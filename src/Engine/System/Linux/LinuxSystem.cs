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
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// What the engine asks of Linux: the small files of /proc and /sys, which any user may read, the
    /// sound server (Pulse) and the X display (X11Screen). Nothing here needs administrator rights, and nothing wakes a
    /// sleeping graphics processor.
    /// </summary>
    [SupportedOSPlatform("linux")]
    sealed class LinuxSystem : SystemPort
    {
        // ------------------------------------------------------------------ the loads and the power

        public override bool CpuTimes(out ulong idle, out ulong all)
        {
            idle = all = 0;
            // "cpu  user nice system idle iowait irq softirq steal guest guest_nice": the guests' time is in user and nice already
            string[] p = FirstLine("/proc/stat").Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (p.Length < 6 || p[0] != "cpu") return false;
            for (int i = 1; i < p.Length && i <= 8; i++)
            {
                ulong v;
                if (!ulong.TryParse(p[i], NumberStyles.None, CultureInfo.InvariantCulture, out v)) return false;
                all += v;
                if (i == 4 || i == 5) idle += v;   // waiting for a disk is idle too, as Windows counts it
            }
            return true;
        }

        public override float MemoryLoad()
        {
            long total = -1, free = -1;
            foreach (string line in File.ReadLines("/proc/meminfo"))
            {
                if (line.StartsWith("MemTotal:", StringComparison.Ordinal)) total = KiloBytes(line);
                else if (line.StartsWith("MemAvailable:", StringComparison.Ordinal)) { free = KiloBytes(line); break; }
            }
            return total > 0 && free >= 0 ? Math.Max(0f, Math.Min(1f, 1f - free / (float)total)) : -1f;
        }

        static long KiloBytes(string line)
        {
            string[] p = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            long v;
            return p.Length > 1 && long.TryParse(p[1], NumberStyles.None, CultureInfo.InvariantCulture, out v) ? v : -1;
        }

        static string FirstLine(string file) { using (var r = new StreamReader(file)) return r.ReadLine() ?? ""; }

        /// <summary>
        /// .NET goes by the hardware type, and the kernel gives a Wi-Fi adapter Ethernet's: "Wi-Fi is on" never held here.
        /// The adapter's folder tells: "phy80211" is its radio, "wireless" the same of older drivers.
        /// </summary>
        public override bool IsWireless(NetworkInterface adapter) { return WirelessIn("/sys/class/net", adapter.Name); }

        static bool WirelessIn(string folder, string name) { return Directory.Exists(folder + "/" + name + "/phy80211") || Directory.Exists(folder + "/" + name + "/wireless"); }

        /// <summary>A device's folder leads to it ("device"); a bridge, a tunnel and a container's end have none.</summary>
        public override int AdapterKind(NetworkInterface adapter) { return KindIn("/sys/class/net", adapter.Name); }

        static int KindIn(string folder, string name) { return Directory.Exists(folder + "/" + name + "/device") ? 2 : 1; }

        const string Supplies = "/sys/class/power_supply";

        public override bool Power(out bool onAc, out int percent, out bool charging)
        {
            onAc = true; percent = -1; charging = false;
            if (!Directory.Exists(Supplies)) return false;
            bool mains = false, online = false;
            double now = 0, full = 0;
            foreach (string d in Directory.GetDirectories(Supplies))
            {
                string type = Libc.Text(d + "/type");
                if (type == "Battery")
                {
                    // a battery of a mouse or a headset says which device it is in
                    if (Libc.Text(d + "/scope") == "Device") continue;
                    if (Libc.Number(d + "/present", 1) == 0) continue;
                    long c = Libc.Number(d + "/capacity", -1);
                    if (c < 0) continue;
                    // several batteries are weighed by what they hold, where they say it
                    double size = Math.Max(1, Math.Max(Libc.Number(d + "/energy_full", 0), Libc.Number(d + "/charge_full", 0)));
                    now += c * size; full += size;
                    if (Libc.Text(d + "/status") == "Charging") charging = true;
                }
                else if (type == "Mains" || type == "USB")
                {
                    mains = true;
                    if (Libc.Number(d + "/online", 0) != 0) online = true;
                }
            }
            if (full > 0) percent = (int)Math.Max(0, Math.Min(100, Math.Round(now / full)));
            onAc = !mains || online || charging;
            return true;
        }

        /// <summary>
        /// The graphics driver's own figure: AMD's gpu_busy_percent, else the share of its time an Intel one was not in its
        /// sleep state. NVIDIA's driver says it to its own library alone, which wakes a sleeping chip: not asked.
        /// </summary>
        public override LoadMeter GpuMeter()
        {
            var files = new List<string>();
            foreach (string card in Directory.Exists("/sys/class/drm") ? Directory.GetDirectories("/sys/class/drm", "card*") : new string[0])
                if (File.Exists(card + "/device/gpu_busy_percent")) files.Add(card + "/device/gpu_busy_percent");
            if (files.Count > 0) return new BusyMeter(files);
            foreach (string card in Directory.Exists("/sys/class/drm") ? Directory.GetDirectories("/sys/class/drm", "card*") : new string[0])
                foreach (string f in new[] { card + "/gt/gt0/rc6_residency_ms", card + "/power/rc6_residency_ms" })
                    if (File.Exists(f)) return new SleepMeter(f);
            throw new PlatformNotSupportedException("no graphics driver here tells its load");
        }

        /// <summary>The busiest of the files that hold a percentage. A sleeping chip is not asked: its power file says so.</summary>
        sealed class BusyMeter : LoadMeter
        {
            readonly List<string> _files;
            public BusyMeter(List<string> files) { _files = files; }

            public override double Read()
            {
                double max = 0;
                foreach (string f in _files)
                {
                    if (Libc.Text(Path.GetDirectoryName(f) + "/power/runtime_status") == "suspended") continue;
                    max = Math.Max(max, Libc.Number(f, 0) / 100.0);
                }
                return max;
            }

            public override void Restart() { }
            public override void Dispose() { }
        }

        /// <summary>A file that counts the milliseconds of sleep.</summary>
        sealed class SleepMeter : LoadMeter
        {
            readonly string _file;
            long _slept = -1, _at;
            public SleepMeter(string file) { _file = file; }

            public override double Read()
            {
                long slept = Libc.Number(_file, -1), at = Environment.TickCount64;
                if (slept < 0) throw new IOException(_file);
                double v = _slept < 0 || at - _at < 50 || slept < _slept ? double.NaN : 1.0 - (slept - _slept) / (double)(at - _at);
                _slept = slept; _at = at;
                return v;
            }

            public override void Restart() { _slept = -1; }
            public override void Dispose() { }
        }

        public override LoadMeter DiskMeter() { return new Disks(); }

        /// <summary>The busiest disk's share of the time with a request under way (/proc/diskstats, the thirteenth number).</summary>
        sealed class Disks : LoadMeter
        {
            Dictionary<string, long> _busy;
            long _at;

            public override double Read()
            {
                var now = new Dictionary<string, long>(StringComparer.Ordinal);
                long at = Environment.TickCount64;
                foreach (string line in File.ReadLines("/proc/diskstats"))
                {
                    string[] p = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    long ms;
                    // the physical disks: a partition's counts are its disk's, a loop or a mapped device's another disk's
                    if (p.Length < 13 || !Directory.Exists("/sys/block/" + p[2] + "/device")) continue;
                    if (long.TryParse(p[12], NumberStyles.None, CultureInfo.InvariantCulture, out ms)) now[p[2]] = ms;
                }
                double max = double.NaN;
                if (_busy != null && at - _at >= 50)
                {
                    max = 0;
                    foreach (KeyValuePair<string, long> d in now)
                    {
                        long before;
                        if (_busy.TryGetValue(d.Key, out before)) max = Math.Max(max, (d.Value - before) / (double)(at - _at));
                    }
                }
                _busy = now; _at = at;
                return max;
            }

            public override void Restart() { _busy = null; }
            public override void Dispose() { }
        }

        // ------------------------------------------------------------------ the volume and the screen's brightness

        public override OutputVolume Volume() { return new ServerVolume(); }

        sealed class ServerVolume : OutputVolume
        {
            public override void Read(out float level, out bool muted, out string error)
            {
                Pulse.State s = Pulse.Now(out error);
                level = s != null ? s.Volume : -1f;
                muted = s != null && s.OutputMuted;
            }
            public override void Dispose() { }
        }

        static string _backlight;   // the folder of the built-in display's, "" = there is none

        /// <summary>
        /// The one the desktops move, by the kernel's own rule (Documentation/ABI/stable/sysfs-class-backlight): the
        /// firmware's before the platform's before the graphics driver's ("raw"), and of several of these the one whose display is
        /// in use - a laptop with two graphics processors has one of each. Until then a "raw" one came first, the last one to choose.
        /// </summary>
        static string BacklightIn(string folder)
        {
            string found = ""; int best = 0;
            if (Directory.Exists(folder))
                foreach (string d in Directory.GetDirectories(folder).Order(StringComparer.Ordinal))
                {
                    string type = Libc.Text(d + "/type");
                    int rank = type == "firmware" ? 4 : type == "platform" ? 3 : Libc.Text(d + "/device/enabled") == "enabled" ? 2 : 1;
                    if (rank > best) { best = rank; found = d; }
                }
            return found;
        }

        public override float ScreenBrightness()
        {
            if (_backlight == null) _backlight = BacklightIn("/sys/class/backlight");
            if (_backlight.Length == 0) return -1f;
            long max = Libc.Number(_backlight + "/max_brightness", 0), now = Libc.Number(_backlight + "/brightness", -1);
            return max > 0 && now >= 0 ? Math.Min(1f, now / (float)max) : -1f;
        }

        public override IDisposable WatchScreenBrightness(Action<float> changed) { return null; }   // asked: two small files

        // ------------------------------------------------------------------ the switches a keyboard shows

        public override void Mutes(out bool output, out bool microphone)
        {
            string error;
            Pulse.State s = Pulse.Now(out error);
            output = s != null && s.OutputMuted;
            microphone = s != null && s.MicrophoneMuted;
        }

        public override bool TouchpadOff() { return false; }   // every desktop keeps it in a place of its own

        /// <summary>Discrete: an NVIDIA chip, or an AMD one beside an Intel one. Its power file says whether it sleeps, without waking it.</summary>
        public override int DiscreteGpu()
        {
            try
            {
                bool intel = false;
                var found = new List<string>();
                foreach (string d in Directory.GetDirectories("/sys/bus/pci/devices"))
                {
                    string c = Libc.Text(d + "/class") ?? "";   // "0x030000" a display, "0x030200" a 3D controller
                    if (!c.StartsWith("0x0300", StringComparison.Ordinal) && !c.StartsWith("0x0302", StringComparison.Ordinal)) continue;
                    string v = Libc.Text(d + "/vendor");
                    if (v == "0x8086") intel = true;
                    else if (v == "0x10de" || v == "0x1002") found.Add(d);
                }
                int result = -1;
                foreach (string d in found)
                {
                    if (Libc.Text(d + "/vendor") == "0x1002" && !intel) continue;
                    string s = Libc.Text(d + "/power/runtime_status");
                    if (s == "active") return 1;
                    if (s == "suspended") result = 0;
                }
                return result;
            }
            catch (Exception) { return -1; }
        }

        [DllImport("libXss.so.1")] static extern IntPtr XScreenSaverAllocInfo();
        [DllImport("libXss.so.1")] static extern int XScreenSaverQueryInfo(IntPtr display, nint window, IntPtr info);
        readonly object _idleLock = new object();
        IntPtr _idleDisplay, _idleInfo;
        bool _noIdle;

        /// <summary>The screen saver of an X display counts it; on Wayland it would count the input of XWayland's programs alone, so there nothing is said.</summary>
        public override double SecondsSinceInput()
        {
            lock (_idleLock)
            {
                if (_noIdle) return 0;
                try
                {
                    if (_idleInfo == IntPtr.Zero)
                    {
                        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"))) { _noIdle = true; return 0; }
                        _idleDisplay = X11.Open();
                        _idleInfo = XScreenSaverAllocInfo();
                    }
                    // XScreenSaverInfo: the window 0, its state 8 and kind 12, until or since 16, the milliseconds without input 24
                    if (XScreenSaverQueryInfo(_idleDisplay, X11.XRootWindow(_idleDisplay, X11.XDefaultScreen(_idleDisplay)), _idleInfo) != 0) return Marshal.ReadInt64(_idleInfo, 24) / 1000.0;
                }
                catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException || ex is PlatformNotSupportedException) { _noIdle = true; }
                return 0;
            }
        }

        public override bool LockKey(LockKey key, out bool on)
        {
            // "input3::capslock": the light the kernel keeps for each keyboard
            string name = key == Engine.LockKey.Caps ? "*::capslock" : key == Engine.LockKey.Num ? "*::numlock" : "*::scrolllock";
            on = false;
            bool any = false;
            foreach (string d in Directory.GetDirectories("/sys/class/leds", name))
            {
                long v = Libc.Number(d + "/brightness", -1);
                if (v < 0) continue;
                any = true;
                if (v > 0) on = true;
            }
            return any;
        }

        public override bool MicrophoneInUse()
        {
            string error;
            Pulse.State s = Pulse.Now(out error);
            return s != null && s.Recording;
        }

        /// <summary>One of the user's programs holds a camera's file open (another user's cannot be seen).</summary>
        public override bool CameraInUse()
        {
            if (!CameraIn("/dev")) return false;
            foreach (string p in Directory.GetDirectories("/proc"))
            {
                if (!char.IsAsciiDigit(p[p.Length - 1])) continue;
                string[] open;
                try { open = Directory.GetFiles(p + "/fd"); } catch (Exception) { continue; }   // another user's, or gone
                foreach (string f in open)
                {
                    try
                    {
                        FileSystemInfo target = File.ResolveLinkTarget(f, false);
                        if (target != null && target.FullName.StartsWith("/dev/video", StringComparison.Ordinal)) return true;
                    }
                    catch (Exception) { }
                }
            }
            return false;
        }

        /// <summary>A camera of any number: one plugged in again while a program held it comes back as "video2", with no "video0".</summary>
        static bool CameraIn(string folder) { return Directory.Exists(folder) && Directory.GetFiles(folder, "video*").Length > 0; }

        // ------------------------------------------------------------------ the sound and the screen

        public override string Listen(ISoundSink sink, bool microphone) { return PulseCapture.Run(sink, microphone); }
        public override ScreenPicture Screen(int width, int height) { return new X11Screen(width, height); }
    }
}
