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
using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// Sunrise: a full day in a loop. The sky runs night → dawn → day → dusk → night as a vertical gradient, while
    /// a warm disc climbs from the left horizon, crosses the top and sets on the right. What makes it: two things
    /// move at once — the sky's color over the day and the sun across the zone — and the sun tints the sky around it
    /// as it goes.
    /// </summary>
    public class SunriseEffect : EffectBase, IHardwareApproximation
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Color("night", "Night", "#050a20", "Sky color in the middle of the night.").InGroup("Colors"),
            ParamSpec.Color("dawn", "Dawn", "#ff5a1e", "Sky color at sunrise and sunset.").InGroup("Colors"),
            ParamSpec.Color("day", "Day", "#3ca0ff", "Sky color at noon.").InGroup("Colors"),
            // not "Sun": that is the schedule's Sunday too, one key in the language pack ("Paz"). The
            // same in Synthwave and Orbits
            ParamSpec.Color("sun", "Sun color", "#fff0a0", "Color of the disc itself.").InGroup("Colors"),
            EffectSupport.Speed(1.0, "How fast the day runs."),
            ParamSpec.Number("dayLength", "Day length", 24, 4, 300, 1, "s", "Seconds for one full night-to-night cycle.").InGroup("Motion"),
            ParamSpec.Number("size", "Sun size", 0.3, 0.06, 0.9, 0.01, "", "Radius of the disc.").InGroup("Shape"),
            // The horizon starts at 0.1, not 0: the sun climbs from the horizon to a fixed height of 0.08
            // (Render, 0 = top edge), so a horizon under 0.08 - nearer the top than the sun's highest point - made it
            // sink as it rose, and one at 0.08 kept it still. From 0.1 it always rises; horizons that already let it
            // rise keep their look (a horizon near the top edge gives a short climb, as it did).
            ParamSpec.Number("horizon", "Horizon", 0.85, 0.1, 1, 0.01, "", "Height of the horizon (1 = bottom edge).").InGroup("Fine tuning")
        };

        class Cfg : EffectConfig
        {
            public int[] Night, Dawn, Day, Sun; public double Speed, Length, Size, Horizon, Aspect;
        }

        public override string Id { get { return "sunrise"; } }
        public override string Name { get { return "Sunrise"; } }
        public override string Description { get { return "A day in a loop: the sky turns while the sun rises, crosses and sets."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>One pass = one day.</summary>
        public override double CycleSeconds(EffectParams p, ZoneInfo zone) { return p.Num("dayLength", 24) / p.Num("speed", 1.0); }

        /// <summary>
        /// In-device version: the sky colors in sequence, with a bright noon and a long night. The day
        /// is counted in ticks and shared out (EffectSupport.FitLoop): each part rounded on its own, the shortest day (4 s)
        /// played in 4.48 s.
        /// </summary>
        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            int[] night = p.Color("night", "#050a20"), dawn = p.Color("dawn", "#ff5a1e");
            int[] day = p.Color("day", "#3ca0ff"), sun = p.Color("sun", "#fff0a0");
            double speed = p.Num("speed", 1.0);
            double len = Math.Max(4, p.Num("dayLength", 24)) / speed;
            var prog = new DeviceProgram();
            var colors = new[] { night, dawn, sun, day, sun, dawn, night };
            double[] shares = { 0.28, 0.10, 0.06, 0.18, 0.06, 0.10, 0.22 };
            var asked = new double[shares.Length];
            for (int i = 0; i < shares.Length; i++) asked[i] = len * shares[i];
            int[] units = EffectSupport.FitLoop(len, colors, asked);
            for (int i = 0; i < colors.Length; i++) prog.Steps.Add(new ProgramStep(colors[i][0], colors[i][1], colors[i][2], units[i]));
            EffectSupport.StartFromLastStep(prog);
            EffectSupport.WaveToward(prog.Wave, 1, 0, 0.5);       // the sun travels across the zone once a day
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
                c.Night = p.Color("night", "#050a20");
                c.Dawn = p.Color("dawn", "#ff5a1e");
                c.Day = p.Color("day", "#3ca0ff");
                c.Sun = p.Color("sun", "#fff0a0");
                c.Speed = p.Num("speed", 1.0);
                c.Length = p.Num("dayLength", 24);
                c.Size = p.Num("size", 0.3);
                c.Horizon = EffectSupport.Clamp(p.Num("horizon", 0.85), 0.1, 1);   // the spec's range (see there): the sun rises
                c.Aspect = EffectSupport.AspectX(ctx.Zone);
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            double ph = (ctx.T * c.Speed / c.Length) % 1.0;   // never below 0: the layer clock starts at 0, the speed and the day's length are above 0 (their ranges)
            // elevation: -1 at midnight, +1 at noon; the sun is above the horizon while it is positive
            double elev = -Math.Cos(ph * 2 * Math.PI);
            double sunX = ph;                                     // left horizon at midnight, right horizon at the next
            double sunY = c.Horizon - (c.Horizon - 0.08) * Math.Max(0, elev);
            // sky mix: night → dawn as the sun approaches the horizon, dawn → day once it is well up
            double toDawn = ColorMath.Clamp01((elev + 0.45) / 0.45);
            double toDay = ColorMath.Clamp01((elev - 0.15) / 0.5);
            LedPoint[] leds = ctx.Leds;
            byte[] rgb = ctx.Rgb;
            double invSize = 1.0 / c.Size;
            for (int i = 0; i < leds.Length; i++)
            {
                double lx = leds[i].X, ly = leds[i].Y;
                // the sky is darker overhead than at the horizon, which is what sells it as a sky
                double height = ColorMath.Clamp01(1.0 - ly / Math.Max(0.001, c.Horizon));
                double dawnHere = toDawn * (1.0 - 0.55 * height);
                double r = c.Night[0] + (c.Dawn[0] - c.Night[0]) * dawnHere;
                double g = c.Night[1] + (c.Dawn[1] - c.Night[1]) * dawnHere;
                double b = c.Night[2] + (c.Dawn[2] - c.Night[2]) * dawnHere;
                if (toDay > 0)
                {
                    double f = toDay * (0.55 + 0.45 * height);
                    r += (c.Day[0] - r) * f; g += (c.Day[1] - g) * f; b += (c.Day[2] - b) * f;
                }
                if (elev > -0.2)
                {
                    double dx = (lx - sunX) * c.Aspect, dy = ly - sunY;
                    double d = Math.Sqrt(dx * dx + dy * dy) * invSize;
                    if (d < 1.6)
                    {
                        // solid core out to 0.55 of the radius, then a halo that bleeds into the sky
                        double k = d <= 0.55 ? 1.0 : Math.Max(0, 1.0 - (d - 0.55) / 1.05);
                        k *= ColorMath.Clamp01((elev + 0.2) / 0.25);
                        r += (c.Sun[0] - r) * k; g += (c.Sun[1] - g) * k; b += (c.Sun[2] - b) * k;
                    }
                }
                int o = i * 3;
                rgb[o] = (byte)EffectSupport.Clamp(r, 0, 255);
                rgb[o + 1] = (byte)EffectSupport.Clamp(g, 0, 255);
                rgb[o + 2] = (byte)EffectSupport.Clamp(b, 0, 255);
            }
        }
    }
}
