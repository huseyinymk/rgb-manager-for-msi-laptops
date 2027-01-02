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
using System.Drawing;
using RgbManagerForMsiLaptops.Ui;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// The developer's server names another address for a link than the app knows (Link): both, each with a button that opens it, how
    /// to tell whether it really moved, and the question. OK = confirmed. A dialog panel (ModalHost). UI thread only.
    /// </summary>
    public sealed class LinkDialog : DialogPanel
    {
        public LinkDialog(string known, string moved)
        {
            Title = L.T("Link change detected");
            int pad = Theme.S(20), gap = Theme.S(8), w = Theme.S(620);
            var mark = new Mark { Location = new Point(pad, pad) };
            Controls.Add(mark);
            int x = mark.Right + pad, y = pad;
            y = Place(L.T("Expected address:"), known, x, y, w - pad - x) + Theme.S(12);
            y = Place(L.T("Address from the server:"), moved, x, y, w - pad - x) + Theme.S(16);
            var advice = Paragraph(Advice, x, y, w - pad - x);
            y = advice.Bottom + Theme.S(20);

            DarkButton more = Button(L.T("More information"), delegate { Dialogs.Message(this, L.T("More information"), Why); }), cancel = Button(L.T("Cancel"), Close),
                confirm = Button(L.T("Confirm"), delegate { DialogResult = DialogResult.OK; Close(); });
            confirm.Primary = true;
            more.Location = new Point(pad, y);
            confirm.Location = new Point(w - pad - confirm.Width, y);
            cancel.Location = new Point(confirm.Left - gap - cancel.Width, y);
            Size = new Size(w, confirm.Bottom + pad);
            // Enter confirms nothing that was not looked at
            FirstFocus = cancel; OkButton = cancel;
        }

        /// <summary>How to tell whether an address really moved: here and in the terminal.</summary>
        public static string Advice
        {
            get { return L.T("Open the expected address first. If it does not open, or takes you to the second one, the link has really moved. If it still opens the project's own page, do not confirm."); }
        }

        /// <summary>Why the app asks, in the developer's own words.</summary>
        public static string Why
        {
            get
            {
                return L.T("The links in my projects are first asked of my own domain, yamakoglu.com. When an address changes, I can correct the link without publishing a new version.") + "\r\n\r\n"
                    + L.T("Normally my server answers with the expected address, and the page opens at once. If my user name changes, or the repository moves or is closed, I enter the new address on my server. The version you have does not know that address, so it asks you. A new address is not opened before you confirm it.") + "\r\n\r\n" + L.T("Once you confirm where the repository is now, its other links follow without a question.")
                    + "\r\n\r\n" + Installer.DeveloperName;
            }
        }

        /// <summary>An address under its name, and the button that opens it; gives where it ends.</summary>
        int Place(string name, string address, int x, int y, int width)
        {
            DarkButton open = Button(L.T("Open"), delegate { if (!UiUtil.OpenUrl(address)) Dialogs.Message(this, Title, L.T("The page could not be opened:") + " " + address); });
            open.AccessibleName = L.T("Open") + ": " + address;
            open.Location = new Point(x + width - open.Width, y);
            DarkLabel label = Paragraph(name, x, y, open.Left - Theme.S(12) - x);
            label.Dim = true;
            return Math.Max(open.Bottom, Paragraph(Lines(address, label.Width), x, label.Bottom, label.Width).Bottom);
        }

        /// <summary>The address in lines of this width: it has no spaces to be wrapped at, and what decides may stand at its end.</summary>
        static string Lines(string address, int width)
        {
            string lines = "", line = "";
            foreach (char c in address)
            {
                if (UiUtil.Measure(line + c, Theme.Body).Width > width)
                {
                    int cut = line.LastIndexOfAny(new[] { '/', '?', '&', '-' }) + 1;
                    if (cut == 0) cut = line.Length;
                    lines += line.Substring(0, cut) + "\r\n";
                    line = line.Substring(cut);
                }
                line += c;
            }
            return lines + line;
        }

        DarkLabel Paragraph(string text, int x, int y, int width)
        {
            var l = new DarkLabel { AutoSize = false, Wrap = true, Text = text };
            l.SetBounds(x, y, width, UiUtil.MeasureWrap(text, Theme.Body, width).Height + Theme.S(4));
            Controls.Add(l);
            return l;
        }

        DarkButton Button(string text, Action click)
        {
            var b = new DarkButton(text) { AutoSizeToText = true };
            b.Click += delegate { click(); };
            Controls.Add(b);
            return b;
        }

        /// <summary>The mark of the question: green, for a change that is nothing wrong by itself.</summary>
        sealed class Mark : DarkControl
        {
            public Mark() : base(false) { Size = Theme.SZ(40, 40); }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                float d = Width, w = d * 0.11f, x = (d - w) / 2;
                Theme.FillRoundRect(g, new RectangleF(0, 0, d, d), d / 2, Theme.Ok);
                Theme.FillRoundRect(g, new RectangleF(x, d * 0.22f, w, d * 0.35f), w / 2, Theme.Bg);
                Theme.FillRoundRect(g, new RectangleF(x, d * 0.67f, w, w), w / 2, Theme.Bg);
            }
        }
    }
}
