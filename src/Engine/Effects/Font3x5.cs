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
    /// A 3 x 5 pixel font for the text scroller (a laptop keyboard has six key rows - the reference one too -, so five
    /// rows of pixels plus one spare). Glyphs are 15-bit masks: row 0 (top) in the highest three bits, the left column
    /// in the highest bit of each row. Letters are upper-case only; a letter with a mark (the Turkish ones among them)
    /// falls back to its base letter (Normalize).
    /// </summary>
    public static class Font3x5
    {
        public const int Width = 3, Height = 5, Advance = 4;   // one blank column between glyphs

        static readonly Dictionary<char, int> _glyphs = Build();

        static Dictionary<char, int> Build()
        {
            var d = new Dictionary<char, int>();
            Add(d, 'A', "010", "101", "111", "101", "101");
            Add(d, 'B', "110", "101", "110", "101", "110");
            Add(d, 'C', "011", "100", "100", "100", "011");
            Add(d, 'D', "110", "101", "101", "101", "110");
            Add(d, 'E', "111", "100", "110", "100", "111");
            Add(d, 'F', "111", "100", "110", "100", "100");
            Add(d, 'G', "011", "100", "101", "101", "011");
            Add(d, 'H', "101", "101", "111", "101", "101");
            Add(d, 'I', "111", "010", "010", "010", "111");
            Add(d, 'J', "001", "001", "001", "101", "010");
            Add(d, 'K', "101", "101", "110", "101", "101");
            Add(d, 'L', "100", "100", "100", "100", "111");
            Add(d, 'M', "101", "111", "111", "101", "101");
            Add(d, 'N', "110", "101", "101", "101", "101");
            Add(d, 'O', "010", "101", "101", "101", "010");
            Add(d, 'P', "110", "101", "110", "100", "100");
            Add(d, 'Q', "010", "101", "101", "110", "011");
            Add(d, 'R', "110", "101", "110", "101", "101");
            Add(d, 'S', "011", "100", "010", "001", "110");
            Add(d, 'T', "111", "010", "010", "010", "010");
            Add(d, 'U', "101", "101", "101", "101", "111");
            Add(d, 'V', "101", "101", "101", "101", "010");
            Add(d, 'W', "101", "101", "111", "111", "101");
            Add(d, 'X', "101", "101", "010", "101", "101");
            Add(d, 'Y', "101", "101", "010", "010", "010");
            Add(d, 'Z', "111", "001", "010", "100", "111");
            Add(d, '0', "111", "101", "101", "101", "111");
            Add(d, '1', "010", "110", "010", "010", "111");
            Add(d, '2', "111", "001", "111", "100", "111");
            Add(d, '3', "111", "001", "111", "001", "111");
            Add(d, '4', "101", "101", "111", "001", "001");
            Add(d, '5', "111", "100", "111", "001", "111");
            Add(d, '6', "111", "100", "111", "101", "111");
            Add(d, '7', "111", "001", "010", "010", "010");
            Add(d, '8', "111", "101", "111", "101", "111");
            Add(d, '9', "111", "101", "111", "001", "111");
            Add(d, ' ', "000", "000", "000", "000", "000");
            Add(d, '.', "000", "000", "000", "000", "010");
            Add(d, ',', "000", "000", "000", "010", "100");
            Add(d, '!', "010", "010", "010", "000", "010");
            Add(d, '?', "110", "001", "010", "000", "010");
            Add(d, '-', "000", "000", "111", "000", "000");
            Add(d, ':', "000", "010", "000", "010", "000");
            Add(d, '\'', "010", "010", "000", "000", "000");
            Add(d, '"', "101", "101", "000", "000", "000");
            Add(d, '/', "001", "001", "010", "100", "100");
            Add(d, '+', "000", "010", "111", "010", "000");
            Add(d, '=', "000", "111", "000", "111", "000");
            Add(d, '(', "010", "100", "100", "100", "010");
            Add(d, ')', "010", "001", "001", "001", "010");
            Add(d, '<', "001", "010", "100", "010", "001");
            Add(d, '>', "100", "010", "001", "010", "100");
            Add(d, '&', "010", "101", "010", "101", "011");
            Add(d, '*', "101", "010", "111", "010", "101");
            Add(d, '_', "000", "000", "000", "000", "111");
            Add(d, '#', "101", "111", "101", "111", "101");
            Add(d, '%', "101", "001", "010", "100", "101");
            Add(d, '@', "010", "101", "111", "100", "011");
            Add(d, '♥', "000", "101", "111", "111", "010");
            return d;
        }

        static void Add(Dictionary<char, int> d, char c, params string[] rows)
        {
            int mask = 0;
            for (int r = 0; r < Height; r++)
                for (int x = 0; x < Width; x++)
                    mask = (mask << 1) | (rows[r][x] == '1' ? 1 : 0);
            d[c] = mask;
        }

        /// <summary>
        /// Upper-cases, maps a letter with a mark to its base letter (Turkish ç ğ ı İ ö ş ü â î û, and é, à, ñ ...) and
        /// turns every other character the font has no glyph for into a space. Scrolling text draws its letters through
        /// this, and Morse code sends them through it (MorseEffect.Build). Only ç ğ ı İ ö ş ü were
        /// mapped: â î û - Turkish too ("hâlâ", "kâr") - and every other letter with a mark were drawn as a space; a letter
        /// whose decomposition (Unicode's form D) starts with a letter of the font takes that letter now.
        /// </summary>
        public static char Normalize(char c)
        {
            switch (c)
            {
                case 'ç': case 'Ç': return 'C';
                case 'ğ': case 'Ğ': return 'G';
                case 'ı': case 'İ': return 'I';   // (a plain 'i' becomes 'I' below, as every other letter; the dotless ı has no decomposition)
                case 'ö': case 'Ö': return 'O';
                case 'ş': case 'Ş': return 'S';
                case 'ü': case 'Ü': return 'U';
                case 'â': case 'Â': return 'A';
                case 'î': case 'Î': return 'I';
                case 'û': case 'Û': return 'U';
            }
            c = char.ToUpperInvariant(c);
            if (_glyphs.ContainsKey(c)) return c;
            // another letter with a mark: its base letter where the font has it. (Called when a text is read, never in a
            // frame: the decomposition makes a string.) A half of a surrogate pair - an emoji's - cannot be decomposed on
            // its own: String.Normalize throws on it, and it is a space as every character without a glyph
            string parts;
            try { parts = c.ToString().Normalize(System.Text.NormalizationForm.FormD); }
            catch (ArgumentException) { return ' '; }
            return parts.Length > 1 && char.IsLetter(parts[0]) && _glyphs.ContainsKey(parts[0]) ? parts[0] : ' ';   // (a letter: "≠" is "=" and a mark, not an equals sign)
        }

        /// <summary>15-bit glyph mask of a (normalised) character; 0 for a space / unknown character.</summary>
        public static int Glyph(char c)
        {
            int m;
            return _glyphs.TryGetValue(c, out m) ? m : 0;
        }

        /// <summary>true when the pixel (column 0..2, row 0..4) of the glyph is lit.</summary>
        public static bool Pixel(int glyph, int column, int row)
        {
            if (column < 0 || column >= Width || row < 0 || row >= Height) return false;
            int bit = (Height - 1 - row) * Width + (Width - 1 - column);
            return ((glyph >> bit) & 1) != 0;
        }
    }

    /// <summary>
    /// Digits written across the keys of a keyboard or the cells of a matrix, 3 x 5 of them each (Font3x5): the
    /// clock's large digits and the number every gauge can show (GaugeDisplay.Number).
    /// </summary>
    public static class LargeDigits
    {
        /// <summary>The columns so many digits take, one free column between two of them.</summary>
        public static int WidthOf(int digits) { return digits * Font3x5.Advance - 1; }

        /// <summary>The columns of a zone: key widths, or a matrix's cells.</summary>
        public static int Columns(ZoneInfo zone) { return zone.Is2D ? (int)Math.Round(EffectSupport.CellsAcross(zone)) : 0; }

        /// <summary>Whether a zone can show so many digits: five rows, columns enough, and a LED of its own under every key.</summary>
        public static bool Fit(ZoneInfo zone, int digits)
        {
            return zone != null && zone.Is2D && zone.Rows >= Font3x5.Height && Columns(zone) >= WidthOf(digits) && (zone.Layout == null || !zone.Layout.SharesLeds);
        }

        /// <summary>
        /// Where so many digits have their place: the columns from `from` on and the row they begin in - the part of the zone
        /// the layer covers where they fit into that, else a keyboard's main keys without the numpad, else the whole zone.
        /// </summary>
        public static void Room(RenderContext ctx, int digits, out int from, out int columns, out int top)
        {
            int all = Columns(ctx.Zone), rows = ctx.Zone.Rows;
            from = 0; columns = (int)(all * EffectSupport.MainWidth(ctx.Zone)); top = (rows - Font3x5.Height) / 2;
            if (columns < WidthOf(digits)) columns = all;
            if (ctx.Mask == null) return;
            int c0 = all, c1 = -1, r0 = rows, r1 = -1;
            foreach (int i in ctx.Mask)
            {
                if (i < 0 || i >= ctx.Leds.Length) continue;
                LedPoint p = ctx.Leds[i];
                int col = (int)Math.Floor(p.X * all);
                c0 = Math.Min(c0, col); c1 = Math.Max(c1, col); r0 = Math.Min(r0, p.Row); r1 = Math.Max(r1, p.Row);
            }
            if (c1 - c0 + 1 < WidthOf(digits) || r1 - r0 + 1 < Font3x5.Height) return;
            from = c0; columns = c1 - c0 + 1; top = r0 + (r1 - r0 + 1 - Font3x5.Height) / 2;
        }

        /// <summary>
        /// Which digit of the number lies over a LED, counted from the left: 0 .. digits - 1, -1 = none. The number begins in
        /// the column `left` and the row `top`, with zeros in front where it has fewer digits. A letter key
        /// stands in the one column its middle is in - the rows of a keyboard are set off against each other, and with every
        /// column a key reaches into the two sides of a 0 grew together -, a wide key shows what any of its columns
        /// holds. colonAfter: so many digits are followed by a colon, two columns wide (its
        /// two points answer `digits`); 0 = no colon.
        /// </summary>
        public static int At(ZoneInfo zone, LedPoint led, int number, int digits, int left, int top, int colonAfter)
        {
            int columns = Columns(zone), colon = colonAfter * Font3x5.Advance;
            int from = (int)Math.Floor(led.X * columns), to = from;
            if ((led.Left + led.Right) * columns > 1.3) { from = (int)Math.Floor((led.X - led.Left) * columns + 0.4); to = (int)Math.Floor((led.X + led.Right) * columns - 0.4); }
            for (int col = from; col <= to; col++)
            {
                int x = col - left, y = led.Row - top;
                if (colon > 0 && x >= colon)
                {
                    if (x < colon + 2) { if (x == colon && (y == 1 || y == 3)) return digits; continue; }
                    x -= 2;
                }
                if (x < 0 || x >= WidthOf(digits) || x % Font3x5.Advance == Font3x5.Width) continue;
                int d = x / Font3x5.Advance, rest = number;
                for (int k = digits - 1; k > d; k--) rest /= 10;
                if (Font3x5.Pixel(Font3x5.Glyph((char)('0' + rest % 10)), x % Font3x5.Advance, y)) return d;
            }
            return -1;
        }
    }
}
