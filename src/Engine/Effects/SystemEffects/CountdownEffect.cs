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

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// A countdown of hours, minutes and seconds, shown as every gauge shows its value (GaugeLook): key
    /// by key, along a strip, as large digits. It runs on the layer's clock - from the moment its layer or its trigger
    /// starts - and knows its own length: a trigger's "one pass" plays it whole, an hour as well as ten seconds (IContentPass).
    /// At its end it flashes, and then it goes (the layers under it show), stays at nothing, or begins anew.
    /// </summary>
    public class CountdownEffect : EffectBase, IFrameRateHint, IBurstAnimation, IContentPass, ISelfShowing, IStartsOnEdit
    {
        static readonly string[] DefaultColors = { "#ff2000", "#ffb000", "#20e060" };
        static readonly string[] Ends = { "leave", "stay", "again" }, EndLabels = { "It goes: the layers under it show", "It stays empty", "It begins anew" };

        static readonly ParamSpec[] _params =
        {
            ParamSpec.Number("hours", "Hours", 0, 0, 23, 1, "h", "Hours of the countdown.").InGroup("Duration"),
            ParamSpec.Number("minutes", "Minutes", 5, 0, 59, 1, "min", "Minutes of the countdown, beside its hours and seconds.").InGroup("Duration"),
            ParamSpec.Number("seconds", "Seconds", 0, 0, 59, 1, "s", "Seconds of the countdown, beside its hours and minutes.").InGroup("Duration"),
            ParamSpec.Enum("end", "At the end", "leave", Ends, EndLabels, "What the countdown does when its time is up and its alarm is over.").InGroup("Duration"),
            ParamSpec.Number("alarm", "Alarm length", 5, 0, 60, 1, "s", "How long the LEDs of the layer flash when the time is up (0 = no alarm).").InGroup("Duration"),
            ParamSpec.Colors("colors", "Colors", DefaultColors, "Color of the time that is left, from none to all of it.").InGroup("Colors"),
            ParamSpec.Color("alarmColor", "Alarm color", "#ffffff", "Color of the flashes when the time is up.").InGroup("Colors"),
            EffectSupport.Background("#040404", "Color of the time that has gone."),
            GaugeDisplay.DisplayParam(GaugeDisplay.Fill),
            GaugeDisplay.DirectionParam(),
            GaugeDisplay.GradientParam(false)
        };

        class Cfg : EffectConfig { public List<int[]> Colors; public int[] Alarm, Bg; public GaugeLook Look; public double Length, Flash; public string End; }

        public override string Id { get { return "countdown"; } }
        public override string Name { get { return "Countdown"; } }
        public override string Category { get { return "System"; } }
        public override string Description { get { return "Counts a time of your own down across the LEDs of the layer and flashes when it is up; in a trigger it plays its whole time."; } }
        public override ParamSpec[] Params { get { return _params; } }
        public double MaxFps { get { return 10; } }
        public double BurstFps(EffectState state) { Cfg c = state != null ? state.Extra as Cfg : null; return c != null ? c.Look.Fps : 0; }

        /// <summary>The countdown's length in seconds - one at the least, so that a countdown of nothing is over at once and not never.</summary>
        static double LengthOf(EffectParams p) { return Math.Max(1, p.Int("hours", 0) * 3600 + p.Int("minutes", 5) * 60 + p.Int("seconds", 0)); }

        /// <summary>One pass: the whole countdown and its alarm. (Afterwards it rests - gone, or empty - or begins anew.)</summary>
        public override double CycleSeconds(EffectParams p, ZoneInfo zone) { return LengthOf(p) + p.Num("alarm", 5); }

        /// <summary>A still picture shows it as it starts: full.</summary>
        public bool ShowsWhenStill(EffectParams p) { return true; }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", DefaultColors), ParamSpec.MaxColors);
                c.Alarm = p.Color("alarmColor", "#ffffff"); c.Bg = p.Color("bg", "#040404");
                c.Look = new GaugeLook(p, _params, ctx.Zone); c.Length = LengthOf(p); c.Flash = p.Num("alarm", 5); c.End = p.Enum("end", "leave", Ends);
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            double t = c.End == "again" ? ctx.T % (c.Length + c.Flash) : ctx.T, left = Math.Max(0, c.Length - t);
            if (t >= c.Length && t < c.Length + c.Flash)
            {
                bool on = (t - c.Length) % 0.5 < 0.25;   // twice a second, beginning with the light
                for (int i = 0; i < ctx.Leds.Length; i++) ColorMath.Set(ctx.Rgb, i * 3, on ? c.Alarm : c.Bg, 1.0);
                return;
            }
            if (t >= c.Length && c.End == "leave") { ctx.Show = 0; return; }
            // as a number: the hours while there are more than 99 minutes left, the minutes while there are more than 99 seconds, else the seconds
            double number = left > 99 * 60 ? Math.Ceiling(left / 3600) : left > 99 ? Math.Ceiling(left / 60) : Math.Ceiling(left);
            c.Look.Paint(ctx, left / c.Length, number, c.Colors, null, c.Bg, true);
        }
    }
}
