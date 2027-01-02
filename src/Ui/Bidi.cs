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
using System.Globalization;

namespace RgbManagerForMsiLaptops.Ui
{
    /// <summary>
    /// The order a line is drawn in when it holds Arabic, Hebrew, Persian or Urdu: those run from right to left, the
    /// numbers and the Latin words in them from left to right. The rules are those of Unicode (UAX #9), for one line without
    /// embedding marks - no text of the app has them. Four things are kinder than the rules: a minus in front of a number stays in
    /// front of it, quotation marks hold together what is between them, as brackets do, a Latin word that begins with a number
    /// ("24-light-bar") is one word, and behind a separator - a comma, a colon, a dash, the dot between two things - a number
    /// goes with the word after it ("RGB, 24 lights").
    /// </summary>
    public static class Bidi
    {
        enum Kind : byte { L, R, AL, EN, AN, ES, ET, CS, NSM, WS, ON }

        /// <summary>A piece of a line of one direction.</summary>
        public struct Piece { public int From, Length; public bool RightToLeft; }

        static bool IsHebrew(int c) { return (c >= 0x590 && c < 0x600) || (c >= 0xFB1D && c < 0xFB50); }
        static bool IsArabic(int c) { return (c >= 0x600 && c < 0x900) || (c >= 0xFB50 && c < 0xFE00) || (c >= 0xFE70 && c <= 0xFEFC); }
        /// <summary>0: neither; else a number for each of the two scripts, and none of another's (Shaper.ScriptOf).</summary>
        internal static int ScriptOf(int c)
        {
            if (c < 0x590) return 0;
            if (c == 0x60C || c == 0x61B || c == 0x61F || c == 0x640) return Shaper.Any;   // the comma, the semicolon, the question mark
            return IsHebrew(c) ? 1 : IsArabic(c) ? 2 : 0;
        }

        /// <summary>The text has letters or marks that run from right to left.</summary>
        public static bool Needed(string text)
        {
            foreach (char c in text) if (c >= 0x590 && (IsHebrew(c) || IsArabic(c))) return true;
            return false;
        }

        /// <summary>
        /// A box of lines that are English whatever the app's language - a log, the text of a file -: each begins where its first
        /// letter says, though the app's language runs from right to left. Set around what measures and draws such a line.
        /// </summary>
        internal static bool ByFirstLetter;

        /// <summary>
        /// Where the line begins: at the right (true) when the app's language does and the line has any letter of that direction,
        /// in another language when its first letter has it. A line of nothing but Latin letters and numbers begins at the left.
        /// </summary>
        public static bool FromRight(string text)
        {
            if (!Needed(text)) return false;
            if (Application.RightToLeft && !ByFirstLetter) return true;
            foreach (char c in text) { Kind k = Of(c); if (k == Kind.R || k == Kind.AL) return true; if (k == Kind.L) return false; }
            return false;
        }

        static Kind Of(char c)
        {
            if (c < 128)
            {
                if (c >= '0' && c <= '9') return Kind.EN;
                if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z')) return Kind.L;
                switch (c)
                {
                    case '+': case '-': return Kind.ES;
                    case '#': case '$': case '%': return Kind.ET;
                    case ',': case '.': case '/': case ':': return Kind.CS;
                    default: return c <= ' ' ? Kind.WS : Kind.ON;
                }
            }
            if (c == 0xA0 || c == 0x60C) return Kind.CS;
            if (c == 0xB0 || c == 0x20AC || c == 0x2030 || c == 0x2032 || c == 0x2033 || c == 0x66A || (c >= 0xA2 && c <= 0xA5)) return Kind.ET;
            if (c == 0x2212) return Kind.ES;
            if (c == 0x200C || c == 0x200D) return Kind.NSM;   // the joiners go with the letter before them
            if (c == 0x200E) return Kind.L;
            if (c == 0x200F) return Kind.R;
            if ((c >= 0x660 && c <= 0x669) || c == 0x66B || c == 0x66C) return Kind.AN;
            if (c >= 0x6F0 && c <= 0x6F9) return Kind.EN;
            switch (CharUnicodeInfo.GetUnicodeCategory(c))
            {
                case UnicodeCategory.NonSpacingMark: case UnicodeCategory.EnclosingMark: return Kind.NSM;
                case UnicodeCategory.SpaceSeparator: case UnicodeCategory.LineSeparator: case UnicodeCategory.ParagraphSeparator: return Kind.WS;
                case UnicodeCategory.UppercaseLetter: case UnicodeCategory.LowercaseLetter: case UnicodeCategory.TitlecaseLetter: case UnicodeCategory.ModifierLetter:
                case UnicodeCategory.OtherLetter: case UnicodeCategory.LetterNumber: case UnicodeCategory.SpacingCombiningMark:
                    return IsHebrew(c) ? Kind.R : IsArabic(c) ? Kind.AL : Kind.L;
                default: return IsHebrew(c) ? Kind.R : c == 0x61B || c == 0x61F || c == 0x6D4 ? Kind.AL : Kind.ON;
            }
        }

