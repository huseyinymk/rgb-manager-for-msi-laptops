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
    /// The keyboard follows how fast you type, the way every gauge shows its value (GaugeDisplay): the color walks from
    /// the idle color to the fast color with the presses per minute, or the keys of the layer fill up as a meter in
    /// its direction, or they grow brighter. Smoothed so a burst of keys does not flicker. State: A[0] = smoothed rate
    /// 0..1 - the typing's, so it outlasts a parameter edit (IKeepsStateOnEdit: an edit started it
    /// from 0 again).
    /// The meter filled the whole zone by the keys' places until then, whatever the layer covered:
    /// five keys at the right end stayed dark until the rate was past their places. A layer on one key shows the rate as
    /// its brightness in every display (GaugeDisplay).
    /// </summary>
    public class TypingSpeedEffect : EffectBase, IInputEffect, IFrameRateHint, IBurstAnimation, IUpgradesParams, IKeepsStateOnEdit
    {
        static readonly string[] DefaultColors = { "#102040", "#00c8ff", "#ffffff" };

        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Slow → fast colors", DefaultColors, "Color when idle, through to the color at full speed.").InGroup("Colors"),
            EffectSupport.Background("#040810", "Color of the part of a meter that is not filled.").When("display", GaugeDisplay.Fill, GaugeDisplay.Wave, GaugeDisplay.Point, GaugeDisplay.Brightness, GaugeDisplay.Number),
            GaugeDisplay.DisplayParam(GaugeDisplay.Color),
            GaugeDisplay.DirectionParam(),
            GaugeDisplay.PeakParam("#000000"),
            GaugeDisplay.GradientParam(true),
            ParamSpec.Number("fullSpeed", "Full-speed rate", 300, 60, 900, 10, "/min", "Key presses per minute that count as full speed.").InGroup("Motion"),
            ParamSpec.Number("smooth", "Smoothing", 1.5, 0.2, 6, 0.1, "s", "How slowly the display follows a change of pace.").InGroup("Motion")
        };

        class Cfg : EffectConfig
        {
            public List<int[]> Colors; public GaugeLook Look; public double Full, Smooth;
            public int[] Bg;
        }

        public override string Id { get { return "typingSpeed"; } }
        public override string Name { get { return "Typing speed"; } }
        public override string Category { get { return "Reactive"; } }
        public override string Description { get { return "The keyboard's color (or a meter) follows how fast you are typing."; } }
        public override ParamSpec[] Params { get { return _params; } }
        public double MaxFps { get { return 15; } }
        public double BurstFps(EffectState state) { Cfg c = state != null ? state.Extra as Cfg : null; return c != null ? c.Look.Fps : 0; }

        /// <summary>IUpgradesParams: the "mode" of old as the display - the whole keyboard's color = Color, the meter from the left = a fill from the left; and the color behind the meter, which was the idle color at a quarter until it became a setting.</summary>
        public void Upgrade(Dictionary<string, object> p)
        {
            object v;
            if (p != null && p.ContainsKey("colors") && !p.ContainsKey("bg"))
            {
                int[] idle = new EffectParams(p).Colors("colors", DefaultColors)[0];
                p["bg"] = "#" + (idle[0] / 4).ToString("x2") + (idle[1] / 4).ToString("x2") + (idle[2] / 4).ToString("x2");
            }
            if (p == null || p.ContainsKey("display") || !p.TryGetValue("mode", out v)) return;
            p.Remove("mode");
            bool meter = (v as string) == "meter";
            p["display"] = meter ? GaugeDisplay.Fill : GaugeDisplay.Color;
            if (meter) p["fillDirection"] = GaugeDisplay.Directions[GaugeDisplay.Right];
        }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", DefaultColors), ParamSpec.MaxColors);
                c.Look = new GaugeLook(p, _params, ctx.Zone);
                c.Full = p.Num("fullSpeed", 300);
                c.Smooth = p.Num("smooth", 1.5);
                c.Bg = p.Color("bg", "#040810");
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            EffectState st = ctx.State;
            if (st.A == null || st.A.Length < 1) st.A = new double[1];
            InputFrame input = ctx.Input;
            double rate = 0;
            if (input != null)
            {
                // the rolling minute is too slow for a live feel: weight the last seconds by the recent-press age
                rate = input.PressesPerMinute / c.Full;
                if (input.LastPressAge > 3.0) rate *= Math.Max(0, 1.0 - (input.LastPressAge - 3.0) / 5.0);
            }
            if (rate > 1) rate = 1;
            double a = 1.0 - Math.Exp(-ctx.Dt / c.Smooth);   // by time, not a step of dt / Smooth a frame
            st.A[0] += (rate - st.A[0]) * a;
            // a meter across the keys the layer covers, colored by place - each key on at once when the rate reaches its
            // step, as the meter's keys always came on
            c.Look.Paint(ctx, st.A[0], st.A[0] * c.Full, c.Colors, null, c.Bg, false);   // as a number: key presses a minute, up to the full
        }
    }
}
