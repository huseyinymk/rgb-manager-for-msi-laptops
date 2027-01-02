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
using System.Text;
using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// What a command answers: plain lines, and tables whose columns stand under each other. Colors and
    /// emphasis are the terminal's, where it has them (Color): the same text without them reads as well, and is what a
    /// script or a file gets.
    /// </summary>
    public sealed class CommandOutput
    {
        const string Reset = "\x1b[0m";
        readonly StringBuilder _text = new StringBuilder();
        public readonly bool Color;
        /// <summary>How many columns a line of the terminal has; a longer text is broken where LineBreaks says.</summary>
        readonly int _width;

        public CommandOutput(bool color, int width) { Color = color; _width = Math.Max(40, width); }

        public override string ToString() { return _text.ToString(); }

        public void Line(string text = "") { _text.Append(text).Append('\n'); }

        /// <summary>A text as it is, its line ends with it.</summary>
        public void Text(string text) { _text.Append(text); }

        /// <summary>A heading.</summary>
        public void Head(string text) { if (_text.Length > 0) Line(); Line(Bold(text)); }

        /// <summary>A text broken to the terminal's width, each line this far in.</summary>
        public void Paragraph(string text, int indent = 0)
        {
            foreach (string l in Wrap(text, _width - indent)) Line(new string(' ', indent) + l);
        }

        /// <summary>A question whose answer is typed after it: what does not fit into one line goes before it.</summary>
        public string Question(string text)
        {
            const int Typed = 6;
            List<string> lines = Wrap(text, _width - Typed);
            for (int i = 0; i < lines.Count - 1; i++) Line(lines[i]);
            return lines[lines.Count - 1];
        }

        public string Bold(string s) { return Color ? "\x1b[1m" + s + Reset : s; }
        public string Dim(string s) { return Color && s.Length > 0 ? "\x1b[2m" + s + Reset : s; }
        public string Good(string s) { return Color ? "\x1b[32m" + s + Reset : s; }
        public string Bad(string s) { return Color ? "\x1b[31m" + s + Reset : s; }

        /// <summary>"#ff8000" with a patch of the color before it, where the terminal has colors.</summary>
        public string Swatch(string hex)
        {
            int[] c = RgbManagerForMsiLaptops.Engine.EffectParams.ParseHex(hex);
            if (!Color || c == null) return hex;
            return "\x1b[48;2;" + c[0].ToString(CultureInfo.InvariantCulture) + ";" + c[1].ToString(CultureInfo.InvariantCulture) + ";" + c[2].ToString(CultureInfo.InvariantCulture) + "m  " + Reset + " " + hex;
        }

        /// <summary>
        /// Rows under each other, each column as wide as its widest text; the last one is broken to what is left of the line,
        /// its further lines under its first.
        /// </summary>
        public void Table(IList<string[]> rows, int indent = 2)
        {
            if (rows.Count == 0) return;
            int columns = 0;
            foreach (string[] r in rows) columns = Math.Max(columns, r.Length);
            var widths = new int[columns];
            foreach (string[] r in rows) for (int i = 0; i < r.Length - 1; i++) widths[i] = Math.Max(widths[i], Visible(r[i]));
            foreach (string[] r in rows)
            {
                var line = new StringBuilder(new string(' ', indent));
                int at = indent;
                for (int i = 0; i < r.Length - 1; i++)
                {
                    line.Append(r[i]).Append(' ', widths[i] - Visible(r[i]) + 2);
                    at += widths[i] + 2;
                }
                string last = r[r.Length - 1] ?? "";
                // a column squeezed to nothing starts a line of its own
                if (_width - at < 24 && Visible(last) > _width - at) { _text.Append(line.ToString().TrimEnd()).Append('\n'); at = indent + 4; line.Clear().Append(' ', at); }
                bool first = true;
                foreach (string l in Wrap(last, _width - at))
                {
                    _text.Append(first ? line.ToString() : new string(' ', at)).Append(l).Append('\n');
                    first = false;
                }
            }
        }

        /// <summary>The columns a text takes: a color's own signs take none.</summary>
        static int Visible(string s)
        {
            int n = 0;
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '\x1b') { while (i < s.Length && s[i] != 'm') i++; continue; }
                n += LineBreaks.Columns(s[i]);
            }
            return n;
        }

        static List<string> Wrap(string text, int width)
        {
            var lines = new List<string>();
            if (width < 10) width = 10;
            foreach (string part in (text ?? "").Split('\n'))
            {
                if (Visible(part) <= width) { lines.Add(part); continue; }
                var line = new StringBuilder();
                int at = 0;
                foreach (LineBreaks.Piece p in LineBreaks.Pieces(part))
                {
                    int w = Visible(p.Text), gap = p.Space ? 1 : 0;
                    if (at > 0 && at + gap + w > width) { lines.Add(line.ToString()); line.Clear(); at = 0; }
                    if (at > 0 && p.Space) { line.Append(' '); at++; }
                    line.Append(p.Text); at += w;
                }
                lines.Add(line.ToString());
            }
            return lines;
        }
    }

    /// <summary>A command that is refused, in words for who typed it. Code: 1 = it could not be done, 2 = it was not understood.</summary>
    sealed class CommandException : Exception
    {
        public readonly int Code;
        public CommandException(string message, int code = 1) : base(message) { Code = code; }
    }
}
