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
    /// How loud it is at the microphone, right now, as a gauge (GaugeLook: every display, direction and
    /// peak mark the other gauges have). The ear hears loudness by ratios, so the scale is one of decibels: a whisper already
    /// moves it and a shout does not overrun it. Nothing of the sound is kept (AudioCapture). Music spectrum and Music pulse
    /// listen to the microphone too, by their "Listens to". State: A[0] = the level shown.
    /// </summary>
    public class MicrophoneEffect : EffectBase, IFrameRateHint
    {
        static readonly string[] DefaultColors = { "#00c060", "#e0e000", "#ff3000" };

        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Colors", DefaultColors, "Color of the level from quiet to loud.").InGroup("Colors"),
            EffectSupport.Background("#020202", "Color of the part of the meter that is not filled."),
            GaugeDisplay.DisplayParam(GaugeDisplay.Fill),
            GaugeDisplay.DirectionParam(),
            GaugeDisplay.PeakParam("#ffffff"),
            GaugeDisplay.GradientParam(true),
            ParamSpec.Number("gain", "Sensitivity", 0, -20, 30, 1, "dB", "More for a quiet voice or a microphone that stands far away, less for a loud room.").InGroup("Reading"),
            ParamSpec.Number("gate", "Quiet below", 0.1, 0, 0.9, 0.01, "", "A level below this counts as silence: the hum of the fans does not light anything.").InGroup("Reading"),
            ParamSpec.Number("smooth", "Smoothing", 0.12, 0.02, 1, 0.02, "s", "How slowly the meter falls when it gets quieter; it rises at once.").InGroup("Motion")
        };

        class Cfg : EffectConfig { public List<int[]> Colors; public int[] Bg; public GaugeLook Look; public double Gain, Gate, Smooth; public readonly AudioLevels Levels = new AudioLevels(); }

        public override string Id { get { return "microphone"; } }
        public override string Name { get { return "Microphone"; } }
        public override string Category { get { return "System"; } }
        public override string Description { get { return "How loud it is at the microphone. Nothing of the sound is kept or sent."; } }
        public override ParamSpec[] Params { get { return _params; } }
        public double MaxFps { get { return 40; } }

        /// <summary>Self-tests: the loudness the meter hears, as the samples' mean level 0..1 (below 0 = the microphone's).</summary>
        public static double TestLoudness = -1;
        const double Quietest = -60, Loudest = -12;   // the ends of the scale, in decibels of a full signal

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", DefaultColors), ParamSpec.MaxColors);
                c.Bg = p.Color("bg", "#020202"); c.Look = new GaugeLook(p, _params, ctx.Zone);
                c.Gain = p.Num("gain", 0); c.Gate = p.Num("gate", 0.1); c.Smooth = p.Num("smooth", 0.12);
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            EffectState st = ctx.State;
            if (st.A == null || st.A.Length < 1) st.A = new double[1];
            double loud = TestLoudness;
            if (loud < 0) { AudioCapture.Microphone.Touch(); AudioCapture.Microphone.CopyLevels(c.Levels); loud = c.Levels.Volume / AudioLevels.VolumeGain; }
            double level = loud > 0 ? EffectSupport.Clamp((20 * Math.Log10(loud) + c.Gain - Quietest) / (Loudest - Quietest), 0, 1) : 0;
            level = c.Gate < 1 ? Math.Max(0, (level - c.Gate) / (1 - c.Gate)) : 0;
            st.A[0] = level >= st.A[0] ? level : level + (st.A[0] - level) * Math.Exp(-ctx.Dt / c.Smooth);
            c.Look.Paint(ctx, st.A[0], st.A[0] * 100, c.Colors, null, c.Bg, true);
        }
    }
}
