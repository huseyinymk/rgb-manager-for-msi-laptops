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

namespace RgbManagerForMsiLaptops.Ui
{
    /// <summary>
    /// A small box under the mouse with a text that does not fit where it stands (a cut choice of a drop-down). It comes when the
    /// mouse has rested on the control for a moment and goes with it.
    /// </summary>
    public static class HoverBox
    {
        const int DelayMs = 450;
        static readonly Dictionary<Control, string> Texts = new Dictionary<Control, string>();
        static Timer _wait;
        static Control _for;
        static Box _box;
        public static readonly Color Back = Color.FromArgb(40, 44, 54), Fore = Color.White, Line = Color.Gray;

        static bool _active = true;
        /// <summary>false = no box comes up (the explain mode says more than they do).</summary>
        public static bool Active { get { return _active; } set { _active = value; if (!value) Hide(); } }
        public static string Of(Control c) { string s; return c != null && Texts.TryGetValue(c, out s) ? s : null; }
        /// <summary>null = none.</summary>
        public static void Set(Control c, string text)
        {
            if (c == null) return;
            if (string.IsNullOrEmpty(text)) { if (Texts.Remove(c)) { c.MouseEnter -= Entered; c.MouseLeave -= Left; c.MouseDown -= Pressed; c.Disposed -= Gone; } if (_for == c) Hide(); return; }
            if (!Texts.ContainsKey(c)) { c.MouseEnter += Entered; c.MouseLeave += Left; c.MouseDown += Pressed; c.Disposed += Gone; }
            Texts[c] = text;
            // given while the pointer is there already - a control finds out as the pointer comes that its text is cut, a list
            // at each row -: its moment begins now. The box came only when the pointer had left and come back
            Form f = c.FindForm();
            if (f != null && c.Visible && c.RectangleToWindow(new Rectangle(Point.Empty, c.Size)).Contains(f.MousePoint)) Entered(c, EventArgs.Empty);
        }
        static void Gone(object s, EventArgs e) { Set((Control)s, null); }
        static void Left(object s, EventArgs e) { Hide(); }
        static void Pressed(object s, MouseEventArgs e) { Hide(); }
        static void Entered(object s, EventArgs e)
        {
            Hide();
            if (!_active) return;
            _for = (Control)s;
            if (_wait == null) { _wait = new Timer { Interval = DelayMs }; _wait.Tick += delegate { Show(); }; }
            _wait.Start();
        }
        static void Hide() { if (_wait != null) _wait.Stop(); _for = null; if (_box != null) { Box b = _box; _box = null; b.Dispose(); } }
        static void Show()
        {
            _wait.Stop();
            Control c = _for;
            Form f = c != null && !c.IsDisposed && c.Visible ? c.FindForm() : null;
            string text = Of(c);
            if (f == null || text == null || f.MousePoint.X < 0) return;
            // (a 4K screen) the letters of what the box is for - the window's, at its
            // scale: the toolkit's default of 13 px was a third of the window's at 250 %
            var b = new Box { Text = text, Font = c.Font };
            int pad = b.Font.Height / 3;
            b.Size = new Size(Math.Min(f.Width - 4, b.Font.Measure(text) + 2 * pad + 2), b.Font.Height + pad);
            Point m = f.MousePoint;
            int y = m.Y + b.Font.Height + pad;
            if (y + b.Height > f.Height) y = m.Y - b.Height - pad;
            b.Location = new Point(Math.Max(2, Math.Min(f.Width - b.Width - 2, m.X)), Math.Max(2, y));
            _box = b;
            f.Controls.Add(b); b.BringToFront();
        }

        sealed class Box : Control
        {
            public Box() { TabStop = false; }
            public override bool HitTest(Point p) { return false; }   // the mouse stays with what is under it
            protected override void OnPaint(PaintEventArgs e)
            {
                using (var b = new SolidBrush(Back)) e.Graphics.FillRectangle(b, ClientRectangle);
                using (var p = new Pen(Line)) e.Graphics.DrawRectangle(p, 0.5f, 0.5f, Width - 1, Height - 1);
                TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Fore, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }
        }
    }
}
