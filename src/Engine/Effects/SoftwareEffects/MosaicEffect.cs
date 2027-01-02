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

using System.Collections.Generic;
using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// Every LED holds its own color from the palette, like a stained-glass mosaic; now and then one LED quietly
    /// cross-fades to a different color. Nothing moves and nothing pulses — the picture only slowly rearranges.
    /// State per LED: A = current color index, B = target color index, C = cross-fade progress (1 = settled).
    /// </summary>
    public class MosaicEffect : EffectBase, IHardwareApproximation
    {
        static readonly string[] DefaultColors = { "#ff0040", "#ff8000", "#ffd000", "#00c060", "#00a0ff", "#7040ff" };

        static readonly ParamSpec[] _params =
        {
            // LEDs, not keys: the mosaic is laid on every zone
            ParamSpec.Colors("colors", "Colors", DefaultColors, "Every LED holds one of these colors.").InGroup("Colors"),
            ParamSpec.Number("changes", "Changes / second", 3.0, 0.1, 30, 0.1, "/s", "How many LEDs start changing color each second.").InGroup("Motion"),
            ParamSpec.Number("fade", "Cross-fade", 0.8, 0.05, 5, 0.05, "s", "How long one LED takes to change color.").InGroup("Motion"),
            ParamSpec.Number("level", "Brightness", 1.0, 0.05, 1, 0.01, "", "Overall brightness of the mosaic.").InGroup("Shape")
        };

        class Cfg : EffectConfig { public List<int[]> Colors; public double Changes, Fade, Level; }

        public override string Id { get { return "mosaic"; } }
        public override string Name { get { return "Mosaic"; } }
        public override string Description { get { return "Every LED holds its own color; now and then one quietly changes."; } }
        public override ParamSpec[] Params { get { return _params; } }

        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            List<int[]> colors = EffectSupport.Take(p.Colors("colors", DefaultColors), DeviceProgram.MaxSteps);
            double fade = EffectSupport.Clamp(p.Num("fade", 0.8), 0.05, 5);
            double level = EffectSupport.Clamp(p.Num("level", 1.0), 0.05, 1);
            var prog = new DeviceProgram();
            int units = EffectSupport.Units(fade * 2);
            // Brightness dims the palette here as it does in Render: the program wrote the colors at
            // full brightness whatever the slider said. At the default (1) the colors are the palette's own.
            foreach (int[] col in colors)
            {
                int[] dimmed = EffectSupport.Scaled(col, level);
                prog.Steps.Add(new ProgramStep(dimmed[0], dimmed[1], dimmed[2], units));
            }
            EffectSupport.StartFromLastStep(prog);
            EffectSupport.WaveToward(prog.Wave, 1, 1, 8.0);   // neighbours sit on different colors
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
                c.Changes = p.Num("changes", 3.0);
                c.Fade = p.Num("fade", 0.8);
                c.Level = p.Num("level", 1.0);
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            EffectState st = ctx.State;
            LedPoint[] leds = ctx.Leds;
            byte[] rgb = ctx.Rgb;
            int n = leds.Length, cc = c.Colors.Count;
            if (st.A == null || st.A.Length != n)
            {
                st.A = new double[n]; st.B = new double[n]; st.C = new double[n];
                for (int i = 0; i < n; i++) { st.A[i] = st.Rnd.Next(cc); st.B[i] = st.A[i]; st.C[i] = 1; }
            }
            double dt = ctx.Dt;
            // start new cross-fades; the expected count per frame is changes * dt
            double want = c.Changes * dt;
            int whole = (int)want;
            if (st.Rnd.NextDouble() < want - whole) whole++;
            for (int k = 0; k < whole && n > 0; k++)
            {
                int i = st.Rnd.Next(n);
                if (st.C[i] < 1) continue;                    // already changing
                st.A[i] = st.B[i];
                // one of the OTHER colors: drawn from the whole list, the color it had came again one
                // time in cc - counted: 177 of 360 changes of a two-color mosaic that changed nothing, and
                // "Changes / second" showed (cc - 1) / cc of what it says. One color alone has nothing to change to.
                int now = (int)st.B[i];
                if (now < 0 || now >= cc) now = 0;
                int next = cc > 1 ? st.Rnd.Next(cc - 1) : 0;
                if (cc > 1 && next >= now) next++;
                st.B[i] = next;
                st.C[i] = 0;
            }
            double step = dt / c.Fade;
            for (int i = 0; i < n; i++)
            {
                if (st.C[i] < 1) { st.C[i] += step; if (st.C[i] > 1) st.C[i] = 1; }
                int ai = (int)st.A[i], bi = (int)st.B[i];
                if (ai < 0 || ai >= cc) ai = 0;
                if (bi < 0 || bi >= cc) bi = 0;
                int o = i * 3;
                if (st.C[i] >= 1) ColorMath.Set(rgb, o, c.Colors[bi], c.Level);
                else
                {
                    ColorMath.Mix(rgb, o, c.Colors[ai], c.Colors[bi], st.C[i]);
                    if (c.Level < 1) ColorMath.Scale(rgb, o, c.Level);
                }
            }
        }
    }
}
