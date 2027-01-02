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
    /// Row of color swatches (wraps): click = edit with the picker (live), "+" = append, hover "x" or right-click = remove
    /// (minimum 1), drag = reorder. ColorsChanged fires live; ColorsCommitted after the picker closes / add / remove / reorder.
    /// Keyboard: the arrows choose a color (it is outlined then), Ctrl + an arrow moves it, Delete
    /// removes it, Enter or Space edits it (once a press, as a button), Plus adds a copy of the
    /// last one. Where the list takes several colors, "Themes" after the "+" opens the color themes (ColorThemes); the
    /// right arrow reaches it after the last color. The control sets its own Height from the number of rows. UI thread only.
    /// </summary>
    public class ColorListEditor : DarkControl, IExplainParts
    {
        readonly List<Color> _colors = new List<Color>();
        int _max = RgbManagerForMsiLaptops.Engine.ParamSpec.MaxColors;   // the color lists' limit until the owner sets its own (MaxColors)
        int _hover = -1, _press = -1, _drop = -1;
        // The color the keys act on, and whether a key chose it: only then it is outlined, so a click
        // or the window coming back leaves no mark (the app draws no focus rings). Enter and Space edited the
        // color under the pointer or else the first, and no key reached the others: a keyboard could edit one color of a
        // list and remove or move none.
        int _key;
        bool _keyShown;
        bool _hoverX, _hoverAdd, _dragging, _picking;
        bool _swallowUp;   // the mouse-down removed a swatch: the matching mouse-up must not act on whatever slid under the cursor
        Point _pressPt;
        // Enter and Space as a button reads them: Enter edits on its first key-down, Space as it
        // comes up, once a press (PressKeys). Every key-down edited, the keyboard's repeat too: Enter held opened the picker,
        // the picker took the next repeat for its own Enter and closed, and the one after it opened the picker again
        readonly PressKeys _pressKeys = new PressKeys();

        /// <summary>The color themes the list offers (null = none; a list of one color has none either).</summary>
        public ColorThemes Themes;
        PopupWindow _themesOpen;
        bool _hoverThemes, _pressThemes;
        bool HasThemes { get { return Themes != null && _max > 1; } }

        public event EventHandler ColorsChanged;
        public event EventHandler ColorsCommitted;

        public ColorListEditor() : base(true)
        {
            Cursor = CursorShape.Hand; Straight = true;   // the colors run over the lights from left to right
            _colors.Add(Color.Red);
            Size = Theme.SZ(240, 28);
            AccessibleRole = AccessibleRole.List;
        }

        /// <summary>What a screen reader reads as the list's value: its colors in order, the one the keys are on first named.</summary>
        internal override string AccValue
        {
            get
            {
                if (_colors.Count == 0) return "";
                int at = Math.Max(0, Math.Min(_colors.Count - 1, _key));
                return (at + 1) + "/" + _colors.Count + ": " + Theme.ToHex(_colors[at]) + " (" + string.Join(", ", HexList().ToArray()) + ")";
            }
        }

        /// <summary>Copy of the list. Setting replaces the colors (1..MaxColors) without raising events.</summary>
        public List<Color> Colors
        {
            get { return new List<Color>(_colors); }
            set
            {
                _colors.Clear();
                if (value != null) foreach (Color c in value) { if (_colors.Count >= _max) break; _colors.Add(c); }
                if (_colors.Count == 0) _colors.Add(Color.White);
                _hover = -1; _press = -1; _drop = -1; _dragging = false;
                if (_key >= _colors.Count) _key = _colors.Count - 1;
                FitHeight(); Invalidate();
            }
        }

        int Count { get { return _colors.Count; } }

        public int MaxColors
        {
            get { return _max; }
            set { _max = Math.Max(1, value); while (_colors.Count > _max) _colors.RemoveAt(_colors.Count - 1); if (_key >= _colors.Count) _key = _colors.Count - 1; FitHeight(); Invalidate(); }
        }

        public List<string> HexList()
        {
            var l = new List<string>();
            foreach (Color c in _colors) l.Add(Theme.ToHex(c));
            return l;
        }

        // ---- layout ----
        int Cell { get { return Theme.S(28); } }
        int Gap { get { return Theme.S(6); } }
        /// <summary>
        /// The remove button sits on a swatch's upper right corner and sticks out of it by this much. The control keeps
        /// that room free above its first row and to the right of its last column (found by reading and then
        /// looked at: the control began where the first row began, so the circle was drawn with its top cut off - and
        /// with its right side cut off wherever a row happened to end at the control's edge).
        /// </summary>
        int Over { get { return Theme.S(4); } }
        /// <summary>How far the swatches begin below the control's top (the row that hosts the control places it that much higher).</summary>
        public int TopInset { get { return Over; } }
        int PerRowFor(int width) { return Math.Max(1, (Math.Max(1, width - Over) + Gap) / (Cell + Gap)); }
        int PerRow { get { return PerRowFor(Width); } }
        bool ShowAdd { get { return _colors.Count < _max; } }
        int SlotCount { get { return _colors.Count + (ShowAdd ? 1 : 0); } }

        Rectangle SlotRect(int i)
        {
            int per = PerRow;
            int row = i / per, col = i % per;
            return new Rectangle(col * (Cell + Gap), Over + row * (Cell + Gap), Cell, Cell);
        }

        Rectangle XRect(int i)
        {
            Rectangle r = SlotRect(i);
            int d = Theme.S(14);
            return new Rectangle(r.Right - d + Theme.S(4), r.Y - Theme.S(4), d, d);
        }

        /// <summary>UI shots: is the remove button of every swatch inside the control, whatever the control's width (rows that end at its edge, rows that do not)?</summary>
        internal static string TestRemoveButtonInside()
        {
            using (var e = new ColorListEditor())
            {
                var five = new List<Color>();
                for (int i = 0; i < 5; i++) five.Add(Color.Red);
                e.Colors = five;
                for (int w = Theme.S(36); w <= Theme.S(220); w++)
                {
                    e.Width = w;   // (OnResize fits the height)
                    var all = new Rectangle(0, 0, e.Width, e.Height);
                    for (int i = 0; i < e.Count; i++) if (!all.Contains(e.XRect(i))) return "OUTSIDE the control at a width of " + w + " px (swatch " + (i + 1) + ")";
                }
                return "inside the control at every width";
            }
        }

        /// <summary>The "Themes" button: after the last slot, on a row of its own where that one has no room left.</summary>
        Rectangle ThemesRect(int width)
        {
            int w = Math.Min(width - Over, UiUtil.Measure(L.T("Themes"), Theme.Body).Width + Theme.S(36));
            int per = PerRowFor(width), row = (SlotCount - 1) / per, x = ((SlotCount - 1) % per + 1) * (Cell + Gap);
            if (x + w > width - Over) { row++; x = 0; }
            return new Rectangle(x, Over + row * (Cell + Gap), w, Cell);
        }

        bool IExplainParts.ExplainAt(Point client, out string key, out string title, out string text)
        {
            key = "themes"; title = L.T("Themes"); text = L.T("Ready colors, and the ones you saved.");
            return HasThemes && ThemesRect(Width).Contains(client);
        }

        internal void CloseThemes() { if (_themesOpen != null) _themesOpen.Dismiss(PopupCloseReason.Programmatic); }

        internal void OpenThemes()
        {
            if (!HasThemes || _themesOpen != null) return;
            _pressThemes = false;
            _themesOpen = Themes.Open(this, ThemesRect(Width), HexList(), delegate(List<Color> colors)
            {
                if (IsDisposed) return;
                Colors = colors;
                Changed(true);
            });
            if (_themesOpen.IsClosed) { _themesOpen = null; return; }
            _themesOpen.Dismissed += delegate { _themesOpen = null; if (!IsDisposed) Invalidate(); };
            Invalidate();
        }

        int SlotAt(Point p)
        {
            for (int i = 0; i < SlotCount; i++) if (SlotRect(i).Contains(p)) return i;
            return -1;
        }

        int InsertIndexAt(Point p)
        {
            int best = _colors.Count;
            for (int i = 0; i < _colors.Count; i++)
            {
                Rectangle r = SlotRect(i);
                if (p.Y < r.Y - Gap / 2) { best = i; break; }
                if (p.Y >= r.Y - Gap / 2 && p.Y < r.Bottom + Gap / 2 && p.X < r.X + r.Width / 2) { best = i; break; }
            }
            return best;
        }

        public override Size GetPreferredSize(Size proposedSize)
        {
            int w = proposedSize.Width > 0 ? proposedSize.Width : Width;
            int per = PerRowFor(w);
            int rows = Math.Max(1, (SlotCount + per - 1) / per);
            int bottom = Over + rows * (Cell + Gap) - Gap;
            return new Size(w, HasThemes ? Math.Max(bottom, ThemesRect(w).Bottom) : bottom);
        }

        void FitHeight()
        {
            int h = GetPreferredSize(new Size(Width, 0)).Height;
            if (Height != h) Height = h;
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); FitHeight(); }

        // ---- changes ----
        void Changed(bool commit)
        {
            Invalidate();
            if (ColorsChanged != null) ColorsChanged(this, EventArgs.Empty);
            if (commit && ColorsCommitted != null) ColorsCommitted(this, EventArgs.Empty);
        }

        void Add(Color c)
        {
            if (_colors.Count >= _max) return;
            _colors.Add(c);
            FitHeight();
            Changed(true);
        }

        void RemoveAt(int i)
        {
            if (_colors.Count <= 1 || i < 0 || i >= _colors.Count) return;
            _colors.RemoveAt(i);
            _hover = -1; _hoverX = false;
            if (_key >= _colors.Count) _key = _colors.Count - 1;
            FitHeight();
            Changed(true);
        }

        void MoveColor(int from, int to)
        {
            if (from < 0 || from >= _colors.Count) return;
            if (to > _colors.Count) to = _colors.Count;
            Color c = _colors[from];
            _colors.RemoveAt(from);
            if (to > from) to--;
            _colors.Insert(to, c);
            Changed(true);
        }

        void Edit(int i)
        {
            if (_picking || i < 0 || i >= _colors.Count) return;
            _picking = true;
            Color initial = _colors[i];
            int idx = i;
            Color? res = null;
            Capture = false;   // called from OnMouseUp: release the capture before the picker's nested loop (see ColorSwatch.OpenPicker)
            try
            {
                res = ColorPickerPopup.Pick(this, SlotRect(i), initial, delegate(Color c)
                {
                    if (idx < _colors.Count && _colors[idx].ToArgb() != c.ToArgb()) { _colors[idx] = c; Changed(false); }
                });
            }
            finally { _picking = false; }
            if (IsDisposed) return;   // binding replaced while the picker was open: the result is stale
            if (idx < _colors.Count)
            {
                Color final = res.HasValue ? res.Value : initial;
                if (_colors[idx].ToArgb() != final.ToArgb()) { _colors[idx] = final; Changed(false); }
            }
            Invalidate();
            if (ColorsCommitted != null) ColorsCommitted(this, EventArgs.Empty);
        }

        // ---- mouse ----
        void UpdateHover(Point p)
        {
            int s = SlotAt(p);
            bool onThemes = HasThemes && ThemesRect(Width).Contains(p);
            if (onThemes != _hoverThemes) { _hoverThemes = onThemes; Invalidate(); }
            bool hx = false, ha = false;
            if (s >= 0 && s < _colors.Count) hx = _colors.Count > 1 && XRect(s).Contains(p);
            else if (s >= 0) ha = true;
            if (s < 0) { for (int i = 0; i < _colors.Count; i++) if (_colors.Count > 1 && XRect(i).Contains(p)) { s = i; hx = true; break; } }
            if (s != _hover || hx != _hoverX || ha != _hoverAdd)
            {
                if (hx != _hoverX) ShowPart(ref _xFade, hx);
                if (ha != _hoverAdd) ShowPart(ref _addFade, ha);
                _hover = s; _hoverX = hx; _hoverAdd = ha; Invalidate();
            }
        }

        Fade _xFade, _addFade;   // the looks of the remove button and of the "add" slot under the pointer come and go over a moment

        void ShowPart(ref Fade f, bool on)
        {
            if (f == null) { if (!on) return; f = new Fade(this, 0.0); }
            f.To(on ? 1.0 : 0.0, on ? Motion.HoverIn : Motion.HoverOut);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_press >= 0 && !_dragging && e.Button == MouseButtons.Left)
            {
                if (Math.Abs(e.X - _pressPt.X) + Math.Abs(e.Y - _pressPt.Y) > Theme.S(6)) { _dragging = true; Capture = true; Cursor = CursorShape.SizeAll; }
            }
            if (_dragging) { int d = InsertIndexAt(e.Location); if (d != _drop) { _drop = d; Invalidate(); } return; }
            UpdateHover(e.Location);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverThemes) { _hoverThemes = false; Invalidate(); }
            if (!_dragging && (_hover != -1 || _hoverX || _hoverAdd))
            {
                if (_hoverX) ShowPart(ref _xFade, false);
                if (_hoverAdd) ShowPart(ref _addFade, false);
                _hover = -1; _hoverX = false; _hoverAdd = false; Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            // the keys go on from the color pressed, and the mark of a key's choice goes (a mouse user sees none)
            int at = SlotAt(e.Location);
            if (at >= 0 && at < _colors.Count) _key = at;
            if (_keyShown) { _keyShown = false; Invalidate(); }
            if (e.Button == MouseButtons.Right)
            {
                int s = SlotAt(e.Location);
                if (s >= 0 && s < _colors.Count) RemoveAt(s);
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            UpdateHover(e.Location);
            _pressThemes = _hoverThemes;
            if (_hoverX && _hover >= 0)
            {
                // Removing the LAST swatch shifts the "+" slot under the cursor; without this flag the mouse-up
                // that follows read as a click on "+" and appended a copy of the remaining color, so the swatch
                // seemed to come back (a swatch further left was removed cleanly: the next color slid there).
                RemoveAt(_hover); _press = -1; _swallowUp = true; return;
            }
            int slot = SlotAt(e.Location);
            if (slot >= 0 && slot < _colors.Count) { _press = slot; _pressPt = e.Location; }
            else _press = -1;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_swallowUp) { _swallowUp = false; UpdateHover(e.Location); return; }
            if (e.Button != MouseButtons.Left) return;
            if (_pressThemes) { _pressThemes = false; if (HasThemes && ThemesRect(Width).Contains(e.Location)) OpenThemes(); return; }
            if (_dragging)
            {
                _dragging = false; Capture = false; Cursor = CursorShape.Hand;
                int from = _press, to = _drop;
                _press = -1; _drop = -1;
                if (from >= 0 && to >= 0 && to != from && to != from + 1) MoveColor(from, to);
                Invalidate();
                return;
            }
            int slot = SlotAt(e.Location);
            int pressed = _press; _press = -1;
            if (slot < 0) return;
            if (slot < _colors.Count) { if (slot == pressed) Edit(slot); }
            else if (ShowAdd && pressed < 0) Add(_colors[_colors.Count - 1]);   // "+" only when the press was on "+" too
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (_dragging && !Capture) { _dragging = false; _press = -1; _drop = -1; Cursor = CursorShape.Hand; Invalidate(); }
        }

        // ---- keyboard: the arrows choose a color, Ctrl + an arrow moves it, Delete removes it, Enter /
        // Space edits it (the one under the pointer while no key has chosen one), Plus copies the last ----
        protected override bool IsInputKey(Keys keyData)
        {
            if ((keyData & Keys.Alt) != 0) return base.IsInputKey(keyData);   // a key with Alt is the window's
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Left: case Keys.Right: case Keys.Up: case Keys.Down: case Keys.Home: case Keys.End: case Keys.Delete:
                    return true;
                case Keys.Enter:
                    return !DialogPanel.EnterIsTheDialogs(this);   // in a dialog with a button Enter presses, Enter is that button's
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Alt) return;
            int last = _colors.Count - 1, end = HasThemes ? last + 1 : last;   // "Themes" stands after the last color
            if (_key > end) _key = end;
            switch (e.KeyCode)
            {
                case Keys.Left: case Keys.Up:
                    if (e.Control) { if (_key > 0 && _key <= last) { MoveColor(_key, _key - 1); _key--; } }
                    else if (_key > 0) _key--;
                    break;
                case Keys.Right: case Keys.Down:
                    if (e.Control) { if (_key < last) { MoveColor(_key, _key + 2); _key++; } }   // (inserted before the color after the next: one place on)
                    else if (_key < end) _key++;
                    break;
                case Keys.Home: _key = 0; break;
                case Keys.End: _key = end; break;
                case Keys.Delete: RemoveAt(_key); break;
                case Keys.Add: case Keys.Oemplus: if (ShowAdd) { Add(_colors[last]); _key = _colors.Count - 1; } break;
                case Keys.Enter: case Keys.Space:
                    e.Handled = true;
                    if (_pressKeys.Down(e.KeyCode)) EditChosen();   // Enter's first key-down; Space edits as it comes up (OnKeyUp)
                    return;
                default: return;
            }
            e.Handled = true;
            _keyShown = true;
            Invalidate();
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            if (_pressKeys.Up(e.KeyCode)) { e.Handled = true; EditChosen(); }   // Space that went down here
        }

        /// <summary>Enter or Space: the color the keys chose is edited - the one under the pointer while no key has chosen one.</summary>
        void EditChosen() { if (_keyShown && HasThemes && _key >= _colors.Count) OpenThemes(); else Edit(_keyShown || _hover < 0 || _hover >= _colors.Count ? _key : _hover); }

        /// <summary>A key that is down as the focus comes back - the Enter that closed the picker - is no press until it has come up.</summary>
        protected override void OnGotFocus(EventArgs e)
        {
            _pressKeys.Got();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            _pressKeys.Lost();   // a key held now comes up somewhere else (in the picker it opened)
            if (_keyShown) { _keyShown = false; Invalidate(); }
            base.OnLostFocus(e);
        }

        // ---- paint ----
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            float rad = Theme.SF(5);
            bool en = Enabled;
            for (int i = 0; i < _colors.Count; i++)
            {
                Rectangle r = SlotRect(i);
                var rf = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1);
                bool ghost = _dragging && i == _press;
                Color c = _colors[i];
                if (!en) c = Theme.Mix(c, Theme.Panel, 0.6);
                if (ghost) c = Theme.WithAlpha(c, 90);
                Theme.FillRoundRect(g, rf, rad, c);
                bool keyed = _keyShown && i == _key && Focused;   // the color the keys act on
                Color border = (i == _hover && !_dragging) || keyed ? Theme.Text : Theme.BorderLight;
                Theme.DrawRoundRect(g, rf, rad, ghost ? Theme.Border : border, Theme.SF(1));
                if (i == _hover && _colors.Count > 1 && !_dragging && en)
                {
                    Rectangle xr = XRect(i);
                    double xt = _xFade != null ? _xFade.Value : (_hoverX ? 1.0 : 0.0);
                    using (var b = new SolidBrush(Theme.Mix(Theme.Panel3, Theme.Danger, xt))) g.FillEllipse(b, xr);
                    using (var p = new Pen(Theme.Bg, Theme.SF(1))) g.DrawEllipse(p, xr);
                    float gs = xr.Width * 0.5f;
                    Glyphs.Draw(g, ButtonGlyph.Close, new RectangleF(xr.X + (xr.Width - gs) / 2f, xr.Y + (xr.Height - gs) / 2f, gs, gs), Theme.Mix(Theme.Text, Color.White, xt), Theme.SF(1.4));
                }
            }
            if (ShowAdd)
            {
                Rectangle r = SlotRect(_colors.Count);
                var rf = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1);
                double at = !en ? 0.0 : (_addFade != null ? _addFade.Value : (_hoverAdd ? 1.0 : 0.0));
                if (at > 0.004) Theme.FillRoundRect(g, rf, rad, Theme.WithAlpha(Theme.Panel3, (int)Math.Round(255 * at)));
                using (var pen = new Pen(Theme.Mix(Theme.Border, Theme.BorderLight, at), Theme.SF(1)))
                using (var path = Theme.RoundRect(rf, rad))
                {
                    pen.DashStyle = DashStyle.Dash;
                    g.DrawPath(pen, path);
                }
                float gs = r.Width * 0.42f;
                Glyphs.Draw(g, ButtonGlyph.Plus, new RectangleF(r.X + (r.Width - gs) / 2f, r.Y + (r.Height - gs) / 2f, gs, gs), en ? Theme.Mix(Theme.TextDim, Theme.Text, at) : Theme.TextMuted, Theme.SF(1.6));
            }
            if (HasThemes)
            {
                Rectangle r = ThemesRect(Width);
                var rf = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1);
                bool lit = en && (_hoverThemes || _themesOpen != null);
                Theme.FillRoundRect(g, rf, rad, lit ? Theme.Panel3 : Theme.Panel2);
                Theme.DrawRoundRect(g, rf, rad, _keyShown && _key >= _colors.Count && Focused ? Theme.Text : _themesOpen != null ? Theme.Accent2 : lit ? Theme.BorderLight : Theme.Border, Theme.SF(1));
                Color ink = !en ? Theme.TextMuted : lit ? Theme.Text : Theme.TextDim;
                int arrow = Theme.S(10);
                UiUtil.DrawText(g, L.T("Themes"), Theme.Body, new Rectangle(r.X + Theme.S(10), r.Y, r.Width - Theme.S(30), r.Height), ink, UiUtil.TfLeft);
                Glyphs.Draw(g, ButtonGlyph.ChevronDown, new RectangleF(r.Right - Theme.S(10) - arrow, r.Y + (r.Height - arrow) / 2f, arrow, arrow), ink, Theme.SF(1.5));
            }
            if (_dragging && _drop >= 0)
            {
                Rectangle r = _drop < _colors.Count ? SlotRect(_drop) : SlotRect(_colors.Count - 1);
                int x = _drop < _colors.Count ? r.X - Gap / 2 - Theme.S(1) : r.Right + Gap / 2 - Theme.S(1);
                using (var b = new SolidBrush(Theme.Accent2)) g.FillRectangle(b, x, r.Y - Theme.S(2), Theme.S(3), r.Height + Theme.S(4));
            }
        }
    }
}
