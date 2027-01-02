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

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// A pulse with the characteristic double "lub-dub" of a heartbeat: a strong beat, a quick softer second beat,
    /// then a rest at the background color. Whole-zone (great on a strip and a single light too). Approximated in-device.
    /// </summary>
    public class HeartbeatEffect : EffectBase, IHardwareApproximation
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Color("color", "Color", "#ff1030", "Color of the beat.").InGroup("Colors"),
            EffectSupport.Background("#140004", "Color between beats."),
            ParamSpec.Number("bpm", "Beats per minute", 60, 20, 180, 1, "bpm", "How many heartbeats per minute.").InGroup("Motion"),
            ParamSpec.Number("secondBeat", "Second beat", 0.65, 0, 1, 0.01, "", "Strength of the softer second beat (0 = single beat).").InGroup("Shape")
        };

        class Cfg : EffectConfig { public int[] Color, Bg, Delta; public double Bpm, Second; }

        public override string Id { get { return "heartbeat"; } }
        public override string Name { get { return "Heartbeat"; } }
        public override string Description { get { return "A double lub-dub pulse like a heartbeat, then a rest."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>
        /// Envelope 0..1 at phase ph (0..1 of one beat): strong beat, short gap, softer second beat, rest. The first
        /// spike peaks a tenth into the beat so its rise is played too (centred on 0 it began at full brightness,
        /// as the phase wraps there: the beat came on between two frames).
        /// </summary>
        static double Beat(double ph, double second)
        {
            double e1 = Spike(ph, 0.10, 0.10);
            double e2 = second * Spike(ph, 0.26, 0.10);
            return Math.Min(1.0, Math.Max(e1, e2));
        }

        static double Spike(double ph, double at, double width)
        {
            double d = (ph - at) / width;
            if (d < -1 || d > 1) return 0;
            return Math.Max(0, 1.0 - Math.Abs(d));
        }

        /// <summary>
        /// One beat of Render's envelope (Beat) in whole ticks: the beat is counted in ticks first
        /// (the nearest number, as Units rounds) and its parts take their share of it - the rise to the first spike (0.10
        /// of the beat), the fall to where the second spike's rise meets it, the second spike (at 0.26), the fall to the
        /// background (0.36) and the rest - each at least the ticks the device needs to reach its color
        /// (DeviceProgram.ReachTicks: two for most of these swings). The loop was each part rounded on its own, with two
        /// one-tick steps taken off the beat even without a second one: 60 bpm played at 75 without the second beat, and
        /// the one-tick spikes reached half their color. Where the whole double beat does not fit the beat's ticks (at the
        /// default 60 bpm: seven against six) the second spike follows the first without the dip between them; where not
        /// even that fits, the beat is slower on the device than asked (its floor: 0.8 s, 75 bpm, with a second beat, 0.64 s
        /// without one).
        /// </summary>
        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            int[] col = p.Color("color", "#ff1030"), bg = p.Color("bg", "#140004");
            double bpm = EffectSupport.Clamp(p.Num("bpm", 60), 20, 180);
            double second = EffectSupport.Clamp(p.Num("secondBeat", 0.65), 0, 1);
            int ticks = Math.Max(1, EffectSupport.Units(60.0 / bpm) / DeviceProgram.TickUnits);
            var colors = new List<int[]>();
            var lengths = new List<int>();
            int up = Math.Max(DeviceProgram.ReachTicks(bg, col), Share(0.10, ticks));
            colors.Add(col); lengths.Add(up);
            if (second > 0.02)
            {
                int[] two = Level(bg, col, second);
                double meet = (2 + 1.6 * second) / (10 * (1 + second));   // where the first spike's fall meets the second's rise (Beat)
                int[] dip = Level(bg, col, 2 - 10 * meet);
                int fall = Math.Max(DeviceProgram.ReachTicks(col, dip), Share(meet - 0.10, ticks));
                int rise = Math.Max(DeviceProgram.ReachTicks(dip, two), Share(0.26 - meet, ticks));
                int down = Math.Max(DeviceProgram.ReachTicks(two, bg), Share(0.10, ticks));
                if (up + fall + rise + down <= ticks) { colors.Add(dip); lengths.Add(fall); colors.Add(two); lengths.Add(rise); }
                else { colors.Add(two); lengths.Add(Math.Max(DeviceProgram.ReachTicks(col, two), Share(0.16, ticks))); }
                colors.Add(bg); lengths.Add(down);
            }
            else { colors.Add(bg); lengths.Add(Math.Max(DeviceProgram.ReachTicks(col, bg), Share(0.10, ticks))); }
            int used = 0;
            foreach (int n in lengths) used += n;
            if (used < ticks) { colors.Add(bg); lengths.Add(ticks - used); }   // the rest of the beat
            var prog = new DeviceProgram();
            for (int i = 0; i < colors.Count; i++) prog.Steps.Add(new ProgramStep(colors[i][0], colors[i][1], colors[i][2], lengths[i] * DeviceProgram.TickUnits));
            EffectSupport.StartFromLastStep(prog);
            prog.Wave.Enabled = false;
            EffectSupport.FitProgram(prog);
            return prog;
        }

        /// <summary>The ticks of a share of the beat (the nearest number).</summary>
        static int Share(double part, int ticks) { return (int)Math.Round(part * ticks, MidpointRounding.AwayFromZero); }

        /// <summary>
        /// The color at a level of the beat: bg + (color - bg) × level, computed per channel so that a negative difference
        /// (a background brighter than the beat in that channel) is not clamped away.
        /// </summary>
        static int[] Level(int[] bg, int[] col, double level)
        {
            var c = new int[3];
            for (int k = 0; k < 3; k++) c[k] = EffectSupport.ClampByte((int)Math.Round(bg[k] + (col[k] - bg[k]) * level));
            return c;
        }

        static int[] Diff(int[] a, int[] b) { return new int[] { a[0] - b[0], a[1] - b[1], a[2] - b[2] }; }

        /// <summary>One heartbeat.</summary>
        public override double CycleSeconds(EffectParams p, ZoneInfo zone) { return 60.0 / EffectSupport.Clamp(p.Num("bpm", 60), 20, 180); }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                EffectParams p = ctx.Params;
                c.Color = p.Color("color", "#ff1030");
                c.Bg = p.Color("bg", "#140004");
                c.Bpm = EffectSupport.Clamp(p.Num("bpm", 60), 20, 180);
                c.Second = EffectSupport.Clamp(p.Num("secondBeat", 0.65), 0, 1);
                c.Delta = Diff(c.Color, c.Bg);
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            double beat = 60.0 / c.Bpm;
            double ph = (ctx.T / beat) % 1.0;   // never below 0: the layer clock starts at 0
            double k = Beat(ph, c.Second);
            LedPoint[] leds = ctx.Leds;
            byte[] rgb = ctx.Rgb;
            for (int i = 0; i < leds.Length; i++) ColorMath.Blend(rgb, i * 3, c.Bg, c.Delta, k);
        }
    }
}
