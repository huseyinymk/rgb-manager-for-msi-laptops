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
using RgbManagerForMsiLaptops.Ui;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// One row of a menu: a text to click, one that opens more of them (Children), a line between two groups (Line), or the
    /// main brightness (Slider). What the tray's menu holds is said with these once; the app's own menu window shows them on
    /// Windows, the desktop's menu on Linux (TrayHost).
    /// </summary>
    public sealed class MenuEntry
    {
        public readonly string Text = "";
        public readonly Action Click;
        public bool Enabled = true, Bold, Checked, Line;
        public List<MenuEntry> Children;
        /// <summary>The row is a slider from 0 to 100 %: what it stands at, and what a new value does (true = let go there).</summary>
        public Func<double> Value;
        public Action<double, bool> SetValue;
        MenuEntry() { }
        public MenuEntry(string text, Action click) { Text = text; Click = click; }
        public static MenuEntry Separator() { return new MenuEntry { Line = true }; }
        public bool IsSlider { get { return Value != null; } }
    }

    /// <summary>
    /// A menu in the app's look, a window of its own beside the pointer: the tray icon's. A row with more behind it opens a second
    /// one at its side. It goes when something in it is chosen, with Esc, and when another window comes to the front. UI thread only.
    /// </summary>
    public sealed class MenuWindow : Form
    {
        // logical px: a row, the room above and below the line between two groups, the slider's row
        const int RowH = 20, LineH = 5, SliderH = 35, MinW = 100;

        readonly List<MenuEntry> _rows;
        readonly MenuWindow _parent;
        readonly List<Rectangle> _places = new List<Rectangle>();
        readonly Dictionary<MenuEntry, SliderControl> _sliders = new Dictionary<MenuEntry, SliderControl>();
        readonly bool _checks;      // a row of it can be ticked: room for the mark before the texts
        MenuWindow _child;
        int _hot = -1, _open = -1;  // the row under the pointer or the arrow keys; the one whose rows the second window shows
        Timer _later;               // a row with more behind it opens a moment after the pointer came to it
        readonly Timer _follow;     // a slider follows its value while the menu is open

        public MenuWindow(List<MenuEntry> rows) : this(rows, null) { }
        MenuWindow(List<MenuEntry> rows, MenuWindow parent)
        {
            Kind = FormKind.Menu;
            TakesFocus = parent == null;   // the second one leaves the keys with the first
            _rows = rows; _parent = parent;
            BackColor = Theme.Panel; ForeColor = Theme.Text; Font = Theme.Body;
            foreach (MenuEntry r in rows) if (r.Checked) _checks = true;
            foreach (MenuEntry r in rows)
            {
                if (!r.IsSlider) continue;
                var s = new SliderControl { Label = r.Text, Minimum = 0, Maximum = 100, Step = 1, Unit = "%", DefaultValue = 100, BackColor = Theme.Panel, Enabled = r.Enabled };
                s.SetValueSilent(r.Value() * 100);
                MenuEntry row = r;
                s.ValueChanged += delegate { row.SetValue(s.Value / 100.0, false); };
                s.ValueCommitted += delegate { row.SetValue(s.Value / 100.0, true); };
                _sliders[r] = s;
                Controls.Add(s);
            }
            // the value changed elsewhere while the menu is open (a key of the keyboard, the screen's brightness it follows): the
            // slider shows it - not while it is being dragged, when it is the slider that changes it
            if (_sliders.Count > 0)
            {
                _follow = new Timer { Interval = 100 };
                _follow.Tick += delegate
                {
                    foreach (KeyValuePair<MenuEntry, SliderControl> kv in _sliders)
                    {
                        if (kv.Value.Capture) continue;
                        double v = kv.Key.Value() * 100;
                        if (Math.Abs(kv.Value.Value - v) >= 0.5) kv.Value.SetValueSilent(v);
                    }
                };
                _follow.Start();
            }
            Place();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { if (_follow != null) _follow.Dispose(); if (_later != null) _later.Dispose(); }
            base.Dispose(disposing);
        }

        int TextX { get { return Theme.S(_checks ? 26 : 7); } }
        Font FontOf(MenuEntry r) { return r.Bold ? Theme.Bold(13) : Theme.Body; }

        /// <summary>The rows' places and the window's size, from their texts.</summary>
        void Place()
        {
            int w = Theme.S(MinW), y = Theme.S(1);
            foreach (MenuEntry r in _rows)
                w = Math.Max(w, r.IsSlider ? Theme.S(254) : r.Line ? 0 : TextX + UiUtil.Measure(r.Text, FontOf(r)).Width + Theme.S(r.Children != null ? 40 : 24));
            foreach (MenuEntry r in _rows)
            {
                int h = Theme.S(r.Line ? LineH : r.IsSlider ? SliderH : RowH);
                var at = new Rectangle(Theme.S(1), y, w - 2 * Theme.S(1), h);
                _places.Add(at);
                if (r.IsSlider) _sliders[r].SetBounds(TextX, y + (h - Theme.S(28)) / 2, w - TextX - Theme.S(7), Theme.S(28));   // its label starts where the rows' texts do
                y += h;
            }
            ClientSize = new Size(w, y + Theme.S(1));
        }

        /// <summary>Opens above and to the left of a point of the screen, as a menu over the taskbar does; inside the screen.</summary>
        public void ShowAt(Point p)
        {
            Rectangle screen = Application.Platform.ScreenAt(p);
            int x = p.X - Width >= screen.X ? p.X - Width : p.X, y = p.Y - Height >= screen.Y ? p.Y - Height : p.Y;
            OpenAt(new Point(x, y), screen);
            Activate();
        }

        void OpenAt(Point at, Rectangle screen)
        {
            Open();
            Host.SetLocation(new Point(Math.Max(screen.X, Math.Min(at.X, screen.Right - Width)), Math.Max(screen.Y, Math.Min(at.Y, screen.Bottom - Height))));
            Show();
        }

        /// <summary>UI shots: the second menu of a row, beside this one.</summary>
        internal MenuWindow TestOpenRow(int row) { OpenRow(row); return _child; }

        // ---- the second window ----

        void OpenRow(int i)
        {
            if (_open == i) return;
            CloseChild();
            if (i < 0 || _rows[i].Children == null || !_rows[i].Enabled) return;
            _open = i;
            _child = new MenuWindow(_rows[i].Children, this);
            Point here = WindowToScreen(ClientRectangle).Location;
            Rectangle screen = Application.Platform.ScreenAt(here);
            int right = here.X + Width - Theme.S(2), left = here.X - _child.Width + Theme.S(2);
            _child.OpenAt(new Point(Mirrored ? (left >= screen.X ? left : right) : right + _child.Width <= screen.Right ? right : left, here.Y + _places[i].Y - Theme.S(1)), screen);
            Invalidate();
        }

        void CloseChild()
        {
            _open = -1;
            MenuWindow c = _child; _child = null;
            if (c != null && !c.IsClosed) c.Close(CloseReason.None);
            Invalidate();
        }

        MenuWindow First { get { MenuWindow m = this; while (m._parent != null) m = m._parent; return m; } }
        bool AnyActive { get { return IsActive || (_child != null && _child.AnyActive); } }

        /// <summary>The whole menu goes.</summary>
        void End() { MenuWindow f = First; if (!f.IsClosed) f.Close(CloseReason.None); }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            // the other window of this menu may be the one that has come to the front: asked once it is
            Application.Post(delegate { MenuWindow f = First; if (!f.IsClosed && !f.AnyActive) f.End(); });
        }

        protected override void OnFormClosed(EventArgs e)
        {
            if (_later != null) _later.Stop();
            CloseChild();
            base.OnFormClosed(e);
        }

        // ---- the mouse and the keys ----

        int RowAt(Point p)
        {
            for (int i = 0; i < _places.Count; i++) if (_places[i].Contains(p)) return _rows[i].Line ? -1 : i;
            return -1;
        }

        void SetHot(int i)
        {
            if (_hot == i) return;
            _hot = i;
            Invalidate();
            if (_later == null) { _later = new Timer { Interval = 200 }; _later.Tick += delegate { _later.Stop(); if (_hot >= 0) OpenRow(_hot); }; }
            _later.Stop();
            if (i >= 0) _later.Start();
        }

        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); SetHot(RowAt(e.Location)); if (_parent != null) _parent.KeepOpen(); }
        /// <summary>The pointer is in the second window: the row it belongs to stays the lit one.</summary>
        void KeepOpen() { _hot = _open; if (_later != null) _later.Stop(); Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); SetHot(_open); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); Choose(RowAt(e.Location)); }

        void Choose(int i)
        {
            if (i < 0 || !_rows[i].Enabled || _rows[i].IsSlider) return;
            if (_rows[i].Children != null) { OpenRow(i); return; }
            Action click = _rows[i].Click;
            End();
            if (click != null) click();   // after the menu has gone: what is chosen may ask something in the app's window
        }

        void Step(int by)
        {
            // none lit yet: Up starts at the last row - from -1 it went to the one before the last
            for (int n = 0, i = _hot >= 0 ? _hot : by > 0 ? -1 : 0; n < _rows.Count; n++)
            {
                i = (i + by + _rows.Count) % _rows.Count;
                if (_rows[i].Line || !_rows[i].Enabled || _rows[i].IsSlider) continue;
                _hot = i; Invalidate();
                return;
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            MenuWindow m = this; while (m._child != null && m._child._hot >= 0) m = m._child;   // the one the arrows are in
            e.Handled = true;
            switch (Onward(e.KeyCode))
            {
                case Keys.Escape: if (_child != null) CloseChild(); else End(); break;
                case Keys.Down: m.Step(1); break;
                case Keys.Up: m.Step(-1); break;
                case Keys.Right: if (m._hot >= 0 && m._rows[m._hot].Children != null) { m.OpenRow(m._hot); if (m._child != null) m._child.Step(1); } break;
                case Keys.Left: if (m._parent != null) m._parent.CloseChild(); break;
                case Keys.Enter: case Keys.Space: m.Choose(m._hot); break;
                default: e.Handled = false; break;
            }
        }

        // ---- painting ----

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            using (var line = new Pen(Theme.Border, Theme.S(1)))
            using (var lit = new SolidBrush(Theme.Panel3))
            {
                for (int i = 0; i < _rows.Count; i++)
                {
                    MenuEntry r = _rows[i]; Rectangle at = _places[i];
                    if (r.Line) { float y = at.Y + at.Height / 2f; g.DrawLine(line, Theme.S(4), (float)Math.Floor(y) + 0.5f, Width - Theme.S(1), (float)Math.Floor(y) + 0.5f); continue; }
                    if (r.IsSlider) continue;
                    if (i == _hot && r.Enabled) g.FillRectangle(lit, at);
                    UiUtil.DrawText(g, r.Text, FontOf(r), new Rectangle(TextX, at.Y, at.Right - TextX, at.Height), r.Enabled ? Theme.Text : Theme.TextMuted, UiUtil.TfLeft);
                    if (r.Children != null)
                    {
                        float s = Theme.SF(10);
                        Glyphs.Draw(g, ButtonGlyph.ChevronRight, new RectangleF(at.Right - Theme.SF(16) - s / 2f, at.Y + (at.Height - s) / 2f, s, s), r.Enabled ? Theme.TextDim : Theme.TextMuted, Theme.SF(1.6));
                    }
                    if (!r.Checked) continue;
                    float b = Theme.SF(13), inset = Theme.SF(2.5);
                    var box = new RectangleF(Theme.SF(6.5), at.Y + (at.Height - b) / 2f, b, b);
                    Theme.FillRoundRect(g, box, Theme.SF(2), Theme.Accent);
                    Glyphs.Draw(g, ButtonGlyph.Check, new RectangleF(box.X + inset, box.Y + inset, b - 2 * inset, b - 2 * inset), Color.White, Theme.SF(1.6));
                }
                float half = Theme.S(1) / 2f;
                g.DrawRectangle(line, half, half, Width - 2 * half, Height - 2 * half);
            }
        }
    }
}
