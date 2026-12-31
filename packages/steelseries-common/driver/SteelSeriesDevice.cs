// RGB Manager for MSI Laptops - lighting for the keyboards, light bars and lid logos of MSI laptops
// Copyright (C) 2026 Hüseyin Yamakoğlu <huseyin@yamakoglu.com>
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
using System.Text;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.Packages.SteelSeries
{
    /// <summary>What a SteelSeries controller's memory should hold: its color table and the programs the table refers to.</summary>
    public sealed class SteelSeriesState : DeviceState
    {
        public readonly HardwareState Hw;

        public SteelSeriesState(HardwareState hw) { Hw = hw ?? new HardwareState(); }

        public override bool HasPrograms { get { return Hw.Programs != null && Hw.Programs.Count > 0; } }

        public override bool SameAs(DeviceState other)
        {
            var o = other as SteelSeriesState;
            return o != null && SteelSeriesCompiler.StateEquals(Hw, o.Hw);
        }
    }

    /// <summary>
    /// One SteelSeries controller (KLC or ALC) as the engine sees it. The device talks to its controller through the
    /// SteelSeriesHub (the DeviceHub), which owns both HID links and the one writer thread that writes their
    /// memory (programs, table packets 20 ms apart, the commit, 250 ms of rest): the two controllers share that
    /// writer, so their writes can go out as a pair (SteelSeriesGroup).
    /// </summary>
    public abstract class SteelSeriesDevice : ILightingDevice, IRawReports, IRescannable, IColorScaled, IDimsItself
    {
        protected readonly ISteelSeriesHub Hub;
        readonly SteelSeriesGroup _group;
        readonly DeviceTiming _timing;

        /// <summary>Which of the hub's two links this device is.</summary>
        public readonly PhysicalDevice Physical;

        protected SteelSeriesDevice(ISteelSeriesHub hub, SteelSeriesGroup group, PhysicalDevice physical, double settleSeconds, WaveRuler ruler)
        {
            if (hub == null) throw new ArgumentNullException("hub");
            Hub = hub;
            _group = group;
            Physical = physical;
            Limits = SteelSeriesShared.Limits(ruler);
            _timing = new DeviceTiming();
            _timing.MaxFps = 60;                         // measured on the GE68: 60 frames a second reach both controllers
            _timing.SettleSeconds = settleSeconds;
            _timing.FrameKeepAliveSeconds = 2.0;
            _timing.FrameStaysUntilCommit = true;        // a 0x0C frame stays on the LEDs until the next 09 commit re-renders the table
            _timing.TableWriteInterruptsStream = true;   // the commit re-renders the table (black under a streamed zone) and the controller rests 250 ms after it
            // No timed rewrite after a connect - the hub's one re-queue of the last state at every (re)connect stays
            // (SteelSeriesHub.EnsureConnected). This said "No rewrite after a connect", which that
            // re-queue contradicts. On the reference machine the keyboard, or the bar, went dark after a boot now
            // and then while the app had written them, and a later write lit them again; an earlier app wrote the memory again 10 s
            // and 45 s after a controller connected, which did not help. The darkness was MSI's LEDKeeper's
            // (MSI Center's Mystic Light): at every sign-in it writes the keyboard controller, and a run left both
            // controllers dark about 20 s after the app's first write; with Mystic Light removed they stayed lit. The app
            // can follow LEDKeeper and write again after each of its runs (Settings › General) - a fixed time here does not
            // know when it runs. The hub logs what each write sent and how long it took (SteelSeriesHub.WriteStates)
        }

        public abstract string Key { get; }
        public abstract string Name { get; }
        public abstract LightCaps Caps { get; }
        public Disclosure Disclosure { get { return Disclosure.WritesDeviceMemory; } }
        public DeviceTiming Timing { get { return _timing; } }
        public ProgramLimits Limits { get; }
        public IWriteGroup WriteGroup { get { return _group; } }

        public virtual bool IsPresent
        {
            get { try { return Hub.IsPresent(Physical); } catch { return true; } }
        }

        public bool IsConnected
        {
            get { try { return Hub.GetStatus(Physical) == DeviceStatus.Connected; } catch { return false; } }
        }

        public DeviceStatus Status
        {
            get { try { return Hub.GetStatus(Physical); } catch { return DeviceStatus.Missing; } }
        }

        /// <summary>The writer holds the controller for a table write (packets, commit, 250 ms of rest): a frame would not get through.</summary>
        public bool IsBusy
        {
            get { try { return Hub.IsWriting(Physical); } catch { return false; } }
        }

        public DateTime LastCommit
        {
            get { try { return Hub.LastCommitTime(Physical); } catch { return DateTime.MinValue; } }
        }

        public abstract bool SendFrame(DeviceFrame frame);

        /// <summary>The controller's table and programs for a still description (the table layout is the controller's).</summary>
        protected abstract HardwareState CompileTable(StillDescription still);

        public DeviceState Compile(StillDescription still) { return new SteelSeriesState(CompileTable(still)); }

        /// <summary>
        /// The exit state: the still's table and programs, and a black hold program in every slot it leaves free up to the
        /// highest one used before - by the previous state (previous: what the engine handed over last), and
        /// by any write of this session (ISteelSeriesHub.HighestSlotWritten): a design of ten programs followed by
        /// one of two left slots 3..10 holding the first design's programs, which the controller plays at power-on. Slots
        /// filled before the app started (another program, an earlier session) are not known here.
        /// </summary>
        public DeviceState CompileLeave(StillDescription still, DeviceState previous)
        {
            HardwareState hw = CompileTable(still);
            var prev = previous as SteelSeriesState;
            int usedBefore = prev != null && prev.Hw.Programs != null ? prev.Hw.Programs.Count : 0;
            int written = 0;
            try { written = Hub.HighestSlotWritten(Physical); } catch { }
            SteelSeriesCompiler.FillUnusedSlots(hw, Math.Max(usedBefore, written));
            return new SteelSeriesState(hw);
        }

        public void Queue(DeviceState state, bool force)
        {
            var s = state as SteelSeriesState;
            if (s == null) return;
            Hub.SetHardwareState(Physical, ForHub(s), force);
        }

        public bool Flush(int timeoutMs) { return Hub.Flush(timeoutMs); }

        public void Reapply() { Hub.Reapply(Physical); }

        /// <summary>
        /// Looks for the controllers again: the hub enumerates and (re)connects both. The app calls it when the device
        /// changes Windows reports have stopped for a moment, 2 s after a resume (with "Re-apply lighting after sleep" on),
        /// every 2 s in the first minute after the start while a controller it expects is not connected
        /// (AppContext.WatchArrivals - this item was missing at first), on the warning strip's Retry,
        /// Settings' Rescan devices and the setup page's Re-check (all through AppContext.RescanDevices), and the driver test
        /// bench calls it. Both devices share the hub: a call within 500 ms of its last scan - the second device's, right
        /// after the first's - is deferred to the hub's writer thread (SteelSeriesHub.Rescan).
        /// </summary>
        public void Rescan() { Hub.Rescan(); }

        // ---- the controller's color scale: the color correction of its zones (Settings › Advanced) is set there

        int[] _fullScale;   // the scale without a correction, r g b (set by the driver, before the loop runs); null = the controller keeps its own

        /// <summary>
        /// The option "colorScale" of the part's device package - [R, G, B], 64..255 each, 255 = the channel at its full
        /// brightness - goes to the controller, and the color correction as a part of it. Without the option the controller
        /// keeps the scale it has, and the loop corrects the colors.
        /// </summary>
        public void TakeColorScale(FoundController controller, DriverHost host)
        {
            object scale = controller.Option(host, "colorScale");
            if (scale == null) return;
            var rgb = scale as List<object>;
            int r = 0, g = 0, b = 0;
            if (rgb == null || rgb.Count != 3 || !Part(rgb[0], out r) || !Part(rgb[1], out g) || !Part(rgb[2], out b))
            {
                if (host.Log != null) host.Log(Name + ": \"colorScale\" is three whole numbers, " + SsProtocol.MinColorScale + " to 255 - left as the controller has it");
                return;
            }
            _fullScale = new[] { r, g, b };
            SetColorScale(1, 1, 1);
        }

        static bool Part(object v, out int part) { return PackageJson.TryInt(v, out part) && part >= SsProtocol.MinColorScale && part <= 255; }

        public bool ScalesColors { get { return _fullScale != null && !Hub.ColorScaleRefused(Physical); } }

        public void SetColorScale(double r, double g, double b)
        {
            int[] full = _fullScale;
            if (full == null) return;
            int[] scale = Scaled(full, r, g, b);
            Hub.SetColorScale(Physical, scale[0], scale[1], scale[2]);
        }

        static int[] Scaled(int[] full, double r, double g, double b) { return new[] { (int)Math.Round(full[0] * r), (int)Math.Round(full[1] * g), (int)Math.Round(full[2] * b) }; }

        public bool TakesColorScale(double r, double g, double b)
        {
            int[] full = _fullScale;
            return full != null && Array.TrueForAll(Scaled(full, r, g, b), v => v >= SsProtocol.MinColorScale);
        }

        public bool DimsItself { get { return Hub.DimsItself(Physical); } }

        public double LeastBrightness { get { return (Physical == PhysicalDevice.Klc ? SsProtocol.LeastKeyboardBrightness : SsProtocol.LeastBarBrightness) / 255.0; } }

        public double StaysAt { get { return Hub.StaysAt(Physical) / 255.0; } }

        public void SetBrightness(double brightness) { Hub.SetBrightness(Physical, (int)Math.Round(255 * brightness)); }

        /// <summary>A state as the hub gets it: its number for the log, and the color scale the controller shows it with (DeviceState.ColorScale).</summary>
        internal HardwareState ForHub(SteelSeriesState s)
        {
            s.Hw.Version = s.Version;
            s.Hw.ColorScale = s.ColorScale == null || _fullScale == null ? null : Scaled(_fullScale, s.ColorScale.Value.R, s.ColorScale.Value.G, s.ColorScale.Value.B);
            return s.Hw;
        }

        // ---- the Developers tab's raw console: the hub refuses every command the protocol notes do not
        //      document (an unknown output command silenced the ALC once) and a program packet without a
        //      transition (it takes the backlight down); what it refused is the call's reason and stays in its LastError ----

        public int FeatureReportLength { get { return SsProtocol.FeatureLength; } }
        public int OutputReportLength { get { return SsProtocol.OutputLength; } }

        public bool SendRaw(bool feature, byte[] report, out string error)
        {
            error = null;
            if (report == null || report.Length != (feature ? SsProtocol.FeatureLength : SsProtocol.OutputLength))
            {
                error = (feature ? "a feature" : "an output") + " report of this controller is " + (feature ? SsProtocol.FeatureLength : SsProtocol.OutputLength) + " bytes long";
                return false;
            }
            // the reason is the one the hub's SendRaw gives for this call. The hub's
            // LastError, which the console showed until then, is the session's last error: an old refusal, perhaps of the
            // other controller, with its old time - or one another thread recorded while this call ran
            try { return Hub.SendRaw(Physical, report, out error); }
            catch (Exception ex) { error = ex.Message; return false; }
        }

        public string Diagnostics()
        {
            var sb = new StringBuilder();
            sb.Append(Name).Append(": ").Append(Hub.GetStatus(Physical));
            string path = Hub.GetPath(Physical);
            if (path != null) sb.Append(" (").Append(path).Append(')');
            DateTime lc = Hub.LastCommitTime(Physical);
            sb.Append(", last memory write ").Append(lc == DateTime.MinValue ? "none" : lc.ToLocalTime().ToString("HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture));   // the report is the same in every culture: ":" is a culture's time separator in a format
            sb.Append(", power ").Append(Hub.PowerStates(Physical));
            // the writer both SteelSeries controllers share: Settings › Developers › Diagnostics lists devices, not the hub
            sb.Append("; writer ").Append(Hub.PendingJobs).Append(" pending, ").Append(Hub.WritesCompleted).Append(" memory writes done, last error ").Append(Hub.LastError ?? "none");
            return sb.ToString();
        }
    }

    /// <summary>
    /// The KLC and the ALC are written by one writer thread: two states handed over together are written as a pair -
    /// every packet of both first, then the two commits back to back - so a change reaches the keyboard and the bar
    /// within about 20 ms of each other instead of a commit's rest apart.
    /// </summary>
    public sealed class SteelSeriesGroup : IWriteGroup
    {
        readonly ISteelSeriesHub _hub;

        public SteelSeriesGroup(ISteelSeriesHub hub)
        {
            if (hub == null) throw new ArgumentNullException("hub");
            _hub = hub;
        }

        public void Queue(ILightingDevice[] devices, DeviceState[] states, bool[] forces)
        {
            if (devices == null || states == null) return;
            HardwareState klc = null, alc = null;
            bool fk = false, fa = false;
            for (int i = 0; i < devices.Length && i < states.Length; i++)
            {
                var d = devices[i] as SteelSeriesDevice;
                var s = states[i] as SteelSeriesState;
                if (d == null || s == null) continue;
                bool force = forces != null && i < forces.Length && forces[i];
                if (d.Physical == PhysicalDevice.Klc) { klc = d.ForHub(s); fk = force; }
                else { alc = d.ForHub(s); fa = force; }
            }
            if (klc == null && alc == null) return;
            _hub.SetHardwareStates(klc, alc, fk, fa);
        }

        public void ReapplyAll() { _hub.ReapplyAll(); }
    }
}
