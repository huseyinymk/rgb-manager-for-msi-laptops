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
    /// A waterfall of rows: one whole row lights up, then the next, and so on down (or up) the zone, each row
    /// fading out behind the front. On a keyboard it follows the real key rows, so the steps are crisp instead
    /// of a smooth gradient — that is what makes it different from a vertical Sweep. On a strip or a single light,
    /// which have no rows, the rows are eight bands along its length (RowOf): the front runs along a strip, and a
    /// single light flashes once a run.
    /// </summary>
    public class CascadeEffect : EffectBase, IHardwareApproximation
    {
        static readonly string[] DefaultColors = { "#00e0ff", "#0060ff" };

        static readonly ParamSpec[] _params =
        {
            // a run takes a color, not a row: Render gives every row of a run the run's color (run k,
            // color k - CycleSeconds); the help said the rows took the colors in turn
            ParamSpec.Colors("colors", "Colors", DefaultColors, "Each run of the front takes the next color.").InGroup("Colors"),
            EffectSupport.Background("#000000", "Color of the rows that are not lit."),
            ParamSpec.Number("rowTime", "Time per row", 0.14, 0.02, 2, 0.01, "s", "How long the front takes to move to the next row.").InGroup("Motion"),
            ParamSpec.Number("fade", "Row fade", 0.45, 0.05, 4, 0.05, "s", "How long a row keeps glowing after the front has passed.").InGroup("Motion"),
            ParamSpec.Bool("upwards", "Upwards", false, "Run from the bottom row to the top instead.").InGroup("Motion"),
            ParamSpec.Number("gap", "Pause between runs", 0.5, 0, 5, 0.05, "s", "Rest after the front reaches the end.").InGroup("Motion")
        };

        class Cfg : EffectConfig { public List<int[]> Colors; public int[] Bg; public double RowTime, Fade, Gap; public bool Up; }

        public override string Id { get { return "cascade"; } }
        public override string Name { get { return "Cascade"; } }
        public override string Description { get { return "Rows light up one after another and fade out behind the front."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>
        /// The device's own version: at every LED one run per color - the flash, the fade, the rest of the run in the
        /// background color - with the wave staggering the LEDs the way Render's front walks the rows.
        /// </summary>
        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            List<int[]> colors = EffectSupport.Take(p.Colors("colors", DefaultColors), DeviceProgram.MaxSteps / 2);
            int[] bg = p.Color("bg", "#000000");
            double rowTime = EffectSupport.Clamp(p.Num("rowTime", 0.14), 0.02, 2);
            double fade = EffectSupport.Clamp(p.Num("fade", 0.45), 0.05, 4);
            double gap = EffectSupport.Clamp(p.Num("gap", 0.5), 0, 5);
            int rows = RowCount(zone);
            // The program follows "Time per row" and "Pause between runs" as Render does. Until now it was a
            // flash and a fade per color with the wave fixed at one period across the rows: rowTime was read into a local
            // nobody used and gap was never read, so both sliders did nothing in the device's version, and it showed a
            // new front every flash + fade (two fronts at once with the two default colors) where Render runs one front
            // through the rows and then pauses. Now each color is one run of Render's length (rows × rowTime + gap, in
            // whole ticks, at least the flash and one tick of fade) at every LED.
            int n = colors.Count, flash = 0, run = 0, fadeUnits = 0, rest = 0;
            double left = 0;
            var ends = new int[n][];
            // The flash is one tick when it can reach its color in one, else two: a channel moves at most 127 a tick
            // (DeviceProgram.ReachTicks), so a one-tick flash from black to #00e0ff (the default) peaked at #007f7f - the
            // front at half brightness, where Render's rows light up fully. Compile gives every step
            // of every program the ticks it needs since, taking them from the step after it; here the rest gives them, so
            // the fade keeps its length.
            for (int ticks = 1; flash == 0; ticks++)
            {
                int f = ticks * DeviceProgram.TickUnits;
                run = Math.Max(f + DeviceProgram.TickUnits, EffectSupport.Units(rows * rowTime + gap));
                fadeUnits = EffectSupport.Units(fade);
                // A fade longer than the run (a long Fade, a short Pause) is still going when the next run's front comes
                // back to the row: Render draws the new run over what is left of the old one, so the fade here ends where
                // Render's is at that moment (1 - run / fade of the color) instead of reaching the background early.
                left = 0;
                if (fadeUnits > run - f) { fadeUnits = run - f; left = Math.Max(0, 1.0 - run * DeviceProgram.UnitSeconds / fade); }
                rest = run - f - fadeUnits;
                // The rest of the run takes a third step per color, so five colors fit the 16 steps; a list of six to
                // eight keeps every color (the list is what the eye follows) and lets the fade last until the next flash.
                if (rest > 0 && n * 3 > DeviceProgram.MaxSteps) { fadeUnits += rest; rest = 0; }
                for (int i = 0; i < n; i++) ends[i] = left > 0 ? SceneKit.Lerp(bg, colors[i], left) : bg;
                int need = 1;
                for (int i = 0; i < n; i++)
                {
                    int[] from = ends[(i + n - 1) % n];   // a flash starts where the color before it ended (a rest ends on bg)
                    if (rest > 0) from = bg;
                    need = Math.Max(need, DeviceProgram.ReachTicks(from, colors[i]));
                }
                if (need <= ticks) flash = f;   // (two ticks reach any color: the loop ends there)
            }
            var prog = new DeviceProgram();
            for (int i = 0; i < n; i++)
            {
                int[] col = colors[i], end = ends[i];
                prog.Steps.Add(new ProgramStep(col[0], col[1], col[2], flash));
                prog.Steps.Add(new ProgramStep(end[0], end[1], end[2], fadeUnits));
                if (rest > 0) prog.Steps.Add(new ProgramStep(bg[0], bg[1], bg[2], rest));
            }
            EffectSupport.StartFromLastStep(prog);
            // The wave spreads rows × rowTime of the loop over the whole height: the first and the last key
            // row, whose centres lie at 0.5 / rows and (rows - 0.5) / rows of it, then light (rows - 1) × rowTime apart,
            // as Render lights them (the strip's eight bands likewise along its length). On a strip or a point the rows
            // are the bands along the length (RowOf), so the wave runs along x there - until now it always ran along y,
            // and all 52 LEDs of the reference bar, which lie on one line, flashed together instead of cascading. A long
            // run with many colors can ask for a wave longer than the device's longest wavelength: the front then
            // crosses slower (the device's limit).
            // The share of the loop the front takes is measured BEFORE FitProgram: a matrix of many rows with long runs
            // can pass the 655 s a program may last, and FitProgram then shortens every step by about the same factor -
            // the share stays right, where rows x rowTime over the shortened loop drew several fronts at once.
            double period = 0;
            foreach (ProgramStep s in prog.Steps) period += s.Duration * DeviceProgram.UnitSeconds;
            EffectSupport.FitProgram(prog);
            int dir = p.Bool("upwards", false) ? -1 : 1;
            bool alongY = zone != null && zone.Is2D;
            EffectSupport.WaveToward(prog.Wave, alongY ? 0 : dir, alongY ? dir : 0, rows * rowTime / period);
            return prog;
        }

        /// <summary>The rows Render walks (RowOf): a keyboard's or matrix's rows (a matrix of 10 rows runs 10, not a laptop keyboard's 6), eight bands along a strip.</summary>
        static int RowCount(ZoneInfo zone) { return zone != null && zone.Is2D ? Math.Max(1, zone.Rows) : 8; }

        /// <summary>Row index of a LED: its row on a keyboard or a matrix, otherwise the position quantised into 8 bands.</summary>
        static int RowOf(LedPoint p, ZoneInfo zone, out int rows)
        {
            if (zone.Is2D) { rows = zone.Rows; int r = p.Row; return r < 0 ? 0 : (r > rows - 1 ? rows - 1 : r); }
            rows = 8;
            int q = (int)(p.X * 8); if (q < 0) q = 0; if (q > 7) q = 7;   // a strip has one row: use bands along it instead
            return q;
        }

        /// <summary>
        /// One run down (or up) the rows and the pause after it (Render's runLength) for every color of the list: run k
        /// takes color k, so the picture comes round after one run per color. It was one run, and
        /// a trigger starts every pass from T = 0: "N times" cascaded the first color N times and the others never.
        /// A run is rows × rowTime + the pause - it was rows × rowTime + fade, which ignored the pause. A Fade
        /// longer than the Pause still glows on the last rows when the next run begins: Render draws the runs from before
        /// T = 0 too, so a pass that starts over goes on with the glow the last one left, as played on.
        /// </summary>
        public override double CycleSeconds(EffectParams p, ZoneInfo zone)
        {
            int colors = EffectSupport.Take(p.Colors("colors", DefaultColors), ParamSpec.MaxColors).Count;
            return colors * (RowCount(zone) * EffectSupport.Clamp(p.Num("rowTime", 0.14), 0.02, 2) + EffectSupport.Clamp(p.Num("gap", 0.5), 0, 5));
        }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", DefaultColors), ParamSpec.MaxColors);
                c.Bg = p.Color("bg", "#000000");
                c.RowTime = EffectSupport.Clamp(p.Num("rowTime", 0.14), 0.02, 2);
                c.Fade = EffectSupport.Clamp(p.Num("fade", 0.45), 0.05, 4);
                c.Gap = EffectSupport.Clamp(p.Num("gap", 0.5), 0, 5);
                c.Up = p.Bool("upwards", false);
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            LedPoint[] leds = SceneKit.SceneLeds(ctx);   // a strip's LEDs by their place along it, as the scene effects read them: an upright strip showed one color, a ring two mirrored halves
            byte[] rgb = ctx.Rgb;
            int rows;
            if (leds.Length == 0) return;
            RowOf(leds[0], ctx.Zone, out rows);
            double runLength = rows * c.RowTime + c.Gap;
            double t = ctx.T % runLength;   // never below 0: the layer clock starts at 0
            int pass = (int)Math.Floor(ctx.T / runLength);
            int n = c.Colors.Count;                           // Take() never returns an empty list
            double rise = Math.Min(0.06, c.RowTime * 0.6);   // a row lights over a few frames, then fades; the steps stay crisp
            // A run's rows go on fading after the next run has begun when the fade outlasts the gap (a long Fade, a
            // short Gap): before, only the current run was drawn, so every row still glowing went dark in the
            // frame the next run started - the reference keyboard's 98 keys at once with Fade at 4 s (the
            // same class as Dissolve once: a stage that cuts off what it started). The runs that can still show are
            // drawn oldest first, each one's rows over what is left of the ones before. The cap of 40
            // drops nothing visible: a run older than those drawn (the current one and 40 before it) still glows only
            // when 40 runs fit into the fade, and then at least 39 newer runs that have risen lie over it at that LED -
            // the j-th of them leaves age / fade < (j + 1) / 40 of what lies under it, so less than 40! / 40^39 (about
            // 3e-15) of the old run shows: not one byte. The runs from before T = 0 as well (pass - m
            // below 0): the effect is one loop from its first frame on, so a trigger's pass that starts over at T = 0
            // shows the glow the end of the last pass left instead of cutting it off.
            int back = (int)Math.Min(40, Math.Ceiling(((rows - 1) * c.RowTime + c.Fade) / runLength));
            for (int i = 0; i < leds.Length; i++)
            {
                int dummy;
                int row = RowOf(leds[i], ctx.Zone, out dummy);
                int idx = c.Up ? (rows - 1 - row) : row;
                double lit = idx * c.RowTime;                 // when the front reaches this row
                double m0 = c.Bg[0], m1 = c.Bg[1], m2 = c.Bg[2];
                for (int m = back; m >= 0; m--)
                {
                    double age = t + m * runLength - lit;
                    if (age < 0 || age > c.Fade) continue;
                    double k = Math.Min(1.0, age / rise) * (1.0 - age / c.Fade);
                    int[] col = c.Colors[(((pass - m) % n) + n) % n];
                    m0 += (col[0] - m0) * k; m1 += (col[1] - m1) * k; m2 += (col[2] - m2) * k;
                }
                int o = i * 3;
                rgb[o] = (byte)m0; rgb[o + 1] = (byte)m1; rgb[o + 2] = (byte)m2;   // truncated like ColorMath.Mix: a single run gives the very bytes it gave before
            }
        }
    }
}
