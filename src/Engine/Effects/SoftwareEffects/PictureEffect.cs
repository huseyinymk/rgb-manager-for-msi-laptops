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
using System.Globalization;
using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// A still picture on the LEDs: each has the color the picture file has at its place (ImageSampler; the page's "Picture to
    /// keys..." makes the layer). Params: map = { "1e": "#ff0000", ... } (LED id in hex, two digits or more - the page writes
    /// id.ToString("x2"); "0x" in front is read too → color), bg = color of every LED that is not in the map.
    /// It was "Per-LED colors", a layer to paint by hand as well: keys selected and the paint
    /// color given to them. A Static color added to the selected keys does the same, with a layer for each color, and the
    /// device keeps the stack of them as one still picture just as it kept this one. A saved layer of the old kind becomes
    /// those layers (AppStore.SplitPaint), one of many colors a picture.
    /// </summary>
    public class PictureEffect : EffectBase
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.KeyMap("map", "LED colors", "Color of each LED (LED id in hex → #rrggbb): the picture's at its place.").InGroup("Colors"),
            EffectSupport.Background("#000000", "Color of every LED the picture has no color for.")
        };

        class Cfg : EffectConfig
        {
            public int[] Bg;
            public Dictionary<int, int[]> Map = new Dictionary<int, int[]>();
        }

        public override string Id { get { return "picture"; } }
        public override string Name { get { return "Picture"; } }
        public override string Category { get { return "Static"; } }
        public override string Description { get { return "A picture on the LEDs."; } }
        public override EffectCaps Caps { get { return EffectCaps.Software | EffectCaps.Static; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>Parses a "map" dictionary (idHex → #rrggbb) into LED id → color. Bad entries are skipped.</summary>
        public static Dictionary<int, int[]> ParseMap(Dictionary<string, object> map, Dictionary<int, int[]> into)
        {
            if (into == null) into = new Dictionary<int, int[]>();
            if (map == null) return into;
            foreach (KeyValuePair<string, object> kv in map)
            {
                try
                {
                    string key = kv.Key.Trim();
                    if (key.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) key = key.Substring(2);
                    // hexadecimal digits only: HexNumber let white space through ("0x 1a")
                    int id = int.Parse(key, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
                    int[] c = EffectParams.ParseHex(kv.Value as string);
                    if (c != null) into[id] = c;
                }
                catch { }
            }
            return into;
        }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                c.Bg = ctx.Params.Color("bg", "#000000");
                ParseMap(ctx.Params.Map("map"), c.Map);
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            LedPoint[] leds = ctx.Leds;
            byte[] rgb = ctx.Rgb;
            for (int i = 0; i < leds.Length; i++)
            {
                int[] col;
                if (!c.Map.TryGetValue(leds[i].Id, out col)) col = c.Bg;
                ColorMath.Set(rgb, i * 3, col, 1.0);
            }
        }
    }
}
