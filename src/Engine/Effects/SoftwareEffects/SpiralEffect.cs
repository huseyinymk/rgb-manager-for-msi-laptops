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
    /// Spiral: curved arms wind out from a centre and turn, so the colors appear to be pulled outwards (or sucked
    /// inwards) along the curve. The color of a LED comes from angle minus twist × radius, which is what bends the
    /// arms — Pinwheel uses angle alone and therefore draws straight sectors, and Radar draws one beam.
    /// </summary>
    public class SpiralEffect : EffectBase, IHardwareApproximation
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Colors", EffectSupport.RainbowSix, "The arms run through these colors.").InGroup("Colors"),
            EffectSupport.Speed(1.0, "How fast the spiral turns."),
            ParamSpec.Number("arms", "Arms", 3, 1, 12, 1, "", "How many arms wind out of the center.").InGroup("Shape").OnRow(),
            ParamSpec.Number("twist", "Twist", 2.5, -8, 8, 0.1, "", "How tightly the arms are wound (negative winds them the other way).").InGroup("Shape").OnRow(),
            ParamSpec.Number("centerX", "Center X", 0.5, 0, 1, 0.01, "", "Where the spiral is centered.").InGroup("Shape"),
            ParamSpec.Number("centerY", "Center Y", 0.5, 0, 1, 0.01, "", "Where the spiral is centered.").InGroup("Shape"),
            ParamSpec.Bool("reverse", "Reverse", false, "Turn the other way.").InGroup("Motion")
        };

        class Cfg : EffectConfig
        {
            public List<int[]> Colors; public double Speed, Twist, Cx, Cy, Dir, Aspect; public int Arms;
        }

        public override string Id { get { return "spiral"; } }
        public override string Name { get { return "Spiral"; } }
        public override string Description { get { return "Curved arms wind out of the center and turn."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>
        /// Color loops over one height of the zone, along the radius: as "Twist" asks, and no more than give every
        /// color two keys. On a keyboard the arms were wound so tightly that each key showed another color.
        /// </summary>
        static double Windings(double twist, int colors, ZoneInfo zone)
        {
            return zone != null && zone.Is2D ? EffectSupport.InRoom(twist, EffectSupport.CellsDown(zone) / (2.0 * Math.Max(1, colors))) : twist;
        }

        /// <summary>
        /// The arms: as asked, and no more than leave every color about a key on a circle halfway out to the
        /// sides. (Once it was measured on the circle that fills the zone's height: with the six default colors every number of
        /// arms was one arm there.)
        /// </summary>
        static int ArmsIn(int arms, int colors, ZoneInfo zone)
        {
            return zone != null && zone.Is2D ? Math.Max(1, (int)Math.Round(EffectSupport.InRoom(arms, EffectSupport.CellsAcross(zone) * 0.5 * Math.PI / (1.2 * Math.Max(1, colors))))) : arms;
        }

        /// <summary>One pass = the arms have turned by one color loop and the picture is the first one again (a quarter loop per second × speed).</summary>
        public override double CycleSeconds(EffectParams p, ZoneInfo zone) { return 4.0 / p.Num("speed", 1.0); }

        /// <summary>
        /// In-device version: the colors cycling while rings travel to or from the spiral's centre (Center X /
        /// Center Y). The device has no angle, so the arms become rings; what it can match is how the colors run at
        /// a LED and which way the rings travel. In Render a LED's color is Gradient(... - turn): it runs BACKWARDS
        /// through the list as time goes on, and "reverse" (Dir) plays the very same picture backwards in time. A step
        /// cannot be shorter than it takes to reach its color from the one before (DeviceProgram.ReachTicks: two ticks
        /// between neighbours of the six default hues), so the six default colors loop in 1.92 s at the fastest: from a speed
        /// of about 2.1 the device stopped following (the stream loops in 0.8 s at speed 5; measured on the reference
        /// bar). Where the loop is too fast for every color, fewer of them play, spread
        /// evenly over the list with the first kept (EffectSupport.ThinLoop), as Chevron's.
        /// </summary>
        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            double speed = p.Num("speed", 1.0);
            List<int[]> list = p.Colors("colors", EffectSupport.RainbowSix), colors = EffectSupport.ThinLoop(4.0 / speed, EffectSupport.Take(list, DeviceProgram.MaxSteps));
            double twist = Windings(p.Num("twist", 2.5), list.Count, zone);   // by the whole list, as Render: fewer colors in a loop are no reason to wind it tighter
            bool reverse = p.Bool("reverse", false);
            // A LED runs through the list once per 4 / speed s, whatever the arms (Render's turn and
            // CycleSeconds): the colors share that loop. Each took 2.4 / speed / arms / colors, so the device cycled about
            // four times as fast as the stream at the default three arms (a loop of 0.96 s against 4 s).
            var prog = new DeviceProgram();
            // the color order at a LED as in Render: backwards through the list, forwards when reversed.
            // The steps ran forwards always, so the device cycled the other way round the colors than the stream (and
            // its rings lay in the opposite order), and "Reverse" did not reach the device at all.
            var order = new List<int[]>(colors);
            if (!reverse) order.Reverse();
            int[] units = EffectSupport.ShareLoop(4.0 / speed, order);
            for (int k = 0; k < order.Count; k++) prog.Steps.Add(new ProgramStep(order[k][0], order[k][1], order[k][2], units[k]));
            EffectSupport.StartFromLastStep(prog);
            prog.Wave.Enabled = true;
            // which way the rings travel: in Render a positive twist draws the arms in towards the centre as they turn, a
            // negative twist the other way; "reverse" turns the other way, so the rings travel the other way too
            prog.Wave.Outward = (twist < 0) != reverse;
            prog.Wave.AxisX = true; prog.Wave.AxisY = true;
            prog.Wave.OriginX = EffectSupport.Clamp(p.Num("centerX", 0.5), 0, 1);
            prog.Wave.OriginY = EffectSupport.Clamp(p.Num("centerY", 0.5), 0, 1);
            // at least half a color loop across the zone, also for a twist near 0: the stream then still shows every
            // color at once round the arms (the angle term), which the device - rings only - can show only along the
            // radius; with no floor it would light every LED in one color, a plain color cycle
            prog.Wave.Repeats = Math.Max(0.5, Math.Abs(twist));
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
                c.Colors = EffectSupport.Take(p.Colors("colors", EffectSupport.RainbowSix), ParamSpec.MaxColors);
                c.Speed = p.Num("speed", 1.0);
                c.Arms = ArmsIn(p.Int("arms", 3), c.Colors.Count, ctx.Zone);
                c.Twist = Windings(p.Num("twist", 2.5), c.Colors.Count, ctx.Zone);
                c.Cx = EffectSupport.Clamp(p.Num("centerX", 0.5), 0, 1);
                c.Cy = EffectSupport.Clamp(p.Num("centerY", 0.5), 0, 1);
                c.Dir = p.Bool("reverse", false) ? -1 : 1;
                c.Aspect = EffectSupport.AspectX(ctx.Zone);
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            LedPoint[] leds = ctx.Leds;
            byte[] rgb = ctx.Rgb;
            double turn = ctx.T * c.Speed * 0.25 * c.Dir;
            double inv2pi = 1.0 / (2 * Math.PI);
            for (int i = 0; i < leds.Length; i++)
            {
                // the x distance is widened by the zone's aspect so the spiral is round on a wide zone (a keyboard) instead of a flat ellipse
                double dx = (leds[i].X - c.Cx) * c.Aspect;
                double dy = leds[i].Y - c.Cy;
                double ang = Math.Atan2(dy, dx) * inv2pi;          // -0.5 .. 0.5 turns
                double rad = Math.Sqrt(dx * dx + dy * dy);
                double u = ang * c.Arms - rad * c.Twist - turn;    // the radius term is what bends the arms
                u -= Math.Floor(u);
                ColorMath.Gradient(c.Colors, u, rgb, i * 3);
            }
        }
    }
}
