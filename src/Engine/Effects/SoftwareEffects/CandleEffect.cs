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
    /// A calm candle: a warm color that breathes and flickers gently and irregularly, with every LED wavering a
    /// little on its own. Unlike Fire there are no heat cells drifting from row to row and no row hotter than the
    /// others — this is a soft, steady glow that occasionally gutters. Lovely on a single light and a strip too;
    /// approximated in-device.
    /// </summary>
    public class CandleEffect : EffectBase, IHardwareApproximation
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Color("color", "Flame color", "#ff8c1e", "Color of the flame at its brightest.").InGroup("Colors"),
            ParamSpec.Color("lowColor", "Ember color", "#7a1e00", "Color the flame drops to when it gutters.").InGroup("Colors"),
            EffectSupport.Speed(1.0, "How restless the flame is."),
            ParamSpec.Number("depth", "Flicker depth", 0.45, 0, 1, 0.01, "", "How far the brightness drops when it flickers.").InGroup("Shape"),
            // LEDs, not keys: the candle burns on every zone - a strip, a single light - not only on keyboards
            ParamSpec.Number("variation", "Per-LED variation", 0.3, 0, 1, 0.01, "", "How much each LED wavers on its own (0 = the whole device together).").InGroup("Shape"),
            ParamSpec.Number("gutter", "Gutter chance", 0.12, 0, 1, 0.01, "", "How often the flame dips deeply, as if in a draft.").InGroup("Fine tuning")
        };

        class Cfg : EffectConfig { public int[] Color, Low, Diff; public double Speed, Depth, Variation, Gutter; }

        public override string Id { get { return "candle"; } }
        public override string Name { get { return "Candle"; } }
        public override string Description { get { return "A warm flame glows and flickers gently, guttering now and then."; } }
        public override ParamSpec[] Params { get { return _params; } }

        static double Hash(double x, double y)
        {
            double v = Math.Sin(x * 127.1 + y * 311.7) * 43758.5453;
            return v - Math.Floor(v);
        }

        /// <summary>Value noise in time that changes smoothly.</summary>
        static double Noise(double seed, double t)
        {
            double t0 = Math.Floor(t), f = t - t0;
            f = f * f * (3 - 2 * f);
            return Hash(seed, t0) * (1 - f) + Hash(seed, t0 + 1) * f;
        }

        /// <summary>
        /// The flame's flicker between its color and its usual dip, and a gutter now and then.
        /// Both at Render's levels (the flame and its ember color mixed as Render mixes them, a LED at the middle of its
        /// own wavering): the dip where the flame's waver is lowest (0.72 of it), the gutter where a draught takes half of
        /// that, and the gutter about as often as Render's chance of one - its two steps (0.85 s at speed 1) in a loop that
        /// long over the chance, the flicker in turn for the rest (at most 14 steps: a chance below about 0.17 - the
        /// default 0.12 among them - plays as about a fifth of the time). It dropped to the ember color itself every 1.44 s,
        /// where the stream seldom dips below four fifths of the way to the flame (a single light swung 127..254 on the
        /// device, 224..250 in the stream).
        /// </summary>
        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            int[] col = p.Color("color", "#ff8c1e"), low = p.Color("lowColor", "#7a1e00");
            double speed = Math.Max(0.1, p.Num("speed", 1.0));
            double depth = EffectSupport.Clamp(p.Num("depth", 0.45), 0, 1);
            double gutter = EffectSupport.Clamp(p.Num("gutter", 0.12), 0, 1);
            double own = 1.0 - 0.25 * EffectSupport.Clamp(p.Num("variation", 0.3), 0, 1);   // Render: 1 - variation × 0.5 × (1 - noise), the noise at its middle
            int[] dip = EffectSupport.Toward(low, col, (1.0 - depth * 0.28) * own);            // the waver at its low: global 0.72
            int[] gut = EffectSupport.Toward(low, col, (1.0 - depth * (1.0 - 0.72 * 0.5)) * own);   // a draught: the waver's low halved
            double[] beat = { 0.35, 0.22, 0.22, 0.35 };   // the flicker's rhythm, seconds at speed 1
            int flicker = gutter > 0 ? (int)EffectSupport.Clamp(2 * Math.Round((0.85 / gutter - 0.85) / 0.57), 2, 14) : 4;
            var prog = new DeviceProgram();
            for (int i = 0; i < flicker; i++)
            {
                int[] c = i % 2 == 0 ? col : dip;
                prog.Steps.Add(new ProgramStep(c[0], c[1], c[2], EffectSupport.Units(beat[i % 4] / speed)));
            }
            if (gutter > 0)
            {
                prog.Steps.Add(new ProgramStep(gut[0], gut[1], gut[2], EffectSupport.Units(0.5 / speed)));      // the gutter
                prog.Steps.Add(new ProgramStep(dip[0], dip[1], dip[2], EffectSupport.Units(0.35 / speed)));     // and back
            }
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
                c.Color = p.Color("color", "#ff8c1e");
                c.Low = p.Color("lowColor", "#7a1e00");
                c.Speed = p.Num("speed", 1.0);
                c.Depth = EffectSupport.Clamp(p.Num("depth", 0.45), 0, 1);
                c.Variation = EffectSupport.Clamp(p.Num("variation", 0.3), 0, 1);
                c.Gutter = EffectSupport.Clamp(p.Num("gutter", 0.12), 0, 1);
                c.Diff = new int[] { c.Color[0] - c.Low[0], c.Color[1] - c.Low[1], c.Color[2] - c.Low[2] };
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            LedPoint[] leds = ctx.Leds;
            byte[] rgb = ctx.Rgb;
            double t = ctx.T * c.Speed;
            // the whole flame: a slow waver plus an occasional deep dip
            double global = 0.72 + 0.28 * Noise(0.5, t * 2.6);
            double dip = Noise(9.3, t * 0.9);
            // the gutter comes on over a few frames (the dip noise crossing a narrow band), not in one: a hard
            // threshold dropped the whole flame by a third between two frames
            double gw = ColorMath.Clamp01((dip - (1.0 - c.Gutter)) / 0.05);
            if (gw > 0) { gw = gw * gw * (3 - 2 * gw); global *= 1.0 - gw * (1.0 - (0.35 + 0.3 * Noise(4.1, t * 6.0))); }
            double baseK = 1.0 - c.Depth * (1.0 - global);
            for (int i = 0; i < leds.Length; i++)
            {
                double own = c.Variation <= 0 ? 1.0 : 1.0 - c.Variation * 0.5 * (1.0 - Noise(i * 0.37 + 1.7, t * 3.4));
                double k = EffectSupport.Clamp(baseK * own, 0, 1);
                ColorMath.Blend(rgb, i * 3, c.Low, c.Diff, k);
            }
        }
    }
}
