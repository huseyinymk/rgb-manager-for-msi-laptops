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
    /// A color wheel spinning around a centre point: the hue depends on the angle to the centre, so the whole
    /// zone looks like a rotating pinwheel. "Arms" repeats the palette around the circle. Approximated in-device
    /// as a hue cycle travelling as a wave (a single point has no angle).
    /// </summary>
    public class PinwheelEffect : EffectBase, IHardwareApproximation
    {
        static readonly ParamSpec[] _params =
        {
            EffectSupport.Speed(1.0, "Rotation speed: 1 = one turn every 4 seconds."),
            ParamSpec.Number("arms", "Arms", 3, 1, 12, 1, "", "How many times the colors repeat around the circle.").InGroup("Shape").OnRow(),
            ParamSpec.Colors("colors", "Colors", EffectSupport.RainbowSix, "The wheel's colors around the circle.").InGroup("Colors"),
            ParamSpec.Number("saturation", "Saturation", 1.0, 0, 1, 0.01, "", "0 = white, 1 = vivid colors.").InGroup("Colors"),
            ParamSpec.Number("centerX", "Center X", 0.5, 0, 1, 0.01, "", "Horizontal center of the wheel.").InGroup("Shape"),
            ParamSpec.Number("centerY", "Center Y", 0.5, 0, 1, 0.01, "", "Vertical center of the wheel.").InGroup("Shape"),
            ParamSpec.Bool("reverse", "Reverse", false, "Spin the other way.").InGroup("Motion")
        };

        class Cfg : EffectConfig { public List<int[]> Colors; public double Speed, Arms, Cx, Cy, Dir, Widen; }

        public override string Id { get { return "pinwheel"; } }
        public override string Name { get { return "Pinwheel"; } }
        public override string Description { get { return "A wheel of rainbow colors, or of your own, spins around the center of the device."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>One pass = the colors have gone round once and the picture is the first one again (90°/s × speed).</summary>
        public override double CycleSeconds(EffectParams p, ZoneInfo zone) { return 4.0 / p.Num("speed", 1.0); }

        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            double speed = p.Num("speed", 1.0);
            double sat = EffectSupport.Clamp(p.Num("saturation", 1.0), 0, 1);
            bool reverse = p.Bool("reverse", false);
            var prog = new DeviceProgram();
            // The hue at a LED as in Render: it RISES as the wheel spins (spin = +90 deg/s × speed) and
            // falls with Reverse. The two orders were the other way round, so the device's colors cycled against the
            // stream's (measured at one LED: +90 deg/s streamed, -94 in the device). Reverse is the spin played backwards
            // in time, so the diagonal wave that stands in for the turning runs the other way as well. Twelve
            // hues, fewer where the device's ticks cannot follow the speed (EffectSupport.AddColorLoop).
            EffectSupport.AddColorLoop(prog, 4.0 / speed, p.Colors("colors", EffectSupport.RainbowSix), sat, !reverse);
            EffectSupport.StartFromLastStep(prog);
            EffectSupport.WaveToward(prog.Wave, reverse ? -1 : 1, reverse ? -1 : 1, Math.Max(1, p.Num("arms", 3)));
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
                c.Speed = p.Num("speed", 1.0);
                c.Arms = Math.Max(1, p.Num("arms", 3));
                c.Colors = EffectSupport.Take(p.Colors("colors", EffectSupport.RainbowSix), ParamSpec.MaxColors);
                c.Colors = EffectSupport.Pale(c.Colors, EffectSupport.Clamp(p.Num("saturation", 1.0), 0, 1));
                c.Cx = EffectSupport.Clamp(p.Num("centerX", 0.5), 0, 1);
                c.Cy = EffectSupport.Clamp(p.Num("centerY", 0.5), 0, 1);
                c.Dir = p.Bool("reverse", false) ? -1 : 1;
                // x is widened a little so the wheel looks round: by 1.8, tuned on the reference keyboard
                // (EffectSupport.TunedAspect: 2.94 times as wide as it is tall as its package then measured it, 3.01 since
                // its places follow the real keyboard, the anchor followed; the full aspect would be exactly
                // round, 1.8 is the value chosen by eye). It was 1.8 on every zone - on a square grid the arms bunched
                // towards the top and the bottom. It scales with the zone's shape now (EffectSupport.ShapeScale): that
                // keyboard keeps its 1.8 exactly, a strip or a single light too - their LEDs lie on one line, and their
                // aspect says nothing about a shape. (the reason given was "any widening gives the same
                // angles" there - true only with the centre on that line; "centerY" can move it off, and then the widening
                // does change the angles, so today's 1.8 stays.)
                c.Widen = 1.8 * EffectSupport.ShapeScale(ctx.Zone);
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            LedPoint[] leds = ctx.Leds;
            byte[] rgb = ctx.Rgb;
            double spin = ctx.T * c.Speed * 0.25 * c.Dir;   // all the colors once in 4 s at speed 1
            for (int i = 0; i < leds.Length; i++)
            {
                // widen x a little so the wheel looks round on a wide zone (see Widen)
                double dx = (leds[i].X - c.Cx) * c.Widen;
                double dy = leds[i].Y - c.Cy;
                double turn = Math.Atan2(dy, dx) / (2 * Math.PI);   // -0.5 .. 0.5 of a circle
                ColorMath.Gradient(c.Colors, EffectSupport.Wrap01(turn * c.Arms + spin), rgb, i * 3);
            }
        }
    }
}
