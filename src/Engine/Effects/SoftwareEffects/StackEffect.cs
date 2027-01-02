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
    /// Stack: blocks drop from the top one at a time and pile up from the bottom, each in its own color. When the
    /// pile reaches the top the whole stack flashes and clears, and it starts again. What it shows is the pile the drops
    /// have built, not a function of the time (Snake's trail and the cell games keep what they built too),
    /// which is what makes this one feel like a game of falling blocks rather than a light pattern.
    /// State: A = the well, one entry per cell (column + row × columns, row 0 at the bottom): the color index of the
    /// block in it + 1, 0 = empty; B[0] = the falling block's column (-1 = none falling), B[1] = its row, B[2] = its color
    /// index, B[3] = the color index + 1 of the block that landed last (0 = none since the well was cleared); LastT = time
    /// of the next drop step; Tag = the drop steps the clear flash has left (six, 0.16 / speed s each).
    /// </summary>
    public class StackEffect : EffectBase, IHardwareApproximation
    {
        /// <summary>
        /// The rows of a single light's well, which nobody sees whole: as many as the reference
        /// keyboard's key rows, six blocks to a column before the flash. The well of one cell it had - a block, the six
        /// steps of the flash, again - was the flash color two thirds of the time (66.6 % of the logo's frames near white).
        /// </summary>
        const int OneLightRows = 6;
        static readonly string[] DefaultColors = { "#00c8ff", "#ffb400", "#ff2a5a", "#46ff64", "#b464ff" };

        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Block colors", DefaultColors, "Each dropping block takes the next color.").InGroup("Colors"),
            EffectSupport.Background("#050505", "Color of the empty board."),
            ParamSpec.Color("flash", "Clear flash", "#ffffff", "Color of the flash when the stack clears.").InGroup("Colors"),
            EffectSupport.Speed(1.0, "How fast the blocks fall."),
            // the automatic count by the zone's kind (EffectSupport.AutoColumns), not "the bar" of one laptop
            ParamSpec.Number("columns", "Columns", 0, 0, 60, 1, "", "Columns of the board (0 = automatic).").InGroup("Fine tuning")
        };

        class Cfg : EffectConfig
        {
            public List<int[]> Colors; public int[] Bg, Flash;
            public double Speed; public int Cols, Rows;
            public int[] Cx, Cy;               // LED index → column / row, resolved once per LED set
            public LedPoint[] Leds;
            public bool Single;                // a single light: the well as a whole (SingleLight)
        }

        public override string Id { get { return "stack"; } }
        public override string Name { get { return "Stack"; } }
        public override string Description { get { return "Blocks fall and pile up until the stack is full, then it flashes and clears."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>In-device version: the block colors in turn, then the clear flash (white by default) and a reset to the empty well.</summary>
        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            // as many block colors as the program holds beside its flash and its empty well (16 - 2): cut
            // to 6, colors 7 and on fell as blocks in the stream but never showed in Hardware mode, with 8 steps left unused
            List<int[]> colors = EffectSupport.Take(p.Colors("colors", DefaultColors), DeviceProgram.MaxSteps - 2);
            int[] bg = p.Color("bg", "#050505"), flash = p.Color("flash", "#ffffff");
            double speed = p.Num("speed", 1.0);
            int per = EffectSupport.Units(0.55 / speed);
            var prog = new DeviceProgram();
            foreach (int[] col in colors) prog.Steps.Add(new ProgramStep(col[0], col[1], col[2], per));
            prog.Steps.Add(new ProgramStep(flash[0], flash[1], flash[2], EffectSupport.Units(0.12)));
            prog.Steps.Add(new ProgramStep(bg[0], bg[1], bg[2], EffectSupport.Units(0.4 / speed)));
            EffectSupport.StartFromLastStep(prog);
            // the pattern climbs the zone. A strip has one row: a wave up it put all its LEDs in step
            // (the whole strip changed as one, where the stream drops each block on a LED of its own), so there the phases
            // are scattered along it, as Confetti's are
            bool rows = zone != null && zone.Is2D;
            EffectSupport.WaveToward(prog.Wave, rows ? 0 : 1, rows ? -1 : 0, rows ? 1.0 : 6.0);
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
                c.Colors = EffectSupport.Take(p.Colors("colors", DefaultColors), ParamSpec.MaxColors);
                c.Bg = p.Color("bg", "#050505");
                c.Flash = p.Color("flash", "#ffffff");
                c.Speed = p.Num("speed", 1.0);
                // one column is allowed, as the slider offers it: a well one column wide still fills from
                // the bottom and clears when full - on a keyboard every block lights a whole key row, on one row of
                // LEDs the well is one cell (a block, the flash, again). The floor of 2 played an explicit 1 as two
                // columns, and a single light (automatic: its one LED) ran a well of two to show one of them.
                c.Cols = EffectSupport.ColumnsOf(p, "columns", ctx);
                // A strip is ONE row of LEDs: a well of one row, so every block that lands lights its LED and the whole
                // fill is seen (before, the well had three rows there and only the middle one was on the LEDs:
                // the first and the last third of every fill happened out of sight). A single
                // light's well is OneLightRows deep, and the light shows it as a whole (SingleLight).
                c.Single = ctx.Leds.Length == 1;
                c.Rows = c.Single ? OneLightRows : ctx.Zone.Is2D ? ctx.Zone.Rows : 1;
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            LedPoint[] leds = SceneKit.SceneLeds(ctx);   // a strip's LEDs by their place along it, as the scene effects read them: an upright strip showed one color, a ring two mirrored halves
            byte[] rgb = ctx.Rgb;
            if (leds.Length == 0) return;
            int cols = c.Cols, rows = c.Rows;
            if (!object.ReferenceEquals(c.Leds, leds) || c.Cx == null || c.Cx.Length != leds.Length)
            {
                c.Leds = leds;
                c.Cx = new int[leds.Length]; c.Cy = new int[leds.Length];
                for (int i = 0; i < leds.Length; i++)
                {
                    c.Cx[i] = (int)EffectSupport.Clamp((int)(leds[i].X * cols), 0, cols - 1);
                    // row 0 is the bottom of the well, so a taller stack reaches further up the zone
                    c.Cy[i] = (int)EffectSupport.Clamp(rows - 1 - (int)(leds[i].Y * rows), 0, rows - 1);
                }
            }
            EffectState st = ctx.State;
            // A = the stack: one entry per cell holding the color index + 1 (0 = empty)
            if (st.A == null || st.A.Length != cols * rows) { st.A = new double[cols * rows]; st.B = null; }
            if (st.B == null || st.B.Length < 4) { st.B = new double[4]; st.B[0] = -1; st.B[2] = -1; st.LastT = ctx.T; st.Tag = 0; }   // the falling block and the last one that landed (see the class)

            double step = 0.16 / c.Speed;
            if (st.LastT > ctx.T + 5 || st.LastT < ctx.T - 5) st.LastT = ctx.T;
            int guard = 0;
            while (ctx.T >= st.LastT && guard++ < 64)
            {
                st.LastT += step;
                if (st.Tag > 0) { st.Tag--; if (st.Tag == 0) { for (int i = 0; i < st.A.Length; i++) st.A[i] = 0; st.B[3] = 0; } continue; }
                if (st.B[0] < 0)
                {
                    // spawn a block above a column that still has room: a few random picks, then the first free one
                    // from a random start (with one column per LED, random picks alone miss the last free columns
                    // more often than not, and the well flashed before it was full)
                    int tries = 0, col;
                    do { col = st.Rnd.Next(cols); tries++; } while (Height(st.A, col, cols, rows) >= rows && tries < 8);
                    if (Height(st.A, col, cols, rows) >= rows)
                    {
                        int start = st.Rnd.Next(cols);
                        col = -1;
                        for (int n = 0; n < cols; n++) { int cand = (start + n) % cols; if (Height(st.A, cand, cols, rows) < rows) { col = cand; break; } }
                    }
                    if (col < 0) { st.Tag = 6; continue; }   // the well is full: flash
                    // a single light's blocks take the colors in turn - all it shows of the stack is
                    // the color of each block that lands, and the device's version plays them in turn (Approximate); a block
                    // of a random color made a random walk round the colors there. Elsewhere a block takes a random one.
                    int count = Math.Max(1, c.Colors.Count);
                    st.B[0] = col; st.B[1] = rows; st.B[2] = c.Single ? ((int)st.B[2] + 1 + count) % count : st.Rnd.Next(count);
                }
                else
                {
                    st.B[1] -= 1;
                    int col = (int)st.B[0];
                    int land = Height(st.A, col, cols, rows);
                    if (st.B[1] <= land)
                    {
                        if (land < rows) { st.A[land * cols + col] = st.B[2] + 1; st.B[3] = st.B[2] + 1; }
                        st.B[0] = -1;
                    }
                }
            }

            double flashK = st.Tag > 0 ? 1.0 : 0.0;
            // the falling block glides one row over each step (its row of record is where the step left it; it sits
            // between two rows in the meantime and never below the landing height), instead of hopping row to row
            double glide = ColorMath.Clamp01(1.0 - (st.LastT - ctx.T) / step);
            int fallCol = (int)st.B[0], fallCi = (int)st.B[2];
            double fallY = st.B[1] - glide;
            if (fallCol >= 0) { int land = Height(st.A, fallCol, cols, rows); if (fallY < land) fallY = land; }
            if (c.Single) { SingleLight(ctx, c, st, flashK > 0, fallCol, fallCi, fallY); return; }
            for (int i = 0; i < leds.Length; i++)
            {
                int col = c.Cx[i], row = c.Cy[i];
                int[] paint = null;
                double k = 1.0;
                if (flashK > 0) paint = c.Flash;
                else
                {
                    int v = (int)st.A[row * cols + col];
                    if (v > 0) paint = c.Colors[(v - 1) % c.Colors.Count];
                    else if (col == fallCol)
                    {
                        double dy = Math.Abs(row - fallY);
                        if (dy < 1.0) { paint = c.Colors[fallCi % c.Colors.Count]; k = 1.0 - dy; }
                    }
                }
                if (paint == null) ColorMath.Set(rgb, i * 3, c.Bg, 1.0);
                else ColorMath.Mix(rgb, i * 3, c.Bg, paint, k);
            }
        }

        /// <summary>
        /// A single light shows its well (OneLightRows deep, the columns as set) as a whole: in the
        /// color of the block that landed last, the brighter the fuller the well - 30 % and the share filled of the other 70:
        /// 42 % with the first of six blocks, full with the last -, a falling block coming into the light over its last row as it lands; the clear flash when the well is
        /// full, then the empty well's color. So the stack piles up, block by block in their colors, before every flash -
        /// 17.6 % of the time at the defaults (the well of one cell it had flashed two thirds of it, its blocks a step each).
        /// </summary>
        static void SingleLight(RenderContext ctx, Cfg c, EffectState st, bool flash, int fallCol, int fallCi, double fallY)
        {
            byte[] rgb = ctx.Rgb;
            if (flash) { ColorMath.Set(rgb, 0, c.Flash, 1.0); return; }
            int cells = c.Cols * c.Rows, filled = 0;
            for (int i = 0; i < st.A.Length; i++) if (st.A[i] > 0) filled++;
            double r = c.Bg[0], g = c.Bg[1], b = c.Bg[2];
            int last = (int)st.B[3];
            if (filled > 0 && last > 0)
            {
                int[] top = c.Colors[(last - 1) % c.Colors.Count];
                double k = 0.3 + 0.7 * filled / cells;
                r += (top[0] - r) * k; g += (top[1] - g) * k; b += (top[2] - b) * k;
            }
            if (fallCol >= 0)
            {
                // within a row of where it lands, the falling block comes in: the light goes over to its color, at the
                // brightness the well will have with it
                double dy = fallY - Height(st.A, fallCol, c.Cols, c.Rows);
                if (dy < 1.0)
                {
                    int[] block = c.Colors[fallCi % c.Colors.Count];
                    double k = 0.3 + 0.7 * Math.Min(cells, filled + 1) / cells, arrive = 1.0 - Math.Max(0.0, dy);
                    double br = c.Bg[0] + (block[0] - c.Bg[0]) * k, bgr = c.Bg[1] + (block[1] - c.Bg[1]) * k, bb = c.Bg[2] + (block[2] - c.Bg[2]) * k;
                    r += (br - r) * arrive; g += (bgr - g) * arrive; b += (bb - b) * arrive;
                }
            }
            rgb[0] = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(r)));
            rgb[1] = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(g)));
            rgb[2] = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(b)));
        }

        /// <summary>Number of filled cells at the bottom of a column (the height the next block lands on).</summary>
        static int Height(double[] stack, int col, int cols, int rows)
        {
            int h = 0;
            while (h < rows && stack[h * cols + col] > 0) h++;
            return h;
        }
    }
}
