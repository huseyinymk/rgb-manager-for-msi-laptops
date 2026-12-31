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
using RgbManagerForMsiLaptops.Core;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.Packages.Simulator
{
    /// <summary>
    /// A lighting device that exists only in memory (the simulator driver's, made for 3.0's drivers). It is on
    /// purpose unlike the SteelSeries controllers - it takes frames and nothing else: no color table, no in-device
    /// programs, no key reaction, nothing it could keep while the app is closed - and its zone has a resolution of
    /// its own (a matrix). The engine must handle it like any device: its zones always stream, it is never asked to
    /// write a memory, the frames carry all of its LEDs. Tests read what it was sent (LastFrame, Frames); in the app -
    /// a screenshot machine, or a run whose settings ask for it (SimulatorDriver) - its zone is shown and driven like
    /// any other. Any thread.
    /// </summary>
    public sealed class SimulatedDevice : ILightingDevice, IDisposable
    {
        readonly DeviceTiming _timing = new DeviceTiming();
        readonly object _lock = new object();
        readonly bool _present;
        byte[] _last;
        int _frames, _compiles;

        /// <summary>A simulated device that is there (the tests, a screenshot machine).</summary>
        public SimulatedDevice() : this(true) { }

        /// <summary>
        /// present = false: a controller the settings remember from a run that had the simulator, in a run
        /// that has it no more (its driver option was taken away): it lights nothing, and a session of a minute forgets
        /// it, as it forgets every device that did not show up. Always there before, it would have stayed for good.
        /// </summary>
        public SimulatedDevice(bool present)
        {
            _present = present;
            _timing.MaxFps = 60;
            _timing.SettleSeconds = 0.4;              // never used: the device has no memory to settle into
            _timing.FrameKeepAliveSeconds = 2.0;
            _timing.FrameStaysUntilCommit = true;     // a frame stays until the next one (there is no commit): the end of a stream sends one more
            _timing.TableWriteInterruptsStream = false;
        }

        /// <summary>A matrix zone of cols × rows LEDs, ids 0.. row after row, each in the middle of its cell.</summary>
        public static ZoneInfo MatrixZone(string id, int cols, int rows)
        {
            if (cols < 1 || rows < 1 || (long)cols * rows > 4096) throw new ArgumentOutOfRangeException("cols", "1..4096 LEDs");   // (long: two big sides overflowed past the check)
            var leds = new LedPoint[cols * rows];
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                {
                    // each LED in the middle of its cell, as a device package's plain matrix list places them (DevicePackages)
                    var lp = new LedPoint();
                    lp.Id = r * cols + c;
                    lp.X = (float)((c + 0.5) / cols);
                    lp.Y = (float)((r + 0.5) / rows);
                    lp.PY = lp.Y;
                    lp.Row = r;
                    leds[r * cols + c] = lp;
                }
            return new ZoneInfo(id, ZoneType.Matrix, leds, cols, rows, rows, cols, null, null, "Simulated matrix", null);
        }

        public string Key { get { return DeviceKeys.Make("simulator", 0, 0, 0); } }
        public string Name { get { return "Simulated matrix"; } }
        public LightCaps Caps { get { return LightCaps.Stream; } }
        public Disclosure Disclosure { get { return Disclosure.None; } }
        public DeviceTiming Timing { get { return _timing; } }
        public ProgramLimits Limits { get { return null; } }
        public IWriteGroup WriteGroup { get { return null; } }
        public bool IsPresent { get { return _present; } }
        public bool IsConnected { get { return _present; } }
        public DeviceStatus Status { get { return _present ? DeviceStatus.Connected : DeviceStatus.Missing; } }
        public bool IsBusy { get { return false; } }
        public DateTime LastCommit { get { return DateTime.MinValue; } }

        /// <summary>Frames taken so far.</summary>
        public int Frames { get { lock (_lock) return _frames; } }

        /// <summary>The LED ids of the last frame (a copy), or null before the first: a picture by LED id (RenderLoop.SetDeviceFrame) carries its own.</summary>
        public int[] LastLedIds { get { lock (_lock) return _lastIds != null ? (int[])_lastIds.Clone() : null; } }
        int[] _lastIds;   // a copy of the last frame's ids, made again only when they change (SendFrame)

        /// <summary>The colors of the last frame (a copy: LED after LED, R G B), or null before the first.</summary>
        public byte[] LastFrame { get { lock (_lock) return _last != null ? (byte[])_last.Clone() : null; } }

        /// <summary>How often the engine asked the device to compile a memory state (it must never: the device has none).</summary>
        public int Compiles { get { lock (_lock) return _compiles; } }

        public bool SendFrame(DeviceFrame frame)
        {
            if (frame == null) return false;
            lock (_lock)
            {
                if (_last == null || _last.Length != frame.Rgb.Length) _last = new byte[frame.Rgb.Length];
                Buffer.BlockCopy(frame.Rgb, 0, _last, 0, frame.Rgb.Length);
                // the ids are copied only when they differ from the last frame's: the copy of every
                // frame was the only garbage of a steady stream on a screenshot machine or with the simulator option
                // (504 bytes a frame for the 120 LEDs of its matrix - the render loop makes none). Compared by content,
                // not by the array: a caller may fill one array again. (DeviceFrame never has null ids.)
                if (!SameIds(_lastIds, frame.LedIds)) _lastIds = (int[])frame.LedIds.Clone();
                _frames++;
            }
            return true;
        }

        static bool SameIds(int[] a, int[] b)
        {
            if (a == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        sealed class NoState : DeviceState
        {
            public override bool HasPrograms { get { return false; } }
            public override bool SameAs(DeviceState other) { return other is NoState; }
        }

        public DeviceState Compile(StillDescription still) { lock (_lock) _compiles++; return new NoState(); }
        public DeviceState CompileLeave(StillDescription still, DeviceState previous) { lock (_lock) _compiles++; return new NoState(); }
        public void Queue(DeviceState state, bool force) { }
        public bool Flush(int timeoutMs) { return true; }
        public void Reapply() { }
        public string Diagnostics() { return Name + ": simulated, " + Frames + " frames"; }

        /// <summary>The log line the device writes when the app lets go of it (Open gives it the host's log; null in the tests).</summary>
        public Action<string> Log;

        /// <summary>
        /// The app's exit, after the last frame: the app disposes every device that is IDisposable, once, before
        /// the objects its driver shares - and recognition disposes at once a device it opened and
        /// its package gave no zone (DeviceManager.Build). The simulator holds nothing; it says so in the log, which is how
        /// the screenshot run shows that a device is disposed. A driver with a writer thread or a port of its own stops it
        /// here.
        /// </summary>
        public void Dispose()
        {
            Action<string> log = Log;
            // "disposed", not "disposed at the exit": recognition disposes a device without zones too
            if (log != null) { try { log(Name + ": disposed (" + Frames + " frames taken)"); } catch { } }
        }
    }
}
