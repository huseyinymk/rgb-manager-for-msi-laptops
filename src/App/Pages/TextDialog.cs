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
using System.Drawing;
using System.Text;
using System.Text.RegularExpressions;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>Settings › About › License, Third-party licenses: a long text to read, over the whole width. A dialog panel (ModalHost). UI thread only.</summary>
    public class TextDialog : DialogPanel
    {
        readonly DarkTextBox _text;
        readonly DarkButton _close;

        public TextDialog(string title, string text)
        {
            Title = title;
            Resizable = true;
            Size = Theme.SZ(960, 640);
            _text = new DarkTextBox();
            _text.Multiline = true; _text.ReadOnly = true;
            _text.Text = Flowing(text); _text.Centered = Headings(text);
            Controls.Add(_text);
            _close = new DarkButton(L.T("Close")); _close.AutoSizeToText = true; _close.Click += delegate { Close(); }; Controls.Add(_close);
            Explain.Set(_text, title, L.T("The text as its authors wrote it, in English."));
            Explain.Set(_close, L.T("Close"), L.T("Closes this window."));
            LayoutControls();
        }

        // a copyright line stands alone, and so do a point of a list and, after a finished sentence, a numbered one
        static readonly Regex Notice = new Regex(@"^(portions )?copyright\s*(\(c\)|©|\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex Point = new Regex(@"^[-*•]\s", RegexOptions.CultureInvariant);
        static readonly Regex Number = new Regex(@"^\(?\w{1,3}[.)]\s", RegexOptions.CultureInvariant);
        static readonly Regex Blank = new Regex(@"\n[ \t]*\n", RegexOptions.CultureInvariant);
        static readonly Regex Words = new Regex(@"\w", RegexOptions.CultureInvariant);

        static readonly Regex Heading = new Regex(@"^#+ (.+)$", RegexOptions.CultureInvariant);
        static readonly Regex Address = new Regex(@"\[([^\]]+)\]\((https://[^)]+)\)", RegexOptions.CultureInvariant);
        static readonly Regex Row = new Regex(@"^\| (.+) \|$", RegexOptions.CultureInvariant);
        static readonly Regex Link = new Regex(@"\[([^\]]+)\]\([^)]+\)", RegexOptions.CultureInvariant);

        /// <summary>
        /// A Markdown file as a text to read: a heading between two lines, a table's rows as a list without the table's head, a
        /// web address in brackets behind its words, no other mark. What stands in a block of its own - each of the licenses -
        /// stays as it is.
        /// </summary>
        internal static string Plain(string markdown)
        {
            string rule = new string('=', 100);
            var shown = new List<string>();
            bool block = false;
            foreach (string line in markdown.Replace("\r\n", "\n").Split('\n'))
            {
                if (line.StartsWith("```", StringComparison.Ordinal)) block = !block;
                else if (block) shown.Add(line);
                else if (line.StartsWith("|---", StringComparison.Ordinal)) shown.RemoveAt(shown.Count - 1);
                else
                {
                    string s = Link.Replace(Address.Replace(line, "$1 ($2)"), "$1");
                    shown.Add(Row.Replace(Heading.Replace(s, rule + "\n$1\n" + rule), m => "- " + m.Groups[1].Value.Replace(" | ", " - ")));
                }
            }
            return string.Join("\n", shown);
        }

        /// <summary>
        /// A license as the box wraps it: its file breaks the lines at some
        /// 70 letters, and the right half of a wide box stayed empty. The lines of a paragraph are put together again; no word of
        /// the text is changed. What is shown alone: the file itself stays as its authors wrote it.
        /// </summary>
        internal static string Flowing(string text)
        {
            var all = new StringBuilder();
            string before = "";
            foreach (string line in text.Replace("\r\n", "\n").Split('\n'))
            {
                string s = line.Trim();
                bool goesOn = before.Length >= 45 && s.Length > 0 && Words.IsMatch(before) && Words.IsMatch(s)
                              && !Notice.IsMatch(before) && !Notice.IsMatch(s) && !Point.IsMatch(s)
                              && !(".;:".IndexOf(before[before.Length - 1]) >= 0 && Number.IsMatch(s));
                if (all.Length > 0) all.Append(goesOn ? " " : "\r\n");
                all.Append(s);
                before = s;
            }
            return all.ToString();
        }

        /// <summary>
        /// The lines a license's file has in the middle of its 70 to 80 letters - its name, "Preamble", "TERMS AND
        /// CONDITIONS" -: they stand in the middle of the box too, not at its left edge like the text.
        /// </summary>
        internal static HashSet<string> Headings(string text)
        {
            var headings = new HashSet<string>(StringComparer.Ordinal);
            foreach (string part in Blank.Split(text.Replace("\r\n", "\n")))
            {
                // every line of the part is in the middle: one alone, or a few that begin at different places (a paragraph set in
                // from the left is as wide as its neighbours and begins where they do)
                string[] lines = part.Trim('\n').Split('\n');
                Func<string, int> room = l => l.Length - l.TrimStart().Length;
                if (Array.TrueForAll(lines, l => room(l) >= 10 && Math.Abs(room(l) + l.Trim().Length / 2.0 - 36) <= 6) && (lines.Length == 1 || Array.Exists(lines, l => room(l) != room(lines[0]))))
                    foreach (string l in lines) headings.Add(l.Trim());
            }
            return headings;
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); LayoutControls(); }

        void LayoutControls()
        {
            if (_close == null) return;
            int pad = Theme.S(12), gap = Theme.S(8);
            int w = ClientSize.Width, h = ClientSize.Height;
            if (w < 100 || h < 100) return;
            _close.Location = new Point(w - pad - _close.Width, h - pad - _close.Height);
            _text.SetBounds(pad, pad, w - pad * 2, _close.Top - gap - pad);
        }
    }
}
