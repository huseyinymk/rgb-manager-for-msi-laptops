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
    /// DNA helix: two strands wind around each other along the zone, the one in front bright and the one behind
    /// dimmed, with rungs where they are farthest apart. Distinct from the oscilloscope trace (one line) and from
    /// the gradients: two crossing lines in two colors, and a depth cue. On a strip (one row) the crossings travel
    /// along it as bright spots that alternate between the two colors.
    /// </summary>
    public class HelixEffect : EffectBase, IHardwareApproximation, IOverKeys
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Color("colorA", "Strand A", "#00c8ff", "Color of the first strand.").InGroup("Colors"),
            ParamSpec.Color("colorB", "Strand B", "#ff3cb4", "Color of the second strand.").InGroup("Colors"),
            ParamSpec.Color("rungColor", "Rungs", "#ffffff", "Color of the rungs between the strands.").InGroup("Colors").When("rungs", "true"),
            EffectSupport.Background("#000000", "Color behind the helix."),
            EffectSupport.Speed(1.0, "How fast the helix turns: 1 = one full turn every 2 seconds."),
            ParamSpec.Number("turns", "Turns across", 1.5, 0.5, 4, 0.1, "", "How many full turns fit across the width.").InGroup("Shape"),
            ParamSpec.Number("amplitude", "Height", 0.36, 0.1, 0.5, 0.01, "", "How far the strands swing from the middle row (0.5 = the whole height).").InGroup("Shape"),
            ParamSpec.Number("thickness", "Strand thickness", 0.14, 0.05, 0.5, 0.01, "", "Thickness of a strand (in heights of the device).").InGroup("Shape"),
            ParamSpec.Bool("rungs", "Show rungs", true, "Draw the rungs that join the strands where they are farthest apart.").InGroup("Shape"),
            ParamSpec.Bool("depth", "Depth", true, "Dim the strand that runs behind the other one.").InGroup("Shape"),
            ParamSpec.Bool("reverse", "Reverse", false, "Turn the other way.").InGroup("Motion").OnRow()
        };

        class Cfg : EffectConfig { public int[] A, B, Rung, Bg; public double Speed, Turns, Amp, Thick, Steep; public bool Rungs, Depth, Reverse; }

        public override string Id { get { return "helix"; } }
        public override string Name { get { return "DNA helix"; } }
        public override string Description { get { return "Two strands wind around each other along the device, joined by rungs."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>The turns across the zone: as asked, and no more than leave each of them a dozen keys or cells - closer together the two strands and their rungs were a scatter of keys.</summary>
        static double TurnsIn(double turns, ZoneInfo zone) { return zone != null && zone.Is2D ? EffectSupport.InRoom(turns, EffectSupport.CellsAcross(zone) / 12.0) : turns; }

        /// <summary>One pass = one full turn of the strands (half a turn per second × speed).</summary>
        public override double CycleSeconds(EffectParams p, ZoneInfo zone) { return 2.0 / p.Num("speed", 1.0); }

        /// <summary>
        /// The two strands coming by a LED in turn, the background between them, carried along the zone by the wave:
        /// crossing bands. One loop of the program is one full turn of the strands: 2 / speed seconds, as in
        /// Render, CycleSeconds and the speed's description (it was 1.5 / speed, a third faster than the stream).
        /// A strand flashes by - up and down as fast as the device reaches its color - and
        /// the background holds for the rest of its half of the turn (EffectSupport.FitLoop counts the turn in ticks). The
        /// steps were strand, a mix of both strands and the background, strand, mix (2 : 1 : 2 : 1): the device never went
        /// dark, where a LED of the stream is dark most of a turn (on a single light 146..253 against 0..254). The rungs
        /// have no steps: two more flashes a turn take more ticks than a turn has at the default speed. From a speed of
        /// about 1.3 a turn has no room for the holds, and from about 1.6 the flashes alone are longer than a turn (the
        /// device's floor: 1.28 s a turn for strands of full colors on black).
        /// </summary>
        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            int[] a = p.Color("colorA", "#00c8ff"), b = p.Color("colorB", "#ff3cb4"), bg = p.Color("bg", "#000000");
            double speed = p.Num("speed", 1.0);
            double turns = TurnsIn(EffectSupport.Clamp(p.Num("turns", 1.5), 0.5, 4), zone);
            var prog = new DeviceProgram();
            double turn = 2.0 / speed, tick = DeviceProgram.TickSeconds;
            var colors = new List<int[]> { a, bg, b, bg };
            var asked = new List<double> { tick, tick, tick, tick };
            int least = 0;
            for (int i = 0; i < colors.Count; i++) least += DeviceProgram.ReachTicks(colors[(i + colors.Count - 1) % colors.Count], colors[i]);
            if (EffectSupport.Units(turn) / DeviceProgram.TickUnits >= least + 2)
            {
                // room for the background's holds after each strand
                colors.Insert(2, bg); asked.Insert(2, 0);
                colors.Add(bg); asked.Add(0);
            }
            int[] units = EffectSupport.FitLoop(turn, colors, asked.ToArray());
            for (int i = 0; i < colors.Count; i++) prog.Steps.Add(new ProgramStep(colors[i][0], colors[i][1], colors[i][2], units[i]));
            EffectSupport.StartFromLastStep(prog);
            EffectSupport.WaveToward(prog.Wave, p.Bool("reverse", false) ? -1 : 1, 0, turns);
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
                c.A = p.Color("colorA", "#00c8ff");
                c.B = p.Color("colorB", "#ff3cb4");
                c.Rung = p.Color("rungColor", "#ffffff");
                c.Bg = p.Color("bg", "#000000");
                c.Speed = p.Num("speed", 1.0);
                c.Turns = TurnsIn(p.Num("turns", 1.5), ctx.Zone);
                c.Amp = p.Num("amplitude", 0.36);
                c.Thick = p.Num("thickness", 0.14);
                c.Rungs = p.Bool("rungs", true);
                c.Depth = p.Bool("depth", true);
                c.Reverse = p.Bool("reverse", false);
                // how steep a strand runs where it crosses the middle, in the zone's own shape: there it is as thick
                // across its own way as where it runs level. Measured straight up and down it was a third as thick, and on a
                // keyboard it broke up into single keys
                c.Steep = ctx.Zone != null && ctx.Zone.Is2D ? c.Amp * 2 * Math.PI * c.Turns / EffectSupport.AspectX(ctx.Zone) : 0;
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            LedPoint[] leds = ctx.Leds;
            byte[] rgb = ctx.Rgb;
            double turn = ctx.T * c.Speed * (c.Reverse ? -0.5 : 0.5);   // turns completed so far
            for (int i = 0; i < leds.Length; i++)
            {
                double x = leds[i].X, y = leds[i].Y;
                double phase = (x * c.Turns - turn) * 2 * Math.PI;
                double s = Math.Sin(phase), z = Math.Cos(phase);   // z > 0: strand A runs in front
                double ya = 0.5 + c.Amp * s, yb = 0.5 - c.Amp * s;
                double invThick = 1.0 / (c.Thick * Math.Sqrt(1 + c.Steep * z * c.Steep * z));
                double ka = Math.Max(0, 1.0 - Math.Abs(y - ya) * invThick);
                double kb = Math.Max(0, 1.0 - Math.Abs(y - yb) * invThick);
                // which strand runs in front swaps where z passes 0, over a short stretch of the turn rather than between
                // two frames (where the strands are farthest apart; thick strands of a low helix still touch there)
                double front = ColorMath.Clamp01(0.5 + z * 2.5);   // 1 = A in front, 0 = B in front
                if (c.Depth)
                {
                    ka *= 0.4 + 0.6 * front;
                    kb *= 1.0 - 0.6 * front;
                }
                double kr = 0;
                if (c.Rungs)
                {
                    // a rung sits where |sin| peaks (q = 0.5 within every half turn), spanning the gap between the strands
                    double q = phase / Math.PI; q -= Math.Floor(q);
                    double along = Math.Max(0, 1.0 - Math.Abs(q - 0.5) / 0.14);
                    if (along > 0)
                    {
                        double reach = c.Amp * Math.Abs(s) + c.Thick * 0.3 - Math.Abs(y - 0.5);   // > 0: within the rung's span; its ends are soft
                        kr = along * 0.55 * ColorMath.Clamp01(reach / (c.Thick * 0.5) + 1.0);
                    }
                }
                // Painted back to front over the background, each at its level: the strand behind, the
                // rung, the strand in front - every one a mix from what lies under it toward its color, so the front strand
                // keeps its color where the two overlap and the background gives way under them, as the device's program
                // steps from the background to a strand's color. Where the front swaps (front between 0 and 1) the
                // two orders are mixed by it, so the picture never jumps. Each channel took the higher of the background and
                // the strands (Math.Max): on a white background the helix was gone (not one of 117600 LED-frames
                // showed it, where the program played the strands), on a colored one a strand lost its channels darker
                // than the background's.
                double r = c.Bg[0], g = c.Bg[1], b = c.Bg[2];   // A in front: B, the rung, A
                Over(ref r, ref g, ref b, c.B, kb);
                Over(ref r, ref g, ref b, c.Rung, kr);
                Over(ref r, ref g, ref b, c.A, ka);
                if (front < 1)
                {
                    double r2 = c.Bg[0], g2 = c.Bg[1], b2 = c.Bg[2];   // B in front: A, the rung, B
                    Over(ref r2, ref g2, ref b2, c.A, ka);
                    Over(ref r2, ref g2, ref b2, c.Rung, kr);
                    Over(ref r2, ref g2, ref b2, c.B, kb);
                    r = r2 + (r - r2) * front; g = g2 + (g - g2) * front; b = b2 + (b - b2) * front;
                }
                int o = i * 3;
                rgb[o] = (byte)Math.Min(255, r); rgb[o + 1] = (byte)Math.Min(255, g); rgb[o + 2] = (byte)Math.Min(255, b);
            }
        }

        /// <summary>(r, g, b) = a mix from (r, g, b) toward col by k (0..1; nothing at 0 and below): a thing at its level over what lies under it.</summary>
        static void Over(ref double r, ref double g, ref double b, int[] col, double k)
        {
            if (k <= 0) return;
            if (k > 1) k = 1;
            r += (col[0] - r) * k; g += (col[1] - g) * k; b += (col[2] - b) * k;
        }
    }
}
