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
    /// Dissolve: the LEDs switch to the next color one by one in a random order until the whole zone wears it,
    /// rest a moment, then dissolve into the color after that. Distinct from the color wipe (a front that sweeps
    /// in from one edge) and from the color cycle (everything fades at once): here the change is scattered.
    /// State: A = the random rank of every LED for the running dissolve, Tag = the number of the dissolve it was drawn
    /// for, plus one (0 = none drawn yet).
    /// </summary>
    public class DissolveEffect : EffectBase, IHardwareApproximation
    {
        static readonly string[] DefaultColors = { "#ff0040", "#00c8ff", "#ffb000", "#8000ff" };

        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Colors", DefaultColors, "Colors the device dissolves into, in turn.").InGroup("Colors"),
            ParamSpec.Number("period", "Seconds per dissolve", 2.0, 0.3, 10, 0.1, "s", "Time for one color to take over every LED.").InGroup("Motion"),
            ParamSpec.Number("hold", "Rest", 0.6, 0, 5, 0.1, "s", "Pause with the whole device in one color before the next dissolve.").InGroup("Motion"),
            ParamSpec.Number("softness", "Softness", 0.15, 0, 1, 0.01, "", "How gently each LED changes: 0 = it snaps, 1 = it fades over most of the dissolve.").InGroup("Shape")
        };

        class Cfg : EffectConfig { public List<int[]> Colors; public double Period, Hold, Soft; }

        public override string Id { get { return "dissolve"; } }
        public override string Name { get { return "Dissolve"; } }
        public override string Description { get { return "The LEDs change to the next color one by one in a random order."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>One pass = once through the colors: a dissolve and its rest per color, ending in the first color again.</summary>
        public override double CycleSeconds(EffectParams p, ZoneInfo zone)
        {
            double cycle = p.Num("period", 2.0) + p.Num("hold", 0.6);
            return cycle * Math.Max(1, Palette(p).Count);
        }

        static List<int[]> Palette(EffectParams p)
        {
            List<int[]> colors = p.Colors("colors", DefaultColors);
            if (colors.Count == 1) { colors = new List<int[]>(colors); colors.Add(new int[] { 0, 0, 0 }); }   // one color dissolves against black
            return colors;
        }

        /// <summary>The colors in turn; the controller fades between the steps, which stands in for the scattered change.</summary>
        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            List<int[]> colors = EffectSupport.Take(Palette(p), DeviceProgram.MaxSteps);
            double cycle = EffectSupport.Clamp(p.Num("period", 2.0), 0.3, 10) + EffectSupport.Clamp(p.Num("hold", 0.6), 0, 5);
            var prog = new DeviceProgram();
            int units = EffectSupport.Units(cycle);
            foreach (int[] c in colors) prog.Steps.Add(new ProgramStep(c[0], c[1], c[2], units));
            EffectSupport.StartFromLastStep(prog);
            prog.Wave.Enabled = false;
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
                c.Colors = Palette(p);
                c.Period = p.Num("period", 2.0);
                c.Hold = p.Num("hold", 0.6);
                c.Soft = EffectSupport.Clamp(p.Num("softness", 0.15), 0, 1);
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            EffectState st = ctx.State;
            LedPoint[] leds = ctx.Leds;
            byte[] rgb = ctx.Rgb;
            int n = leds.Length;
            double cycle = c.Period + c.Hold;
            int k = (int)Math.Floor(ctx.T / cycle);
            double inCycle = ctx.T - k * cycle;
            if (st.A == null || st.A.Length != n || st.Tag != k + 1)
            {
                // a fresh random order for this dissolve (Fisher–Yates over the ranks 0..n-1)
                if (st.A == null || st.A.Length != n) st.A = new double[n];
                for (int i = 0; i < n; i++) st.A[i] = i;
                Random rnd = st.Rnd;
                for (int i = n - 1; i > 0; i--)
                {
                    int j = rnd.Next(i + 1);
                    double tmp = st.A[i]; st.A[i] = st.A[j]; st.A[j] = tmp;
                }
                st.Tag = k + 1;
            }
            int count = c.Colors.Count;
            int[] prev = c.Colors[((k % count) + count) % count], next = c.Colors[(((k + 1) % count) + count) % count];
            // One LED takes softW "LEDs' worth" of the count to change. The count must run on PAST the last LED by
            // that width, or the LEDs that start last never finish: until then it stopped at n, so with the
            // default softness 14 of the reference keyboard's 98 keys hung between the two colors for the whole rest
            // and snapped to the new color the instant the next dissolve began - at softness 1 all but one did. The
            // width is a share of the dissolve: 80 % of it at softness 1 ("fades over most of the dissolve"), the
            // starts spread over the rest.
            double share = 0.8 * c.Soft;
            double softW = c.Soft <= 0 ? 0 : Math.Max(0.5, share * n / (1.0 - share));
            double progress = Math.Min(1.0, inCycle / c.Period) * (n + softW);   // LEDs converted so far, fractional
            for (int i = 0; i < n; i++)
            {
                double m = progress - st.A[i];
                if (softW > 0) m /= softW;
                if (m <= 0) ColorMath.Set(rgb, i * 3, prev, 1.0);
                else if (m >= 1) ColorMath.Set(rgb, i * 3, next, 1.0);
                else ColorMath.Mix(rgb, i * 3, prev, next, m);
            }
        }
    }
}
