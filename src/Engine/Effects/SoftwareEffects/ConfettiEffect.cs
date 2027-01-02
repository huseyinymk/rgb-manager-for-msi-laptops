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
    /// Party confetti: LEDs pop to a random vivid color at full brightness and fade out quickly, many at a time.
    /// Distinct from Starlight (soft, sparse, slow twinkle) — this is dense, saturated and snappy. State per LED:
    /// A = brightness, B = color index. Approximated in-device as fast color pops.
    /// </summary>
    public class ConfettiEffect : EffectBase, IHardwareApproximation
    {
        static readonly string[] DefaultColors = { "#ff2d55", "#ffcc00", "#34c759", "#00c8ff", "#af52de", "#ff9500" };

        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Colors", DefaultColors, "Confetti is thrown in these colors.").InGroup("Colors"),
            EffectSupport.Background("#000000", "Color behind the confetti."),
            // LEDs, not keys: confetti pops on every zone
            ParamSpec.Number("density", "Density", 0.5, 0.02, 1, 0.01, "", "How many LEDs pop per second (relative to the LED count).").InGroup("Motion"),
            EffectSupport.Speed(1.0, "Overall pace: how fast confetti appears and fades."),
            ParamSpec.Number("fade", "Fade rate", 2.2, 0.3, 8, 0.1, "/s", "How quickly each piece fades out.").InGroup("Motion")
        };

        class Cfg : EffectConfig { public List<int[]> Colors; public int[] Bg; public double Density, Speed, Fade; }

        public override string Id { get { return "confetti"; } }
        public override string Name { get { return "Confetti"; } }
        public override string Description { get { return "Bright party confetti pops all over the device and fades away."; } }
        public override ParamSpec[] Params { get { return _params; } }

        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            List<int[]> colors = EffectSupport.Take(p.Colors("colors", DefaultColors), DeviceProgram.MaxSteps / 2);
            int[] bg = p.Color("bg", "#000000");
            double speed = Math.Max(0.1, p.Num("speed", 1.0));
            var prog = new DeviceProgram();
            int hold = DeviceProgram.TickUnits, gap = EffectSupport.Units(0.28 / speed);
            foreach (int[] col in colors)
            {
                prog.Steps.Add(new ProgramStep(col[0], col[1], col[2], hold));
                prog.Steps.Add(new ProgramStep(bg[0], bg[1], bg[2], gap));
            }
            EffectSupport.StartFromLastStep(prog);
            EffectSupport.WaveToward(prog.Wave, 1, 0, 6.0);   // scattered across the zone
            EffectSupport.FitProgram(prog);
            return prog;
        }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", DefaultColors), ParamSpec.MaxColors);
                c.Bg = p.Color("bg", "#000000");
                c.Density = p.Num("density", 0.5);
                c.Speed = Math.Max(0.1, p.Num("speed", 1.0));
                c.Fade = p.Num("fade", 2.2);
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            EffectState st = ctx.State;
            LedPoint[] leds = ctx.Leds;
            byte[] rgb = ctx.Rgb;
            int n = leds.Length;
            if (st.A == null || st.A.Length != n) { st.A = new double[n]; st.B = new double[n]; }
            double dt = ctx.Dt;
            double fade = c.Fade * c.Speed;
            // Density is a per-LED chance, which reads as "pops per second across the zone" on a keyboard (the
            // reference one has 98 keys) but leaves a single light dark for many seconds. Below a handful of LEDs
            // the rate is raised so the effect still has something to show there.
            double spawn = c.Density * c.Speed * dt * 4.0 * (n < 8 ? 8.0 / Math.Max(1, n) : 1.0);
            Random rnd = st.Rnd;
            int cc = c.Colors.Count;
            for (int i = 0; i < n; i++)
            {
                st.A[i] -= fade * dt;
                if (st.A[i] < 0) st.A[i] = 0;
                if (st.A[i] <= 0 && rnd.NextDouble() < spawn) { st.A[i] = 1.0; st.B[i] = rnd.Next(cc); }
                int ci = (int)st.B[i]; if (ci < 0 || ci >= cc) ci = 0;
                ColorMath.Mix(rgb, i * 3, c.Bg, c.Colors[ci], st.A[i]);   // the piece's color at its level over the background, as the device's steps: it was added to the background (on white every piece vanished)
            }
            // a piece still pops (40 ms to full), but over a couple of frames rather than one
            EffectSupport.SlewLimit(ctx.State, rgb, n, dt, 0.04);
        }
    }
}
