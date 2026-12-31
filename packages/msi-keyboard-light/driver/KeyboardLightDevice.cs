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
using System.Globalization;
using System.Threading;
using RgbManagerForMsiLaptops.Core;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.Packages.MsiKeyboardLight
{
    /// <summary>
    /// A keyboard with one color of its own, as the engine drives it: a device that keeps one still picture (PersistentTable) and dims
    /// itself (IDimsItself). Of the picture only one thing counts - whether it is dark -, the brightness picks one of the three levels.
    ///
    /// The level is written when the one the app asks for changes, and at no other time: the laptop's own light key sets it too,
    /// and what the key has set stays (ILightLevel tells the app, whose brightness follows). A thread of the device's own reads and
    /// writes: a call into the embedded controller takes too long for the render thread.
    /// </summary>
    public sealed class KeyboardLightDevice : ILightingDevice, IDimsItself, ILightLevel, INeedsRights, IDisposable
    {
        /// <summary>The brightest level; 0 is off.</summary>
        public const int Levels = 3;
        const int LookMs = 1000;        // how often the level is read: a press of the light key shows in the app this much later at most
        const int JoinMs = 1000;
        const int WakeMs = 5000;        // looks further apart than this: the laptop has slept; for as long afterwards a new level is its own doing, not the key's

        readonly ILightLevelPort _port; // null: no hardware is touched (the pictures of the app, the tests of its pages)
        readonly bool _found;
        readonly Action<string> _log;
        readonly DeviceTiming _timing = new DeviceTiming { SettleSeconds = 0, FrameStaysUntilCommit = true, TableWriteInterruptsStream = false };   // (no flash memory: nothing wears)
        readonly object _lock = new object();
        readonly AutoResetEvent _signal = new AutoResetEvent(false);

        // under _lock
        double _brightness = 1;
        LitState _state;                // null: the app has not said yet what it wants to see
        int _asked = -1;                // the level the app asked for last, -1 = none yet
        bool _write, _again;            // _asked waits for the thread; _again: it is written even where the light has it already
        bool _working, _disposed;
        Action<double> _changed;
        Thread _thread;
        int _level = -1;                // the level the light has, as far as the thread knows
        long _writes;
        DateTime _looked = DateTime.MaxValue, _awake;   // the thread's: its last look, and since when the laptop is awake (the clock on the wall goes on in a sleep)

        volatile bool _connected;
        volatile string _problem = "";

        public KeyboardLightDevice(ILightLevelPort port, bool found, Action<string> log)
        {
            _port = port; _found = found; _log = log;
            _connected = port == null && found;
            if (port == null || !found) return;
            _thread = new Thread(Loop) { IsBackground = true, Name = "KeyboardLight" };
            _thread.Start();
        }

        public string Key { get { return DeviceKeys.Make("msi-keyboard-light", 0, 0, 0); } }
        public string Name { get { return "MSI keyboard light"; } }
        public LightCaps Caps { get { return LightCaps.PersistentTable; } }
        public Disclosure Disclosure { get { return Disclosure.WritesEc; } }
        public DeviceTiming Timing { get { return _timing; } }
        public ProgramLimits Limits { get { return null; } }
        public IWriteGroup WriteGroup { get { return null; } }
        public bool IsPresent { get { return _found; } }
        public bool IsConnected { get { return _connected; } }
        public DeviceStatus Status { get { return _connected ? DeviceStatus.Connected : DeviceStatus.Missing; } }
        public bool IsBusy { get { return false; } }
        public DateTime LastCommit { get { return DateTime.MinValue; } }

        public string RightsReason
        {
            get { return !_connected && _port != null && _port.NeedsRights ? "The light of this keyboard needs administrator rights: Windows opens MSI's channel to it to administrators only." : ""; }
        }

        // ------------------------------------------------------------------ what the app wants

        /// <summary>What there is to keep of a picture: whether the keyboard is lit.</summary>
        sealed class LitState : DeviceState
        {
            public bool Lit;
            public override bool HasPrograms { get { return false; } }
            public override bool SameAs(DeviceState other) { var o = other as LitState; return o != null && o.Lit == Lit; }
        }

        public bool SendFrame(DeviceFrame frame) { return false; }

        public DeviceState Compile(StillDescription still)
        {
            var s = new LitState();
            if (still != null)
                foreach (StillZone z in still.Zones)
                    if (z != null && z.Leds != null && Array.Exists(z.Leds, l => l.R + l.G + l.B > 0)) s.Lit = true;
            return s;
        }

        public DeviceState CompileLeave(StillDescription still, DeviceState previous) { return Compile(still); }

        public void Queue(DeviceState state, bool force)
        {
            var s = state as LitState;
            if (s == null) return;
            lock (_lock) { _state = s; Ask(force); }
        }

        public bool DimsItself { get { return true; } }
        public double LeastBrightness { get { return 1.0 / Levels; } }

        public void SetBrightness(double brightness)
        {
            lock (_lock)
            {
                if (brightness == _brightness) return;
                _brightness = brightness;
                Ask(false);
            }
        }

        /// <summary>The level nearest to a brightness; whatever is lit has at least the lowest one.</summary>
        static int LevelOf(double brightness)
        {
            return brightness > 0 ? Math.Max(1, Math.Min(Levels, (int)Math.Round(brightness * Levels, MidpointRounding.AwayFromZero))) : 0;
        }

        /// <summary>Under _lock: the level the picture and the brightness ask for goes to the thread when it is another one than before.</summary>
        void Ask(bool force)
        {
            if (_state == null || _thread == null || _disposed) return;
            int level = _state.Lit ? LevelOf(_brightness) : 0;
            if (level == _asked && !force) return;
            _asked = level; _write = true; _again |= force;
            _signal.Set();
        }

        /// <summary>The level once more: the laptop has slept, or another program has been at it.</summary>
        public void Reapply() { lock (_lock) Ask(true); }

        public bool Flush(int timeoutMs)
        {
            long start = Ticks.Now;
            lock (_lock)
            {
                while (_thread != null && !_disposed && (_write || _working))
                {
                    if (!_working && !_connected) return false;   // (it does not answer: there is nothing to wait for)
                    int left = timeoutMs - Ticks.Since(start, Ticks.Now);
                    if (left <= 0) return false;
                    Monitor.Wait(_lock, left);
                }
                return true;
            }
        }

        // ------------------------------------------------------------------ the light key

        public void TellLevel(Action<double> changed) { lock (_lock) _changed = changed; }

        // ------------------------------------------------------------------ the thread

        void Loop()
        {
            Look();
            while (true)
            {
                int level = -1; bool again;
                lock (_lock)
                {
                    if (_disposed) return;
                    if (_write) level = _asked;
                    again = _again;
                    _write = _again = false; _working = true;
                }
                if (level < 0) Look();
                else if (again || level != _level) Set(level);
                lock (_lock) { _working = false; Monitor.PulseAll(_lock); }
                _signal.WaitOne(LookMs);
            }
        }

        void Set(int level)
        {
            bool done = _port.Write(level);
            Answers(done);
            lock (_lock)
            {
                if (done) { _level = level; _writes++; }
                else _write = _again = true;   // tried again at the next look
            }
        }

        /// <summary>The level as it is: another one than the thread knows was set by the light key - or by a laptop that woke up, which the app sets right (Reapply).</summary>
        void Look()
        {
            DateTime at = DateTime.UtcNow;
            if ((at - _looked).TotalMilliseconds > WakeMs) _awake = at;
            _looked = at;
            int now = _port.Read();
            Answers(now >= 0);
            if (now < 0) return;
            Action<double> tell;
            lock (_lock)
            {
                tell = _level >= 0 && now != _level && !_write && (at - _awake).TotalMilliseconds > WakeMs ? _changed : null;
                _level = now;
            }
            if (tell != null) tell((double)now / Levels);
        }

        void Answers(bool yes)
        {
            string problem = yes ? "" : _port.Problem;
            if (_log != null && (yes != _connected || problem != _problem)) _log(Name + ": " + (yes ? "answers" : "does not answer - " + problem));
            _problem = problem; _connected = yes;
        }

        public string Diagnostics()
        {
            lock (_lock)
                return Name + ": " + (_connected ? "level " + _level.ToString(CultureInfo.InvariantCulture) + " of " + Levels.ToString(CultureInfo.InvariantCulture) + ", " + _writes.ToString(CultureInfo.InvariantCulture) + " written"
                                                 : "does not answer" + (_problem.Length > 0 ? " - " + _problem : ""));
        }

        public void Dispose()
        {
            Thread t;
            lock (_lock) { if (_disposed) return; _disposed = true; _changed = null; t = _thread; Monitor.PulseAll(_lock); }
            _signal.Set();
            if (t != null) t.Join(JoinMs);
        }
    }
}
