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
    /// <summary>The hue circle projected along an angle and scrolled over time (90 degrees of hue a second at speed 1).</summary>
    public class RainbowWaveEffect : EffectBase, IHardwareApproximation
    {
        static readonly ParamSpec[] _params =
        {
            EffectSupport.Speed(1.0, "Scroll speed: 1 = all the colors have come by once in 4 seconds."),
            ParamSpec.Number("scale", "Scale", 1.0, 0.1, 5, 0.05, "×", "How many times the colors fit across the device (1 = once).").InGroup("Shape"),
            ParamSpec.Angle("angle", "Angle", 0, "Direction of the wave (0 = left to right, 90 = top to bottom).").InGroup("Motion"),
            ParamSpec.Colors("colors", "Colors", EffectSupport.RainbowSix, "The wave runs through these colors.").InGroup("Colors"),
            ParamSpec.Number("saturation", "Saturation", 1.0, 0, 1, 0.01, "", "Color saturation (0 = white, 1 = pure colors).").InGroup("Colors"),
            ParamSpec.Bool("reverse", "Reverse", false, "Scroll in the opposite direction.").InGroup("Motion")
        };

        class Cfg : EffectConfig { public List<int[]> Colors; public double Speed, Scale, Ca, Sa, Dir; }

        public override string Id { get { return "rainbowWave"; } }
        public override string Name { get { return "Rainbow wave"; } }
        public override string Description { get { return "A rainbow, or colors of your own, that flows across the device."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>
        /// The hue circle (twelve hues, fewer at speeds the device's ticks cannot follow: EffectSupport.AddColorLoop), wave
        /// block along the angle so the device shows "scale" rainbows.
        /// </summary>
        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            double period = 4.0 / p.Num("speed", 1.0);   // one full hue circle
            double scale = Math.Max(0.1, p.Num("scale", 1.0));
            double ang = p.Num("angle", 0) * Math.PI / 180.0;
            double sat = EffectSupport.Clamp(p.Num("saturation", 1.0), 0, 1);
            bool reverse = p.Bool("reverse", false);
            var prog = new DeviceProgram();
            // at a fixed LED the hue DEcreases over time (the pattern moves towards +direction), and INcreases with Reverse
            // (Render negates its shift). The falling order was used with Reverse too: the device
            // then stepped through the hues backwards, the rainbow mirrored (red, magenta, blue instead of red, yellow, green)
            EffectSupport.AddColorLoop(prog, period, p.Colors("colors", EffectSupport.RainbowSix), sat, reverse);
            EffectSupport.StartFromLastStep(prog);
            EffectSupport.WaveAlong(prog.Wave, Math.Cos(ang), Math.Sin(ang), reverse, scale);
            EffectSupport.FitProgram(prog);
            return prog;
        }

        /// <summary>One full hue circle passing a LED.</summary>
        public override double CycleSeconds(EffectParams p, ZoneInfo zone) { return 4.0 / p.Num("speed", 1.0); }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                EffectParams p = ctx.Params;
                c.Speed = p.Num("speed", 1.0);
                c.Scale = p.Num("scale", 1.0);
                double ang = p.Num("angle", 0) * Math.PI / 180.0;
                c.Ca = Math.Cos(ang); c.Sa = Math.Sin(ang);
                c.Colors = EffectSupport.Take(p.Colors("colors", EffectSupport.RainbowSix), ParamSpec.MaxColors);
                c.Colors = EffectSupport.Pale(c.Colors, EffectSupport.Clamp(p.Num("saturation", 1.0), 0, 1));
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
                ColorMath.Gradient(c.Colors, EffectSupport.Wrap01(proj * c.Scale - shift), rgb, i * 3);
            }
        }
    }
}
