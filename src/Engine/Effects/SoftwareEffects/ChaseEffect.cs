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
    /// Theatre marquee chase: evenly spaced lit dots run along the zone, like the bulbs around an old cinema
    /// sign. Every dot can take the next color of the list, which gives the classic multicolor chase.
    /// Distinct from Sweep (one band) and Comet (one head with a tail): here the whole zone is a repeating pattern.
    /// </summary>
    public class ChaseEffect : EffectBase, IHardwareApproximation, IOverKeys
    {
        static readonly string[] DefaultColors = { "#ffffff", "#ff0040", "#00c8ff" };

        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Colors", DefaultColors, "The dots take these colors in turn.").InGroup("Colors"),
            EffectSupport.Background("#000000", "Color between the dots."),
            EffectSupport.Speed(1.0, "Chase speed: 1 = the pattern moves one whole device length every 2 seconds."),
            ParamSpec.Number("dots", "Dots", 6, 1, 24, 1, "", "How many lit dots are on the device at once.").InGroup("Shape"),
            ParamSpec.Number("dutyCycle", "Dot size", 0.35, 0.05, 0.9, 0.01, "", "How much of each gap the dot fills.").InGroup("Shape"),
            ParamSpec.Number("softness", "Softness", 0.35, 0, 1, 0.01, "", "0 = hard bulbs, 1 = soft glow.").InGroup("Shape").OnRow(),
            ParamSpec.Bool("reverse", "Reverse", false, "Run the other way.").InGroup("Motion"),
            EffectSupport.Axis("x")
        };

        class Cfg : EffectConfig { public List<int[]> Colors; public int[] Bg; public double Speed, Dots, Duty, Soft, Dir; public bool Vertical; }

        public override string Id { get { return "chase"; } }
        public override string Name { get { return "Marquee chase"; } }
        public override string Description { get { return "Evenly spaced dots chase along the device like cinema-sign bulbs."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>
        /// A dot of each color and the gap after it, in the order the dots pass a LED, carried along the zone by the
        /// wave. The device's floor: a dot cannot be shorter than it takes to reach its color from the gap and to go back
        /// (DeviceProgram.ReachTicks: two ticks each way for the default colors on black), so the three default colors
        /// take 1.92 s at the fastest where the stream brings them past a LED in 1 / speed s (at the default six dots): from
        /// a speed of about 0.5 the device stops following, and at the default speed it chases at about half the stream's
        /// pace (measured on the reference bar).
        /// </summary>
        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            List<int[]> colors = EffectSupport.Take(p.Colors("colors", DefaultColors), DeviceProgram.MaxSteps / 2);
            int[] bg = p.Color("bg", "#000000");
            // the spec's ranges, the same in Render and CycleSeconds (EffectParams.WithDefaults already keeps
            // a layer's numbers in them; the clamps here said 0.05 and no upper end for the speed, no upper end for the dots)
            double speed = EffectSupport.Clamp(p.Num("speed", 1.0), 0.1, 5);
            int dots = Dots(p);
            double duty = EffectSupport.Clamp(p.Num("dutyCycle", 0.35), 0.05, 0.9);
            double gap = 2.0 / speed / dots;                    // seconds one dot period lasts at a fixed LED
            bool vertical = p.Enum("axis", "x", EffectSupport.AxisOptions) == "y";
            int dir = p.Bool("reverse", false) ? -1 : 1;
            int n = colors.Count;
            // The dots in Render's order. Render numbers its cells along the axis and gives cell i color i:
            // left to right (top to bottom) the colors run 1, 2, 3, and a pattern running forwards brings them to a LED
            // as 3, 2, 1. The wave plays the program later the nearer a LED is to the edge the pattern runs to, so a
            // program playing 1, 2, 3 showed them 3, 2, 1 across the zone - the list back to front (with three colors
            // or more; two look the same either way). Forwards the program now plays the list backwards from the first
            // color (1, 3, 2); in reverse the order it had was already Render's.
            var prog = new DeviceProgram();
            for (int k = 0; k < n; k++)
            {
                int[] col = colors[dir > 0 ? (n - k) % n : k];
                prog.Steps.Add(new ProgramStep(col[0], col[1], col[2], EffectSupport.Units(gap * duty)));
                prog.Steps.Add(new ProgramStep(bg[0], bg[1], bg[2], EffectSupport.Units(gap * (1 - duty))));
            }
            EffectSupport.StartFromLastStep(prog);
            // One loop of the program holds one dot of every color, so "dots" dots across the zone - what
            // the spec promises and Render draws (dots cells, the colors in turn) - are dots / colors loops across it.
            // Until now it asked for "dots" loops: the device showed dots × colors dots (18 with the defaults instead of
            // 6), packed that much closer and moving that many times slower than the stream (half a length a second at speed 1).
            EffectSupport.WaveToward(prog.Wave, vertical ? 0 : dir, vertical ? dir : 0, (double)dots / n);
            EffectSupport.FitProgram(prog);
            return prog;
        }

        /// <summary>
        /// The pattern has moved on by whole lengths of the zone until every dot wears its color again: a length moves each
        /// dot's color on by dots (mod the colors), so colors / gcd(dots, colors) lengths. It was one
        /// length - a loop only while the dots are a multiple of the colors (the defaults, 6 and 3): with 4 dots and 3
        /// colors a trigger that starts every pass from T = 0 recolored every dot at each new pass.
        /// </summary>
        public override double CycleSeconds(EffectParams p, ZoneInfo zone)
        {
            int count = EffectSupport.Take(p.Colors("colors", DefaultColors), ParamSpec.MaxColors).Count, dots = Dots(p);
            return EffectSupport.StepsOfColors(count, dots) * 2.0 / EffectSupport.Clamp(p.Num("speed", 1.0), 0.1, 5);
        }

        /// <summary>
        /// The dots, a whole number within the spec's range (its step is 1): cell i takes color i % colors, so only a whole
        /// number of dots brings the colors round after whole lengths (CycleSeconds). Render and
        /// Approximate took a hand-edited 4.5 as it was.
        /// </summary>
        static int Dots(EffectParams p) { return (int)EffectSupport.Clamp(p.Int("dots", 6), 1, 24); }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", DefaultColors), ParamSpec.MaxColors);
                c.Bg = p.Color("bg", "#000000");
                c.Speed = EffectSupport.Clamp(p.Num("speed", 1.0), 0.1, 5);   // the spec's ranges, as in Approximate
                c.Dots = Dots(p);
                c.Duty = EffectSupport.Clamp(p.Num("dutyCycle", 0.35), 0.05, 0.9);
                c.Soft = EffectSupport.Clamp(p.Num("softness", 0.35), 0, 1);
                c.Dir = p.Bool("reverse", false) ? -1 : 1;
                c.Vertical = p.Enum("axis", "x", EffectSupport.AxisOptions) == "y";
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            LedPoint[] leds = SceneKit.SceneLeds(ctx);   // a strip's LEDs by their place along it, as the scene effects read them: an upright strip showed one color, a ring two mirrored halves
            byte[] rgb = ctx.Rgb;
            double shift = ctx.T * c.Speed * 0.5 * c.Dir;      // half the zone's length per second at speed 1
            int count = c.Colors.Count;
            // however hard the bulbs, a dot's edge must take a few frames to cross a LED (half a LED pitch, or the
            // way it travels in 50 ms), else the LEDs switch rather than move; a dark gap always remains
            double minEdge = Math.Max(0.5 * EffectSupport.LedPitch(ctx.Zone, c.Vertical), Math.Abs(c.Speed) * 0.5 * 0.05) * c.Dots;
            // "Softness" goes on from there, up to a glow that fills the gap. It was a share of the dot's own size,
            // which on a keyboard never came near that least edge: the setting did nothing there
            double room = (1.0 - c.Duty) * 0.5, edge = minEdge >= room ? room : minEdge + (room - minEdge) * c.Soft;
            for (int i = 0; i < leds.Length; i++)
            {
                double u = (c.Vertical ? leds[i].Y : leds[i].X) - shift;
                double cellPos = u * c.Dots;                    // which dot cell and where inside it
                double cell = Math.Floor(cellPos);
                double frac = cellPos - cell;
                // distance from the centre of the dot, 0 at the middle of the lit part
                double d = Math.Abs(frac - 0.5) - (c.Duty * 0.5);
                double k = d <= 0 ? 1.0 : Math.Max(0, 1.0 - d / edge);
                if (k <= 0) { ColorMath.Set(rgb, i * 3, c.Bg, 1.0); continue; }
                int ci = (int)(((cell % count) + count) % count);
                ColorMath.Mix(rgb, i * 3, c.Bg, c.Colors[ci], k);
            }
        }
    }
}
