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
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using RgbManagerForMsiLaptops.Core;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.Packages.MsiKeyboard
{
    /// <summary>
    /// A keyboard controller that takes its colors in groups of lights (MsiKeyboardProtocol), as the engine drives it.
    ///
    /// Frames: such a controller has no command that colors every light at once - the lights of one color take it through
    /// one to four reports -, so a picture of 24 different colors is 48 reports, which do not fit in the few milliseconds
    /// SendFrame has on the render thread. SendFrame keeps the newest picture and returns; a writer thread of the device's own
    /// writes it, only the lights whose color changed, the lights of one color together. An unchanged picture handed over
    /// again - the engine's keep-alive, and its picture after a memory write - is written again whole: another program may
    /// have written the controller (after a resume, for example). A controller that would fall behind
    /// a picture of many shades gets a moving one in fewer (MsiKeyboardProtocol.MaxMovingColors), and its own colors as soon
    /// as it stands still for a moment.
    ///
    /// Memory: a memory write writes every light's color - or the loop it plays by itself (PlaysLoops) - and then saves: the
    /// controller keeps that in its flash and shows it at power-on. The device is busy meanwhile (IsBusy); a picture that comes then waits. A protocol without a
    /// memory is never asked for one (Caps).
    ///
    /// Threads: SendFrame (render thread), Queue / Compile (render thread, the exit's thread), Rescan (a pool thread),
    /// the rest any thread; _lock guards what they share with the writer and is never held during I/O. The writer starts
    /// with the first picture or state. With DriverHost.NoHardware (the UI shots, the tests) nothing is opened and no
    /// writer starts. At the app's exit (IDisposable) the writer stops and the handle is closed.
    ///
    /// Written first as MsiZoneDevice for MSI's 4- and 24-zone controllers; what is the same for the
    /// other controllers of this way moved here with it, their commands into a protocol each.
    /// </summary>
    public sealed class MsiKeyboardDevice : ILightingDevice, IRescannable, IDisposable
    {
        const int ReconnectMs = 2000;   // a controller that cannot be opened is tried again at most this often
        const int IdleWaitMs = 500;     // the writer looks at waiting work at least this often (a state for a missing controller)
        const int StandsStillMs = 150;  // no new picture for this long: the one shown in fewer shades gets its own
        const int FewestBits = 3;       // the coarsest a moving picture's shades get: 8 steps of each color
        const int WriterJoinMs = 1000;

        readonly FoundController _controller;
        readonly DriverHost _host;
        readonly MsiKeyboardProtocol _protocol;
        readonly int _lights;
        readonly DeviceTiming _timing = new DeviceTiming();
        readonly object _lock = new object();
        readonly AutoResetEvent _signal = new AutoResetEvent(false);

        // guarded by _lock
        string _path;                  // the interface's path (recognition's, or the one Rescan found); null = not found yet
        bool _pathChanged;             // Rescan found it under another path: the writer opens that one
        int _featureLength;            // the interface's feature report length (the protocol's until Windows gives one)
        readonly byte[] _want;         // the picture the frames ask for, light by light (lights × 3)
        readonly bool[] _named;        // a frame has given the light a color
        bool _framePending, _frameFull;
        LightState _pending, _written; // the memory state waiting for the writer, and the last one it wrote
        bool _working;                 // the writer is at a picture or a state (Flush waits for it)
        bool _startOver;               // Reapply without a memory: the controller gets its opening reports and the whole picture again
        Thread _writer;
        bool _disposed;
        long _frames, _reports, _failed;
        double _reportMs, _reportMsMax;

        // the writer thread's own (made before it starts, or by it)
        IHidLink _link;
        bool _ownLink;                 // _link is the HidDevice the writer made (a self-test's recorder is the test's)
        bool _begun;                   // the open controller took the protocol's opening reports, or refused them OpeningTries times
        int _refused;                  // openings it did not take since it was connected
        const int OpeningTries = 3;
        readonly byte[] _shown;        // what each light shows, as far as the writer knows (lights × 3)
        readonly bool[] _known;        // the light shows _shown (false at the start, after an open and after a failed write)
        bool _roughly;                 // the picture is shown in fewer shades than it has
        int _missed;                   // reports that failed in a row
        long _lastTry;
        bool _tried;

        // read by any thread
        volatile bool _seen, _connected, _openFailed, _failing, _busy, _retryNow;
        long _lastCommitTicks;         // UTC ticks of the last save, 0 = none (Interlocked)

        public MsiKeyboardDevice(FoundController controller, DriverHost host, MsiKeyboardProtocol protocol) : this(controller, host, protocol, null) { }

        /// <summary>
        /// A device that writes through a link of the caller's: the loop self-test's recorder, which checks the reports and
        /// their order without a controller. null: the controller's HID interface (HidDevice), opened by the writer.
        /// </summary>
        public MsiKeyboardDevice(FoundController controller, DriverHost host, MsiKeyboardProtocol protocol, IHidLink link)
        {
            if (protocol == null) throw new ArgumentNullException("protocol");
            _controller = controller;
            _host = host;
            _protocol = protocol;
            _lights = protocol.Lights;
            HidInfo hid = controller != null ? controller.Hid : null;
            // the interface recognition found in this scan is present (a controller only expected - seen on this machine
            // before, not there now - comes without a path, and Rescan looks for it)
            _path = hid != null && !string.IsNullOrEmpty(hid.Path) ? hid.Path : null;
            _featureLength = hid != null && hid.CapsKnown && protocol.Takes(hid) ? hid.FeatureLength : protocol.ReportLength;
            _seen = _path != null;
            _link = link;
            _want = new byte[_lights * 3];
            _named = new bool[_lights];
            _shown = new byte[_lights * 3];
            _known = new bool[_lights];
            // MaxFps: the engine may hand a picture every frame - SendFrame only keeps it; how many reach the LEDs a second
            // is the writer's pace (Diagnostics). The controller keeps a color until another comes (no time-out), and a frame
            // stays until the next write.
            _timing.MaxFps = protocol.MaxFps;
            _timing.FrameKeepAliveSeconds = protocol.KeepAliveSeconds;
            _timing.FrameStaysUntilCommit = true;
            _timing.FramesTimeOut = false;
            _timing.TableWriteInterruptsStream = protocol.KeepsColors;   // a memory write writes every light's color: it would cover a stream
            _timing.MaxFrameLeds = 0;
        }

        public string Key { get { return _controller != null ? _controller.Key : ""; } }
        public string Name { get { return _protocol.Name; } }
        public LightCaps Caps { get { return (_protocol.Streams ? LightCaps.Stream : LightCaps.None) | (_protocol.KeepsColors ? LightCaps.PersistentTable : LightCaps.None) | (_protocol.PlaysLoops ? LightCaps.DevicePrograms : LightCaps.None); } }
        public Disclosure Disclosure { get { return _protocol.KeepsColors ? Disclosure.WritesDeviceMemory : Disclosure.None; } }
        public DeviceTiming Timing { get { return _timing; } }
        /// <summary>The loops' steps, and waves: each light begins its loop elsewhere (Compile), just where the preview shows it.</summary>
        // the steps are the protocol's (LoopSteps): its effect report may hold fewer colors
        ProgramLimits _loopLimits;
        public ProgramLimits Limits
        {
            get
            {
                if (!_protocol.PlaysLoops) return null;
                return _loopLimits ?? (_loopLimits = new ProgramLimits(_protocol.LoopSteps, true));
            }
        }
        public IWriteGroup WriteGroup { get { return null; } }
        public bool IsPresent { get { return _seen; } }
        public bool IsConnected { get { return _connected; } }
        public DeviceStatus Status { get { return _failing ? DeviceStatus.Error : _connected ? DeviceStatus.Connected : DeviceStatus.Missing; } }
        public bool IsBusy { get { return _busy; } }

        public DateTime LastCommit
        {
            get { long t = Interlocked.Read(ref _lastCommitTicks); return t == 0 ? DateTime.MinValue : new DateTime(t, DateTimeKind.Utc); }
        }

        // ------------------------------------------------------------------ pictures

        /// <summary>
        /// Keeps the picture for the writer and returns at once: false while the controller cannot be opened or its last
        /// report failed (the engine hands the picture over again), true otherwise. The LEDs the picture names that the
        /// controller does not have (a tool's picture) are left out, the lights it does not name keep their colors.
        /// </summary>
        public bool SendFrame(DeviceFrame frame)
        {
            if (frame == null || !_protocol.Streams || (_host != null && _host.NoHardware)) return false;
            lock (_lock)
            {
                if (_disposed || !_seen) return false;
                bool same = true;
                for (int i = 0; i < frame.Count; i++)
                {
                    int z = _protocol.LightOf(frame.LedIds[i]);
                    if (z < 0) continue;
                    int o = z * 3, f = i * 3;
                    if (!_named[z] || _want[o] != frame.Rgb[f] || _want[o + 1] != frame.Rgb[f + 1] || _want[o + 2] != frame.Rgb[f + 2]) same = false;
                    _want[o] = frame.Rgb[f]; _want[o + 1] = frame.Rgb[f + 1]; _want[o + 2] = frame.Rgb[f + 2];
                    _named[z] = true;
                }
                if (same) _frameFull = true;   // the keep-alive: written again whole (the class summary)
                _framePending = true;
                StartWriterLocked();
            }
            _signal.Set();
            return !_openFailed && !_failing;
        }

        // ------------------------------------------------------------------ memory

        /// <summary>What the memory holds: each light's color - a static LED's, a key reaction's resting color, a program's stand-in - and the loop of a light that plays one.</summary>
        sealed class LightState : DeviceState
        {
            public readonly byte[] Rgb;
            public readonly LightLoop[] Loops;   // null = the light has its color
            public LightState(int lights) { Rgb = new byte[lights * 3]; Loops = new LightLoop[lights]; }
            public override bool HasPrograms { get { return Array.Exists(Loops, l => l != null); } }
            public override bool SameAs(DeviceState other)
            {
                var o = other as LightState;
                if (o == null || !Bytes.Same(o.Rgb, Rgb)) return false;
                for (int i = 0; i < Loops.Length; i++) if (Loops[i] == null ? o.Loops[i] != null : !Loops[i].SameAs(o.Loops[i])) return false;
                return true;
            }
        }

        public DeviceState Compile(StillDescription still)
        {
            var s = new LightState(_lights);
            if (still == null) return s;
            foreach (StillZone sz in still.Zones)
            {
                if (sz == null || sz.Leds == null || sz.Zone == null) continue;
                for (int j = 0; j < sz.Leds.Length && j < sz.Zone.Leds.Length; j++)
                {
                    int z = _protocol.LightOf(sz.Zone.Leds[j].Id);
                    if (z < 0) continue;
                    StillLed l = sz.Leds[j];
                    s.Rgb[z * 3] = l.R; s.Rgb[z * 3 + 1] = l.G; s.Rgb[z * 3 + 2] = l.B;
                    if (_protocol.PlaysLoops && l.Kind == StillKind.Program && l.Program >= 0 && l.Program < sz.Programs.Count)
                    {
                        DeviceProgram p = sz.Programs[l.Program];
                        // a controller with a wave of its own gets the program's wave as it is (LightLoop.OfWave)
                        s.Loops[z] = _protocol.PlaysWaves ? LightLoop.OfWave(p) : LightLoop.Of(p, p.PhaseSecondsFor(sz.Zone.Leds[j]));
                    }
                }
            }
            return s;
        }

        /// <summary>The same as Compile: the controller has no program slots an old animation could be left in (a light's loop is gone with its next color).</summary>
        public DeviceState CompileLeave(StillDescription still, DeviceState previous) { return Compile(still); }

        /// <summary>
        /// Hands a state to the writer (the newest wins). A state the memory holds already is not written again unless the
        /// engine forces it: every write wears the controller's flash.
        /// </summary>
        public void Queue(DeviceState state, bool force)
        {
            var s = state as LightState;
            if (s == null || !_protocol.KeepsColors || (_host != null && _host.NoHardware)) return;
            lock (_lock)
            {
                if (_disposed) return;
                if (!force && _written != null && _written.SameAs(s)) { _pending = null; return; }
                _pending = s;
                StartWriterLocked();
            }
            _signal.Set();
        }

        /// <summary>Writes the last state again (the one waiting, else the one written), whatever the dedup says - or, for a controller without a memory, its opening reports and the whole picture.</summary>
        public void Reapply()
        {
            lock (_lock)
            {
                if (_disposed || _writer == null) return;
                if (_protocol.KeepsColors)
                {
                    LightState s = _pending ?? _written;
                    if (s == null) return;
                    _pending = s;
                }
                else { _startOver = true; _framePending = true; }
            }
            _signal.Set();
        }

        /// <summary>
        /// Waits until the writer has nothing left, or the time is up: a state for a controller that cannot be opened stays
        /// (false at the time-out); a picture does not (the engine sends a newer one).
        /// </summary>
        public bool Flush(int timeoutMs)
        {
            long start = Ticks.Now;
            lock (_lock)
            {
                while (_writer != null && !_disposed && (_pending != null || _framePending || _working))
                {
                    int left = timeoutMs - Ticks.Since(start, Ticks.Now);
                    if (left <= 0) return false;
                    Monitor.Wait(_lock, left);
                }
                return true;
            }
        }

        // ------------------------------------------------------------------ the writer

        void StartWriterLocked()
        {
            if (_writer != null || _disposed) return;
            _writer = new Thread(WriterLoop);
            _writer.IsBackground = true;
            _writer.Name = "MsiKeyboardWriter";
            _writer.Start();
        }

        void WriterLoop()
        {
            while (true)
            {
                bool woken = _signal.WaitOne(_roughly ? StandsStillMs : IdleWaitMs);
                LightState state;
                bool frame, full, startOver, finish;
                byte[] want = null;
                bool[] named = null;
                lock (_lock)
                {
                    if (_disposed) { _working = false; Monitor.PulseAll(_lock); return; }
                    state = _pending;
                    frame = _framePending; full = _frameFull; startOver = _startOver;
                    _framePending = false; _frameFull = false; _startOver = false;
                    finish = _roughly && !woken && !frame;   // no newer picture came: this one gets its own colors
                    _working = state != null || frame || finish;
                    if (!_working) { Monitor.PulseAll(_lock); continue; }
                    if (frame || finish) { want = (byte[])_want.Clone(); named = (bool[])_named.Clone(); }
                }
                try
                {
                    // a controller that cannot be opened keeps its state waiting for when it can; its picture is dropped (the
                    // engine hands over a newer one: SendFrame says false meanwhile)
                    if (EnsureOpen(startOver))
                    {
                        if (state != null && WriteState(state))
                            lock (_lock) { _written = state; if (ReferenceEquals(_pending, state)) _pending = null; }
                        if (want != null) WriteFrame(want, named, full, full || finish);
                    }
                }
                catch (Exception ex) { Log("the writer failed: " + ex.Message); }
                lock (_lock) { _working = false; Monitor.PulseAll(_lock); }
            }
        }

        /// <summary>The lights of one color, and that color (0xRRGGBB).</summary>
        sealed class Group
        {
            public int Color;
            public readonly LightMask Lights = new LightMask();
        }

        /// <summary>
        /// The lights of the picture that do not show their color yet - every light it names with full, or where the writer
        /// does not know what a light shows -, the lights of one color together. stays: the picture is one that stands still,
        /// and gets its own colors however many there are; a newer picture ends that at the next group.
        /// </summary>
        void WriteFrame(byte[] want, bool[] named, bool full, bool stays)
        {
            int limit = stays ? 0 : _protocol.MaxMovingColors, bits = 8;
            List<Group> groups = Groups(want, named, full, bits);
            while (limit > 0 && groups.Count > limit && bits > FewestBits) groups = Groups(want, named, full, --bits);
            bool ok = groups.Count == 0;
            if (groups.Count > 0)
            {
                // all of it dark: the protocol's own command for that, where it has one
                bool dark = _protocol.HasOff;
                for (int z = 0; z < _lights && dark; z++) if (named[z] && (want[z * 3] | want[z * 3 + 1] | want[z * 3 + 2]) != 0) dark = false;
                ok = dark ? WriteOff() : WriteColors(groups, stays);
                if (ok) lock (_lock) _frames++;
            }
            _roughly = false;
            for (int z = 0; ok && z < _lights && !_roughly; z++)
            {
                byte r = want[z * 3], g = want[z * 3 + 1], b = want[z * 3 + 2];
                _protocol.Nearest(ref r, ref g, ref b);
                if (named[z] && !Shows(z, r, g, b)) _roughly = true;
            }
        }

        /// <summary>The picture's lights that are to be written, by color; bits = how many of each color's 8 bits count (fewer: shades next to each other are one).</summary>
        List<Group> Groups(byte[] want, bool[] named, bool full, int bits)
        {
            var groups = new List<Group>();
            var byColor = new Dictionary<int, Group>();
            for (int z = 0; z < _lights; z++)
            {
                if (named != null && !named[z]) continue;
                byte r = Shade(want[z * 3], bits), g = Shade(want[z * 3 + 1], bits), b = Shade(want[z * 3 + 2], bits);
                _protocol.Nearest(ref r, ref g, ref b);
                if (!full && Shows(z, r, g, b)) continue;
                int c = (r << 16) | (g << 8) | b;
                Group at;
                if (!byColor.TryGetValue(c, out at)) { at = new Group(); at.Color = c; byColor[c] = at; groups.Add(at); }
                at.Lights.Add(z);
            }
            return groups;
        }

        /// <summary>A color's part on a scale of 2^bits steps (black stays black, full stays full).</summary>
        static byte Shade(byte v, int bits) { int top = (1 << bits) - 1; return bits >= 8 ? v : (byte)((v >> (8 - bits)) * 255 / top); }

        bool Shows(int z, byte r, byte g, byte b) { return _known[z] && _shown[z * 3] == r && _shown[z * 3 + 1] == g && _shown[z * 3 + 2] == b; }

        /// <summary>
        /// A memory write: every light's color, then the save. Busy meanwhile: the engine holds its pictures back, and
        /// the one it sends after the write (LastCommit) is written whole.
        /// </summary>
        bool WriteState(LightState state)
        {
            _busy = true;
            try
            {
                bool loops = state.HasPrograms, dark = !loops && _protocol.HasOff && Array.TrueForAll(state.Rgb, v => v == 0);
                bool[] still = loops ? Array.ConvertAll(state.Loops, l => l == null) : null;   // null: every light
                if (!(dark ? WriteOff() : WriteColors(Groups(state.Rgb, still, true, 8), false)) || (loops && !WriteLoops(state.Loops)) || !_protocol.Save(Port())) return false;
                Interlocked.Exchange(ref _lastCommitTicks, DateTime.UtcNow.Ticks);
                return true;
            }
            finally { _busy = false; }
        }

        /// <summary>
        /// Each group: its lights, its color. The lights written show their color from now on; after a report that failed,
        /// what any light shows is not known, and the next picture writes every light it names. giveWay: a newer picture ends
        /// it at the next group (the lights not written are still different, and the next picture sees that).
        /// </summary>
        bool WriteColors(List<Group> groups, bool giveWay)
        {
            ReportPort port = Port();
            foreach (Group g in groups)
            {
                if (giveWay) lock (_lock) if (_framePending || _pending != null) break;
                byte r = (byte)(g.Color >> 16), gr = (byte)(g.Color >> 8), b = (byte)g.Color;
                if (!_protocol.Color(port, g.Lights, r, gr, b)) { Forget(); return false; }
                for (int z = 0; z < _lights; z++)
                    if (g.Lights[z]) { _shown[z * 3] = r; _shown[z * 3 + 1] = gr; _shown[z * 3 + 2] = b; _known[z] = true; }
            }
            if (groups.Count > 0 && !_protocol.Show(port)) { Forget(); return false; }
            return true;
        }

        /// <summary>Each loop to the lights that play it. What such a light shows is not known from then on: the next picture writes it whatever its color.</summary>
        bool WriteLoops(LightLoop[] loops)
        {
            var done = new bool[loops.Length];
            for (int z = 0; z < loops.Length; z++)
            {
                if (loops[z] == null || done[z]) continue;
                var lights = new LightMask();
                for (int i = z; i < loops.Length; i++) if (!done[i] && loops[z].SameAs(loops[i])) { lights.Add(i); done[i] = true; _known[i] = false; }
                if (!_protocol.Loop(Port(), lights, loops[z])) { Forget(); return false; }
            }
            return true;
        }

        bool WriteOff()
        {
            if (!_protocol.Off(Port())) { Forget(); return false; }
            for (int z = 0; z < _lights; z++) { _shown[z * 3] = _shown[z * 3 + 1] = _shown[z * 3 + 2] = 0; _known[z] = true; }
            return true;
        }

        /// <summary>What the lights show is not known (any more).</summary>
        void Forget() { for (int z = 0; z < _lights; z++) _known[z] = false; }

        ReportPort Port()
        {
            int length;
            lock (_lock) length = _featureLength;
            return new ReportPort(length, r => Transfer(r, false), r => Transfer(r, true), Thread.Sleep);
        }

        /// <summary>One report sent or read back; its time and outcome for Diagnostics, and a log line when the reports start or stop failing.</summary>
        bool Transfer(byte[] report, bool read)
        {
            long t0 = Stopwatch.GetTimestamp();
            bool ok = read ? _link.GetFeature(report) : _link.SetFeature(report);
            double ms = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
            lock (_lock)
            {
                _reports++;
                if (!ok) _failed++;
                _reportMs = ms;
                if (ms > _reportMsMax) _reportMsMax = ms;
            }
            bool was = _failing;
            _missed = ok ? 0 : _missed + 1;
            _failing = _missed > _protocol.MissesAllowed;
            _connected = _link.Connected;
            if (_failing && !was) Log("a report failed - " + _link.LastErrorText);
            else if (ok && was) Log("the reports go through again");
            return ok;
        }

        /// <summary>
        /// Opens the controller's interface (the writer's thread): the path recognition or Rescan found, at most every
        /// ReconnectMs while it cannot be opened. A newly opened controller gets the protocol's opening reports, and what its
        /// lights show is not known: the next picture writes every light it names. startOver: the same for an open one.
        /// And for one that did not take all of them: an answer that failed once left the per-key controller uncleared.
        /// One that refuses them OpeningTries times gets its colors without them: an uncleared keyboard is better than a dark one.
        /// </summary>
        bool EnsureOpen(bool startOver)
        {
            string path;
            int length;
            bool changed;
            lock (_lock) { path = _path; length = _featureLength; changed = _pathChanged; _pathChanged = false; }
            if (changed && _ownLink && _link != null) { _link.Close(); _link = null; }   // the controller came back elsewhere: a new handle
            if (_link != null && _link.Connected)
            {
                if (_begun && !startOver) return true;
                Forget();
                return Begin();
            }
            long now = Ticks.Now;
            if (_tried && !_retryNow && Ticks.Since(_lastTry, now) < ReconnectMs) return false;
            _tried = true;
            _retryNow = false;
            _lastTry = now;
            if (path == null) return false;
            if (_link == null) { _link = new HidDevice(path, length, 0); _ownLink = true; }
            if (!_link.Connect(new List<string> { path }))
            {
                if (!_openFailed) Log("cannot be opened - " + _link.LastErrorText);
                _openFailed = true;
                _connected = false;
                _failing = false;   // a controller that cannot be opened is missing, not failing
                return false;
            }
            if (_openFailed) Log("opened");
            _openFailed = false;
            _connected = true;
            Forget();
            _refused = 0;
            return Begin();
        }

        /// <summary>The protocol's opening reports; true when the colors may follow.</summary>
        bool Begin() { return _begun = _protocol.Open(Port()) || ++_refused >= OpeningTries; }

        // ------------------------------------------------------------------ looking for the controller again

        /// <summary>
        /// IRescannable (a pool thread): while the interface is not open, it is looked for again, read only - a controller
        /// only expected at the start becomes present when found, one that came back under another path is opened there.
        /// </summary>
        public void Rescan()
        {
            if ((_host != null && _host.NoHardware) || _connected) return;
            HidInfo found = FindInterface(HidInfo.Scan());
            if (found == null) return;
            bool first;
            lock (_lock)
            {
                if (_disposed) return;
                first = !_seen;
                if (!string.Equals(_path, found.Path, StringComparison.OrdinalIgnoreCase)) { _path = found.Path; _pathChanged = true; }
                _featureLength = found.FeatureLength;
                _seen = true;
            }
            _retryNow = true;
            if (first) Log("found (" + found.Path + ")");
            _signal.Set();
        }

        /// <summary>
        /// The interface of this controller among hids, or null: its vendor id, product id and interface, taken by the
        /// package's match list and by the protocol's closer look (Takes). Pure: it only compares what Windows told of each
        /// interface.
        /// </summary>
        HidInfo FindInterface(IList<HidInfo> hids)
        {
            HidInfo want = _controller != null ? _controller.Hid : null;
            if (hids == null || want == null) return null;
            List<DriverMatch> matches = Recognition.MatchesOf(_controller.Driver);
            foreach (HidInfo h in hids)
            {
                if (h == null || h.Vid != want.Vid || h.Pid != want.Pid || Math.Max(0, h.Interface) != Math.Max(0, want.Interface)) continue;
                if (matches.Exists(m => m.Matches(h)) && _protocol.Takes(h)) return h;
            }
            return null;
        }

        // ------------------------------------------------------------------ the rest

        void Log(string line)
        {
            Action<string> log = _host != null ? _host.Log : null;
            if (log == null) return;
            try { log(Name + ": " + line); } catch { }
        }

        /// <summary>The connection, the pictures and reports written, how long a report takes (the writer's pace) and the last memory write.</summary>
        public string Diagnostics()
        {
            DateTime commit = LastCommit;
            lock (_lock)
                return Name + ": " + Status + "; " + _frames + " picture(s) written, " + _reports + " report(s) sent, " + _failed + " failed"
                       + (_reports > 0 ? "; a report took " + Ms(_reportMs) + " (the slowest " + Ms(_reportMsMax) + ")" : "")
                       + (_protocol.KeepsColors ? "; memory " + (commit == DateTime.MinValue ? "not written yet" : "written at " + commit.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture)) : "");
        }

        static string Ms(double ms) { return ms.ToString("0.0", CultureInfo.InvariantCulture) + " ms"; }

        /// <summary>The app's exit (after the last picture and the memory's flush): the writer stops, the handle is closed and nothing opens it again.</summary>
        public void Dispose()
        {
            Thread writer;
            lock (_lock)
            {
                if (_disposed) return;
                _disposed = true;
                writer = _writer;
                Monitor.PulseAll(_lock);
            }
            _signal.Set();
            if (writer != null && writer != Thread.CurrentThread) writer.Join(WriterJoinMs);
            IHidLink link = _link;
            if (link != null) link.Close();
            _connected = false;
        }
    }
}
