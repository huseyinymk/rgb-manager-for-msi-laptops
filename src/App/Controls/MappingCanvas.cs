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
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>A light of the LED mapping tool's picture (MappingCanvas.SlotClicked).</summary>
    public sealed class MapSlotEventArgs : EventArgs
    {
        public readonly MapSlot Slot;
        public readonly MouseButtons Button;
        public MapSlotEventArgs(MapSlot slot, MouseButtons button) { Slot = slot; Button = button; }
    }

    /// <summary>A strip light dragged to another place (MappingCanvas.Reordered): its id goes from one light to the other.</summary>
    public sealed class MapReorderEventArgs : EventArgs
    {
        public readonly int From, To;
        public MapReorderEventArgs(int from, int to) { From = from; To = to; }
    }

    /// <summary>
    /// The LED mapping tool's picture of one zone: its lights as rounded boxes in the zone's units, fitted into the
    /// control - a keyboard's keys with their legends (the character of the layout the views print for a key that types
    /// one - the keyboard's print, Windows' layout or the one chosen in the settings, KeyText -, like the keyboard
    /// view), a strip's or a matrix's cells with their numbers, a point's one light. A light with a LED id shows it;
    /// one without is drawn hollow. The light that has the LED lit on the controller right now is marked with a blue
    /// frame, the selected one with a white frame.
    ///
    /// A click raises SlotClicked (the tool decides: assign the lit LED, or select). A keyboard's keys can be dragged
    /// to a new place and resized by the handle at the selected key's bottom right corner, in steps of Snap key units;
    /// Changing is raised once before a drag changes anything (the tool keeps its undo step), Changed after it. The
    /// fit is kept while a key is dragged, so the key stays under the pointer. A strip's light is dragged along the
    /// strip instead: a marker shows where it goes, and Reordered tells the tool which place its id moves to (a strip
    /// found out of order is put in order by hand). Keys that cover each other are marked in the warning color, the
    /// package rules' own test (DrawOverlaps). UI thread only.
    /// </summary>
    public sealed class MappingCanvas : DarkControl
    {
        /// <summary>The step of a drag in key units (the reference keyboard's keys are placed to thousandths: its render's pixels).</summary>
        public const double Snap = 0.05;
        /// <summary>The smallest key a drag makes.</summary>
        public const double MinKey = 0.25;

        MapZone _zone;
        MapSlot _selected, _hover;
        int _marked = -1;

        // the fit: zone units -> pixels (kept while a key is dragged); a strip's cells are drawn taller than wide (_scaleY)
        float _scale = 1f, _scaleY = 1f;
        PointF _origin;
        double _minX, _minY;
        bool _frozen;

        // a press on a light: maybe a click, maybe the start of a drag
        MapSlot _press;
        bool _pressResize, _dragging;
        Point _down;
        double _startX, _startY, _startW, _startH;

        public event EventHandler<MapSlotEventArgs> SlotClicked;
        public event EventHandler Changing;
        public event EventHandler Changed;
        public event EventHandler<MapReorderEventArgs> Reordered;

        // a strip light dragged along the strip: where its id would go (-1 = no such drag), and the light selected before
        // the drag - the selection goes back to it when the drag moves nothing and is no click
        bool _reordering;
        int _reorderTo = -1;
        MapSlot _selectedBefore;

        public MappingCanvas() : base(true)
        {
            BackColor = Theme.Bg;
            Cursor = CursorShape.Default; Straight = true;
            AccessibleRole = AccessibleRole.Graphic;
        }

        /// <summary>What a screen reader reads as the picture's value: the selected light - a key by its legend - and its LED id, if it has one.</summary>
        internal override string AccValue
        {
            get
            {
                MapSlot s = _selected;
                if (s == null || _zone == null) return "";
                string name = _zone.Type == ZoneType.Keyboard ? KeyText(s, _zone.Print, KeyLabels.CurrentLayout()) : L.F("LED {0}", _zone.Slots.IndexOf(s) + 1);
                return s.HasLed ? name + " " + LedMap.Hex(s.Led) : name;
            }
        }

        /// <summary>The zone shown (null = none: the page says what to do).</summary>
        public MapZone Zone
        {
            get { return _zone; }
            set
            {
                _zone = value;
                if (_selected != null && (_zone == null || !_zone.Slots.Contains(_selected))) _selected = null;
                _hover = null; _press = null; _dragging = false; _frozen = false;
                Invalidate();
            }
        }

        /// <summary>The selected light (white frame; a keyboard key gets the resize handle), or null.</summary>
        public MapSlot Selected
        {
            get { return _selected; }
            set { if (_selected == value) return; _selected = value; Invalidate(); NotifyAccessibility(AccessibleEvents.ValueChange); }
        }

        /// <summary>The LED id lit on the controller now: the light that has it is marked (blue frame). -1 = none.</summary>
        public int MarkedLed
        {
            get { return _marked; }
            set { if (_marked == value) return; _marked = value; Invalidate(); }
        }

        /// <summary>What the empty picture says (no zone yet).</summary>
        public string EmptyText = "";

        bool Movable { get { return _zone != null && _zone.Type == ZoneType.Keyboard; } }
        bool Reorderable { get { return _zone != null && _zone.Type == ZoneType.Strip && _zone.Slots.Count > 1; } }

        /// <summary>The strip light nearest to an x of the control (a drag along the strip).</summary>
        int StripIndexAt(int x)
        {
            if (_zone == null || _zone.Slots.Count == 0) return -1;
            Fit();
            double u = (x - _origin.X) / _scale + _minX;
            return Math.Max(0, Math.Min(_zone.Slots.Count - 1, (int)Math.Floor(u)));
        }

        // ------------------------------------------------------------------ the fit

        void Fit()
        {
            if (_frozen || _zone == null) return;
            double minX = 0, minY = 0, maxX = Math.Max(1, _zone.Width), maxY = Math.Max(1, _zone.Height);
            foreach (MapSlot s in _zone.Slots)
            {
                minX = Math.Min(minX, s.X); minY = Math.Min(minY, s.Y);
                maxX = Math.Max(maxX, s.X + s.W); maxY = Math.Max(maxY, s.Y + s.H);
            }
            if (_zone.Type == ZoneType.Keyboard) { maxX += 0.5; }   // room to drag a key out to the right
            float m = Theme.SF(18);
            double w = Math.Max(0.5, maxX - minX), h = Math.Max(0.5, maxY - minY);
            float sx = (float)((Width - 2 * m) / w), sy = (float)((Height - 2 * m) / h);
            float s1 = Math.Max(1f, Math.Min(sx, sy));
            // a strip's cells and a point's light do not grow into giant boxes
            float cap = _zone.Type == ZoneType.Keyboard ? Theme.SF(90) : _zone.Type == ZoneType.Point ? Theme.SF(140) : Theme.SF(56);
            _scale = Math.Min(s1, cap);
            _scaleY = _scale;
            // a strip's cells are drawn taller than wide: a long strip's narrow cells still have room for their LED ids
            if (_zone.Type == ZoneType.Strip) _scaleY = Math.Max(_scale, Math.Min(sy, Math.Min(Theme.SF(48), _scale * 2.4f)));
            _minX = minX; _minY = minY;
            _origin = new PointF((float)((Width - w * _scale) / 2.0), (float)((Height - h * _scaleY) / 2.0));
        }

        RectangleF RectOf(MapSlot s)
        {
            float gap = Math.Max(1f, Math.Min(Theme.SF(3), _scale * 0.06f));
            float x = _origin.X + (float)((s.X - _minX) * _scale) + gap, y = _origin.Y + (float)((s.Y - _minY) * _scaleY) + gap;
            return new RectangleF(x, y, Math.Max(2f, (float)(s.W * _scale) - 2 * gap), Math.Max(2f, (float)(s.H * _scaleY) - 2 * gap));
        }

        RectangleF HandleOf(MapSlot s)
        {
            RectangleF r = RectOf(s);
            float hs = Theme.SF(9);
            return new RectangleF(r.Right - hs * 0.6f, r.Bottom - hs * 0.6f, hs, hs);
        }

        /// <summary>The light under a point of the control (the one drawn last wins), or null.</summary>
        MapSlot SlotAt(Point p)
        {
            if (_zone == null) return null;
            Fit();
            for (int i = _zone.Slots.Count - 1; i >= 0; i--)
            {
                RectangleF r = RectOf(_zone.Slots[i]);
                r.Inflate(1, 1);
                if (r.Contains(p)) return _zone.Slots[i];
            }
            return null;
        }

        // ------------------------------------------------------------------ painting

        protected override void OnResize(EventArgs e) { base.OnResize(e); Invalidate(); }

        /// <summary>
        /// Windows' input language changed (Win+Space): the keys labelled from Windows' layout are
        /// drawn with the new one at once, as the keyboard views are (KeyText asks the layout at every paint).
        /// </summary>
        protected override void OnInputLanguageChanged(EventArgs e) { base.OnInputLanguageChanged(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            if (_zone == null || _zone.Slots.Count == 0)
            {
                if (!string.IsNullOrEmpty(EmptyText)) UiUtil.DrawPlaceholder(g, EmptyText, Theme.Body, ClientRectangle, Theme.TextDim);   // wrapped and centred: a narrow canvas cut it on one line
                return;
            }
            Fit();
            IntPtr hkl = _zone.Type == ZoneType.Keyboard ? KeyLabels.CurrentLayout() : IntPtr.Zero;
            // the zone's own area (its size), under the lights: where the package's units are
            if (_zone.Width > 0 && _zone.Height > 0)
            {
                var area = new RectangleF(_origin.X + (float)(-_minX * _scale), _origin.Y + (float)(-_minY * _scaleY), (float)(_zone.Width * _scale), (float)(_zone.Height * _scaleY));
                area.Inflate(Theme.SF(6), Theme.SF(6));
                Theme.FillRoundRect(g, area, Theme.SF(8), Theme.Panel);
            }
            for (int i = 0; i < _zone.Slots.Count; i++) DrawSlot(g, _zone.Slots[i], i, hkl);
            DrawOverlaps(g);
            if (_selected != null && Movable && _zone.Slots.Contains(_selected))
            {
                RectangleF h = HandleOf(_selected);
                Theme.FillRoundRect(g, h, Theme.SF(2), Color.White);
                Theme.DrawRoundRect(g, h, Theme.SF(2), Theme.Bg, Theme.SF(1));
            }
            // a strip light on its way to another place: a bar on the side of the light it goes to
            if (_reordering && _press != null && _reorderTo >= 0 && _reorderTo < _zone.Slots.Count)
            {
                int from = _zone.Slots.IndexOf(_press);
                RectangleF t = RectOf(_zone.Slots[_reorderTo]);
                float bw = Math.Max(2f, Theme.SF(3));
                float bx = _reorderTo < from ? t.Left - bw * 1.5f : t.Right + bw * 0.5f;
                if (_reorderTo != from) Theme.FillRoundRect(g, new RectangleF(bx, t.Top - Theme.SF(4), bw, t.Height + Theme.SF(8)), bw / 2f, Color.White);
            }
        }

        /// <summary>
        /// Keys that cover each other: each framed in the warning color, the part they share filled
        /// with it - a mark, not a stop: a key can still be dragged anywhere (past another one on its way), and the tool's
        /// hint names the keys. The test is the package rules' own (MapZone.OverlappingKeys: PackageValidator.KeysOverlap
        /// over the keys that will be saved), so what is marked here is what Check and the saving refuse. Until then keys
        /// could be dragged over each other unseen, and a package saved so.
        /// </summary>
        void DrawOverlaps(Graphics g)
        {
            List<MapSlot[]> pairs = _zone.OverlappingKeys();
            if (pairs.Count == 0) return;
            var marked = new List<MapSlot>();
            using (var fill = new SolidBrush(Color.FromArgb(160, Theme.Warn)))
                foreach (MapSlot[] p in pairs)
                {
                    double x0 = Math.Max(p[0].X, p[1].X), y0 = Math.Max(p[0].Y, p[1].Y);
                    double x1 = Math.Min(p[0].X + p[0].W, p[1].X + p[1].W), y1 = Math.Min(p[0].Y + p[0].H, p[1].Y + p[1].H);
                    var r = new RectangleF(_origin.X + (float)((x0 - _minX) * _scale), _origin.Y + (float)((y0 - _minY) * _scaleY),
                                           (float)((x1 - x0) * _scale), (float)((y1 - y0) * _scaleY));
                    // a few pixels each way at least: a covering of a few hundredths of a key is under a pixel at this size
                    float least = Theme.SF(3);
                    if (r.Width < least) { r.X -= (least - r.Width) / 2f; r.Width = least; }
                    if (r.Height < least) { r.Y -= (least - r.Height) / 2f; r.Height = least; }
                    g.FillRectangle(fill, r);
                    if (!marked.Contains(p[0])) marked.Add(p[0]);
                    if (!marked.Contains(p[1])) marked.Add(p[1]);
                }
            foreach (MapSlot s in marked)
            {
                if (s == _selected) continue;   // the selected key keeps its white frame (and its handle)
                RectangleF r = RectOf(s);
                Theme.DrawRoundRect(g, r, Math.Min(Theme.SF(5), Math.Min(r.Width, r.Height) / 4f), Theme.Warn, Theme.SF(2));
            }
        }

        /// <summary>
        /// A keyboard key's legend as the picture draws it: the character of the keyboard layout the views label keys
        /// with now (KeyLabels.NameOf with the zone's print - the keyboard's own print by default, else Windows' layout or
        /// the chosen one), else the package's label. The print is the zone's (MapZone.Print, which a
        /// map from a package keeps): the picture passed none and drew Windows' layout where every keyboard view draws the
        /// print - Ğ Ü Ş on the reference keyboard, printed [ ] ; - so it and the tool's texts named keys the views do not
        /// show. Shared with the tool's texts that name a key (LedMappingTool.SlotText: the
        /// overlap warning, "the map has it on …"): they gave the package's English label, and on a Turkish layout two
        /// keys drawn as Ğ and Ü were named '[' and ']' - names the user could not find on the picture.
        /// </summary>
        public static string KeyText(MapSlot s, string print, IntPtr hkl)
        {
            var kd = new KeyDef();
            kd.Usage = s.Usage; kd.Label = s.Label;
            return s.Usage > 0 ? KeyLabels.NameOf(kd, print, hkl) : s.Label;
        }

        void DrawSlot(Graphics g, MapSlot s, int index, IntPtr hkl)
        {
            RectangleF r = RectOf(s);
            bool marked = s.HasLed && s.Led == _marked;
            bool hover = s == _hover && !_dragging;
            float rad = Math.Min(Theme.SF(5), Math.Min(r.Width, r.Height) / 4f);
            Color fill = s.HasLed ? Theme.Panel3 : Theme.Bg;
            if (marked) fill = Theme.Mix(Theme.Panel3, Theme.Accent2, 0.45);
            else if (hover) fill = Theme.Mix(fill, Theme.BorderLight, 0.35);
            Theme.FillRoundRect(g, r, rad, fill);
            if (s == _selected) Theme.DrawRoundRect(g, r, rad, Color.White, Theme.SF(2));
            else if (marked) Theme.DrawRoundRect(g, r, rad, Theme.Accent2, Theme.SF(2));
            else if (s.HasLed) Theme.DrawRoundRect(g, r, rad, Theme.BorderLight, Theme.SF(1));
            else
            {
                // a light without a LED id: a dashed outline (it is saved as a key without a light, or not at all)
                using (GraphicsPath p = Theme.RoundRect(r, rad))
                using (var pen = new Pen(Theme.Border, Theme.SF(1)))
                {
                    pen.DashStyle = DashStyle.Dash;
                    g.DrawPath(pen, p);
                }
            }

            // the text: a key's legend, a cell's number, the point's name; the LED id below when there is room
            string main;
            switch (_zone.Type)
            {
                case ZoneType.Keyboard: main = KeyText(s, _zone.Print, hkl); break;
                case ZoneType.Point: main = ""; break;
                // column and row with a space after the comma: "3,2" is three point two in a
                // language that writes its decimals with a comma (Turkish), "3, 2" two numbers there as well
                case ZoneType.Matrix: main = (s.Column + 1) + ", " + (s.Row + 1); break;
                default: main = (index + 1).ToString(); break;
            }
            Color ink = s.HasLed ? Theme.Text : Theme.TextMuted;
            string id = s.HasLed ? LedMap.Hex(s.Led) : "";
            if (_zone.Type == ZoneType.Point)
            {
                // "LED 0x29" is one text: the word stood beside the id by hand
                UiUtil.DrawText(g, s.HasLed ? L.F("LED {0}", id) : L.T("No LED yet"), Theme.Small, Rectangle.Round(r), ink, UiUtil.TfCenter);
                return;
            }
            // two lines (the legend or number, the LED id under it) when the box is tall enough and the id fits across it
            float px2 = Math.Max(Theme.SF(8), Math.Min(Theme.SF(13), r.Height * 0.3f));
            Font idFont = Theme.Font(Math.Max(7.5, px2 * 0.8 / Theme.Scale));
            bool twoLines = id.Length > 0 && r.Height >= Theme.SF(30) && UiUtil.Measure(id, idFont).Width <= r.Width - Theme.SF(2);
            float px = twoLines ? px2 : Math.Max(Theme.SF(8), Math.Min(Theme.SF(13), r.Height * 0.42f));
            Font f = Theme.Font(px / (float)Theme.Scale);
            // a legend or a number wider than its box is drawn smaller (down to 7 px) instead of being cut
            if (main.Length > 0)
            {
                float room = r.Width - Theme.SF(4);
                int mw = UiUtil.Measure(main, f).Width;
                if (mw > room && mw > 0)
                {
                    px = Math.Max(Theme.SF(7), px * room / mw);
                    f = Theme.Font(px / (float)Theme.Scale);
                }
            }
            if (twoLines)
            {
                var top = new RectangleF(r.X, r.Y + r.Height * 0.08f, r.Width, r.Height * 0.52f);
                var bottom = new RectangleF(r.X, r.Y + r.Height * 0.55f, r.Width, r.Height * 0.4f);
                if (main.Length > 0 && r.Width >= Theme.SF(14)) UiUtil.DrawText(g, main, f, Rectangle.Round(top), ink, UiUtil.TfCenter);
                UiUtil.DrawText(g, id, idFont, Rectangle.Round(bottom), marked ? Color.White : Theme.TextDim, UiUtil.TfCenter);
            }
            else if (r.Width >= Theme.SF(14) && r.Height >= Theme.SF(12))
                UiUtil.DrawText(g, main.Length > 0 ? main : id, f, Rectangle.Round(r), ink, UiUtil.TfCenter);
        }

        // ------------------------------------------------------------------ the mouse

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            base.OnMouseDown(e);
            if (_zone == null) return;
            // another button pressed while the left one holds a light (a click to be, a key's drag, a
            // strip light's move) is ignored: it took the press over - a key already moved never got its Changed, and the
            // left release became a click, which in the finder gave the lit LED to the key only meant to be moved
            if (_press != null && e.Button != MouseButtons.Left) return;
            Fit();
            MapSlot hit = null;
            bool resize = false;
            if (e.Button == MouseButtons.Left && _selected != null && Movable && _zone.Slots.Contains(_selected) && HandleOf(_selected).Contains(e.Location)) { hit = _selected; resize = true; }
            if (hit == null) hit = SlotAt(e.Location);
            _press = hit;
            _pressResize = resize;
            _dragging = false;
            _down = e.Location;
            if (hit != null)
            {
                _startX = hit.X; _startY = hit.Y; _startW = hit.W; _startH = hit.H;
                Capture = true;
            }
            if (e.Button == MouseButtons.Right)
            {
                // a right-click is a click too (the tool: select without assigning)
                _press = null;
                Capture = false;
                EventHandler<MapSlotEventArgs> h = SlotClicked;
                if (h != null) h(this, new MapSlotEventArgs(hit, MouseButtons.Right));
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_press != null && (e.Button & MouseButtons.Left) != 0 && (_reordering || (Reorderable && !_dragging)))
            {
                // a strip light dragged along the strip: the marker follows the pointer, the ids move on the release
                if (!_reordering)
                {
                    if (Math.Abs(e.X - _down.X) < Theme.S(5)) return;
                    _reordering = true;
                    _frozen = true;
                    _selectedBefore = _selected;
                    _selected = _press; NotifyAccessibility(AccessibleEvents.ValueChange);
                }
                int to = StripIndexAt(e.X);
                if (to != _reorderTo) { _reorderTo = to; Invalidate(); }
                return;
            }
            if (_press != null && (e.Button & MouseButtons.Left) != 0)
            {
                if (!_dragging)
                {
                    if (!Movable || Math.Abs(e.X - _down.X) + Math.Abs(e.Y - _down.Y) < Theme.S(5)) return;
                    _dragging = true;
                    _frozen = true;   // the fit stays while the key moves: it must stay under the pointer
                    _selected = _press; NotifyAccessibility(AccessibleEvents.ValueChange);
                    EventHandler ch = Changing;
                    if (ch != null) ch(this, EventArgs.Empty);
                }
                double dx = (e.X - _down.X) / (double)_scale, dy = (e.Y - _down.Y) / (double)_scale;
                // in steps from where the key was, not onto the grid of steps: see StepFrom
                if (_pressResize)
                {
                    _press.W = Math.Max(MinKey, StepFrom(_startW, dx));
                    _press.H = Math.Max(MinKey, StepFrom(_startH, dy));
                }
                else
                {
                    _press.X = StepFrom(_startX, dx);
                    _press.Y = StepFrom(_startY, dy);
                }
                Invalidate();
                return;
            }
            MapSlot h2 = SlotAt(e.Location);
            bool overHandle = _selected != null && Movable && _zone.Slots.Contains(_selected) && HandleOf(_selected).Contains(e.Location);
            // the explain mode's question mark stays while it is on (Explain gives every control
            // it): the drag and hand cursors said a light could be moved where a click explains it - as the split
            // container's size cursor waits for the mode to end (DarkSplitContainer.WantsSizeCursor)
            if (!Explain.IsActive)
                Cursor = overHandle ? CursorShape.SizeNWSE : (h2 != null && Movable ? CursorShape.SizeAll : (h2 != null && Reorderable ? CursorShape.SizeWE : (h2 != null ? CursorShape.Hand : CursorShape.Default)));
            if (h2 != _hover) { _hover = h2; Invalidate(); }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            MapSlot pressed = _press;
            bool dragged = _dragging;
            if (_reordering)
            {
                // the strip light was dragged: the tool moves its id to the light the marker showed
                int from = pressed != null && _zone != null ? _zone.Slots.IndexOf(pressed) : -1, to = _reorderTo;
                _reordering = false; _reorderTo = -1;
                EndPress();
                EventHandler<MapReorderEventArgs> rh = Reordered;
                if (rh != null && from >= 0 && to >= 0 && from != to) { rh(this, new MapReorderEventArgs(from, to)); return; }
                // released where it was pressed (a press that slid a few pixels - 12.5 at 250 %): a
                // click on the light, as one that did not slide - the selection changed without a word (the tool's fields kept
                // the light before, and in the finder the lit LED was given to no light)
                _selected = _selectedBefore;
                EventHandler<MapSlotEventArgs> ch = SlotClicked;
                if (ch != null && pressed != null) ch(this, new MapSlotEventArgs(pressed, MouseButtons.Left));
                return;
            }
            EndPress();
            if (dragged) { EventHandler ch = Changed; if (ch != null) ch(this, EventArgs.Empty); return; }
            // a click (no drag): on a light, or on the empty picture (null: the tool clears the selection)
            if (pressed == null) pressed = SlotAt(e.Location);
            EventHandler<MapSlotEventArgs> h = SlotClicked;
            if (h != null) h(this, new MapSlotEventArgs(pressed, MouseButtons.Left));
        }

        void EndPress()
        {
            _press = null;
            _dragging = false;
            _frozen = false;
            if (Capture) Capture = false;
            Invalidate();
        }

        /// <summary>The capture went away in the middle of a drag (Alt+Tab, a dialog): the key stays where it got to.</summary>
        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (_press != null && !Capture)
            {
                bool dragged = _dragging;
                _press = null; _dragging = false; _frozen = false;
                // a strip light's move is dropped: nothing moved yet - and the selection is the one before it,
                // which the tool's fields still show
                if (_reordering) _selected = _selectedBefore;
                _reordering = false; _reorderTo = -1;
                Invalidate();
                if (dragged) { EventHandler ch = Changed; if (ch != null) ch(this, EventArgs.Empty); }
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover != null) { _hover = null; Invalidate(); }
        }

        /// <summary>A place or a size in Snap steps, without float noise.</summary>
        public static double SnapOf(double v)
        {
            return Math.Round(Math.Round(v / Snap) * Snap, 3);
        }

        /// <summary>
        /// A place or a size moved by whole Snap steps from where it was (to thousandths, without
        /// float noise). A drag and the arrow keys put the key onto the grid of steps until then (SnapOf of the new
        /// value): harmless while every package's keys stood on it, but the reference keyboard's places are its render's,
        /// in thousandths - one step right put a key a little lower as well (1.735 became 1.75), into the row below, and
        /// the key was marked as covering its neighbours though only moved sideways. Now the axis that did not move
        /// stays exactly where it was, and the one that did keeps its offset.
        /// </summary>
        public static double StepFrom(double start, double delta)
        {
            return Math.Round(start + SnapOf(delta), 3);
        }
    }
}
