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
using System.Diagnostics;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// The key event bus between the window (RawInput WM_INPUT on the UI thread) and the render thread. Events are
    /// kept in a small ring with a running sequence number; every compositor pulls the events it has not seen yet
    /// into its InputFrame once per frame (Snapshot). Only which key it was, up / down and when are stored: a key by its
    /// LED index (a zone keyboard's key by its zone's, held by the key itself: ZoneKeyEvent), one without a
    /// LED by its index among the layout's VirtualKeys (the held keys), and with every event
    /// where the key is and its half width - no Windows key codes, no characters. Thread-safe; the render path
    /// allocates nothing.
    /// One bus per keyboard zone, in that zone's LED indices (the render loop had one, in its
    /// first keyboard zone's LED indices and places, and every zone read it. A second keyboard's reacting layers lit
    /// the first keyboard's LED indices - the wrong keys - and saw no key at all while the key listener was off: it
    /// asked the first keyboard's stacks only, so a second keyboard reacting alone never turned it on).
    /// </summary>
    public sealed class InputState
    {
        struct Ev { public int Led; public bool Down; public double Time; public float X, Y, HalfW; }

        const int RingSize = 256;      // events kept for the pull; a compositor further behind loses the oldest
        const int RateWindow = 512;    // key-down stamps kept for the presses-per-minute statistic

        readonly object _lock = new object();
        readonly Stopwatch _clock = Stopwatch.StartNew();
        readonly Ev[] _ring = new Ev[RingSize];
        long _seq;                     // total events ever recorded; event i sits at _ring[i % RingSize]
        readonly bool[] _held;         // per LED: (a zone keyboard's) one of its keys is down
        readonly bool[] _vheld;        // per LED-less key with a place (e.g. the reference keyboard's space bar)
        // a zone keyboard's keys share LEDs, so its keys are held each by itself - two keys of one zone are two
        // strokes, and the zone's LED stays down until the last of its keys is up: per key, and per LED how many are down
        readonly bool[] _kheld;
        readonly int[] _keysDown;
        double _lastDown = -1e9;
        readonly double[] _downStamps = new double[RateWindow];
        int _stampHead, _stampCount;
        double _lastEventTime = -1e9;

        /// <summary>Called after every key event, outside the lock (the render loop hooks its wake-up here so an idle-paced reactive stack answers a key press at once).</summary>
        public Action Wake;

        public InputState(int ledCount) : this(ledCount, 0, 0) { }

        public InputState(int ledCount, int virtualKeyCount) : this(ledCount, virtualKeyCount, 0) { }

        /// <param name="keyCount">a zone keyboard's keys with a LED (KeyboardLayout.Keys), which ZoneKeyEvent holds each by itself; 0 for a keyboard with a LED per key</param>
        public InputState(int ledCount, int virtualKeyCount, int keyCount)
        {
            _held = new bool[Math.Max(1, ledCount)];
            _vheld = new bool[Math.Max(1, virtualKeyCount)];
            _kheld = new bool[Math.Max(1, keyCount)];
            _keysDown = new int[_held.Length];
        }

        /// <summary>Seconds of the bus clock (monotonic).</summary>
        double Now() { return _clock.ElapsedTicks / (double)Stopwatch.Frequency; }

        /// <summary>Seconds since the last key event of any kind (1e9 when none).</summary>
        public double SecondsSinceLastEvent { get { lock (_lock) return Now() - _lastEventTime; } }

        /// <summary>Records a key press / release for a LED index without a position (tests); -1 counts for the rate only. Any thread.</summary>
        public void KeyEvent(int led, bool down) { KeyEvent(led, -1, down, 0f, 0f, 0f); }

        /// <summary>
        /// Records a key press / release. led = LED index of the key (-1 for a key without a LED); virtualKey = index
        /// of a LED-less key that still has a position (e.g. the reference keyboard's space bar; -1 otherwise); x / y =
        /// the key's position in LedPoint units and halfWidth half its width in X units, so effects can start a ripple
        /// from a LED-less key and along a wide key's whole length. A key with neither index is counted for the typing
        /// rate only. Any thread.
        /// Returns false for a typematic repeat of a key this bus holds down already (dropped: one press per physical
        /// stroke), true otherwise. The render loop hands every keyboard zone the stroke on a bus
        /// of its own (RenderLoop.KeyStroke): a zone that has no such key drops the repeats a zone that has it saw, so
        /// every zone counts the same presses per minute.
        /// </summary>
        public bool KeyEvent(int led, int virtualKey, bool down, float x, float y, float halfWidth) { return Record(led, -1, virtualKey, down, x, y, halfWidth); }

        /// <summary>
        /// A key of a zone keyboard went down or up: led = its zone's LED index, key = the key's own index among
        /// the keys with a LED (KeyboardLayout.Keys), x / y / halfWidth the key's own place (a ripple starts at the key,
        /// not at its zone's middle). The key is held by itself - a second key of the zone pressed while the first is down
        /// is a stroke of its own, not a repeat of the first -, and the LED counts as held while any of its keys is down.
        /// Returns false for a typematic repeat of that key. Any thread.
        /// </summary>
        public bool ZoneKeyEvent(int led, int key, bool down, float x, float y, float halfWidth) { return Record(led, key, -1, down, x, y, halfWidth); }

        bool Record(int led, int key, int virtualKey, bool down, float x, float y, float halfWidth)
        {
            double t = Now();
            lock (_lock)
            {
                _lastEventTime = t;
                if (key >= 0 && key < _kheld.Length && led >= 0 && led < _held.Length)
                {
                    if (down && _kheld[key]) return false;   // typematic repeat of this key
                    if (_kheld[key] != down) { _kheld[key] = down; _keysDown[led] += down ? 1 : -1; }   // (an up of a key not down counts nothing)
                    _held[led] = _keysDown[led] > 0;
                }
                else if (led >= 0 && led < _held.Length)
                {
                    if (down && _held[led]) return false;   // typematic repeat: one press per physical stroke
                    _held[led] = down;
                }
                else if (virtualKey >= 0 && virtualKey < _vheld.Length)
                {
                    if (down && _vheld[virtualKey]) return false;
                    _vheld[virtualKey] = down;
                }
                if (down)
                {
                    _lastDown = t;
                    _downStamps[(_stampHead + _stampCount) % RateWindow] = t;
                    if (_stampCount < RateWindow) _stampCount++; else _stampHead = (_stampHead + 1) % RateWindow;
                }
                if (led >= 0 || virtualKey >= 0)
                {
                    Ev e; e.Led = led >= 0 ? led : -1; e.Down = down; e.Time = t; e.X = x; e.Y = y; e.HalfW = halfWidth;
                    _ring[_seq % RingSize] = e;
                    _seq++;
                }
            }
            Action w = Wake;
            if (w != null) { try { w(); } catch { } }
            return true;
        }

        /// <summary>Forgets every held key (e.g. after the RawInput registration was dropped, so no key stays "down" forever).</summary>
        public void ReleaseAll()
        {
            lock (_lock)
            {
                for (int i = 0; i < _held.Length; i++) { _held[i] = false; _keysDown[i] = 0; }
                for (int i = 0; i < _vheld.Length; i++) _vheld[i] = false;
                for (int i = 0; i < _kheld.Length; i++) _kheld[i] = false;
            }
        }

        /// <summary>
        /// Render thread. Fills f with the events newer than seq (at most InputFrame.MaxEvents, the newest ones win),
        /// the held-key state and the statistics, and advances seq to the newest event.
        /// </summary>
        public void Snapshot(ref long seq, InputFrame f)
        {
            double now = Now();
            lock (_lock)
            {
                long from = seq;
                if (from < 0) from = _seq;                            // a stack that starts to listen (seq -1) hears what comes from now on, not the last 64 strokes of the ring
                if (from < _seq - RingSize) from = _seq - RingSize;   // the ring was overrun: skip what is gone
                if (_seq - from > InputFrame.MaxEvents) from = _seq - InputFrame.MaxEvents;
                int n = 0;
                for (long i = from; i < _seq; i++)
                {
                    Ev e = _ring[i % RingSize];
                    f.Led[n] = e.Led; f.Down[n] = e.Down; f.Age[n] = now - e.Time; f.X[n] = e.X; f.Y[n] = e.Y; f.HalfW[n] = e.HalfW;
                    n++;
                }
                f.Count = n;
                seq = _seq;
                if (f.Held == null || f.Held.Length != _held.Length) f.Held = new bool[_held.Length];
                Array.Copy(_held, f.Held, _held.Length);
                if (f.VirtualHeld == null || f.VirtualHeld.Length != _vheld.Length) f.VirtualHeld = new bool[_vheld.Length];
                Array.Copy(_vheld, f.VirtualHeld, _vheld.Length);
                f.LastPressAge = now - _lastDown;
                // rolling rate: drop stamps older than a minute from the tail
                while (_stampCount > 0 && now - _downStamps[_stampHead] > 60.0) { _stampHead = (_stampHead + 1) % RateWindow; _stampCount--; }
                f.PressesPerMinute = _stampCount;
            }
        }
    }
}
