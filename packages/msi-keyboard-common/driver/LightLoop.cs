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
using RgbManagerForMsiLaptops.Core;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.Packages.MsiKeyboard
{
    /// <summary>
    /// An animation MSI's keyboard controllers play by themselves: a loop of colors at places 0..100 of its time,
    /// each fading into the next, for the lights it was sent to (the controllers' effect 3, "color cycle"). Such a controller
    /// has no wave of the engine's model; but every light can have a loop of its own, so a wave is one loop that each light
    /// begins elsewhere (Of's phase). The last place is 100 and has the
    /// first color, or the loop jumps; the time is in hundredths of a second.
    /// A controller with a wave of its own (MsiKeyboardProtocol.PlaysWaves: MSI's per-key one, effect 4) gets the
    /// program's wave as it is instead (OfWave, Wave): one loop for all its lights, which the controller spreads from a center.
    /// </summary>
    public sealed class LightLoop
    {
        /// <summary>The colors in one loop, the closing one included: as many as an effect report holds.</summary>
        const int MaxColors = 10;
        /// <summary>The color fades a program may have, so that the loop can begin within any of them: the color it begins with, the steps' ends, the closing one.</summary>
        public const int MaxSteps = MaxColors - 2;
        /// <summary>The shortest and the longest loop anybody has run on such a controller, in hundredths of a second: a faster or slower program plays at this.</summary>
        const int Shortest = 100, Longest = 6000;

        /// <summary>One loop's time, in hundredths of a second.</summary>
        readonly int _period;
        /// <summary>The colors, four bytes each as the effect report has them: place 0..100, red, green, blue.</summary>
        readonly byte[] _colors;
        /// <summary>The controller's own wave the loop travels in (OfWave), null for a loop each light plays as it is.</summary>
        readonly LoopWave _wave;

        LightLoop(int period, byte[] colors, LoopWave wave) { _period = period; _colors = colors; _wave = wave; }

        /// <summary>One loop's time, in hundredths of a second.</summary>
        public int Period { get { return _period; } }
        /// <summary>How many colors the loop has, the closing one at place 100 included.</summary>
        public int Count { get { return _colors.Length / 4; } }
        /// <summary>The place of color i, 0..100 of the loop's time.</summary>
        public int PlaceAt(int i) { return _colors[i * 4]; }
        /// <summary>Color i as 0xRRGGBB.</summary>
        public int ColorAt(int i) { return (_colors[i * 4 + 1] << 16) | (_colors[i * 4 + 2] << 8) | _colors[i * 4 + 3]; }
        /// <summary>The controller's own wave this loop travels in, or null (OfWave).</summary>
        public LoopWave Wave { get { return _wave; } }

        /// <summary>The program as a light plays it that runs phaseSeconds ahead of it.</summary>
        public static LightLoop Of(DeviceProgram program, double phaseSeconds)
        {
            double period = program.PeriodSeconds, phase = phaseSeconds % period;
            if (phase < 0) phase += period;
            // the moments a fade ends, from where this light begins, in their order
            var times = new List<double> { 0 };
            double end = 0;
            for (int i = 0; i < program.CompiledSteps; i++)
            {
                end += program.StepUnits(i) * DeviceProgram.UnitSeconds;
                double t = (end - phase) % period;
                if (t < 0) t += period;
                if (t > 1e-6 && t < period - 1e-6) times.Add(t);
            }
            times.Sort();
            times.Add(period);
            int n = times.Count;
            var colors = new byte[n * 4];
            var rgb = new byte[3];
            int before = -1;
            for (int i = 0; i < n; i++)
            {
                // whole hundredths of the loop, each after the one before it, with room for the ones behind it
                int place = i == n - 1 ? 100 : Math.Max(before + 1, Math.Min(100 - (n - 1 - i), (int)Math.Round(times[i] / period * 100)));
                program.Evaluate(i == n - 1 ? 0 : times[i], phase, rgb, 0);
                colors[i * 4] = (byte)place;
                Buffer.BlockCopy(rgb, 0, colors, i * 4 + 1, 3);
                before = place;
            }
            return new LightLoop(Math.Max(Shortest, Math.Min(Longest, (int)Math.Round(period * 100))), colors, null);
        }

        /// <summary>
        /// The program for a controller with a wave of its own: the loop as the wave's origin plays it, and the wave
        /// (LoopWave.Of) - the same loop for every light, which the controller then spreads. A program without a wave is Of's.
        /// </summary>
        public static LightLoop OfWave(DeviceProgram program)
        {
            LightLoop loop = Of(program, 0);
            LoopWave wave = LoopWave.Of(program.Wave);
            return wave == null ? loop : new LightLoop(loop._period, loop._colors, wave);
        }

        public bool SameAs(LightLoop other)
        {
            return other != null && other._period == _period && Bytes.Same(other._colors, _colors)
                   && (_wave == null ? other._wave == null : _wave.SameAs(other._wave));
        }

        /// <summary>An effect report with this loop: its first bytes up to the colors (the period goes into bytes 3 and 4), then the colors.</summary>
        public byte[] Report(params byte[] head)
        {
            var r = new byte[head.Length + _colors.Length];
            Buffer.BlockCopy(head, 0, r, 0, head.Length);
            r[3] = (byte)_period; r[4] = (byte)(_period >> 8);
            Buffer.BlockCopy(_colors, 0, r, head.Length, _colors.Length);
            return r;
        }
    }

    /// <summary>
    /// The wave block of MSI's per-key controller (1462:1565), bytes 5..9 of its effect report: the center's place across and
    /// down the keyboard (0..100 each), the wave's length (times 10), the way it spreads (0 circular, 1 horizontal,
    /// 2 vertical) and its direction (1 outgoing, 0 inward). With the center at the right edge, 0 sweeps the keys from left to
    /// right: it runs toward the center, so 1 is the engine's Outward. The length is LengthAcross by the wave's repeats, at
    /// most 255 - the byte's; a longer one is sent as 255.
    /// </summary>
    public sealed class LoopWave
    {
        /// <summary>The length taken for one loop across the keyboard: a guess (MSI's default of 10 then shows about five).</summary>
        const double LengthAcross = 52.0;

        public readonly byte X, Y, Length, Mode, Direction;

        LoopWave(byte x, byte y, byte length, byte mode, byte direction) { X = x; Y = y; Length = length; Mode = mode; Direction = direction; }

        /// <summary>The engine's wave in the controller's bytes, or null for no wave (none, or one along no axis).</summary>
        public static LoopWave Of(WaveSettings w)
        {
            if (w == null || !w.Enabled || (!w.AxisX && !w.AxisY)) return null;
            byte mode = (byte)(w.AxisX && w.AxisY ? 0 : w.AxisX ? 1 : 2);
            return new LoopWave(Place(w.OriginX), Place(w.OriginY), (byte)Math.Max(1, Math.Min(255, Math.Round(LengthAcross / w.Repeats))), mode, (byte)(w.Outward ? 1 : 0));
        }

        static byte Place(double v01) { return (byte)Math.Max(0, Math.Min(100, (int)Math.Round(v01 * 100))); }

        public bool SameAs(LoopWave o) { return o != null && o.X == X && o.Y == Y && o.Length == Length && o.Mode == Mode && o.Direction == Direction; }
    }
}
