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
using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// Gentle snowfall: pale flakes drift down over a night-blue sky, swaying slightly from side to side. Soft, slow
    /// and calm — distinct from Matrix rain (bright heads, straight fall). Made for a keyboard or a matrix, where the
    /// fall shows; it is offered on every zone: a strip, whose LEDs lie on one line at the middle height, glows where a
    /// flake falls through that line, and a single light whenever one passes it.
    /// State per flake: A = x column, B = vertical phase offset, C = sway phase.
    /// </summary>
    public class SnowfallEffect : EffectBase, IOverKeys
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Color("flake", "Flake color", "#eaf4ff", "Color of the snowflakes.").InGroup("Colors"),
            EffectSupport.Background("#03060f", "Color of the night sky."),
            ParamSpec.Number("flakes", "Flakes", 22, 4, 60, 1, "", "How many flakes are falling.").InGroup("Shape"),
            EffectSupport.Speed(1.0, "How fast the snow falls."),
            ParamSpec.Number("sway", "Sway", 0.06, 0, 0.25, 0.005, "", "How far each flake drifts sideways.").InGroup("Motion"),
            // "on a keyboard": the size is a share of the zone, one key only where it is a keyboard
            ParamSpec.Number("size", "Flake size", 0.16, 0.05, 0.5, 0.01, "", "Soft radius of a flake (0.17 ≈ one key on a keyboard).").InGroup("Shape")
        };

        class Cfg : EffectConfig
        {
            public int[] Flake, Bg; public int Count; public double Speed, Sway, Size, Aspect;
            public double[] Fx, Fy;      // per-flake position, resolved once a frame
        }

        public override string Id { get { return "snow"; } }
        public override string Name { get { return "Snowfall"; } }
        public override string Description { get { return "Soft snowflakes drift down over a calm night sky."; } }
        public override ParamSpec[] Params { get { return _params; } }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                EffectParams p = ctx.Params;
                c.Flake = p.Color("flake", "#eaf4ff");
                c.Bg = p.Color("bg", "#03060f");
                c.Count = p.Int("flakes", 22);
                c.Speed = p.Num("speed", 1.0);
                c.Sway = p.Num("sway", 0.06);
                c.Size = p.Num("size", 0.16);
                // along a strip the reference keyboard's aspect (SceneKit.AspectOf): the strip a
                // row of that keyboard, a flake about a key long along it as across the keyboard. With a strip's aspect of 1 a
                // flake lit some 17 of the reference bar's 52 LEDs, and the bar's LEDs were lit 35 % of the time against the
                // keyboard's 11 %
                c.Aspect = SceneKit.AspectOf(ctx.Zone);
                c.Fx = new double[c.Count]; c.Fy = new double[c.Count];
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            EffectState st = ctx.State;
            int n = c.Count;
            if (st.A == null || st.A.Length != n)
            {
                st.A = new double[n]; st.B = new double[n]; st.C = new double[n];
                for (int i = 0; i < n; i++)
                {
                    st.A[i] = st.Rnd.NextDouble();               // base column
                    st.B[i] = st.Rnd.NextDouble();               // vertical phase
                    st.C[i] = st.Rnd.NextDouble() * 6.28;        // sway phase
                }
            }
            LedPoint[] leds = ctx.Leds;
            byte[] rgb = ctx.Rgb;
            double t = ctx.T * c.Speed;
            double invSize = 1.0 / c.Size;
            // A flake's position depends on the flake, not the LED, so resolve all of them before the LED loop.
            // A flake travels from one flake-radius above the top to one below the bottom, so it drifts into view
            // and out of it instead of appearing on the top row the moment it leaves the bottom one.
            double range = 1.0 + 2.0 * c.Size;
            for (int i = 0; i < n; i++)
            {
                double y = (st.B[i] * range + t * (0.25 + 0.15 * (i % 3))) % range;   // slow fall, a few speeds; never below 0 (neither t nor the phase is)
                c.Fy[i] = y - c.Size;
                c.Fx[i] = st.A[i] + c.Sway * Math.Sin(t * 1.5 + st.C[i]);
            }
            for (int j = 0; j < leds.Length; j++)
            {
                double r = c.Bg[0], g = c.Bg[1], b = c.Bg[2];
                double lx = leds[j].X, ly = leds[j].Y;
                for (int i = 0; i < n; i++)
                {
                    double fy = c.Fy[i], fx = c.Fx[i];
                    double dx = (lx - fx) * c.Aspect;                            // physical distance on a wide zone
                    double dy = ly - fy;
                    double d = Math.Sqrt(dx * dx + dy * dy) * invSize;
                    double k = Math.Max(0, 1 - d);
                    if (k <= 0) continue;
                    r += (c.Flake[0] - c.Bg[0]) * k; g += (c.Flake[1] - c.Bg[1]) * k; b += (c.Flake[2] - c.Bg[2]) * k;
                }
                int o = j * 3;
                rgb[o] = (byte)Math.Max(0, Math.Min(255, r)); rgb[o + 1] = (byte)Math.Max(0, Math.Min(255, g)); rgb[o + 2] = (byte)Math.Max(0, Math.Min(255, b));
            }
        }
    }
}
