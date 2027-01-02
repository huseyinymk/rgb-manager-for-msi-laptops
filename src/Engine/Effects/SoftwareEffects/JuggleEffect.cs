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
    /// Juggle: several dots, each in its own color and at its own pace, swing back and forth along the zone and
    /// leave fading trails. Distinct from Scanner (one eye) and from
    /// Comet (one head with its trail, which turns sharply at the ends when it bounces): the dots overtake and cross
    /// each other all the time, and each slows down toward the ends and turns softly there -
    /// half as long near an end as the pendulum it swung like until then (EffectSupport.SoftTurn).
    /// State: A = the trail of every LED (r, g, b and its level).
    /// </summary>
    public class JuggleEffect : EffectBase, IHardwareApproximation
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Colors", EffectSupport.RainbowSix, "The dots take their colors from this list.").InGroup("Colors"),
            EffectSupport.Background("#000000", "Color of the LEDs no dot has touched lately."),
            ParamSpec.Number("count", "Dots", 4, 1, 8, 1, "", "How many dots are juggled.").InGroup("Shape"),
            EffectSupport.Speed(1.0, "Overall pace of the dots."),
            // "on a keyboard": the width is a share of the zone, one key only where it is a keyboard
            ParamSpec.Number("size", "Dot size", 0.05, 0.01, 0.3, 0.005, "", "Width of a dot (0.05 ≈ one key on a keyboard).").InGroup("Shape"),
            ParamSpec.Number("fade", "Trail fade", 4, 0.5, 12, 0.1, "/s", "How quickly a trail fades (higher = shorter).").InGroup("Motion"),
            EffectSupport.Axis("x")
        };

        class Cfg : EffectConfig
        {
            public List<int[]> Colors; public int[] Bg; public int Count; public double Speed, Size, Fade; public bool Vertical;
            public LedPoint[] Leds; public int[] Mask; public double Min, Max;   // the walls, worked out again when the LEDs or the layer's mask change
            public int[][] Dot;   // color of every dot
        }

        public override string Id { get { return "juggle"; } }
        public override string Name { get { return "Juggle"; } }
        public override string Description { get { return "Colored dots swing back and forth at different paces, crossing each other."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>Short pulses of the dot colors running through the wave: crossing bands of color.</summary>
        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            List<int[]> colors = EffectSupport.Take(p.Colors("colors", EffectSupport.RainbowSix), DeviceProgram.MaxSteps / 2);
            int[] bg = p.Color("bg", "#000000");
            double speed = p.Num("speed", 1.0);
            bool vertical = p.Enum("axis", "x", EffectSupport.AxisOptions) == "y";
            var prog = new DeviceProgram();
            int on = EffectSupport.Units(0.5 / speed), off = EffectSupport.Units(0.7 / speed);
            foreach (int[] c in colors)
            {
                prog.Steps.Add(new ProgramStep(c[0], c[1], c[2], on));
                prog.Steps.Add(new ProgramStep(bg[0], bg[1], bg[2], off));
            }
            EffectSupport.StartFromLastStep(prog);
            EffectSupport.WaveToward(prog.Wave, vertical ? 0 : 1, vertical ? 1 : 0, 2.0);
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
                c.Colors = p.Colors("colors", EffectSupport.RainbowSix);
                c.Bg = p.Color("bg", "#000000");
                c.Count = p.Int("count", 4);   // rounded as every count is (EffectParams.Int): (int) cut 2.6 off to 2
                c.Speed = p.Num("speed", 1.0);
                c.Size = p.Num("size", 0.05);
                c.Fade = p.Num("fade", 4);
                c.Vertical = p.Enum("axis", "x", EffectSupport.AxisOptions) == "y";
                c.Dot = new int[c.Count][];
                var tmp = new byte[3];
                for (int i = 0; i < c.Count; i++)
                {
                    ColorMath.Gradient(c.Colors, c.Count == 1 ? 0 : (double)i / c.Count, tmp, 0);
                    c.Dot[i] = new int[] { tmp[0], tmp[1], tmp[2] };
                }
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            EffectState st = ctx.State;
            LedPoint[] leds = SceneKit.SceneLeds(ctx);   // a strip's LEDs by their place along it, as the scene effects read them: an upright strip showed one color, a ring two mirrored halves
            byte[] rgb = ctx.Rgb;
            int n = leds.Length;
            if (st.A == null || st.A.Length != n * 4) st.A = new double[n * 4];
            if (!object.ReferenceEquals(c.Leds, leds) || !object.ReferenceEquals(c.Mask, ctx.Mask))
            {
                c.Leds = leds; c.Mask = ctx.Mask;
                // on a single light the dots swing through it on a track the width of the zone
                // (EffectSupport.Track), and it flashes as each goes by, as the device's program does: on the light's own
                // width (a floor of 0.01, a fifth of a dot) no dot ever left it - a steady light where the device flashed.
                // Elsewhere the dots turn at the outermost LEDs the layer covers (its mask) -
                // where they spread at least a dot wide (2 × Size): a narrower mask has
                // the zone's walls, and its keys shine as the dots go by
                EffectSupport.Track(ctx, leds, c.Vertical, out c.Min, out c.Max, 2 * c.Size);
            }
            double[] trail = st.A;
            double decay = Math.Exp(-c.Fade * ctx.Dt);
            for (int o = 0; o < trail.Length; o++) trail[o] *= decay;
            double span = c.Max - c.Min;
            double halfKey = EffectSupport.HalfKey(ctx.Zone, c.Vertical);
            for (int d = 0; d < c.Count; d++)
            {
                // every dot swings at a pace of its own: they drift apart, cross and overtake forever.
                // It slows down toward the ends and turns softly (EffectSupport.SoftTurn), half as long near an end
                // as the pendulum it was, 0.5 + 0.5 sin(2π × 0.18 (1 + 0.31 d) × speed × T + 1.7 d) - at that pace and phase:
                // u counts the dot's swings (one there and back a unit), and the pendulum was in the middle going up where
                // its sine was 0, a quarter of a swing in
                double u = ctx.T * c.Speed * 0.18 * (1 + 0.31 * d) + d * 1.7 / (2 * Math.PI) + 0.25;
                double f = EffectSupport.SoftTurn(EffectSupport.Triangle(2 * u));
                double pos = c.Min + span * f;
                int[] col = c.Dot[d];
                for (int i = 0; i < n; i++)
                {
                    double k = 1.0 - EffectSupport.LineOff(leds[i], c.Vertical, pos, c.Size, halfKey);
                    if (k <= 0) continue;
                    int o = i * 4;
                    double r = col[0] * k, g = col[1] * k, b = col[2] * k;
                    if (r > trail[o]) trail[o] = r;
                    if (g > trail[o + 1]) trail[o + 1] = g;
                    if (b > trail[o + 2]) trail[o + 2] = b;
                    if (k > trail[o + 3]) trail[o + 3] = k;
                }
            }
            // the trail over the background at its level (ColorMath.Light: bg × (1 - level) + trail, one
            // dot's color at its level, as the device's steps and ColorMath.Mix have it): it was added to the background, so
            // over one that is not black the dots were brighter than their colors (and the device showed the plain colors)
            for (int i = 0; i < n; i++)
            {
                int t = i * 4;
                ColorMath.Light(rgb, i * 3, c.Bg, trail[t], trail[t + 1], trail[t + 2], trail[t + 3]);
            }
            // a dot is one key wide and, at full swing, crosses a key in two frames: its front rises over a few instead
            EffectSupport.SlewLimit(ctx.State, rgb, n, ctx.Dt, 0.06);
        }
    }
}
