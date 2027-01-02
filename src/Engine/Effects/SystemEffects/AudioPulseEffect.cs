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
    /// The whole zone breathes with the music: its brightness follows the bass (or the overall volume) and
    /// the color walks along the list with the treble, with a flash on every detected beat. Any zone (streamed).
    /// State: A[0] = smoothed level, A[1] = beat flash, A[2] = hue position.
    /// </summary>
    public class AudioPulseEffect : EffectBase, IFrameRateHint
    {
        static readonly string[] DefaultColors = { "#2000ff", "#ff0080", "#ffd000" };
        static readonly string[] Sources = { "bass", "volume", "treble" };
        static readonly string[] SourceLabels = { "Bass", "Overall volume", "Treble" };

        // the pulse in front of the displays every gauge has: the level of the sound is a level like any other
        const string Pulse = "pulse";

        static readonly ParamSpec[] _params =
        {
            EffectSupport.SoundParam(),
            GaugeDisplay.DisplayParam(Pulse, Pulse, "Pulse", "The whole zone grows brighter and darker with the sound, and its color drifts with the treble."),
            GaugeDisplay.DirectionParam(), GaugeDisplay.PeakParam("#000000"), GaugeDisplay.GradientParam(true),
            EffectSupport.Background("#000000", "Color of the part of a meter that is not filled.").When("display", GaugeDisplay.All),
            ParamSpec.Colors("colors", "Colors", DefaultColors, "The pulse drifts along this list with the treble; a meter runs along it from quiet to loud.").InGroup("Colors"),
            ParamSpec.Enum("source", "Follows", "bass", Sources, SourceLabels, "Which part of the sound drives the brightness.").InGroup("Motion"),
            ParamSpec.Number("floor", "Idle level", 0.1, 0, 1, 0.01, "", "Brightness in silence.").InGroup("Shape").When("display", Pulse),
            ParamSpec.Number("gain", "Gain", 1.2, 0.2, 3, 0.05, "×", "Scales the level.").InGroup("Motion"),
            ParamSpec.Color("beatColor", "Beat flash", "#ffffff", "Color flashed on a beat (black = no flash).").InGroup("Colors"),
            ParamSpec.Number("decay", "Decay", 4.0, 0.5, 12, 0.1, "/s", "How fast the level drops after a hit.").InGroup("Motion"),
            // "the zone" and "the lights", not "the keyboard": the pulse plays on every zone
            ParamSpec.Bool("radial", "Radial", false, "Light spreads from the center instead of lighting the whole layer at once.").InGroup("Shape").When("display", Pulse)
        };

        class Cfg : EffectConfig
        {
            public AudioCapture Sound; public GaugeLook Look; public int[] Bg; public List<int[]> Colors; public int Source; public double Floor, Gain, Decay; public int[] Beat; public bool Radial, HasBeat; public AudioLevels Levels = new AudioLevels(); public byte[] Tmp = new byte[3];
            public LedPoint[] Leds; public double[] R;   // Radial: every LED's distance from the middle, 0 = the middle .. 1 = the farthest LED
        }

        public override string Id { get { return "audioPulse"; } }
        public override string Name { get { return "Music pulse"; } }
        public override string Category { get { return "System"; } }
        public override string Description { get { return "The lights pulse with the bass of what is playing and flash on the beat."; } }
        public override ParamSpec[] Params { get { return _params; } }
        public double MaxFps { get { return 30; } }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", DefaultColors), ParamSpec.MaxColors);
                c.Sound = EffectSupport.SoundOf(p); c.Look = new GaugeLook(p, _params, ctx.Zone); c.Bg = p.Color("bg", "#000000");
                c.Source = Array.IndexOf(Sources, p.Enum("source", "bass", Sources)); if (c.Source < 0) c.Source = 0;
                c.Floor = EffectSupport.Clamp(p.Num("floor", 0.1), 0, 1);
                c.Gain = p.Num("gain", 1.2);
                c.Beat = p.Color("beatColor", "#ffffff");
                c.HasBeat = c.Beat[0] + c.Beat[1] + c.Beat[2] > 0;
                c.Decay = p.Num("decay", 4.0);
                c.Radial = p.Bool("radial", false);
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            EffectState st = ctx.State;
            if (st.A == null || st.A.Length < 3) st.A = new double[3];
            c.Sound.Touch();
            c.Sound.CopyLevels(c.Levels);
            double src = c.Source == 1 ? c.Levels.Volume : (c.Source == 2 ? c.Levels.Treble : c.Levels.Bass);
            double target = Math.Min(1.0, src * c.Gain);
            double dt = ctx.Dt;
            if (target >= st.A[0]) st.A[0] = target; else st.A[0] = Math.Max(target, st.A[0] - c.Decay * dt);
            if (c.Levels.Beat && c.HasBeat) st.A[1] = 1.0; else st.A[1] = Math.Max(0, st.A[1] - 6.0 * dt);
            st.A[2] += dt * (0.05 + c.Levels.Treble * 0.6);   // color drifts faster with more treble
            if (c.Look.Display != Pulse)
            {
                // a meter of the same level, with the same flash on the beat over what it lights
                c.Look.Paint(ctx, st.A[0], st.A[0] * 100, c.Colors, null, c.Bg, true);
                for (int i = 0; i < ctx.Rgb.Length; i++) ctx.Rgb[i] = (byte)Math.Min(255, ctx.Rgb[i] + c.Beat[i % 3] * st.A[1] * 0.5);
                return;
            }
            double level = c.Floor + (1 - c.Floor) * st.A[0];
            ColorMath.Gradient(c.Colors, st.A[2] * 0.2, c.Tmp, 0);
            LedPoint[] leds = ctx.Leds;
            byte[] rgb = ctx.Rgb;
            if (c.Radial && !object.ReferenceEquals(c.Leds, leds))
            {
                // a LED's distance from the middle over the farthest LED's, worked out once per LED
                // set (physically round: x is aspect-corrected), so that the light reaches the zone's farthest LED as the
                // level reaches 1 on every zone. It was over 1.55, the reference keyboard's corner: the farthest LED of a
                // strip was 0.32 away, of a square matrix 0.40 - from those levels up the whole zone was lit, and Radial
                // spread only across the lowest third of the levels.
                c.Leds = leds;
                c.R = new double[leds.Length];
                double aspect = EffectSupport.AspectX(ctx.Zone), max = 0;
                for (int i = 0; i < leds.Length; i++)
                {
                    double dx = (leds[i].X - 0.5) * aspect, dy = leds[i].Y - 0.5;
                    c.R[i] = Math.Sqrt(dx * dx + dy * dy);
                    if (c.R[i] > max) max = c.R[i];
                }
                if (max <= 0) max = 1;                          // a single light is the middle: lit at the level
                for (int i = 0; i < leds.Length; i++) c.R[i] /= max;
            }
            double flash = st.A[1];
            for (int i = 0; i < leds.Length; i++)
            {
                double k = level;
                if (c.Radial)
                {
                    double d = c.R[i];
                    k = d <= level ? level : Math.Max(c.Floor, level * Math.Max(0, 1 - (d - level) * 3));
                }
                int o = i * 3;
                double r = c.Tmp[0] * k + c.Beat[0] * flash, g = c.Tmp[1] * k + c.Beat[1] * flash, b = c.Tmp[2] * k + c.Beat[2] * flash;
                rgb[o] = (byte)Math.Min(255, r); rgb[o + 1] = (byte)Math.Min(255, g); rgb[o + 2] = (byte)Math.Min(255, b);
            }
        }
    }
}
