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
    /// A heat map of your typing: every press warms its key a little and the heat cools slowly, so the keys you
    /// use most glow hottest (cold → warm → hot colors). Distinct from Key glow, whose glow fades within seconds
    /// (its Fade-out time: 0.8 s by default, 5 at the most) — this one keeps the heat far longer (its Cooling time,
    /// how long a hot key takes to cool down completely: 90 s by default, up to ten minutes). State per LED: A = heat
    /// 0..1 - the typing's, so it outlasts a parameter edit (IKeepsStateOnEdit: an edit gave the
    /// layer a fresh state, and minutes of heat were gone).
    /// </summary>
    public class TypingHeatmapEffect : EffectBase, IInputEffect, IPerKeyEffect, IFrameRateHint, IKeepsStateOnEdit
    {
        static readonly string[] DefaultColors = { "#001a33", "#0050c8", "#00d0a0", "#ffd000", "#ff2000" };

        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Heat colors", DefaultColors, "Color from a cold key to the hottest key.").InGroup("Colors"),
            ParamSpec.Number("warm", "Heat per press", 0.12, 0.02, 0.5, 0.01, "", "How much one press warms a key.").InGroup("Motion"),
            ParamSpec.Number("cool", "Cooling time", 90, 5, 600, 5, "s", "Time for a hot key to cool down completely.").InGroup("Motion"),
            ParamSpec.Bool("relative", "Relative scale", true, "The hottest key is always fully hot.").InGroup("Shape")
        };

        class Cfg : EffectConfig { public List<int[]> Colors; public double Warm, Cool; public bool Relative; }

        public override string Id { get { return "heatmap"; } }
        public override string Name { get { return "Typing heatmap"; } }
        public override string Category { get { return "Reactive"; } }
        public override string Description { get { return "Keys you press often glow hotter; the heat cools slowly over minutes."; } }
        public override ParamSpec[] Params { get { return _params; } }
        public double MaxFps { get { return 15; } }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", DefaultColors), ParamSpec.MaxColors);
                c.Warm = p.Num("warm", 0.12);
                c.Cool = p.Num("cool", 90);
                c.Relative = p.Bool("relative", true);
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            EffectState st = ctx.State;
            LedPoint[] leds = ctx.Leds;
            byte[] rgb = ctx.Rgb;
            int n = leds.Length;
            if (st.A == null || st.A.Length != n) st.A = new double[n];
            InputFrame input = ctx.Input;
            if (input != null)
                for (int e = 0; e < input.Count; e++)
                {
                    int li = input.Led[e];
                    if (input.Down[e] && li >= 0 && li < n) st.A[li] = Math.Min(1.0, st.A[li] + c.Warm);
                }
            double cool = ctx.Dt / c.Cool;
            double max = 0.001;
            for (int i = 0; i < n; i++)
            {
                if (st.A[i] > 0) { st.A[i] -= cool; if (st.A[i] < 0) st.A[i] = 0; }
                if (st.A[i] > max) max = st.A[i];
            }
            double scale = c.Relative ? 1.0 / max : 1.0;
            for (int i = 0; i < n; i++)
            {
                double h = Math.Min(1.0, st.A[i] * scale);
                ColorMath.GradientClamped(c.Colors, h, rgb, i * 3);
            }
        }
    }
}
