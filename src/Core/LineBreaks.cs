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
using System.Linq;

namespace RgbManagerForMsiLaptops.Core
{
    /// <summary>
    /// Where a line of text may end, the same for the window (UiUtil.WrapLines) and the terminal (CommandOutput). At a space;
    /// and Chinese and Japanese, which have none between their words, between any two of their letters - but a line begins with
    /// no closing mark or small kana and ends with no opening bracket. Korean has spaces, and is broken at them. Thai has
    /// none either, but breaks between words only: its pack brings the words (Words).
    /// </summary>
    public static class LineBreaks
    {
        // closing brackets and quotation marks, stops, the long-vowel and repetition marks, the small kana
        const string NotFirst = "、。，．・：；？！゛゜ヽヾゝゞ々ー’”）〕］｝〉》」』】〗…‥％ぁぃぅぇぉっゃゅょゎァィゥェォッャュョヮヵヶ%,.:;?!)]}\"";
        const string NotLast = "‘“（〔［｛〈《「『【〖([{\"";

        /// <summary>The words of a script that writes them without spaces: a language pack's "_words", a space between them; null or empty: none.</summary>
        public static string Words
        {
            set
            {
                _words = new HashSet<string>((value ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);
                _longest = 0;
                foreach (string w in _words) _longest = Math.Max(_longest, w.Length);
            }
        }
        static HashSet<string> _words = new HashSet<string>();
        static int _longest;

        /// <summary>The text (one paragraph) in the pieces a line is made of; Space: a space stands before it, left out where a line begins with it.</summary>
        public static IEnumerable<Piece> Pieces(string text)
        {
            bool space = false;
            foreach (string word in text.Replace(" " + Again, Tied + Again).Split(' ').Select(w => w.Replace(Tied + Again, " " + Again)))
            {
                int from = 0;
                bool[] starts = WordStarts(word);
                for (int i = 1; i < word.Length; i++)
                    if (Between(word[i - 1], word[i]) || starts != null && starts[i]) { yield return new Piece { Text = word.Substring(from, i - from), Space = space }; from = i; space = false; }
                yield return new Piece { Text = word.Substring(from), Space = space };
                space = true;
            }
        }

        public struct Piece { public string Text; public bool Space; }

        const string Again = "\x0E46", Tied = "\x0001";   // Thai's sign for "the word before once more": a space before it, and never first in a line

        static bool Thai(char c) { return c >= '\x0E00' && c <= '\x0E7F'; }

        /// <summary>
        /// Where a Thai word begins behind another one, null without any: each stretch of Thai letters is cut into the known
        /// words that leave the fewest letters over, and of those into the fewest. A letter left over stays with what is before it.
        /// </summary>
        static bool[] WordStarts(string s)
        {
            if (_longest == 0 || !s.Any(Thai)) return null;
            var starts = new bool[s.Length];
            for (int from = 0; from < s.Length; from++)
            {
                if (!Thai(s[from])) continue;
                int end = from;
                while (end < s.Length && Thai(s[end])) end++;
                int n = end - from;
                var cost = new int[n + 1];   // from here to the end: letters left over, then words
                var take = new int[n];       // the length of the word that begins here, 0: a letter left over
                for (int i = n - 1; i >= 0; i--)
                {
                    cost[i] = cost[i + 1] + 1000;
                    for (int l = Math.Min(_longest, n - i); l > 0; l--)
                        if (cost[i + l] + 1 < cost[i] && _words.Contains(s.Substring(from + i, l))) { cost[i] = cost[i + l] + 1; take[i] = l; }
                }
                for (int i = 0; i < n; i += Math.Max(1, take[i]))
                    if (i > 0 && take[i] > 0) starts[from + i] = true;
                from = end;
            }
            return starts;
        }

        static bool Between(char a, char b)
        {
            return (Ideographic(a) || Ideographic(b)) && NotFirst.IndexOf(b) < 0 && NotLast.IndexOf(a) < 0;
        }

        /// <summary>Kana, Chinese characters, their punctuation and the full-width forms.</summary>
        static bool Ideographic(char c)
        {
            return c >= '\x3000' && c <= '\x30FF' || c >= '\x3400' && c <= '\x4DBF' || c >= '\x4E00' && c <= '\x9FFF' || c >= '\xF900' && c <= '\xFAFF' || c >= '\xFF01' && c <= '\xFF60';
        }

        /// <summary>The columns a letter takes in a terminal: two for a Chinese, Japanese or Korean one, none for a mark that stands on another letter.</summary>
        public static int Columns(char c)
        {
            if (char.IsLowSurrogate(c)) return 0;
            if (Ideographic(c) || c >= '\xAC00' && c <= '\xD7A3' || c >= '\x1100' && c <= '\x115F') return 2;
            UnicodeCategory kind = char.GetUnicodeCategory(c);
            return kind == UnicodeCategory.NonSpacingMark || kind == UnicodeCategory.EnclosingMark || kind == UnicodeCategory.Format ? 0 : 1;
        }
    }
}
