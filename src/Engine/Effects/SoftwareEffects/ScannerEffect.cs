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
    /// Scanner: one bright bar sweeps left, then right, then left again, dragging a symmetric trail behind it on
    /// both sides — the Larson scanner of Knight Rider and Cylon fame. Distinct from Comet (a one-sided tail, and a
    /// head that wraps around where it does not bounce) and from Sweep (a hard band with a halo): here the eye is a
    /// soft lobe whose glow decays with distance, and it eases at the turning points instead of snapping back.
    /// </summary>
    public class ScannerEffect : EffectBase, IHardwareApproximation, IUpgradesParams
    {
        static readonly ParamSpec[] _params =
        {
            EffectSupport.OneColorOrMore("Eye colors", "#ff1800", "Colors of the scanning eye, one per crossing."),
            EffectSupport.Background("#0a0000", "Color of the LEDs away from the eye."),   // (it said the strip, on every zone)
            // The text now says what the eye has always done in the stream (Render): a crossing takes
            // 2 / speed seconds, a there-and-back 4 / speed. It promised a there-and-back every 2 seconds (as did the
            // comments, CycleSeconds and the in-device program), but the slower pace is the one saved layers play at
            // in the stream, so the words follow the eye rather than the eye the words.
            EffectSupport.Speed(1.0, "How fast the eye sweeps: 1 = one crossing every 2 seconds, there and back in 4."),
            SceneKit.Count(1, 1, 4),
            ParamSpec.Number("width", "Eye width", 0.13, 0.02, 0.6, 0.01, "", "Half-width of the bright eye.").InGroup("Shape"),
            ParamSpec.Number("falloff", "Trail falloff", 2.2, 0.5, 8, 0.1, "", "Higher = a tighter eye with a shorter glow.").InGroup("Shape"),
            ParamSpec.Bool("ease", "Ease at the ends", true, "Slow down at the turning points instead of snapping back.").InGroup("Motion"),
            EffectSupport.Axis("x")
        };

        class Cfg : EffectConfig
        {
            public List<int[]> Colors; public int[] Bg; public double Speed, Width, Falloff; public bool Ease, Vertical; public int Count;
            public LedPoint[] Leds; public int[] Mask; public double Min, Max;   // the walls, worked out again when the LEDs or the layer's mask change
        }

        public override string Id { get { return "scanner"; } }
        public override string Name { get { return "Scanner"; } }
        public override string Description { get { return "A single bright eye sweeps back and forth with a glowing trail."; } }
        public override ParamSpec[] Params { get { return _params; } }
        public void Upgrade(Dictionary<string, object> p) { EffectSupport.ColorToColors(p); }

        /// <summary>
        /// In-device version: a short bright pulse followed by darkness, carried across the zone by the wave.
        /// The glow is the color at 0.35 over the background, as Render mixes the eye: scaled on its own it
        /// dipped below a background that is not black.
        /// </summary>
        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            int[] bg = p.Color("bg", "#0a0000");
            List<int[]> list = EffectSupport.Take(p.Colors("colors", new[] { "#ff1800" }), DeviceProgram.MaxSteps / 2);
            double speed = p.Num("speed", 1.0);
            // Seconds for one crossing: the wave carries one pulse across the whole zone per loop.
            // 2 / speed, the stream's crossing; it was 1 / speed, so the device's eye ran twice as fast as the
            // streamed one (1.12 s per crossing against 2 s at speed 1).
            double pass = 2.0 / speed;
            double width = EffectSupport.Clamp(p.Num("width", 0.13), 0.02, 0.6);
            var prog = new DeviceProgram();
            // The dark rest is what is left of the crossing after the eye and its glow, so the loop is the
            // nearest whole number of 160 ms ticks to it. Counted in ticks with the eye's and the
            // glow's reach (EffectSupport.FitLoop): the rest rounded on its own after them, and Compile lengthening the eye
            // and its glow to reach their colors after that, made a crossing of 2.24 s at width 0.02; an eye wider than
            // about 0.55 took 2.40 s for itself and its glow, where it now gives up what the crossing has not got.
            // with several colors a crossing of each in turn, with several eyes that much sooner one after another
            double count = Math.Max(1, p.Int("count", 1)), gap = pass / count;
            var colors = new List<int[]>();
            var asked = new List<double>();
            foreach (int[] col in list)
            {
                colors.Add(col); asked.Add(pass * width);
                if (list.Count * 3 <= DeviceProgram.MaxSteps) { colors.Add(EffectSupport.Toward(bg, col, 0.35)); asked.Add(pass * width * 0.8); }   // the glow, where there are steps for it
                colors.Add(bg); asked.Add(0);
            }
            int[] units = EffectSupport.FitLoop(gap * list.Count, colors, asked.ToArray());
            for (int i = 0; i < colors.Count; i++) prog.Steps.Add(new ProgramStep(colors[i][0], colors[i][1], colors[i][2], units[i]));
            EffectSupport.StartFromLastStep(prog);
            bool vertical = p.Enum("axis", "x", EffectSupport.AxisOptions) == "y";
            EffectSupport.WaveToward(prog.Wave, vertical ? 0 : 1, vertical ? 1 : 0, count / list.Count);
            EffectSupport.FitProgram(prog);
            return prog;
        }

        /// <summary>
        /// One sweep there and back: 4 / speed, one period of Render's triangle. It was 2 / speed, a single
        /// crossing, so a trigger playing the layer "once" stopped with the eye at the far end and every next pass
        /// jumped it back to the start edge. As many of them as it takes the colors to come round.
        /// </summary>
        public override double CycleSeconds(EffectParams p, ZoneInfo zone)
        {
            int colors = EffectSupport.Take(p.Colors("colors", new[] { "#ff1800" }), ParamSpec.MaxColors).Count;
            int passes = EffectSupport.StepsOfColors(colors, Math.Max(1, p.Int("count", 1)));
            return (passes % 2 == 1 ? 2 * passes : passes) * 2.0 / p.Num("speed", 1.0);
        }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", new[] { "#ff1800" }), ParamSpec.MaxColors);
                c.Count = Math.Max(1, p.Int("count", 1));
                c.Bg = p.Color("bg", "#0a0000");
                c.Speed = p.Num("speed", 1.0);
                c.Width = p.Num("width", 0.13);
                c.Falloff = EffectSupport.Clamp(p.Num("falloff", 2.2), 0.5, 8);
                c.Ease = p.Bool("ease", true);
                c.Vertical = p.Enum("axis", "x", EffectSupport.AxisOptions) == "y";
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            LedPoint[] leds = SceneKit.SceneLeds(ctx);   // a strip's LEDs by their place along it, as the scene effects read them: an upright strip showed one color, a ring two mirrored halves
            byte[] rgb = ctx.Rgb;
            if (!object.ReferenceEquals(c.Leds, leds) || !object.ReferenceEquals(c.Mask, ctx.Mask))
            {
                c.Leds = leds; c.Mask = ctx.Mask;
                // a single light - or a strip swept up and down, its LEDs at one place along the
                // axis - is passed by the eye as a LED of a line is (EffectSupport.Track, as Comet's head and Juggle's dots):
                // the eye sweeps a track the width of the zone through it and the light flashes as it goes by, twice a
                // there-and-back, as the device's program flashes once a crossing. On the light's own place (with a floor of
                // 0.01 under the span) the eye passed it at one turn only: the reference logo flashed every 4 s at speed 1,
                // its program every 2 s. Elsewhere the eye turns at the outermost LEDs the layer covers (its mask) -
                // where they spread at least a LED or a key of the axis: the eye grows
                // with its walls (Eye width is a share of them), and a mask on one place has the zone's walls
                EffectSupport.Track(ctx, leds, c.Vertical, out c.Min, out c.Max, EffectSupport.LedPitch(ctx.Zone, c.Vertical));
            }
            double span = c.Max - c.Min;   // at least 0.01 (Track)
            // Ease: the eye slows down toward the turning points and turns softly there, as a real mirror scanner's does.
            // Half as long near an end as the cosine it was, 0.5 - 0.5
            // cos(π tri), as Juggle's dots (EffectSupport.SoftTurn): 0.45 s within half a key of each end of the reference
            // keyboard at speed 1, about 0.22 s now; without the ease the eye turns at its full pace (about 0.12 s there).
            // A saved layer keeps its own "Ease at the ends", on or off
            double width = c.Width * span, halfKey = EffectSupport.HalfKey(ctx.Zone, c.Vertical);
            for (int i = 0; i < leds.Length; i++) ColorMath.Set(rgb, i * 3, c.Bg, 1.0);
            for (int j = 0; j < c.Count; j++)
            {
                // several eyes follow each other at the same distance on their way there and back; where two of
                // them cross, each lies over the one before by its own light
                double v = ctx.T * c.Speed * 0.5 - j * 2.0 / c.Count, tri = EffectSupport.Triangle(v);   // 0 → 1 → 0, one there-and-back per 4/speed (a crossing per 2/speed)
                double pos = c.Min + span * (c.Ease ? EffectSupport.SoftTurn(tri) : tri);
                int[] col = EffectSupport.InTurn(c.Colors, (long)Math.Floor(v) * c.Count + j);
                for (int i = 0; i < leds.Length; i++)
                {
                    double d = EffectSupport.LineOff(leds[i], c.Vertical, pos, width, halfKey);
                    if (d >= 1) continue;
                    double k = Math.Pow(1.0 - d, c.Falloff);
                    int o = i * 3;
                    for (int ch = 0; ch < 3; ch++) rgb[o + ch] = (byte)(rgb[o + ch] + (col[ch] - rgb[o + ch]) * k);
                }
            }
        }
    }
}