        static bool Number(Kind k) { return k == Kind.EN || k == Kind.AN; }

        /// <summary>The depth of each letter: even = from left to right, odd = from right to left.</summary>
        static byte[] Levels(string text, bool fromRight)
        {
            int n = text.Length;
            var k = new Kind[n];
            for (int i = 0; i < n; i++) k[i] = Of(text[i]);
            // a sign in front of a number is part of it
            for (int i = 0; i + 1 < n; i++) if (k[i] == Kind.ES && k[i + 1] == Kind.EN && (i == 0 || k[i - 1] == Kind.WS || k[i - 1] == Kind.ON)) k[i] = Kind.EN;
            // a number that a Latin word begins with is part of the word
            for (int i = 0; i < n; i++)
            {
                if (k[i] != Kind.EN) continue;
                int end = i; while (end < n && (k[end] == Kind.EN || k[end] == Kind.ES || k[end] == Kind.CS)) end++;
                if (end < n && k[end] == Kind.L) for (int j = i; j < end; j++) k[j] = Kind.L;
                i = end - 1;
            }
            Kind side = fromRight ? Kind.R : Kind.L;

            // the rules of the weak ones
            Kind before = side, strong = side;
            for (int i = 0; i < n; i++) { if (k[i] == Kind.NSM) k[i] = before; before = k[i]; }
            for (int i = 0; i < n; i++)
            {
                if (k[i] == Kind.L || k[i] == Kind.R || k[i] == Kind.AL) strong = k[i];
                else if (k[i] == Kind.EN && strong == Kind.AL) k[i] = Kind.AN;
            }
            for (int i = 0; i < n; i++) if (k[i] == Kind.AL) k[i] = Kind.R;
            for (int i = 1; i + 1 < n; i++)
                if (k[i - 1] == k[i + 1] && ((k[i] == Kind.ES && k[i - 1] == Kind.EN) || (k[i] == Kind.CS && Number(k[i - 1])))) k[i] = k[i - 1];
            for (int i = 0; i < n; i++)
            {
                if (k[i] != Kind.ET) continue;
                int end = i; while (end < n && k[end] == Kind.ET) end++;
                if ((i > 0 && k[i - 1] == Kind.EN) || (end < n && k[end] == Kind.EN)) for (int j = i; j < end; j++) k[j] = Kind.EN;
                i = end - 1;
            }
            strong = side;
            for (int i = 0; i < n; i++)
            {
                if (fromRight && NumberOfTheNext(text, k, i)) strong = Kind.R;
                if (k[i] == Kind.ES || k[i] == Kind.ET || k[i] == Kind.CS) k[i] = Kind.ON;
                if (k[i] == Kind.L || k[i] == Kind.R) strong = k[i]; else if (k[i] == Kind.EN && strong == Kind.L) k[i] = Kind.L;
            }

            // brackets and quotation marks: both take the direction of what is between them
            var open = new List<int>();
            for (int i = 0; i < n; i++)
            {
                if (k[i] != Kind.ON) continue;
                char c = text[i];
                int pair = -1;
                if (c == '"') pair = open.FindLastIndex(o => text[o] == '"');
                else { int at = ")]}»".IndexOf(c); if (at >= 0) { char other = "([{«"[at]; pair = open.FindLastIndex(o => text[o] == other); } }
                if (pair >= 0) { int from = open[pair]; open.RemoveRange(pair, open.Count - pair); Pair(k, from, i, side); }
                else if ("\"([{«".IndexOf(c) >= 0) open.Add(i);
            }

            // what is left takes the direction of its two neighbors where they agree, else the line's
            for (int i = 0; i < n; i++)
            {
                if (k[i] != Kind.WS && k[i] != Kind.ON) continue;
                int end = i; while (end < n && (k[end] == Kind.WS || k[end] == Kind.ON)) end++;
                Kind a = i == 0 ? side : Strong(k[i - 1]), b = end == n ? side : Strong(k[end]);
                for (int j = i; j < end; j++) k[j] = a == b ? a : side;
                i = end - 1;
            }
            var level = new byte[n];
            for (int i = 0; i < n; i++)
                level[i] = (byte)(fromRight ? (k[i] == Kind.R ? 1 : 2) : k[i] == Kind.L ? 0 : k[i] == Kind.R ? 1 : 2);
            for (int i = n - 1; i >= 0 && char.IsWhiteSpace(text[i]); i--) level[i] = (byte)(fromRight ? 1 : 0);
            return level;
        }
        /// <summary>At this comma or other separator: a space, a number and a word from right to left come after it.</summary>
        static bool NumberOfTheNext(string text, Kind[] k, int at)
        {
            if (",،:;·-–—+".IndexOf(text[at]) < 0 || at + 2 >= k.Length || k[at + 1] != Kind.WS || k[at + 2] != Kind.EN) return false;
            int i = at + 2; while (i < k.Length && k[i] != Kind.L && k[i] != Kind.R) i++;
            return i < k.Length && k[i] == Kind.R;
        }
        static Kind Strong(Kind k) { return k == Kind.L ? Kind.L : Kind.R; }   // a number counts as the direction around it
        static void Pair(Kind[] k, int from, int to, Kind side)
        {
            bool other = false;
            for (int i = from + 1; i < to; i++)
            {
                if (k[i] == Kind.WS || k[i] == Kind.ON) continue;
                if (Strong(k[i]) == side) { k[from] = k[to] = side; return; }
                other = true;
            }
            if (!other) return;
            Kind before = side;
            for (int i = from - 1; i >= 0; i--) if (k[i] != Kind.WS && k[i] != Kind.ON) { before = Strong(k[i]); break; }
            // a quotation is one thing, whatever stands before it: "Fire" keeps both its marks
            k[from] = k[to] = before != side || side == Kind.R && k[from + 1] == Kind.L && k[to - 1] == Kind.L ? (side == Kind.R ? Kind.L : Kind.R) : side;
        }

        /// <summary>The line in pieces of one direction each, as they stand from left to right.</summary>
        public static List<Piece> Pieces(string text)
        {
            var all = new List<Piece>();
            if (text.Length == 0) return all;
            bool fromRight = FromRight(text);
            byte[] level = Levels(text, fromRight);
            var depth = new List<int>();
            int top = 0;
            for (int i = 0; i < text.Length;)
            {
                int end = i; while (end < text.Length && level[end] == level[i]) end++;
                all.Add(new Piece { From = i, Length = end - i, RightToLeft = (level[i] & 1) != 0 }); depth.Add(level[i]);
                top = Math.Max(top, level[i]);
                i = end;
            }
            // from the deepest on, what is that deep or deeper is turned around
            for (int d = top; d >= 1; d--)
                for (int i = 0; i < all.Count; i++)
                {
                    if (depth[i] < d) continue;
                    int end = i; while (end < all.Count && depth[end] >= d) end++;
                    all.Reverse(i, end - i); depth.Reverse(i, end - i);
                    i = end - 1;
                }
            return all;
        }
    }
}
