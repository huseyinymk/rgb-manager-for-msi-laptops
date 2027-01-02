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
    /// <summary>A looping gradient through the color list, projected along an angle and scrolled (a quarter of a loop a second at speed 1: a loop every 4 s).</summary>
    public class GradientScrollEffect : EffectBase, IHardwareApproximation
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Colors", new string[] { "#ff0080", "#0080ff" }, "Colors of the gradient; it loops back from the last color to the first.").InGroup("Colors"),
            EffectSupport.Speed(1.0, "Scroll speed: 1 = one full gradient loop every 4 seconds."),
            ParamSpec.Number("scale", "Scale", 1.0, 0.1, 5, 0.05, "×", "How many gradient loops fit across the device.").InGroup("Shape"),
            ParamSpec.Angle("angle", "Angle", 0, "Direction of the scroll (0 = left to right, 90 = top to bottom).").InGroup("Motion"),
            ParamSpec.Bool("reverse", "Reverse", false, "Scroll in the opposite direction.").InGroup("Motion")
        };

        class Cfg : EffectConfig { public List<int[]> Colors; public double Speed, Scale, Ca, Sa, Dir; }

        public override string Id { get { return "gradientScroll"; } }
        public override string Name { get { return "Gradient scroll"; } }
        public override string Description { get { return "A smooth multi-color gradient that flows across the device."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>
        /// The colors in the order a fixed LED meets them, with a wave block along the angle: backwards through the
        /// gradient as it scrolls forwards, forwards through it with Reverse (Render's shift then runs the other way).
        /// The steps were always backwards and Reverse flipped only the wave: the device played the
        /// list the wrong way round and mirrored (measured: +90 deg/s streamed, -70 in the device with hue-ordered colors).
        /// A step cannot be shorter than it takes to reach its color from the one before (DeviceProgram.ReachTicks: two
        /// ticks for a full swing), so a loop of n such colors takes 0.32 × n s at the fastest - the two default colors
        /// 0.64 s, below the stream's 0.8 s at the top speed, but six hues 1.92 s: from a speed of about 2.1 the device
        /// stopped following them (measured on the reference bar). Where the loop is
        /// too fast for every color, fewer of them play, spread evenly over the list with the first kept
        /// (EffectSupport.ThinLoop), as Chevron's.
        /// </summary>
        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            double period = 4.0 / p.Num("speed", 1.0);   // one full gradient loop
            double scale = Math.Max(0.1, p.Num("scale", 1.0));
            double ang = p.Num("angle", 0) * Math.PI / 180.0;
            bool reverse = p.Bool("reverse", false);
            List<int[]> colors = EffectSupport.ThinLoop(period, EffectSupport.Take(p.Colors("colors", new string[] { "#ff0080", "#0080ff" }), DeviceProgram.MaxSteps));
            var prog = new DeviceProgram();
            var order = new List<int[]>(colors);
            if (!reverse) order.Reverse();
            int[] units = EffectSupport.ShareLoop(period, order);   // the loop in whole ticks, shared out
            for (int k = 0; k < order.Count; k++) prog.Steps.Add(new ProgramStep(order[k][0], order[k][1], order[k][2], units[k]));
            EffectSupport.StartFromLastStep(prog);
            EffectSupport.WaveAlong(prog.Wave, Math.Cos(ang), Math.Sin(ang), reverse, scale);
            EffectSupport.FitProgram(prog);
            return prog;
        }

        /// <summary>One full gradient loop passing a LED.</summary>
        public override double CycleSeconds(EffectParams p, ZoneInfo zone) { return 4.0 / p.Num("speed", 1.0); }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                EffectParams p = ctx.Params;
                c.Colors = p.Colors("colors", new string[] { "#ff0080", "#0080ff" });
                c.Speed = p.Num("speed", 1.0);
                c.Scale = p.Num("scale", 1.0);
                double ang = p.Num("angle", 0) * Math.PI / 180.0;
                c.Ca = Math.Cos(ang); c.Sa = Math.Sin(ang);
                c.Dir = p.Bool("reverse", false) ? -1.0 : 1.0;
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            LedPoint[] leds = SceneKit.SceneLeds(ctx);   // a strip's LEDs by their place along it, as the scene effects read them: an upright strip showed one color, a ring two mirrored halves
            byte[] rgb = ctx.Rgb;
            double shift = ctx.T * c.Speed * 0.25 * c.Dir;
            for (int i = 0; i < leds.Length; i++)
            {
                double proj = leds[i].X * c.Ca + leds[i].Y * c.Sa;
                ColorMath.Gradient(c.Colors, proj * c.Scale - shift, rgb, i * 3);
            }
        }
    }
}
