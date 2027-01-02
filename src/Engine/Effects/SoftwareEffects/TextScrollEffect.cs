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
    /// A message scrolls across a keyboard or a matrix in a 3 x 5 pixel font: the LEDs form a grid of columns (key units
    /// on a keyboard - the reference 16-inch one is 17 wide; a matrix's cells) and logical rows, each character takes
    /// three columns plus one blank, and the text runs from right to left (or the other way). Upper-case letters, digits
    /// and common punctuation; a letter with a mark (the Turkish ones among them) falls back to its base letter
    /// (Font3x5.Normalize). Approximated in-device as the text colors running past.
    /// </summary>
    public class TextScrollEffect : EffectBase, IHardwareApproximation, IRowsEffect, IContentPass
    {
        static readonly string[] DefaultColors = { "#00e5ff", "#ff2fd0" };

        static readonly ParamSpec[] _params =
        {
            // every character the font draws (Font3x5: it has " _ and ♥ too) and what happens to the
            // others - the list stopped at @, and a capital, a letter's base letter and a space were the code's alone to know
            ParamSpec.Text("text", "Text", "HELLO WORLD", "The message to scroll.").InGroup("Shape"),
            // and fewer of them where the text passes too fast for its steps (Approximate)
            ParamSpec.Colors("colors", "Text colors", DefaultColors, "The text runs through these colors.").InGroup("Colors"),
            // LEDs and rows of LEDs: the text scrolls on a matrix as well as on a keyboard (IRowsEffect),
            // and "the Esc/F row" was a six-row keyboard's - the rule itself is Render's: row = the LED's row - the offset
            EffectSupport.Background("#000000", "Color of the LEDs around the letters."),
            EffectSupport.Speed(1.0, "Scroll speed: 1 = about four columns per second."),
            ParamSpec.Number("rowOffset", "Top row", 0, 0, 1, 1, "", "0 = the top five rows, 1 = one row lower.").InGroup("Shape"),
            ParamSpec.Bool("reverse", "Left to right", false, "Scroll the other way.").InGroup("Motion"),
            ParamSpec.Number("gap", "Gap", 6, 0, 30, 1, "columns", "Blank columns before the text comes around again.").InGroup("Shape")
        };

        class Cfg : EffectConfig
        {
            public int[] Glyphs; public List<int[]> Colors; public int[] Bg; public double Speed; public int RowOffset, Gap; public bool LeftToRight;
            public int TotalCols;
            public double Board;   // the board's width in columns (key units on a keyboard, cells on a matrix)
            public byte[] Tmp = new byte[3];
        }

        public override string Id { get { return "textScroll"; } }
        public override string Name { get { return "Scrolling text"; } }
        public override string Description { get { return "Your own message scrolls across the LEDs in a pixel font."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>
        /// The text colors in the order a LED meets them - the colors run along the text from its first letter, which
        /// passes a LED first right to left and last left to right (Render) - carried past by the wave.
        /// The list order was played both ways: left to right the device ran through the colors backwards.
        /// At the stream's pace: one loop is the text passing a LED (its colors, lit two thirds of the
        /// time for the gaps between the letters) and the dark run of the gap and the board after it - the effect's pass,
        /// 16.75 s for "HELLO WORLD" on the reference keyboard -, and the wave carries it across the zone as fast as the letters cross
        /// it (the board's columns of the loop's). It flickered the colors every 0.9 s with two loops across the zone.
        /// Where the text passes too fast for every color - a lit color and the dark after it take
        /// the ticks that reach them (DeviceProgram.ReachTicks) -, fewer of the colors play, spread evenly over the list with
        /// the first kept (EffectSupport.Spread), one at the least: the most whose loop is the stream's.
        /// </summary>
        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            List<int[]> list = EffectSupport.Take(p.Colors("colors", DefaultColors), DeviceProgram.MaxSteps / 2);
            int[] bg = p.Color("bg", "#000000");
            double colsPerSecond = 4.0 * p.Num("speed", 1.0);   // as Render and CycleSeconds
            string text = p.Str("text", "HELLO WORLD"); if (string.IsNullOrEmpty(text)) text = " ";
            int textCols = text.Length * Font3x5.Advance;
            double board = BoardColumns(zone), loopCols = textCols + p.Int("gap", 6) + Math.Ceiling(board);
            int dark = EffectSupport.Units((loopCols - textCols) / colsPerSecond);   // the gap and the board go by in the dark
            int loop = EffectSupport.Units(textCols / colsPerSecond) + dark;          // the stream's loop, in whole ticks
            DeviceProgram prog = null;
            for (int k = list.Count; k >= 1; k--)
            {
                List<int[]> colors = EffectSupport.Spread(list, k);
                if (p.Bool("reverse", false)) { colors = new List<int[]>(colors); colors.Reverse(); }
                int[] shares = EffectSupport.ShareLoop(textCols / colsPerSecond, colors.Count);
                prog = new DeviceProgram();
                for (int i = 0; i < colors.Count; i++)
                {
                    int[] col = colors[i];
                    int on = shares[i] / DeviceProgram.TickUnits >= 2 ? (int)Math.Round(shares[i] / DeviceProgram.TickUnits * 2 / 3.0) * DeviceProgram.TickUnits : shares[i];
                    prog.Steps.Add(new ProgramStep(col[0], col[1], col[2], on));
                    if (on < shares[i]) prog.Steps.Add(new ProgramStep(bg[0], bg[1], bg[2], shares[i] - on));
                }
                if (prog.Steps.Count < DeviceProgram.MaxSteps) prog.Steps.Add(new ProgramStep(bg[0], bg[1], bg[2], dark));
                else prog.Steps[prog.Steps.Count - 1].Duration += dark;   // (eight colors fill the 16 steps: the last gap takes it)
                EffectSupport.StartFromLastStep(prog);
                if (EffectSupport.FitsLoop(prog, loop)) break;
            }
            EffectSupport.WaveToward(prog.Wave, p.Bool("reverse", false) ? 1 : -1, 0, board / loopCols);
            EffectSupport.FitProgram(prog);
            return prog;
        }

        static int[] Compile(string text)
        {
            if (string.IsNullOrEmpty(text)) text = " ";
            var g = new int[text.Length];
            for (int i = 0; i < text.Length; i++) g[i] = Font3x5.Glyph(Font3x5.Normalize(text[i]));
            return g;
        }

        /// <summary>
        /// Whether pixel (col, row) of the scrolling strip is part of a letter (the strip past the text is the blank gap).
        /// The strip is laid on the LEDs in the order it comes in: scrolling right to left, column 0 is the left edge of
        /// the first letter and the columns run rightwards; scrolling left to right, column 0 is the right edge of the
        /// last letter and the columns run leftwards. Either way the text reads left to right on the LEDs.
        /// </summary>
        static bool Lit(Cfg c, int col, int row, int textCols)
        {
            if (col < 0 || col >= textCols) return false;
            int gi = col / Font3x5.Advance, within = col % Font3x5.Advance;
            int glyph = c.Glyphs[c.LeftToRight ? c.Glyphs.Length - 1 - gi : gi];
            int px = c.LeftToRight ? Font3x5.Width - 1 - within : within;
            return within < Font3x5.Width && Font3x5.Pixel(glyph, px, row);
        }

        /// <summary>
        /// The columns the letters are laid out on: the zone's width - key units on a keyboard (the
        /// constant 17.64 before, one keyboard's), cells on a matrix (its grid's columns: its size,
        /// which a matrix may give in any units, until then) - so a 3-column glyph covers 3 cells there too. No zone (a
        /// pass counted without one): no board, the text and its gap alone. The text is drawn on a
        /// keyboard or a matrix only (IRowsEffect: the zones' resolvers leave it out of a strip and a single light, and
        /// with it the trigger and sequence editors' times), so the columns this gave a strip (17.64 for 52 LEDs) and a
        /// single light were never used; they went, and so did Render's middle row for a zone without rows.
        /// </summary>
        static double BoardColumns(ZoneInfo zone)
        {
            return zone != null ? Math.Max(1.0, EffectSupport.CellsAcross(zone)) : 0;
        }

        /// <summary>
        /// The message has scrolled past once (in from one side, out at the other). The user's
        /// message is content (IContentPass): a trigger's "once" plays it to its end however long it is - a pass of an
        /// animation counts only up to 30 s.
        /// </summary>
        public override double CycleSeconds(EffectParams p, ZoneInfo zone)
        {
            string text = p.Str("text", "HELLO WORLD"); if (string.IsNullOrEmpty(text)) text = " ";
            int cols = text.Length * Font3x5.Advance + p.Int("gap", 6) + (int)Math.Ceiling(BoardColumns(zone));
            return cols / (4.0 * p.Num("speed", 1.0));
        }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                EffectParams p = ctx.Params;
                c.Glyphs = Compile(p.Str("text", "HELLO WORLD"));
                c.Colors = EffectSupport.Take(p.Colors("colors", DefaultColors), ParamSpec.MaxColors);
                c.Bg = p.Color("bg", "#000000");
                c.Speed = p.Num("speed", 1.0);
                c.RowOffset = p.Int("rowOffset", 0) != 0 ? 1 : 0;
                c.Gap = p.Int("gap", 6);
                c.LeftToRight = p.Bool("reverse", false);
                c.Board = BoardColumns(ctx.Zone);
                c.TotalCols = c.Glyphs.Length * Font3x5.Advance + c.Gap + (int)Math.Ceiling(c.Board);   // the text plus the width of the board
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            LedPoint[] leds = ctx.Leds;
            byte[] rgb = ctx.Rgb;
            double boardCols = c.Board;
            double shift = ctx.T * c.Speed * 4.0;   // columns scrolled so far
            int textCols = c.Glyphs.Length * Font3x5.Advance;
            for (int i = 0; i < leds.Length; i++)
            {
                int o = i * 3;
                int row = leds[i].Row - c.RowOffset;
                if (row < 0 || row >= Font3x5.Height) { ColorMath.Set(rgb, o, c.Bg, 1.0); continue; }
                double keyCol = leds[i].X * boardCols;   // key-unit column of this LED
                // Position of this column inside the scrolling strip. Right to left (the default) the strip moves left, the
                // first letter starting at the left edge; left to right it moves right, the last letter starting at the
                // right edge - the first frame already shows text (an effect card, a short trigger), and the rest comes in
                // from the far side. (the two were swapped - the default moved right and
                // "Left to right" moved left, the opposite of the option, of this class's description and of the in-device
                // version, which Approximate sends the other way.)
                double pos = c.LeftToRight ? (shift - keyCol + boardCols) : (keyCol + shift);
                // below 0 only for a LED a hair outside the zone's 0..1 while the strip has hardly moved: a package may put a
                // key's centre up to a millionth of its units past an edge (PackageValidator)
                double strip = pos % c.TotalCols; if (strip < 0) strip += c.TotalCols;
                // A LED sits between two strip columns most of the time: it shows both, weighted by how far the
                // strip has moved on, so the letters slide across the LEDs instead of hopping one column at a time.
                int col = (int)Math.Floor(strip);
                double frac = strip - col;
                int col1 = col + 1; if (col1 >= c.TotalCols) col1 -= c.TotalCols;
                bool lit0 = Lit(c, col, row, textCols), lit1 = Lit(c, col1, row, textCols);
                double k = (lit0 ? 1.0 - frac : 0.0) + (lit1 ? frac : 0.0);
                if (k <= 0.002) { ColorMath.Set(rgb, o, c.Bg, 1.0); continue; }
                // the colors run along the text from its first letter, whichever way it scrolls
                int at = lit0 ? col : col1;
                double along = c.LeftToRight ? textCols - 1 - at : at;
                ColorMath.Gradient(c.Colors, along / (double)Math.Max(1, textCols), c.Tmp, 0);
                rgb[o] = (byte)(c.Bg[0] + (c.Tmp[0] - c.Bg[0]) * k);
                rgb[o + 1] = (byte)(c.Bg[1] + (c.Tmp[1] - c.Bg[1]) * k);
                rgb[o + 2] = (byte)(c.Bg[2] + (c.Tmp[2] - c.Bg[2]) * k);
            }
        }
    }
}
