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
    /// Classic demoscene plasma: several 2-D sine fields are summed and mapped to the hue circle, giving smooth
    /// shifting blobs of color with no visible direction. Approximated in-device as a hue color cycle.
    /// </summary>
    public class PlasmaEffect : EffectBase, IHardwareApproximation
    {
        static readonly ParamSpec[] _params =
        {
            EffectSupport.Speed(1.0, "How fast the plasma boils."),
            ParamSpec.Number("scale", "Scale", 1.0, 0.3, 4, 0.05, "×", "Size of the color blobs (larger scale = smaller blobs).").InGroup("Shape"),
            ParamSpec.Colors("colors", "Colors", EffectSupport.RainbowSix, "The plasma runs through these colors.").InGroup("Colors"),
            ParamSpec.Number("saturation", "Saturation", 1.0, 0, 1, 0.01, "", "0 = white, 1 = vivid colors.").InGroup("Colors"),
            ParamSpec.Number("hueSpread", "Color spread", 1.0, 0.1, 3, 0.05, "×", "How many of the colors the plasma shows at once.").InGroup("Colors")
        };

        class Cfg : EffectConfig { public List<int[]> Colors; public double Speed, Scale, Spread; }

        public override string Id { get { return "plasma"; } }
        public override string Name { get { return "Plasma"; } }
        public override string Description { get { return "Smooth psychedelic blobs of color drift and merge across the device."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>
        /// In-device stand-in: the hue circle, rising, once in 8 s at speed 1. Through
        /// EffectSupport.AddColorLoop, as the other hue loops: twelve hues where the loop has the ticks for them, fewer where
        /// it is faster, the loop counted in whole ticks and shared out. Twelve hues, each rounded to whole ticks on its
        /// own, played 7.68 s at speed 1 for 8, 3.84 s at speed 2.5 for 3.2, and 1.92 s from a speed of about 2.8 on (2.67 s
        /// asked at speed 3, 1.6 s at speed 5 - where four hues play now).
        /// </summary>
        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            double speed = p.Num("speed", 1.0);
            double sat = EffectSupport.Clamp(p.Num("saturation", 1.0), 0, 1);
            var prog = new DeviceProgram();
            EffectSupport.AddColorLoop(prog, 8.0 / speed, p.Colors("colors", EffectSupport.RainbowSix), sat, true);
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
                c.Speed = p.Num("speed", 1.0);
                c.Scale = Math.Max(0.3, p.Num("scale", 1.0));
                c.Colors = EffectSupport.Take(p.Colors("colors", EffectSupport.RainbowSix), ParamSpec.MaxColors);
                c.Colors = EffectSupport.Pale(c.Colors, EffectSupport.Clamp(p.Num("saturation", 1.0), 0, 1));
                c.Spread = Math.Max(0.1, p.Num("hueSpread", 1.0));
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            LedPoint[] leds = ctx.Leds;
            byte[] rgb = ctx.Rgb;
            double t = ctx.T * c.Speed;
            double s = c.Scale * Math.PI * 2;
            for (int i = 0; i < leds.Length; i++)
            {
                double x = leds[i].X, y = leds[i].Y;
                double v = Math.Sin(x * s * 1.5 + t)
                         + Math.Sin((y * s * 1.2) + t * 1.1)
                         + Math.Sin((x + y) * s * 0.9 + t * 0.7)
                         + Math.Sin(Math.Sqrt((x - 0.5) * (x - 0.5) + (y - 0.5) * (y - 0.5)) * s * 2.0 - t * 1.3);
                ColorMath.Gradient(c.Colors, EffectSupport.Wrap01(v / 8.0 * c.Spread + t / 18.0), rgb, i * 3);
            }
        }
    }
}
