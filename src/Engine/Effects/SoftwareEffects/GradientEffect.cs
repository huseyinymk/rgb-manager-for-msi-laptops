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
    /// A still run of colors over the LEDs of the layer, from the first of them to the last in the direction
    /// chosen: the selected keys' own, or the zone's. Static (EffectCaps.Static): a device that keeps colors keeps it. It
    /// was a button of the per-LED colors layer ("Gradient..."), which wrote a color into every LED's entry of its map.
    /// </summary>
    public class GradientEffect : EffectBase
    {
        static readonly string[] Directions = { "right", "down", "center", "diagonal" };
        static readonly string[] DirectionLabels = { "Left → right", "Top → bottom", "From the center", "Diagonal" };
        static readonly string[] Palette = { "#ff0000", "#0000ff" };

        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Colors", Palette, "The colors from one end of the gradient to the other.").InGroup("Colors"),
            ParamSpec.Enum("direction", "Direction", "right", Directions, DirectionLabels, "Which way the colors run.").InGroup("Shape").OnRow()
        };

        class Cfg : EffectConfig { public List<int[]> Colors; public int Direction; public LedPoint[] Leds; public int[] Mask; public double[] At; }

        public override string Id { get { return "gradient"; } }
        public override string Name { get { return "Gradient"; } }
        public override string Category { get { return "Static"; } }
        public override string Description { get { return "A still run of colors over the LEDs."; } }
        public override EffectCaps Caps { get { return EffectCaps.Software | EffectCaps.Static; } }
        public override ParamSpec[] Params { get { return _params; } }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", Palette), ParamSpec.MaxColors);
                c.Direction = Math.Max(0, Array.IndexOf(Directions, p.Enum("direction", "right", Directions)));
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            LedPoint[] leds = SceneKit.SceneLeds(ctx);
            if (!ReferenceEquals(c.Leds, leds) || !ReferenceEquals(c.Mask, ctx.Mask)) Place(c, ctx, leds);
            for (int i = 0; i < leds.Length; i++) ColorMath.GradientClamped(c.Colors, c.At[i], ctx.Rgb, i * 3);
        }

        /// <summary>How far along the gradient each LED lies, 0..1: 0 the first LED of the layer in the direction, 1 its last one.</summary>
        static void Place(Cfg c, RenderContext ctx, LedPoint[] leds)
        {
            c.Leds = leds; c.Mask = ctx.Mask; c.At = new double[leds.Length];
            double aspect = EffectSupport.AspectX(ctx.Zone), min = double.MaxValue, max = double.MinValue;
            for (int i = 0; i < leds.Length; i++)
            {
                double x = leds[i].X, y = leds[i].PY, v = x;
                if (c.Direction == 1) v = y;
                else if (c.Direction == 2) v = Math.Sqrt((x - 0.5) * aspect * (x - 0.5) * aspect + (y - 0.5) * (y - 0.5));   // round on the zone
                else if (c.Direction == 3) v = x + y * 0.5;
                c.At[i] = v;
                if (c.Mask != null && Array.IndexOf(c.Mask, i) < 0) continue;
                min = Math.Min(min, v); max = Math.Max(max, v);
            }
            double span = max - min;
            for (int i = 0; i < leds.Length; i++) c.At[i] = span > 1e-6 ? ColorMath.Clamp01((c.At[i] - min) / span) : 0;
        }
    }
}
