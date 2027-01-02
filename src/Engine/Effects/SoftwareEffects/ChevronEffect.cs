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
    /// Chevron: the color bands are bent into arrows that point along the motion and move across the
    /// width. Distinct from the rainbow wave and from Sweep, whose bands are
    /// straight: the middle row leads and the outer rows trail, so the pattern reads as a row of arrowheads. On a
    /// strip (one row) it plays as a plain moving gradient.
    /// </summary>
    public class ChevronEffect : EffectBase, IHardwareApproximation
    {
        static readonly string[] DirOptions = { "right", "left" };
        static readonly string[] DirLabels = { "Pointing right", "Pointing left" };

        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Colors", EffectSupport.RainbowSix, "Colors of the bands, in order.").InGroup("Colors"),
            EffectSupport.Speed(1.0, "How fast the arrows move: 1 = one color loop every 3 seconds."),
            ParamSpec.Number("bands", "Bands across", 2, 0.5, 6, 0.1, "", "How many full color loops fit across the width.").InGroup("Shape"),
            ParamSpec.Number("bend", "Arrow bend", 1.0, 0, 3, 0.05, "", "How far the tip of an arrow leads its wings: 0 = straight bands, 1 = arrows of a right angle.").InGroup("Shape").OnArea(),
            ParamSpec.Enum("direction", "Direction", "right", DirOptions, DirLabels, "Which way the arrows point and travel.").InGroup("Motion").OnRow()
        };

        class Cfg : EffectConfig
        {
            public List<int[]> Colors; public double Speed, Bands, Bend; public bool Left;
            public LedPoint[] Leds; public double[] Base;   // the fixed part of every LED's phase (position + bend)
        }

        public override string Id { get { return "chevron"; } }
        public override string Name { get { return "Chevron"; } }
        // "the device", not "the keys": every zone is offered the chevrons, not only keyboards
        public override string Description { get { return "Color bands bent into arrows march across the device."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>
        /// Color loops across the zone: as "Bands across" asks, and no more than give every color a little more
        /// than a key. With that and the bend in the zone's own shape (Render) the arrows can be seen on a keyboard; a row
        /// was a third of a loop from the next one, and no key had to do with the one above it.
        /// </summary>
        static double Loops(double bands, int colors, ZoneInfo zone)
        {
            return zone != null && zone.Is2D ? EffectSupport.InRoom(bands, EffectSupport.CellsAcross(zone) / (1.2 * Math.Max(1, colors))) : bands;
        }

        /// <summary>One pass = one loop through the colors (one every three seconds × speed).</summary>
        public override double CycleSeconds(EffectParams p, ZoneInfo zone) { return 3.0 / p.Num("speed", 1.0); }

        /// <summary>
        /// The colors in turn, carried across the zone by the wave (the bend cannot be reproduced in-device). In Render
        /// a LED's color is Gradient(... - t): it runs BACKWARDS through the list, so the steps go from the last color to
        /// the first (as GradientScroll's). They went in list order: the device played the colors
        /// the other way round and the bands mirrored (measured: -120 deg/s of hue at a LED streamed, +125 in the device).
        /// A step cannot be shorter than it takes to reach its color from the one before (DeviceProgram.ReachTicks: two
        /// ticks between neighbours of the six default hues), so the six default colors loop in 1.92 s at the fastest: from
        /// a speed of about 1.6 the device stopped following (1.92 s where the stream loops in 1.5 s at speed 2, 0.6 s at
        /// speed 5; measured on the reference bar). Where the loop is too fast for every
        /// color, fewer of them play, spread evenly over the list with the first kept (EffectSupport.ThinLoop): the device
        /// keeps the stream's loop - the six hues at speed 2 as four (red, yellow, cyan, blue) in 1.44 s, at speed 5 as two
        /// (red, cyan) in 0.64 s.
        /// </summary>
        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            double speed = p.Num("speed", 1.0);
            List<int[]> list = p.Colors("colors", EffectSupport.RainbowSix), colors = EffectSupport.ThinLoop(3.0 / speed, EffectSupport.Take(list, DeviceProgram.MaxSteps));
            double bands = Loops(EffectSupport.Clamp(p.Num("bands", 2), 0.5, 6), list.Count, zone);   // by the whole list, as Render: fewer colors in a loop are no reason for more loops
            bool left = p.Enum("direction", "right", DirOptions) == "left";
            var prog = new DeviceProgram();
            var order = new List<int[]>(colors);
            order.Reverse();
            int[] units = EffectSupport.ShareLoop(3.0 / speed, order);   // the loop in whole ticks, shared out
            for (int k = 0; k < order.Count; k++) prog.Steps.Add(new ProgramStep(order[k][0], order[k][1], order[k][2], units[k]));
            EffectSupport.StartFromLastStep(prog);
            EffectSupport.WaveToward(prog.Wave, left ? -1 : 1, 0, bands);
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
                c.Bands = Loops(p.Num("bands", 2), c.Colors.Count, ctx.Zone);
                c.Bend = p.Num("bend", 1.0);
                c.Left = p.Enum("direction", "right", DirOptions) == "left";
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            LedPoint[] leds = ctx.Leds;
            byte[] rgb = ctx.Rgb;
            if (!object.ReferenceEquals(c.Leds, leds))
            {
                // phase = (distance along the motion + bend × distance from the middle row) × bands: rows away from
                // the middle see every color later, which bends the band into an arrowhead pointing along the motion.
                // both distances in the same units: at a bend of 1 a key row is one key behind the next
                c.Leds = leds;
                c.Base = new double[leds.Length];
                for (int i = 0; i < leds.Length; i++)
                {
                    double along = c.Left ? 1.0 - leds[i].X : leds[i].X;
                    c.Base[i] = (along + Math.Abs(leds[i].Y - 0.5) / EffectSupport.AspectX(ctx.Zone) * c.Bend) * c.Bands;
                }
            }
            double t = ctx.T * c.Speed / 3.0;
            for (int i = 0; i < leds.Length; i++) ColorMath.Gradient(c.Colors, c.Base[i] - t, rgb, i * 3);
        }
    }
}
