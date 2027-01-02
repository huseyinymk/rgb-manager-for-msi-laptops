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
using RgbManagerForMsiLaptops.Core;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.Packages.Template
{
    /// <summary>
    /// TEMPLATE: a controller that takes volatile frames and nothing else (LightCaps.Stream) - the smallest useful
    /// driver: every software effect of the app works with it. It opens its HID interface lazily, on the first frame
    /// (tried again every two seconds while the controller is missing), sends each frame as the output reports
    /// BuildReports makes, and has no memory to write (Compile gives a state that never changes, Queue does nothing).
    /// When the app asks for a rescan (IRescannable) it looks for its interface again - a controller that was only
    /// expected at the start, or that came back under another path, is found there. With DriverHost.NoHardware (the UI
    /// shots, the tests) it never opens anything. Any thread; SendFrame is called from one thread at a time - the render
    /// thread, or, for a device the LED mapping tool opened itself, a thread of the tool's (under its own lock) - and the
    /// template's _lock guards it anyway. At the app's exit (IDisposable) it closes the handle it opened.
    ///
    /// The parts to fill in are marked TODO. As it is, BuildReports makes no report: the template sends NOTHING to a
    /// device until you write your controller's documented protocol there.
    /// </summary>
    public sealed class TemplateDevice : ILightingDevice, IRescannable, IDisposable
    {
        /// <summary>TODO: your controller's output report length, report id byte included (the "outputReport" of package.json).</summary>
        public const int OutputLength = 65;

        const int ReconnectMs = 2000;   // a missing controller is looked for at most this often

        readonly FoundController _controller;
        readonly DriverHost _host;
        readonly DeviceTiming _timing = new DeviceTiming();
        readonly object _lock = new object();
        HidDevice _hid;              // opened on the first frame (never with NoHardware)
        string _path;                // the interface's path: the one recognition found, or the one Rescan found (null: not yet)
        // what the engine asks every frame, from any thread, is kept in volatile fields: cheap and lock-free (a
        // SendFrame holds _lock while its reports go out)
        volatile bool _seen;         // the controller was found in this session (IsPresent is sticky)
        volatile bool _connected;    // the interface was open after the last attempt
        volatile bool _failing;      // the last frame could not be written (Status: Error until one is - or Missing, when the controller cannot be opened)
        bool _disposed;              // Dispose closed the handle: nothing opens it again (under _lock)
        long _lastTry = Ticks.Now - ReconnectMs;
        long _frames, _failed;

        public TemplateDevice(FoundController controller, DriverHost host)
        {
            _controller = controller;
            _host = host;
            // Recognition found the controller's interface in this scan, so it has been seen (a controller that is only
            // expected - seen on this machine before, not there now - comes without a path, and Rescan looks for it).
            // The engine renders, streams and writes nothing for a device that is not present: a device that waited for
            // its first frame to become present would wait for ever.
            _path = controller != null && controller.Hid != null && !string.IsNullOrEmpty(controller.Hid.Path) ? controller.Hid.Path : null;
            _seen = _path != null;
            // TODO: what your controller takes. MaxFrameLeds = the most LEDs one frame can carry (0 = no limit known).
            // FrameStaysUntilCommit: a frame stays on the LEDs until something replaces it - on a controller without a
            // memory, the next frame - so when a stream ends (the lights go off) the engine sends one last frame, black.
            // Set it false only if the LEDs go dark by themselves when frames stop; with false on any other controller,
            // the last picture would stay lit after the lights went off. FramesTimeOut: true when the controller drops a
            // frame that is not sent again within a few seconds and shows an effect of its own - the engine then keeps
            // sending (black while the lights are off); FrameKeepAliveSeconds must then be shorter than its timeout.
            // TableWriteInterruptsStream only matters for a device with a memory (the guide, section 6).
            _timing.MaxFps = 60;
            _timing.FrameKeepAliveSeconds = 2.0;
            _timing.MaxFrameLeds = 0;
            _timing.FrameStaysUntilCommit = true;
            _timing.FramesTimeOut = false;
            _timing.TableWriteInterruptsStream = false;
        }

        public string Key { get { return _controller != null ? _controller.Key : ""; } }
        // TODO: a short English name for the logs and the diagnostics card (Settings › Developers)
        public string Name { get { return "Template device"; } }
        public LightCaps Caps { get { return LightCaps.Stream; } }
        public Disclosure Disclosure { get { return Disclosure.None; } }   // frames only: nothing is kept, nothing else is touched
        public DeviceTiming Timing { get { return _timing; } }
        public ProgramLimits Limits { get { return null; } }               // no in-device programs
        public IWriteGroup WriteGroup { get { return null; } }
        public bool IsPresent { get { return _seen; } }
        public bool IsConnected { get { return _connected; } }
        // a controller that is there but refuses frames is an Error - not Connected and Missing by turns, as the handle
        // opens and closes again; one that cannot be opened is Missing (EnsureOpen)
        public DeviceStatus Status { get { return _failing ? DeviceStatus.Error : _connected ? DeviceStatus.Connected : DeviceStatus.Missing; } }
        public bool IsBusy { get { return false; } }                        // nothing is ever written into a memory
        public DateTime LastCommit { get { return DateTime.MinValue; } }

        /// <summary>One volatile picture: every LED of every zone of the device. A few milliseconds at most; false when the controller is not there.</summary>
        public bool SendFrame(DeviceFrame frame)
        {
            if (frame == null) return false;
            lock (_lock)
            {
                if (!EnsureOpen()) return false;
                bool ok = true;
                foreach (byte[] report in BuildReports(frame))
                    if (!_hid.SetOutputReport(report)) { ok = false; break; }
                if (ok) _frames++; else _failed++;
                _failing = !ok;
                // a failed send closes the interface after one retry - and HidDevice's reconnect for that retry looks for it
                // among all of the machine's HID interfaces, on this thread (the render thread): a SetupDi enumeration, a few
                // milliseconds at most (the guide, section 5)
                _connected = _hid.Connected;
                return ok;
            }
        }

        /// <summary>
        /// TODO: the reports of one frame, in your controller's DOCUMENTED protocol. frame.LedIds[i] gets the color
        /// frame.Rgb[i * 3], frame.Rgb[i * 3 + 1], frame.Rgb[i * 3 + 2] (brightness and color correction applied). Each
        /// report is OutputLength bytes, report id first. Never guess a command: a report the firmware does not expect
        /// can switch the controller into a state it keeps in its own memory - on the reference machine one such report
        /// left the light bar's controller dark through a full power drain and a BIOS reset, and only the same command
        /// with its normal value brought it back (tools/alc-recovery). The template makes none, so it sends nothing.
        /// </summary>
        List<byte[]> BuildReports(DeviceFrame frame)
        {
            var reports = new List<byte[]>();
            // The shape only - NOT a real protocol:
            //   var r = new byte[OutputLength];
            //   r[0] = 0x00;   // the report id
            //   ...your controller's command bytes, then its records from frame.LedIds and frame.Rgb...
            //   reports.Add(r);
            return reports;
        }

        /// <summary>Opens the interface recognition found, at most every ReconnectMs while it is missing; never with NoHardware. Under _lock.</summary>
        bool EnsureOpen()
        {
            if (_host != null && _host.NoHardware) return false;
            if (_disposed) return false;   // the app is ending: the handle stays closed (Dispose)
            if (_hid != null && _hid.Connected) { _connected = true; return true; }
            long now = Ticks.Now;
            if (_hid != null && Ticks.Since(_lastTry, now) < ReconnectMs) return false;
            _lastTry = now;
            if (_hid == null)
            {
                // the very interface recognition (or Rescan) found - its path -, with the report length of the package's
                // match entry; an expected controller that has not been found yet has none
                if (_path == null) return false;
                _hid = new HidDevice(_path, 0, OutputLength);
            }
            // only the known path is opened: Connect(null) would enumerate every HID interface of the machine, and
            // this runs on the render thread (SendFrame must return within a few milliseconds). Looking for the controller
            // anew is Rescan's work, on a pool thread.
            // a controller that cannot be opened is missing, whatever its last frame did: a frame that failed as the
            // controller went away must not keep it in Error for as long as it is gone
            if (!_hid.Connect(new List<string> { _path })) { _connected = false; _failing = false; return false; }
            // (it is present already: a path is only set together with _seen - the constructor, Found)
            _connected = true;
            return true;
        }

        // ---- looking for the controller again ----

        /// <summary>
        /// IRescannable: the app calls it on a pool thread after every device change Windows reports, 2 s after a
        /// resume (with "Re-apply lighting after sleep" on) and when the user asks for a rescan. While the interface is
        /// not open it is looked for again, read-only, the way recognition looks (FindInterface). That matters most for
        /// a controller that was only EXPECTED at the start - seen on this machine before, not there yet: some
        /// controllers enumerate seconds after a boot. It comes without a path, is not present, and so gets no frame
        /// that could open it: without a rescan it would stay dark for the whole session. Found, it is present, and the
        /// engine starts sending it frames. Never with NoHardware.
        /// </summary>
        public void Rescan()
        {
            if (_host != null && _host.NoHardware) return;
            if (_connected) return;
            Found(FindInterface(HidInfo.Scan(), _controller));   // outside the lock: a scan takes a few milliseconds
        }

        /// <summary>The controller's interface is there (path; null = it is not): present from now on, opened by the next frame.</summary>
        void Found(string path)
        {
            if (path == null) return;
            bool first;
            lock (_lock)
            {
                // another path than the one the handle was made for (the controller came back elsewhere): a new handle
                if (_hid != null && !string.Equals(_hid.PathMatch, path, StringComparison.OrdinalIgnoreCase)) { _hid.Dispose(); _hid = null; }
                _path = path;
                _lastTry = Ticks.Now - ReconnectMs;   // the next frame may open it at once
                // present together with its path, under the lock the frames take: a frame never finds a path of a
                // controller that is not present yet
                first = !_seen;
                _seen = true;
            }
            if (first && _host != null && _host.Log != null) _host.Log(Name + ": found (" + path + ")");
        }

        /// <summary>
        /// The path of this controller's interface among hids, or null: the vendor id, product id and interface of the
        /// controller recognition found or the settings remembered, taken by the package's match list and by the
        /// driver's closer look (TemplateDriver.Matches). Pure: it only compares what Windows told of each interface.
        /// </summary>
        public static string FindInterface(IList<HidInfo> hids, FoundController controller)
        {
            HidInfo want = controller != null ? controller.Hid : null;
            if (hids == null || want == null) return null;
            List<DriverMatch> matches = Recognition.MatchesOf(controller.Driver);
            var driver = new TemplateDriver();
            foreach (HidInfo h in hids)
            {
                if (h == null || h.Vid != want.Vid || h.Pid != want.Pid || Math.Max(0, h.Interface) != Math.Max(0, want.Interface)) continue;
                if (matches.Exists(m => m.Matches(h)) && driver.Matches(h)) return h.Path;
            }
            return null;
        }

        // ---- no memory: the engine never needs one written (a device with a memory: the guide, section 6) ----

        sealed class NoState : DeviceState
        {
            public override bool HasPrograms { get { return false; } }
            public override bool SameAs(DeviceState other) { return other is NoState; }
        }

        public DeviceState Compile(StillDescription still) { return new NoState(); }
        public DeviceState CompileLeave(StillDescription still, DeviceState previous) { return new NoState(); }
        public void Queue(DeviceState state, bool force) { }
        public bool Flush(int timeoutMs) { return true; }
        public void Reapply() { }

        /// <summary>The status the Hardware card shows (Connected, Missing, Error - not the handle alone: a failed frame closes it) and the frames so far.</summary>
        public string Diagnostics()
        {
            lock (_lock) return Name + ": " + Status + ", " + _frames + " frame(s) sent, " + _failed + " failed";
        }

        /// <summary>
        /// IDisposable: the app disposes the device once at its exit, after the last frame -
        /// and recognition at once when the device's package gave it no zone. The HID handle the template opened is closed
        /// here (it stayed open until the process ended), and nothing opens it again. A driver that keeps more - a writer
        /// thread, a port - stops or closes it here too (the guide, section 4: the optional interfaces).
        /// </summary>
        public void Dispose()
        {
            lock (_lock)
            {
                _disposed = true;
                if (_hid != null) { _hid.Dispose(); _hid = null; }
                _connected = false;
            }
        }
    }
}
