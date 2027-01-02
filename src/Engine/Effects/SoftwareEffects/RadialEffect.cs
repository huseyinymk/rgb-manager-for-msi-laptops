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
    /// Radial waves: color rings keep leaving the centre of the zone (or running into it). Distinct from Ripple (rings from random points that
    /// die out) and from Pinwheel (which turns around the centre): the rings come from one fixed centre, or from
    /// two centres side by side. The in-device version is the controller's own wave block with its origin in the
    /// middle, so a device with in-device programs plays it by itself.
    /// </summary>
    public class RadialEffect : EffectBase, IHardwareApproximation
    {
        static readonly string[] DirOptions = { "out", "in" };
        static readonly string[] DirLabels = { "Outward (from the center)", "Inward (toward the center)" };

        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Colors", EffectSupport.RainbowSix, "Colors of the rings, in order.").InGroup("Colors"),
            EffectSupport.Speed(1.0, "Ring speed: 1 = the colors complete one loop every 3 seconds."),
            ParamSpec.Number("rings", "Rings across", 1.5, 0.25, 6, 0.05, "", "How many full color loops fit between the center and the edge.").InGroup("Shape").OnRow(),
            ParamSpec.Enum("direction", "Direction", "out", DirOptions, DirLabels, "Whether the rings leave the center or run into it.").InGroup("Motion"),
            ParamSpec.Bool("dual", "Two centers", false, "Two ring sources side by side (left half and right half) instead of one in the middle.").InGroup("Shape")
        };

        class Cfg : EffectConfig
        {
            public List<int[]> Colors; public double Speed, Rings; public bool Inward, Dual;
            public LedPoint[] Leds; public double[] R;   // distance of every LED from its centre, 0 = centre .. 1 = the farthest LED
        }

        public override string Id { get { return "radial"; } }
        public override string Name { get { return "Radial waves"; } }
        public override string Description { get { return "Color rings keep spreading out of the center of the device (or run into it)."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>One pass = one loop through the colors (one every three seconds × speed).</summary>
        public override double CycleSeconds(EffectParams p, ZoneInfo zone) { return 3.0 / p.Num("speed", 1.0); }

        /// <summary>
        /// The colors in turn, carried by the in-device wave from (or to) the middle of the zone - in the order a LED meets
        /// them: in Render an outward ring walks the list backwards at a LED (Gradient(... - t)), an inward one forwards.
        /// The steps were always in list order: outward - the default - the device's rings ran
        /// through the colors backwards (measured: -120 deg/s of hue at a LED streamed, +125 in the device). A step cannot be
        /// shorter than it takes to reach its color from the one before (DeviceProgram.ReachTicks: two ticks between
        /// neighbours of the six default hues), so the six default colors loop in 1.92 s at the fastest: from a speed of
        /// about 1.6 the device stopped following (1.92 s where the stream loops in 1.5 s at speed 2, 0.6 s at speed 5;
        /// measured on the reference bar). Where the loop is too fast for every color,
        /// fewer of them play, spread evenly over the list with the first kept (EffectSupport.ThinLoop), as Chevron's.
        /// </summary>
        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            double speed = p.Num("speed", 1.0);
            List<int[]> colors = EffectSupport.ThinLoop(3.0 / speed, EffectSupport.Take(p.Colors("colors", EffectSupport.RainbowSix), DeviceProgram.MaxSteps));
            double rings = EffectSupport.Clamp(p.Num("rings", 1.5), 0.25, 6);
            bool inward = p.Enum("direction", "out", DirOptions) == "in";
            var prog = new DeviceProgram();
            var order = new List<int[]>(colors);
            if (!inward) order.Reverse();
            int[] units = EffectSupport.ShareLoop(3.0 / speed, order);   // the loop in whole ticks, shared out
            for (int k = 0; k < order.Count; k++) prog.Steps.Add(new ProgramStep(order[k][0], order[k][1], order[k][2], units[k]));
            EffectSupport.StartFromLastStep(prog);
            WaveSettings w = prog.Wave;
            w.Enabled = true;
            w.OriginX = 0.5; w.OriginY = 0.5;
            w.AxisX = true; w.AxisY = zone.Is2D;
            w.Outward = !inward;
            w.Repeats = rings * 2;   // the rings from the centre to the edge span half the width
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
                c.Speed = p.Num("speed", 1.0);
                c.Rings = p.Num("rings", 1.5);
                c.Inward = p.Enum("direction", "out", DirOptions) == "in";
                c.Dual = p.Bool("dual", false);
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            LedPoint[] leds = ctx.Leds;
            byte[] rgb = ctx.Rgb;
            if (!object.ReferenceEquals(c.Leds, leds))
            {
                // the distance of a LED from its centre is fixed: resolved once per LED set (physically round: x is aspect-corrected)
                c.Leds = leds;
                c.R = new double[leds.Length];
                double aspect = EffectSupport.AspectX(ctx.Zone), max = 0;
                for (int i = 0; i < leds.Length; i++)
                {
                    double cx = c.Dual ? (leds[i].X < 0.5 ? 0.25 : 0.75) : 0.5;
                    double dx = (leds[i].X - cx) * aspect, dy = leds[i].Y - 0.5;
                    double r = Math.Sqrt(dx * dx + dy * dy);
                    c.R[i] = r;
                    if (r > max) max = r;
                }
                if (max <= 0) max = 1;
                for (int i = 0; i < leds.Length; i++) c.R[i] /= max;
            }
            double t = ctx.T * c.Speed / 3.0;   // color loops per second at speed 1: one every three seconds
            double shift = c.Inward ? t : -t;   // outward: a color's ring grows with time (its radius = (pos + t) / rings)
            for (int i = 0; i < leds.Length; i++) ColorMath.Gradient(c.Colors, c.R[i] * c.Rings + shift, rgb, i * 3);
        }
    }
}
