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

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// Daylight: one color of white that follows the real time of day — warm and dim at night, warm white in the
    /// morning, clean white through the day, amber in the evening — like a screen-warming tool for the lights. A
    /// STATIC effect (a color table where a zone plays from its device's memory) that the loop re-evaluates once a
    /// minute; the table changes only as the color drifts, a handful of memory writes per day. Distinct from Sunrise,
    /// which is an animation of a day in a loop: this one shows the actual clock.
    /// </summary>
    public class DaylightEffect : EffectBase, IDynamicStatic, IFrameRateHint
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Color("night", "Night", "#ff5a14", "Color in the middle of the night.").InGroup("Colors"),
            ParamSpec.Color("morning", "Morning", "#ffb070", "Color around sunrise.").InGroup("Colors"),
            ParamSpec.Color("day", "Day", "#ffffff", "Color through the day.").InGroup("Colors"),
            ParamSpec.Color("evening", "Evening", "#ffa040", "Color around sunset.").InGroup("Colors"),
            ParamSpec.Number("sunrise", "Sunrise", 7, 4, 10, 0.5, "h", "Hour of the day the morning color is reached.").InGroup("Motion"),
            ParamSpec.Number("sunset", "Sunset", 19.5, 15, 22, 0.5, "h", "Hour of the day the evening color is reached.").InGroup("Motion"),
            ParamSpec.Number("nightLevel", "Night brightness", 25, 5, 100, 1, "%", "How bright the night color is compared with the day.").InGroup("Colors"),
            ParamSpec.Number("previewHour", "Preview hour", -1, -1, 24, 0.5, "h", "-1 = the real clock; any other value shows that hour.").InGroup("Fine tuning")
        };

        class Cfg : EffectConfig
        {
            public int[] Night, Morning, Day, Evening; public double Sunrise, Sunset, NightLevel, Preview;
            public double CacheHour = double.NaN; public byte CacheR, CacheG, CacheB;   // the color of CacheHour: it changes once a minute, the frames come sixty times a second
        }

        public override string Id { get { return "daylight"; } }
        public override string Name { get { return "Daylight"; } }
        public override string Category { get { return "System"; } }
        public override string Description { get { return "A white that follows the clock: warm and dim at night, clean white by day, amber in the evening."; } }
        public override EffectCaps Caps { get { return EffectCaps.Software | EffectCaps.Static; } }
        public override ParamSpec[] Params { get { return _params; } }
        public double RefreshSeconds { get { return 60; } }
        public double MaxFps { get { return 0.5; } }

        /// <summary>The color and level for an hour of the day (0..24): straight lines between six key moments, wrapping at midnight.</summary>
        static void ColorAt(Cfg c, double hour, out double r, out double g, out double b)
        {
            double sr = c.Sunrise, ss = c.Sunset;
            if (ss < sr + 3) ss = sr + 3;
            double nl = c.NightLevel;
            // key moments: (hour, color, level), folded into 0..24 and sorted so the wrap at midnight is just another gap
            double[] hs = { sr - 1.5, sr, sr + 2.5, ss - 2, ss, ss + 2.5 };
            int[][] cs = { c.Night, c.Morning, c.Day, c.Day, c.Evening, c.Night };
            double[] ls = { nl, 1, 1, 1, 1, nl };
            int count = hs.Length;
            for (int i = 0; i < count; i++) hs[i] -= Math.Floor(hs[i] / 24) * 24;
            for (int i = 1; i < count; i++)
            {
                double h = hs[i]; int[] cc = cs[i]; double lv = ls[i];
                int j = i - 1;
                while (j >= 0 && hs[j] > h) { hs[j + 1] = hs[j]; cs[j + 1] = cs[j]; ls[j + 1] = ls[j]; j--; }
                hs[j + 1] = h; cs[j + 1] = cc; ls[j + 1] = lv;
            }
            hour -= Math.Floor(hour / 24) * 24;
            int i0 = count - 1;
            for (int i = 0; i < count; i++) if (hs[i] <= hour) i0 = i;
            int i1 = (i0 + 1) % count;
            double h0 = hs[i0], h1 = hs[i1];
            double span = h1 - h0; if (span <= 0) span += 24;
            double pos = hour - h0; if (pos < 0) pos += 24;
            double f = span <= 0 ? 0 : ColorMath.Clamp01(pos / span);
            double l = ls[i0] + (ls[i1] - ls[i0]) * f;
            r = (cs[i0][0] + (cs[i1][0] - cs[i0][0]) * f) * l;
            g = (cs[i0][1] + (cs[i1][1] - cs[i0][1]) * f) * l;
            b = (cs[i0][2] + (cs[i1][2] - cs[i0][2]) * f) * l;
        }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                EffectParams p = ctx.Params;
                c.Night = p.Color("night", "#ff5a14");
                c.Morning = p.Color("morning", "#ffb070");
                c.Day = p.Color("day", "#ffffff");
                c.Evening = p.Color("evening", "#ffa040");
                c.Sunrise = p.Num("sunrise", 7);
                c.Sunset = p.Num("sunset", 19.5);
                c.NightLevel = p.Num("nightLevel", 25) / 100.0;
                c.Preview = p.Num("previewHour", -1);
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            double hour;
            if (c.Preview >= 0) hour = c.Preview;
            else { DateTime now = DateTime.Now; hour = now.Hour + now.Minute / 60.0; }
            if (hour != c.CacheHour)
            {
                // worked out once per minute (ColorAt sorts small arrays): next to a fast layer this effect renders at the full frame rate
                double r, g, b;
                ColorAt(c, hour, out r, out g, out b);
                c.CacheR = (byte)EffectSupport.Clamp(Math.Round(r), 0, 255); c.CacheG = (byte)EffectSupport.Clamp(Math.Round(g), 0, 255); c.CacheB = (byte)EffectSupport.Clamp(Math.Round(b), 0, 255);
                c.CacheHour = hour;
            }
            byte br = c.CacheR, bg = c.CacheG, bb = c.CacheB;
            byte[] rgb = ctx.Rgb;
            for (int i = 0; i < ctx.Leds.Length; i++) { int o = i * 3; rgb[o] = br; rgb[o + 1] = bg; rgb[o + 2] = bb; }
        }
    }
}
