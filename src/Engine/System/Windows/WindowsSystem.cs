// RGB Manager for MSI Laptops - lighting for the keyboards, light bars and lid logos of MSI laptops
// Copyright (C) 2026, 2027 Hüseyin Yamakoğlu <huseyin@yamakoglu.com>
//
// This file is part of RGB Manager for MSI Laptops.
//
// RGB Manager for MSI Laptops is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, version 3.
//
// RGB Manager for MSI Laptops is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with RGB Manager for MSI Laptops.  If not, see <https://www.gnu.org/licenses/>.
//
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;
using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>What the engine asks of Windows (the calls the samplers made themselves; the words on each are theirs).</summary>
    [SupportedOSPlatform("windows")]
    sealed class WindowsSystem : SystemPort
    {
        [StructLayout(LayoutKind.Sequential)]
        struct FILETIME { public uint Low, High; public ulong Value { get { return ((ulong)High << 32) | Low; } } }

        [StructLayout(LayoutKind.Sequential)]
        struct MEMORYSTATUSEX
        {
            public uint Length, MemoryLoad;
            public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct SYSTEM_POWER_STATUS
        {
            public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag;
            public int BatteryLifeTime, BatteryFullLifeTime;
        }

        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetSystemTimes(out FILETIME idle, out FILETIME kernel, out FILETIME user);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX buffer);
        [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS status);
        [DllImport("user32.dll")] static extern short GetKeyState(int virtualKey);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_ID_List_SizeW(out int length, string filter, int flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_ID_ListW(string filter, char[] buffer, int length, int flags);

        // ------------------------------------------------------------------ the loads and the power

        public override bool CpuTimes(out ulong idle, out ulong all)
        {
            FILETIME i, kernel, user;
            bool ok = GetSystemTimes(out i, out kernel, out user);
            idle = i.Value; all = kernel.Value + user.Value;   // the kernel's time has the idle time in it
            return ok;
        }

        public override float MemoryLoad()
        {
            var m = new MEMORYSTATUSEX();
            m.Length = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            return GlobalMemoryStatusEx(ref m) ? Math.Max(0f, Math.Min(1f, m.MemoryLoad / 100f)) : -1f;
        }

        [DllImport("iphlpapi.dll")] static extern int ConvertInterfaceGuidToLuid(ref Guid id, out ulong luid);
        [DllImport("iphlpapi.dll")] static extern int GetIfEntry2(byte[] row);

        /// <summary>
        /// From the adapter's row (MIB_IF_ROW2 of netioapi.h, 1352 bytes: the LUID it is asked by at 0, its flags at
        /// 1152 - bit 0 a device, bit 1 a filter). .NET lists the filters of an adapter beside it, each with its counters.
        /// </summary>
        public override int AdapterKind(NetworkInterface adapter)
        {
            Guid id; ulong luid;
            if (!Guid.TryParse(adapter.Id, out id) || ConvertInterfaceGuidToLuid(ref id, out luid) != 0) return 1;
            var row = new byte[1352];
            BitConverter.GetBytes(luid).CopyTo(row, 0);
            if (GetIfEntry2(row) != 0) return 1;
            return (row[1152] & 2) != 0 ? 0 : (row[1152] & 1) != 0 ? 2 : 1;
        }

        public override bool Power(out bool onAc, out int percent, out bool charging)
        {
            onAc = true; percent = -1; charging = false;
            SYSTEM_POWER_STATUS s;
            if (!GetSystemPowerStatus(out s)) return false;
            onAc = s.ACLineStatus != 0;   // 0 = battery, 1 = mains, 255 = unknown
            bool none = (s.BatteryFlag & 128) != 0 || s.BatteryLifePercent > 100;   // 128 = no system battery; 255 % = unknown
            percent = none ? -1 : s.BatteryLifePercent;
            // BatteryFlag 255 = "unknown": every bit set, the charging bit (8) too
            charging = s.BatteryFlag != 255 && (s.BatteryFlag & 128) == 0 && (s.BatteryFlag & 8) != 0;
            return true;
        }

        /// <summary>Windows' own "GPU Engine" counters: the busiest engine of any adapter, summed over the processes, which is the number Task Manager shows; nothing is asked of the graphics driver, so a sleeping discrete GPU stays asleep.</summary>
        public override LoadMeter GpuMeter() { return new CounterMeter(@"\GPU Engine(*)\Utilization Percentage", false); }

        /// <summary>How much of the time the physical disks were NOT idle.</summary>
        public override LoadMeter DiskMeter() { return new CounterMeter(@"\PhysicalDisk(_Total)\% Idle Time", true); }

        sealed class CounterMeter : LoadMeter
        {
            readonly PdhCounter _counter;
            readonly bool _idle;   // the counter is the time nothing is done, in percent
            public CounterMeter(string path, bool idle) { _counter = new PdhCounter(path); _idle = idle; }

            public override double Read()
            {
                List<KeyValuePair<string, double>> all = _counter.Read();
                if (all == null) return double.NaN;
                if (_idle) return all.Count == 0 || double.IsNaN(all[0].Value) ? double.NaN : 1.0 - all[0].Value / 100.0;
                var byEngine = new Dictionary<string, double>();
                double max = 0;
                foreach (KeyValuePair<string, double> d in all)
                {
                    if (double.IsNaN(d.Value) || d.Value <= 0) continue;
                    // "pid_1234_luid_0x…_0x…_phys_0_eng_3_engtype_3D": the engine is what follows the process id
                    int at = d.Key.IndexOf("luid_", StringComparison.OrdinalIgnoreCase);
                    string engine = at >= 0 ? d.Key.Substring(at) : d.Key;
                    double sum; byEngine.TryGetValue(engine, out sum);
                    byEngine[engine] = sum += d.Value;
                    if (sum > max) max = sum;
                }
                return max / 100.0;
            }

            public override void Restart() { _counter.Restart(); }
            public override void Dispose() { _counter.Dispose(); }
        }

        // ------------------------------------------------------------------ the volume and the screen's brightness

        /// <summary>Core Audio's IAudioEndpointVolume of the default output: the number and the mute switch Windows' own volume flyout shows. The endpoint is looked up again every three seconds, so that a switch to the headphones is followed.</summary>
        public override OutputVolume Volume() { return new EndpointVolume(); }

        sealed class EndpointVolume : OutputVolume
        {
            const int EndpointEveryMs = 3000;   // also the pace of the retries while there is no sound device at all
            IAudioEndpointVolume _vol;
            long _tick = Ticks.Now - EndpointEveryMs * 2;
            string _why = "";

            public override void Read(out float level, out bool muted, out string error)
            {
                level = -1f; muted = false; error = "";
                if (Ticks.Since(_tick) >= EndpointEveryMs)
                {
                    _tick = Ticks.Now;
                    IAudioEndpointVolume fresh = DefaultOutput();
                    if (fresh != null || _vol == null) { Release(ref _vol); _vol = fresh; }
                }
                if (_vol == null) { error = _why; return; }
                try
                {
                    float l; bool m = false;
                    int hr = _vol.GetMasterVolumeLevelScalar(out l);
                    if (hr >= 0) hr = _vol.GetMute(out m);
                    if (hr >= 0) { level = l < 0 ? 0f : l > 1 ? 1f : l; muted = m; return; }
                    // a reading that failed says so too (the device went away, say), until the next that works
                    error = "the sound output did not answer (0x" + hr.ToString("X8", CultureInfo.InvariantCulture) + ")";
                }
                catch (Exception ex) { error = ex.Message; }
                Release(ref _vol);
                _why = error;
            }

            IAudioEndpointVolume DefaultOutput()
            {
                IMMDeviceEnumerator en = null;
                try
                {
                    en = (IMMDeviceEnumerator)new MMDeviceEnumeratorObject();
                    // without a control: no sound output at all is no error (the volume reads
                    // unknown), a look-up that failed or a device that refused its control is
                    string why;
                    IAudioEndpointVolume v = CoreAudio.EndpointVolume(en, CoreAudio.eRender, CoreAudio.eConsole, out why);
                    _why = v != null ? "" : why;
                    return v;
                }
                catch (Exception ex) { _why = ex.Message; return null; }
                finally { if (en != null) try { Marshal.ReleaseComObject(en); } catch { } }
            }

            public override void Dispose() { Release(ref _vol); }
        }

        static void Release(ref IAudioEndpointVolume v)
        {
            if (v == null) return;
            try { Marshal.ReleaseComObject(v); } catch { }
            v = null;
        }

        /// <summary>WmiMonitorBrightness in root\wmi: what the brightness keys move.</summary>
        public override float ScreenBrightness()
        {
            float found = -1f;
            using (var wmi = new Wmi(@"root\wmi"))
                foreach (WmiObject o in wmi.Query("SELECT Active, CurrentBrightness FROM WmiMonitorBrightness"))
                    using (o)
                    {
                        object active = o["Active"], b = o["CurrentBrightness"];
                        if (found >= 0 || (active is bool && !(bool)active)) continue;   // (the first active one; the others are let go of)
                        if (b != null) found = Share(b);
                    }
            return found;
        }

        public override IDisposable WatchScreenBrightness(Action<float> changed)
        {
            var w = new WmiWatch(@"root\wmi", "SELECT * FROM WmiMonitorBrightnessEvent", delegate(WmiObject ev)
            {
                object active = ev["Active"], b = ev["Brightness"];
                if (active is bool && !(bool)active) return;
                if (b != null) changed(Share(b));
            }, null);
            w.Start();
            return w;
        }

        static float Share(object percent) { return Math.Min(1f, Math.Max(0f, Convert.ToInt32(percent, CultureInfo.InvariantCulture) / 100f)); }

        // ------------------------------------------------------------------ the switches a keyboard shows

        const int EndpointCheckMs = 1000;
        long _lastEndpointTick = Ticks.Now - EndpointCheckMs * 2;
        bool _endpointsValid;   // the endpoints held are the defaults of _endpointIds, each that exists answered
        IAudioEndpointVolume _render, _captureConsole, _captureComm;
        readonly string[] _endpointIds = new string[3];   // the ids they were taken for: output, mic (console), mic (communications); null = none

        /// <summary>
        /// The mute states of the default output and microphone. Windows' defaults are looked at once a
        /// second (FollowDefaults): a headset that became the default output or mic - plugged in, chosen in the sound settings
        /// - is read from then on, and a mic that appears after the start is picked up. Until then the endpoints were looked
        /// up again only after a read failed: while the laptop's own speakers and mic stayed present and answered, mute and
        /// micMute read them on.
        /// </summary>
        public override void Mutes(out bool output, out bool microphone)
        {
            output = false; microphone = false;
            if (Ticks.Since(_lastEndpointTick) >= EndpointCheckMs)
            {
                _lastEndpointTick = Ticks.Now;
                FollowDefaults();
            }
            if (!_endpointsValid) return;
            bool m1 = false, m2 = false, m3 = false;
            bool ok = Mute(_render, out m1) & Mute(_captureConsole, out m2) & Mute(_captureComm, out m3);
            if (!ok)
            {
                // the endpoint went away (device change): read as "off" now, taken again at the next look
                ReleaseEndpoints();
                return;
            }
            output = m1;
            microphone = m2 || m3;
        }

        /// <summary>
        /// Looks at the ids of the default output and microphone, and takes their volume controls again when they are not
        /// the ones held (MustLookUp): a default that changed, came or went, or endpoints a read found gone.
        /// </summary>
        void FollowDefaults()
        {
            IMMDeviceEnumerator en = null;
            try
            {
                en = (IMMDeviceEnumerator)new MMDeviceEnumeratorObject();
                // the output of the console role, as the volume meter and the loopback read it (CoreAudio)
                string[] ids = { CoreAudio.DefaultId(en, CoreAudio.eRender, CoreAudio.eConsole), CoreAudio.DefaultId(en, CoreAudio.eCapture, CoreAudio.eConsole),
                                 CoreAudio.DefaultId(en, CoreAudio.eCapture, CoreAudio.eCommunications) };
                if (!MustLookUp(_endpointsValid, _endpointIds, ids)) return;
                ReleaseEndpoints();
                _render = Endpoint(en, CoreAudio.eRender, CoreAudio.eConsole);
                _captureConsole = Endpoint(en, CoreAudio.eCapture, CoreAudio.eConsole);
                _captureComm = Endpoint(en, CoreAudio.eCapture, CoreAudio.eCommunications);
                Array.Copy(ids, _endpointIds, ids.Length);
                // valid when every default that exists gave its control: one that refused is asked again at the next look
                _endpointsValid = (ids[0] == null || _render != null) && (ids[1] == null || _captureConsole != null) && (ids[2] == null || _captureComm != null);
            }
            catch { ReleaseEndpoints(); }
            finally { if (en != null) try { Marshal.ReleaseComObject(en); } catch { } }
        }

        /// <summary>The endpoints must be taken again: the ones held are not valid, or a default's id is not the one they were taken for (a default that changed, came or went).</summary>
        static bool MustLookUp(bool valid, string[] held, string[] now)
        {
            if (!valid) return true;
            for (int i = 0; i < now.Length; i++) if (!string.Equals(held[i], now[i], StringComparison.Ordinal)) return true;
            return false;
        }

        static bool Mute(IAudioEndpointVolume v, out bool muted)
        {
            muted = false;
            if (v == null) return true;   // no such endpoint (no microphone, say): not an error
            try { return v.GetMute(out muted) >= 0; }
            catch { return false; }
        }

        /// <summary>
        /// One endpoint's volume control, null when there is none or COM fails (the other endpoints are still tried; a
        /// default that exists and gave none is asked again at the next look, FollowDefaults - why it failed is not shown
        /// anywhere, so it is not kept).
        /// </summary>
        static IAudioEndpointVolume Endpoint(IMMDeviceEnumerator en, int flow, int role)
        {
            string why;
            try { return CoreAudio.EndpointVolume(en, flow, role, out why); }
            catch { return null; }
        }

        void ReleaseEndpoints()
        {
            Release(ref _render); Release(ref _captureConsole); Release(ref _captureComm);
            _endpointsValid = false;
        }

        const string TouchpadStatusKey = @"Software\Microsoft\Windows\CurrentVersion\PrecisionTouchPad\Status";

        /// <summary>The precision-touchpad status key Windows keeps for the touchpad's on / off switch.</summary>
        public override bool TouchpadOff()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(TouchpadStatusKey, false))
                {
                    object v = k != null ? k.GetValue("Enabled") : null;
                    return v is int && (int)v == 0;
                }
            }
            catch { return false; }
        }

        // ---- the discrete GPU's power state (the standard signal dgpuActive) ----
        // Some laptops show the GPU mode with their power LED; a keyboard package says so with its power key's
        // "indicatorColor" (signal dgpuActive) - which laptops, and in what colors, is the packages' to say, not this
        // reader's. The mode shows in the device power state of the display adapters, which Windows keeps and hands
        // out without touching the device (a query never wakes a sleeping GPU): DEVPKEY_Device_PowerData,
        // PD_MostRecentPowerState = 1 (on) .. 4 (off). Measured: NVIDIA D0, Intel D3 = discrete mode.
        const int CM_GETIDLIST_FILTER_PRESENT = 0x100, CM_GETIDLIST_FILTER_CLASS = 0x200;
        const string DisplayClassGuid = "{4d36e968-e325-11ce-bfc1-08002be10318}";

        /// <summary>Discrete = an NVIDIA adapter, or an AMD one next to an Intel adapter. A query of Windows' own bookkeeping, under a millisecond.</summary>
        public override int DiscreteGpu()
        {
            try
            {
                int len;
                const int flags = CM_GETIDLIST_FILTER_CLASS | CM_GETIDLIST_FILTER_PRESENT;
                if (CM_Get_Device_ID_List_SizeW(out len, DisplayClassGuid, flags) != 0 || len <= 1) return -1;
                var buf = new char[len];
                if (CM_Get_Device_ID_ListW(DisplayClassGuid, buf, len, flags) != 0) return -1;
                string[] ids = new string(buf).Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries);
                bool intel = false;
                foreach (string id in ids) if (id.IndexOf("VEN_8086", StringComparison.OrdinalIgnoreCase) >= 0) intel = true;
                int result = -1;
                foreach (string id in ids)
                {
                    bool nvidia = id.IndexOf("VEN_10DE", StringComparison.OrdinalIgnoreCase) >= 0;
                    bool amd = id.IndexOf("VEN_1002", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!nvidia && !(amd && intel)) continue;
                    int state = DevicePower.NodeState(id);   // 1 = D0 .. 4 = D3, -1 unread
                    if (state == 1) return 1;
                    if (state >= 2 && state <= 4) result = 0;
                }
                return result;
            }
            catch { return -1; }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct LASTINPUTINFO { public uint Size, Time; }
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO info);

        public override double SecondsSinceInput()
        {
            var last = new LASTINPUTINFO { Size = (uint)Marshal.SizeOf<LASTINPUTINFO>() };
            return GetLastInputInfo(ref last) ? unchecked((uint)Environment.TickCount - last.Time) / 1000.0 : 0;
        }

        public override bool LockKey(LockKey key, out bool on)
        {
            const int VK_CAPITAL = 0x14, VK_NUMLOCK = 0x90, VK_SCROLL = 0x91;
            on = (GetKeyState(key == Engine.LockKey.Caps ? VK_CAPITAL : key == Engine.LockKey.Num ? VK_NUMLOCK : VK_SCROLL) & 1) != 0;
            return true;
        }

        // ---- the microphone and the camera in use ----
        // What Windows itself shows with the microphone icon in the taskbar. Read from the place Windows keeps it for the
        // privacy page of its Settings: HKCU\…\CapabilityAccessManager\ConsentStore\microphone (and \webcam), one key per app
        // - the desktop programs under "NonPackaged" - each with the time it last started and last stopped using the device;
        // a stop time of 0 means "still using it". Read-only, the user's own registry hive, no administrator rights (checked
        // on the reference machine: nine app keys and one desktop program under "microphone"). When the app runs
        // elevated under ANOTHER account than the one signed in, the hive read is that account's and nothing is ever in use.
        // A read takes a millisecond or two.
        const string MediaStore = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\";

        public override bool MicrophoneInUse() { return InUse("microphone"); }
        public override bool CameraInUse() { return InUse("webcam"); }

        static bool InUse(string capability)
        {
            try
            {
                using (RegistryKey root = Registry.CurrentUser.OpenSubKey(MediaStore + capability, false))
                    return root != null && AnyInUse(root, 0);
            }
            catch { return false; }
        }

        /// <summary>This program's key among the desktop programs: its path with # for the backslashes.</summary>
        static readonly string Own = (Environment.ProcessPath ?? "").Replace('\\', '#');

        static bool AnyInUse(RegistryKey key, int depth)
        {
            foreach (string name in key.GetSubKeyNames())
            {
                try
                {
                    using (RegistryKey sub = key.OpenSubKey(name, false))
                    {
                        if (sub == null || string.Equals(name, Own, StringComparison.OrdinalIgnoreCase)) continue;
                        object start = sub.GetValue("LastUsedTimeStart"), stop = sub.GetValue("LastUsedTimeStop");
                        if (start != null && stop != null && Convert.ToInt64(stop, CultureInfo.InvariantCulture) == 0 && Convert.ToInt64(start, CultureInfo.InvariantCulture) != 0) return true;
                        if (depth == 0 && AnyInUse(sub, 1)) return true;   // "NonPackaged": one key per desktop program
                    }
                }
                catch { }
            }
            return false;
        }

        // ------------------------------------------------------------------ the sound and the screen

        public override string Listen(ISoundSink sink, bool microphone) { return WasapiCapture.Run(sink, microphone); }
        public override ScreenPicture Screen(int width, int height) { return new GdiScreen(width, height); }
    }
}
