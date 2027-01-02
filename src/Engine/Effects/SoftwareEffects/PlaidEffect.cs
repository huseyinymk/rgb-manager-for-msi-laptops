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
    /// Plaid: stripes running across the width in one color and stripes running down the height in another drift
    /// in opposite directions; where they cross, the colors add up to a third. Distinct from Checkerboard (still
    /// squares that swap) and from the sweeps (one band): two families of stripes sliding over each other. On a
    /// strip (one row) the row stripes become a slow pulse under the moving column stripes.
    /// </summary>
    public class PlaidEffect : EffectBase, IHardwareApproximation
    {
        static readonly ParamSpec[] _params =
        {
            // labels of their own: the counts below were labelled the same
            ParamSpec.Color("colorA", "Row stripe color", "#ff3000", "Color of the stripes running across the width.").InGroup("Colors"),
            ParamSpec.Color("colorB", "Column stripe color", "#0080ff", "Color of the stripes running down the height.").InGroup("Colors"),
            EffectSupport.Background("#000000", "Color between the stripes."),
            EffectSupport.Speed(1.0, "How fast the stripes drift."),
            ParamSpec.Number("columns", "Column stripes", 3, 1, 8, 1, "", "How many column stripes fit across the width.").InGroup("Shape"),
            ParamSpec.Number("rows", "Row stripes", 2, 1, 3, 1, "", "How many row stripes fit down the height.").InGroup("Shape"),
            ParamSpec.Number("width", "Stripe width", 0.5, 0.15, 0.85, 0.01, "", "Share of the pattern a stripe covers (0.5 = stripe and gap the same size).").InGroup("Shape"),
            ParamSpec.Number("softness", "Edge softness", 0.25, 0, 1, 0.01, "", "How soft the stripe edges are.").InGroup("Shape")
        };

        class Cfg : EffectConfig { public int[] A, B, Bg; public double Speed, Cols, Rows, Width, Soft; }

        public override string Id { get { return "plaid"; } }
        public override string Name { get { return "Plaid"; } }
        public override string Description { get { return "Crossing stripes in two colors slide over each other."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>
        /// One pass = both families of stripes are where they started: the column stripes move a quarter stripe per second
        /// × speed and the row stripes, a little slower on purpose, 0.7 of that - they meet again after ten column stripes
        /// and seven row stripes, 40 s at speed 1. It was one column stripe (4 s): the row stripes
        /// were then 0.7 stripe on, and a trigger that starts every pass from T = 0 moved them back in one frame (on a
        /// strip or a single light, whose row stripes are the pulse of the whole zone, every LED jumped). The stripes
        /// keep their speeds - the look stays as it was - and a pass is their true loop.
        /// </summary>
        public override double CycleSeconds(EffectParams p, ZoneInfo zone) { return 40.0 / p.Num("speed", 1.0); }

        /// <summary>The two stripe colors and their sum, carried across the zone by the wave.</summary>
        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            int[] a = p.Color("colorA", "#ff3000"), b = p.Color("colorB", "#0080ff"), bg = p.Color("bg", "#000000");
            double speed = p.Num("speed", 1.0);
            double cols = EffectSupport.Clamp(p.Num("columns", 3), 1, 8);
            int[] both = new int[] { Math.Min(255, a[0] + b[0]), Math.Min(255, a[1] + b[1]), Math.Min(255, a[2] + b[2]) };
            var prog = new DeviceProgram();
            int u = EffectSupport.Units(1.0 / speed);
            prog.Steps.Add(new ProgramStep(a[0], a[1], a[2], u));
            prog.Steps.Add(new ProgramStep(both[0], both[1], both[2], u));
            prog.Steps.Add(new ProgramStep(b[0], b[1], b[2], u));
            prog.Steps.Add(new ProgramStep(bg[0], bg[1], bg[2], u));
            EffectSupport.StartFromLastStep(prog);
            EffectSupport.WaveToward(prog.Wave, 1, 0, cols);
            EffectSupport.FitProgram(prog);
            return prog;
        }

        /// <summary>1 inside a stripe, 0 in the gap, with a soft edge: v = position within one stripe period (0..1).</summary>
        static double Band(double v, double width, double soft)
        {
            v -= Math.Floor(v);
            double d = Math.Abs(v - 0.5);          // distance from the stripe centre in periods
            double edge = width * 0.5;
            if (soft <= 0) return d <= edge ? 1 : 0;
            double s = soft * 0.25;
            return ColorMath.Clamp01((edge + s - d) / (2 * s));
        }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                EffectParams p = ctx.Params;
                c.A = p.Color("colorA", "#ff3000");
                c.B = p.Color("colorB", "#0080ff");
                c.Bg = p.Color("bg", "#000000");
                c.Speed = p.Num("speed", 1.0);
                c.Cols = p.Num("columns", 3);
                c.Rows = p.Num("rows", 2);
                c.Width = p.Num("width", 0.5);
                c.Soft = EffectSupport.Clamp(p.Num("softness", 0.25), 0, 1);
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            LedPoint[] leds = ctx.Leds;
            byte[] rgb = ctx.Rgb;
            double t = ctx.T * c.Speed * 0.25;
            for (int i = 0; i < leds.Length; i++)
            {
                double kb = Band(leds[i].X * c.Cols - t, c.Width, c.Soft);          // column stripes slide right
                double ka = Band(leds[i].Y * c.Rows + t * 0.7, c.Width, c.Soft);    // row stripes slide up, a little slower
                // the stripes over the background, which gives way where they are; where they cross,
                // their colors still add up to the third (the device's steps: A, A + B, B and the background). They were
                // added to the background, so over one that is not black a stripe was brighter than its color.
                ColorMath.Light(rgb, i * 3, c.Bg, c.A[0] * ka + c.B[0] * kb, c.A[1] * ka + c.B[1] * kb, c.A[2] * ka + c.B[2] * kb, ka + kb);
            }
        }
    }
}
