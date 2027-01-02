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
using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>Raised when a LED is clicked (any mouse button, no drag).</summary>
    public class LedClickEventArgs : EventArgs
    {
        public readonly int Id;
        public readonly MouseButtons Button;
        public LedClickEventArgs(int id, MouseButtons button) { Id = id; Button = button; }
    }

    /// <summary>
    /// Base class of the live zone views (ZoneViews: keyboard, strip, matrix, point - on the reference machine the
    /// keyboard, the light bar and the lid logo).
    ///
    /// Threading: every member is UI-thread only. The render loop hands frames to the UI thread which calls
    /// <see cref="SetFrame"/> (at the preview rate, up to 60 Hz); the frame is copied into an internal buffer and the control is
    /// invalidated only when a byte changed. Geometry (paths, rectangles, brushes, low-res templates) is cached by
    /// the subclass in <see cref="ComputeLayout"/>, which runs when the view is resized or gets its handle, when its LEDs,
    /// its back color or its labels change, and when a view lays itself out anew (a keyboard's ReloadArt and its settle
    /// timer) — never per paint.
    ///
    /// Selection (Interactive only): left click = select only that LED, Ctrl+click = toggle, Shift+click = add, left
    /// drag = rubber band (Ctrl or Shift adds, plain replaces), a click on empty space = clear (it took a
    /// double-click), Escape = clear, Ctrl+A = select all. The keyboard has the same: the arrow
    /// keys move an outlined key cursor to the nearest LED that way (MoveKey), Space is a click on it - with Ctrl or
    /// Shift a Ctrl- or Shift-click -, the menu key (or Shift+F10) a right-click; a screen reader sees the LEDs as the
    /// items of a list, named (LedName) and selected or not (LedViewAccessible). Until then one LED could be chosen with
    /// the mouse only.
    /// </summary>
    public abstract class LedViewBase : Control
    {
        // ---- LED data ----
        LedPoint[] _leds = new LedPoint[0];
        byte[] _frame = new byte[0];
        readonly Dictionary<int, int> _indexById = new Dictionary<int, int>();

        // ---- interaction state ----
        readonly HashSet<int> _selected = new HashSet<int>();
        bool _interactive = true;
        bool _showLabels = true;
        int _hoverIndex = -1;
        bool _mouseDown;
        bool _dragging;
        Point _downPoint;
        Rectangle _bandRect;
        HashSet<int> _dragBase;          // selection to add the band content to (Ctrl/Shift) or empty (plain)
        int _downHit = -1;
        bool _downOnEmpty;               // the left button went down on empty space without Ctrl or Shift: its release clears the selection
        Rectangle _content;

        // ---- the keyboard's cursor ----
        int _keyIndex = -1;              // the LED the arrow keys stand on (index; -1 = none yet): the last one moved to or clicked
        bool _keyShown;                  // it is outlined (as the hovered LED is): a key moved it, and the mouse has not moved since
        Point _keyMouse;                 // where the pointer was when it was shown: a mouse move message without a move does not hide it
        bool _spaceDown;                 // Space is held: its repeats do not click again (a held Ctrl+Space toggled on and off)

        // ---- reusable drawing objects (no per-frame allocations) ----
        protected readonly SolidBrush FillBrush = new SolidBrush(Color.Black);
        protected readonly Pen LinePen = new Pen(Color.Black, 1f);

        protected LedViewBase()
        {
            BackColor = Theme.Panel;
            ForeColor = Theme.Text;
            TabStop = true;
            Selectable = true;
            Straight = true;   // the lights are where they are, in every language
        }

        // ================================================================================================
        // Public contract
        // ================================================================================================

        /// <summary>LED definitions; index = position in the RGB frame. Set once by the page.</summary>
        public LedPoint[] Leds
        {
            get { return _leds; }
            set
            {
                _leds = value ?? new LedPoint[0]; _given = true;
                _indexById.Clear();
                for (int i = 0; i < _leds.Length; i++) if (!_indexById.ContainsKey(_leds[i].Id)) _indexById[_leds[i].Id] = i;
                byte[] nf = new byte[_leds.Length * 3];
                Array.Copy(_frame, nf, Math.Min(_frame.Length, nf.Length));
                _frame = nf;
                _hoverIndex = -1;
                _keyIndex = -1; _keyShown = false; _centerLed = -1;   // an index of the old LEDs means another LED now
                _selected.RemoveWhere(id => !_indexById.ContainsKey(id));
                OnLedsChanged();
                RecomputeLayout();
                Invalidate();
            }
        }

        /// <summary>UI thread, at the preview rate (up to 60 Hz). Copies the frame (Leds.Length*3 bytes) and invalidates only on change.</summary>
        public void SetFrame(byte[] rgb)
        {
            if (rgb == null) return;
            int n = Math.Min(rgb.Length, _frame.Length);
            if (rgb.AsSpan(0, n).SequenceEqual(_frame.AsSpan(0, n))) return;
            Buffer.BlockCopy(rgb, 0, _frame, 0, n);
            Invalidate();
        }

        /// <summary>
        /// Takes the lights another view of the same zone shows now. The view a zone's picture flies away from is on a
        /// hidden page and gets no frames of its own any more, but it is still painted for the flight (PageTransition).
        /// </summary>
        internal void CopyFrameFrom(LedViewBase other) { if (other != null && other != this) SetFrame(other._frame); }

        /// <summary>
        /// The picture of the zone inside the view - a keyboard's artwork, a strip's or a matrix's housing, a lid or a
        /// lamp: what travels between the start page's card and the zone's own page (PageTransition). It has the
        /// same proportions at every size of the view, so it can be stretched from the one to the other.
        /// </summary>
        public virtual Rectangle HeroRect { get { return ClientRectangle; } }

        /// <summary>
        /// false = display only (no hover, no selection) and no tab stop: a picture that takes no key is not a
        /// stop of the Tab key either. Each owner of such a picture had to switch its tab stop off by
        /// hand, and Settings › Hardware did not: Tab walked through every controller picture there (the package gallery
        /// had opened with the focus on its first picture the same way).
        /// </summary>
        public bool Interactive
        {
            get { return _interactive; }
            set
            {
                if (_interactive == value) return;
                _interactive = value;
                TabStop = value;
                if (!value) { _hoverIndex = -1; _mouseDown = false; _dragging = false; _keyShown = false; }
                Invalidate();
            }
        }

        /// <summary>A strip view's LED numbers under its squares (BarView reads it and leaves them out where they do not fit); the other views draw what they draw whatever it says - a keyboard its legends always.</summary>
        public bool ShowLabels
        {
            get { return _showLabels; }
            set { if (_showLabels == value) return; _showLabels = value; RecomputeLayout(); Invalidate(); }   // the strip view decides in its layout whether the labels fit
        }

        /// <summary>Selected LED ids (live set — do not mutate; use the selection methods).</summary>
        public HashSet<int> Selected { get { return _selected; } }

        public event EventHandler SelectionChanged;
        public event EventHandler<LedClickEventArgs> LedClicked;

        public void SelectAll()
        {
            bool changed = false;
            for (int i = 0; i < _leds.Length; i++) if (_selected.Add(_leds[i].Id)) changed = true;
            if (changed) RaiseSelectionChanged();
        }

        public void ClearSelection()
        {
            if (_selected.Count == 0) return;
            _selected.Clear();
            RaiseSelectionChanged();
        }

        public void SetSelection(IEnumerable<int> ids)
        {
            var next = new HashSet<int>();
            if (ids != null) foreach (int id in ids) if (_indexById.ContainsKey(id)) next.Add(id);
            if (next.SetEquals(_selected)) return;
            _selected.Clear();
            _selected.UnionWith(next);
            RaiseSelectionChanged();
        }

        void ToggleSelection(int id)
        {
            if (!_indexById.ContainsKey(id)) return;
            if (!_selected.Remove(id)) _selected.Add(id);
            RaiseSelectionChanged();
        }

        /// <summary>
        /// What a click on a LED does to the selection - the mouse's and Space's (one rule for both):
        /// Ctrl toggles it, Shift adds it, a plain click keeps only it.
        /// </summary>
        void ClickSelect(int id, bool ctrl, bool shift)
        {
            if (ctrl) ToggleSelection(id);
            else if (shift) { if (_selected.Add(id)) RaiseSelectionChanged(); }
            else if (_selected.Count != 1 || !_selected.Contains(id))
            {
                _selected.Clear(); _selected.Add(id); RaiseSelectionChanged();
            }
        }

        /// <summary>
        /// A LED's name for a screen reader: "LED 3" - its place in the zone, as the LED mapping tool
        /// and the controller pictures number them; a keyboard view names its keys (KeyboardView).
        /// </summary>
        internal virtual string LedName(int index) { return L.F("LED {0}", index + 1); }

        /// <summary>What the keyboard does in the view, for the explanation of the frame editor's picture.</summary>
        public static string KeyboardHelp() { return L.T("With the keyboard: the arrow keys move, Space clicks, the menu key right-clicks."); }

        // ================================================================================================
        // Subclass contract
        // ================================================================================================

        /// <summary>Draw the whole view (graphics already set up; background cleared unless OwnsBackground).</summary>
        protected abstract void PaintLeds(Graphics g);

        /// <summary>Recompute cached geometry for the given content rectangle (padding already removed).</summary>
        protected abstract void ComputeLayout(Rectangle content);

        /// <summary>LED index under the point, or -1.</summary>
        protected abstract int LedAt(Point p);

        /// <summary>Bounding rectangle of a LED (used for rubber-band selection).</summary>
        protected abstract RectangleF LedRect(int index);

        /// <summary>Called after Leds changed, before ComputeLayout.</summary>
        protected virtual void OnLedsChanged() { }

        /// <summary>true = PaintLeds covers the whole client area itself (no Clear before it).</summary>
        protected virtual bool OwnsBackground { get { return false; } }

        /// <summary>Client area minus Theme.S(12) padding.</summary>
        protected Rectangle ContentRect { get { return _content; } }

        protected int LedCount { get { return _leds.Length; } }
        protected LedPoint Led(int index) { return _leds[index]; }
        protected int IndexOf(int id) { int i; return _indexById.TryGetValue(id, out i) ? i : -1; }

        /// <summary>Raw channel access (0..255) without a Color allocation on hot paths.</summary>
        protected int LedChannel(int index, int channel)
        {
            int o = index * 3 + channel;
            return o >= 0 && o < _frame.Length ? _frame[o] : 0;
        }

        protected bool IsSelectedIndex(int index) { return index >= 0 && index < _leds.Length && _selected.Contains(_leds[index].Id); }

        protected int HoverIndex { get { return _interactive ? _hoverIndex : -1; } }

        /// <summary>The LED the keyboard's cursor is on while it is shown (MoveKey), else -1.</summary>
        protected int KeyCursorIndex { get { return _interactive && _keyShown && _keyIndex >= 0 && _keyIndex < _leds.Length ? _keyIndex : -1; } }

        /// <summary>The outlines of the view's LEDs, each with its LED's index: one for each LED, a zone keyboard's LED has one for each of its keys.</summary>
        protected virtual IEnumerable<KeyValuePair<int, GraphicsPath>> Outlines() { yield break; }

        Bitmap _outlined;         // the selection's outlines as one picture, over _outlinedAt
        Rectangle _outlinedAt;
        int _outlineCount = -1;   // how many outlines the selection has; below 0 = not counted since it changed

        /// <summary>
        /// The outlines over the lights: the selection's, the hover's on a LED that is not selected, and
        /// the keyboard's cursor, its dashes over either. area = where the LEDs are. More than a few selected LEDs have
        /// their outlines in one picture, made when the selection changes: each is a shape of its own for the graphics card, and
        /// one of another size in every frame of a page's flight - a hundred selected keys took more than a frame's time.
        /// </summary>
        protected void DrawOutlines(Graphics g, Rectangle area)
        {
            if (!_interactive) return;
            int hover = HoverIndex, key = KeyCursorIndex;
            if (_outlineCount < 0) { _outlineCount = 0; foreach (KeyValuePair<int, GraphicsPath> p in Outlines()) if (IsSelectedIndex(p.Key)) _outlineCount++; }
            bool one = _outlineCount > 4 && area.Width > 0 && area.Height > 0;
            if (one)
            {
                if (_outlined != null && _outlinedAt != area) DropOutlines();
                if (_outlined == null)
                {
                    _outlined = new Bitmap(area.Width, area.Height); _outlinedAt = area;
                    using (Graphics o = Graphics.FromImage(_outlined))
                    {
                        o.TranslateTransform(-area.X, -area.Y);
                        foreach (KeyValuePair<int, GraphicsPath> p in Outlines()) if (IsSelectedIndex(p.Key)) DrawSelectionOutline(o, p.Value);
                    }
                }
                g.DrawImage(_outlined, area);
            }
            if (hover < 0 && key < 0 && (one || _selected.Count == 0)) return;
            foreach (KeyValuePair<int, GraphicsPath> p in Outlines())
            {
                if (IsSelectedIndex(p.Key)) { if (!one) DrawSelectionOutline(g, p.Value); }
                else if (p.Key == hover && hover >= 0) DrawHoverOutline(g, p.Value);
                if (p.Key == key && key >= 0) DrawCursorOutline(g, p.Value);
            }
        }

        void DropOutlines() { _outlineCount = -1; if (_outlined != null) { _outlined.Dispose(); _outlined = null; } }

        protected override void OnRest() { base.OnRest(); DropOutlines(); }

        /// <summary>The keyboard's cursor: a 2 px dashed outline in the rubber band's color.</summary>
        protected void DrawCursorOutline(Graphics g, GraphicsPath path)
        {
            LinePen.Color = Theme.Accent2;
            LinePen.Width = Theme.SF(2);
            LinePen.DashStyle = DashStyle.Dash;
            try { g.DrawPath(LinePen, path); }
            finally { LinePen.DashStyle = DashStyle.Solid; }   // the pen is shared: every other outline is solid
        }

        /// <summary>
        /// The outlines are the keys' own frames (a drawn keyboard: KeyboardView), which turn white
        /// as a whole - filled, not lines drawn beside the keys.
        /// </summary>
        protected virtual bool OutlinesAreFrames { get { return false; } }

        /// <summary>2 px white rounded outline (selected) around a path; a frame white all over.</summary>
        protected void DrawSelectionOutline(Graphics g, GraphicsPath path)
        {
            if (OutlinesAreFrames) { using (var b = new SolidBrush(Theme.Selection)) g.FillPath(b, path); return; }
            LinePen.Color = Theme.Selection;
            LinePen.Width = Theme.SF(2);
            g.DrawPath(LinePen, path);
        }

        /// <summary>Subtle light outline (hover) around a path; a frame lit white, fainter than a selected one's.</summary>
        protected void DrawHoverOutline(Graphics g, GraphicsPath path)
        {
            if (OutlinesAreFrames) { using (var b = new SolidBrush(Color.FromArgb(150, 255, 255, 255))) g.FillPath(b, path); return; }
            LinePen.Color = Color.FromArgb(150, 255, 255, 255);
            LinePen.Width = Theme.SF(1);
            g.DrawPath(LinePen, path);
        }

        // ---- low-res scene helpers (the point view's; Pack the strip view's too) ----

        /// <summary>Packs a color as 0x00RRGGBB (a pixel of LivePixels).</summary>
        protected static int Pack(Color c) { return (c.R << 16) | (c.G << 8) | c.B; }

        /// <summary>true when (px, py) lies inside the rounded rectangle.</summary>
        protected static bool InRoundRect(RectangleF r, float radius, float px, float py)
        {
            if (px < r.X || py < r.Y || px > r.Right || py > r.Bottom) return false;
            float dx = 0, dy = 0;
            if (px < r.X + radius) dx = r.X + radius - px; else if (px > r.Right - radius) dx = px - (r.Right - radius);
            if (py < r.Y + radius) dy = r.Y + radius - py; else if (py > r.Bottom - radius) dy = py - (r.Bottom - radius);
            return dx * dx + dy * dy <= radius * radius;
        }

        /// <summary>2x2 supersampled coverage (0..4) of a scene pixel of size gs centred at (px, py) by the rounded rectangle.</summary>
        protected static int RoundRectCoverage(RectangleF r, float radius, float px, float py, float gs)
        {
            float o = gs * 0.25f;
            int n = 0;
            if (InRoundRect(r, radius, px - o, py - o)) n++;
            if (InRoundRect(r, radius, px + o, py - o)) n++;
            if (InRoundRect(r, radius, px - o, py + o)) n++;
            if (InRoundRect(r, radius, px + o, py + o)) n++;
            return n;
        }

        /// <summary>Mixes two packed colors: num/den of b, the rest a.</summary>
        protected static int MixPacked(int a, int b, int num, int den)
        {
            if (num <= 0) return a; if (num >= den) return b;
            int r = (((a >> 16) & 255) * (den - num) + ((b >> 16) & 255) * num) / den;
            int g = (((a >> 8) & 255) * (den - num) + ((b >> 8) & 255) * num) / den;
            int bl = ((a & 255) * (den - num) + (b & 255) * num) / den;
            return (r << 16) | (g << 8) | bl;
        }

        /// <summary>Panel2 plate color with the bevel gradient at vertical position t (0 = top, 1 = bottom).</summary>
        protected static int PlateShade(float t)
        {
            if (t < 0) t = 0; if (t > 1) t = 1;
            // equivalent of a gradient from (18,255,255,255) to (40,0,0,0) painted over Panel2
            float a = (18f + 22f * t) / 255f;
            float c = 255f * (1f - t);
            int r = (int)(Theme.Panel2.R * (1 - a) + c * a);
            int g = (int)(Theme.Panel2.G * (1 - a) + c * a);
            int b = (int)(Theme.Panel2.B * (1 - a) + c * a);
            return (r << 16) | (g << 8) | b;
        }

        // ================================================================================================
        // Layout / painting
        // ================================================================================================

        protected void RecomputeLayout()
        {
            // a view that is still being made (its background color is set before its own fields are) has nothing to lay out
            if (!_given) return;
            // in a window that is not open yet, not before it is (OnHandleCreated), or a picture is asked for: an app that starts in
            // the tray drew its keyboard for nobody
            Form f = FindForm();
            _layoutDue = f != null && !f.IsHandleCreated;
            if (!_layoutDue) LayOut();
        }
        bool _layoutDue, _given;   // _given: the view has got its LEDs
        /// <summary>In a low view the picture gets some of the room that is kept free around it.</summary>
        public bool Tight;

        void LayOut()
        {
            _layoutDue = false;
            int pad = Theme.S(12);
            if (Tight) pad = Math.Min(pad, ClientRectangle.Height / 8);
            Rectangle r = ClientRectangle;
            r.Inflate(-pad, -pad);
            if (r.Width < 4) r.Width = 4;
            if (r.Height < 4) r.Height = 4;
            _content = r;
            // a layout that throws leaves the view empty (the subclass keeps nothing half built); it is logged once - at
            // first it was swallowed without a word, and a keyboard drawing too large to render showed an
            // empty view with nothing in the log
            DropOutlines();
            try { ComputeLayout(r); }
            catch (Exception ex) { LogOnce(GetType().Name + ": the layout failed - " + ex.GetType().Name + ": " + ex.Message); }
        }

        static readonly HashSet<string> _logged = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>
        /// Writes a line to the app's log (UiUtil.Log; it was this class's own hook at first)
        /// once per process: a view lays out again on every resize, and its reason would fill the log.
        /// </summary>
        protected static void LogOnce(string line)
        {
            lock (_logged) { if (!_logged.Add(line)) return; }
            UiUtil.WriteLog(line);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            RecomputeLayout();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            RecomputeLayout();
        }

        protected override void OnBackColorChanged(EventArgs e)
        {
            base.OnBackColorChanged(e);
            RecomputeLayout();
            Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs pevent) { /* painted in OnPaint */ }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (_layoutDue) LayOut();
            PaintCore(e.Graphics);
        }

        void PaintCore(Graphics g)
        {
            if (!OwnsBackground) g.Clear(BackColor);
            // a paint that throws leaves the view as far as it got; the log says why, once - as a
            // layout that throws: it was swallowed without a word
            try { PaintLeds(g); }
            catch (Exception ex) { LogOnce(GetType().Name + ": the painting failed - " + ex.GetType().Name + ": " + ex.Message); }
            if (_center.HasValue && _interactive && _leds.Length > 0) DrawCenter(g);
            if (_dragging && _bandRect.Width > 0 && _bandRect.Height > 0) DrawBand(g, _bandRect);
        }

        // ================================================================================================
        // The center of an effect
        // ================================================================================================

        // (an effect with a center asked for two numbers, and where they were on the keyboard one had to guess)
        PointF? _center;                 // the center of the effect being edited, 0..1 across and down the zone; null = it has none
        bool _centerAcross, _centerDown; // the ways it counts: a wave that runs across alone has a center line, not a point
        bool _picking, _centerHeld;      // the next press takes the place under the pointer; the marker is held
        Point _pickAt;
        Size _grab;                      // from the marker's middle to the pointer that holds it: a press beside the dot does not move it
        int _centerLed = -1;             // Unrolled: the LED it was put on, of several that share its place
        PointF _centerWas;               // where it was when it was taken

        /// <summary>The marker was moved: the new place, and true once it is let go.</summary>
        public event Action<PointF, bool> CenterMoved;

        /// <summary>Shows the center of the effect being edited; across and down say which of its numbers count. null = none.</summary>
        public void SetCenter(PointF? at, bool across, bool down)
        {
            if (_centerHeld) return;   // the user has it
            if (!at.HasValue) EndPicking();
            if (_center == at && _centerAcross == across && _centerDown == down) return;
            _center = at; _centerAcross = across; _centerDown = down;
            Invalidate();
        }

        /// <summary>The next press on the view puts the center there (Esc, or a second call: it stays where it is).</summary>
        public void PickCenter()
        {
            if (!_center.HasValue) return;
            if (_picking) { EndPicking(); return; }
            _picking = true; _pickAt = PointToClient(Application.MousePosition); Cursor = CursorShape.Cross;
            Focus(); Invalidate();
        }

        void EndPicking() { if (!_picking) return; _picking = false; Cursor = CursorShape.Default; Invalidate(); }

        /// <summary>The line from a LED's place in the zone to its middle in the view, through the two LEDs farthest apart; false on a row of them (down) or a single one.</summary>
        bool Line(bool down, out float from, out float length)
        {
            from = down ? _content.Y : _content.X; length = down ? _content.Height : _content.Width;
            int a = -1, b = -1;
            Func<int, float> at = i => down ? _leds[i].PY : _leds[i].X;
            for (int i = 0; i < _leds.Length; i++)
            {
                if (LedRect(i).Width <= 0) continue;
                if (a < 0 || at(i) < at(a)) a = i;
                if (b < 0 || at(i) > at(b)) b = i;
            }
            if (a < 0 || at(b) - at(a) < 1e-4f) return false;
            RectangleF ra = LedRect(a), rb = LedRect(b);
            float pa = down ? ra.Y + ra.Height / 2 : ra.X + ra.Width / 2, pb = down ? rb.Y + rb.Height / 2 : rb.X + rb.Width / 2;
            length = (pb - pa) / (at(b) - at(a)); from = pa - at(a) * length;
            return true;
        }

        /// <summary>
        /// The view shows in one row the LEDs of a strip that does not lie along one line across (the edge of a lid, going
        /// round it): how far across the view something is says nothing of its place in the zone, and the center stands on a LED -
        /// the nearest to it. The marker stood anywhere there, and a drag put the center at the zone's edges.
        /// </summary>
        protected bool Unrolled;

        /// <summary>The LED with a place in the view that is the least away, the marker's own first among equals; -1 without one.</summary>
        int NearestLed(Func<int, float> away)
        {
            int best = _centerLed < _leds.Length ? _centerLed : -1;
            for (int i = 0; i < _leds.Length; i++)
                if (LedRect(i).Width > 0 && (best < 0 || away(i) < away(best) - 0.006f)) best = i;   // (the settings keep two decimals)
            return best;
        }

        /// <summary>The center's place in the view.</summary>
        protected PointF CenterPoint()
        {
            float x0, w, y0, h;
            if (Unrolled)
            {
                PointF c = _center.Value;
                int led = NearestLed(i => (_centerAcross ? Math.Abs(_leds[i].X - c.X) : 0) + (_centerDown ? Math.Abs(_leds[i].PY - c.Y) : 0));
                RectangleF r = led >= 0 ? LedRect(led) : (RectangleF)_content;
                return new PointF(r.X + r.Width / 2, r.Y + r.Height / 2);
            }
            Line(false, out x0, out w);
            bool rows = Line(true, out y0, out h);
            RectangleF one = _leds.Length > 0 ? LedRect(0) : (RectangleF)_content;
            return new PointF(x0 + (_centerAcross ? _center.Value.X : 0.5f) * w, rows ? y0 + (_centerDown ? _center.Value.Y : 0.5f) * h : one.Y + one.Height / 2);
        }

        void LetGoOfCenter()
        {
            Invalidate();
            Action<PointF, bool> tell = CenterMoved;
            if (tell != null && _center.HasValue && _center.Value != _centerWas) tell(_center.Value, true);   // (a click that moved nothing is no edit)
        }

        void MoveCenter(Point p)
        {
            float x0, w, y0, h;
            PointF c = _center.Value;
            if (Unrolled)
            {
                int led = NearestLed(i => { RectangleF r = LedRect(i); return Math.Abs(r.X + r.Width / 2 - p.X); });
                if (led < 0) return;
                _centerLed = led;
                if (_centerAcross) c.X = (float)Math.Round(_leds[led].X, 2);
                if (_centerDown) c.Y = (float)Math.Round(_leds[led].PY, 2);
            }
            else if (_centerAcross && Line(false, out x0, out w)) c.X = (float)Math.Round(Math.Max(0, Math.Min(1, (p.X - x0) / w)), 2);
            if (!Unrolled && _centerDown && Line(true, out y0, out h)) c.Y = (float)Math.Round(Math.Max(0, Math.Min(1, (p.Y - y0) / h)), 2);
            bool moved = c != _center.Value;
            _center = c;
            Invalidate();
            Action<PointF, bool> tell = CenterMoved;
            if (tell != null && moved) tell(c, false);
        }

        bool OnCenter(Point p)
        {
            if (!_center.HasValue || !_interactive) return false;
            PointF c = CenterPoint();
            float dx = p.X - c.X, dy = p.Y - c.Y, r = Theme.S(13);
            return dx * dx + dy * dy <= r * r;
        }

        /// <summary>The marker: a white ring between dark with a red dot, seen on every color and between the white frames of selected keys, and the line a wave along one way starts from.</summary>
        void DrawCenter(Graphics g)
        {
            PointF c = CenterPoint();
            float r = Theme.SF(_centerHeld ? 11 : 9);
            foreach (bool dark in new[] { true, false })
            {
                LinePen.Color = dark ? Color.FromArgb(190, 0, 0, 0) : Color.White;
                LinePen.Width = Theme.SF(dark ? 5 : 2);
                if (_centerAcross != _centerDown)
                {
                    Rectangle h = HeroRect;
                    if (_centerAcross || Unrolled) { g.DrawLine(LinePen, c.X, h.Top, c.X, c.Y - r); g.DrawLine(LinePen, c.X, c.Y + r, c.X, h.Bottom); }
                    else { g.DrawLine(LinePen, h.Left, c.Y, c.X - r, c.Y); g.DrawLine(LinePen, c.X + r, c.Y, h.Right, c.Y); }
                }
                g.DrawEllipse(LinePen, c.X - r, c.Y - r, r * 2, r * 2);
                FillBrush.Color = dark ? LinePen.Color : Theme.Accent;
                float dot = Theme.SF(dark ? 6 : 5);
                g.FillEllipse(FillBrush, c.X - dot, c.Y - dot, dot * 2, dot * 2);
            }
            if (!_picking) return;
            LinePen.Color = Theme.Accent2; LinePen.Width = Theme.SF(1);
            if (_centerAcross || Unrolled) g.DrawLine(LinePen, _pickAt.X, 0, _pickAt.X, Height);
            if (_centerDown && !Unrolled) g.DrawLine(LinePen, 0, _pickAt.Y, Width, _pickAt.Y);
        }

        protected void DrawBand(Graphics g, Rectangle band)
        {
            FillBrush.Color = Color.FromArgb(55, Theme.Accent2);
            g.FillRectangle(FillBrush, band);
            LinePen.Color = Color.FromArgb(200, Theme.Accent2); LinePen.Width = 1f;
            g.DrawRectangle(LinePen, band.X, band.Y, band.Width, band.Height);
        }

        // ================================================================================================
        // Mouse / keyboard
        // ================================================================================================

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_interactive) return;
            if (_centerHeld) { MoveCenter(e.Location - _grab); return; }
            if (_picking) { _pickAt = e.Location; Invalidate(); return; }
            if (!_mouseDown) Cursor = OnCenter(e.Location) ? CursorShape.SizeAll : CursorShape.Default;
            if (_mouseDown && e.Button == MouseButtons.Left)
            {
                if (!_dragging)
                {
                    Size ds = new Size(Application.DragSize, Application.DragSize);
                    if (Math.Abs(e.X - _downPoint.X) >= ds.Width / 2 + 1 || Math.Abs(e.Y - _downPoint.Y) >= ds.Height / 2 + 1)
                    {
                        _dragging = true;
                        Capture = true;
                    }
                }
                if (_dragging)
                {
                    _bandRect = RectFromPoints(_downPoint, e.Location);
                    ApplyBand();
                    Invalidate();
                }
                return;
            }
            // the mouse is used again: the keyboard's cursor gives the outline back to the pointer
            if (_keyShown && e.Location != _keyMouse) { _keyShown = false; Invalidate(); }
            SetHover(LedAt(e.Location));
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (!_dragging) SetHover(-1);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!_interactive) return;
            Focus();
            if (e.Button == MouseButtons.Left && (_picking || OnCenter(e.Location)))
            {
                bool picked = _picking;
                Point c = Point.Round(CenterPoint());
                _grab = picked ? Size.Empty : new Size(e.X - c.X, e.Y - c.Y);
                _centerWas = _center.Value;
                EndPicking();
                _centerHeld = true; Capture = true;
                if (picked) MoveCenter(e.Location); else Invalidate();
                return;
            }
            int hit = LedAt(e.Location);
            _downHit = hit;
            // the arrow keys go on from the LED clicked; its outline is the pointer's now
            if (hit >= 0) _keyIndex = hit;
            if (_keyShown) { _keyShown = false; Invalidate(); }
            if (e.Button != MouseButtons.Left) return;
            _mouseDown = true;
            _dragging = false;
            _downPoint = e.Location;
            Keys mods = TestModifiers.HasValue ? TestModifiers.Value : Application.ModifierKeys;
            bool ctrl = (mods & Keys.Control) != 0;
            bool shift = (mods & Keys.Shift) != 0;
            _dragBase = ctrl || shift ? new HashSet<int>(_selected) : new HashSet<int>();
            // a click on empty space lets the selection go - on its release, so that a
            // band dragged from there is a band. It took a double-click, and the user's single clicks around the keys did
            // nothing. (On a LED the second press of a fast pair is a press like the first - the class of the
            // lost second presses: Windows hands the second press over as a double-click.)
            _downOnEmpty = hit < 0 && !ctrl && !shift;
            if (hit >= 0) ClickSelect(_leds[hit].Id, ctrl, shift);
        }

        /// <summary>UI shots: the modifier keys a simulated press comes with (null = the real ones).</summary>
        Keys? TestModifiers;

        /// <summary>
        /// UI shots: a single plain click on the view's empty room, as the mouse gives it (down, then up at the
        /// same point, no modifier) - on the first point of its edges that no LED covers. Says where, or that there was none.
        /// </summary>
        internal string TestClickEmpty()
        {
            if (!_interactive) return "not interactive";
            foreach (Point p in new[] { new Point(2, 2), new Point(Width - 3, 2), new Point(2, Height - 3), new Point(Width - 3, Height - 3), new Point(Width / 2, 2) })
            {
                if (LedAt(p) >= 0) continue;
                TestModifiers = Keys.None;
                try
                {
                    OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, p.X, p.Y, 0));
                    OnMouseUp(new MouseEventArgs(MouseButtons.Left, 1, p.X, p.Y, 0));
                }
                finally { TestModifiers = null; }
                return "at " + p.X + "," + p.Y;
            }
            return "no empty room";
        }

        /// <summary>UI shots: Ctrl+click on a LED twice in quick succession, as Windows delivers it (the second press is a double-click): both must toggle.</summary>
        internal string TestCtrlClickTwice()
        {
            int idx = -1; Point p = Point.Empty;
            for (int i = 0; i < _leds.Length && idx < 0; i++)
            {
                RectangleF r = LedRect(i);
                if (r.Width <= 2 || r.Height <= 2) continue;
                p = new Point((int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2));
                if (LedAt(p) == i) idx = i;
            }
            if (idx < 0 || !_interactive) return "no LED to click";
            int id = _leds[idx].Id;
            bool was = _selected.Contains(id);
            TestModifiers = Keys.Control;
            try
            {
                OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, p.X, p.Y, 0)); OnMouseUp(new MouseEventArgs(MouseButtons.Left, 1, p.X, p.Y, 0));
                bool after1 = _selected.Contains(id);
                OnMouseDown(new MouseEventArgs(MouseButtons.Left, 2, p.X, p.Y, 0)); OnMouseUp(new MouseEventArgs(MouseButtons.Left, 2, p.X, p.Y, 0));
                bool after2 = _selected.Contains(id);
                return after1 != was && after2 == was ? "both presses count" : "THE SECOND PRESS IS LOST";
            }
            finally { TestModifiers = null; }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!_interactive) return;
            if (_centerHeld)
            {
                if (e.Button != MouseButtons.Left) return;
                _centerHeld = false; Capture = false;
                LetGoOfCenter();
                return;
            }
            bool wasDragging = _dragging;
            if (e.Button == MouseButtons.Left && _mouseDown)
            {
                _mouseDown = false;
                if (_dragging)
                {
                    _dragging = false;
                    Capture = false;
                    _bandRect = RectFromPoints(_downPoint, e.Location);
                    ApplyBand();
                    Invalidate();
                }
            }
            if (!wasDragging)
            {
                int hit = LedAt(e.Location);
                if (hit >= 0 && hit == _downHit)
                {
                    EventHandler<LedClickEventArgs> h = LedClicked;
                    if (h != null) h(this, new LedClickEventArgs(_leds[hit].Id, e.Button));
                }
                else if (hit < 0 && _downOnEmpty && e.Button == MouseButtons.Left) ClearSelection();   // a click on empty space
            }
            _downOnEmpty = false;
            _downHit = -1;
            SetHover(LedAt(e.Location));
        }

        /// <summary>
        /// The capture went away in the middle of a band drag (Alt+Tab, a dialog that came up): no mouse-up follows,
        /// so without this the band stayed painted over the keys until the next click. The selection keeps what
        /// the band had reached, as the sliders and lists do with their drags.
        /// </summary>
        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (_centerHeld && !Capture) { _centerHeld = false; LetGoOfCenter(); }
            if (_dragging && !Capture) { _dragging = false; _mouseDown = false; _bandRect = Rectangle.Empty; Invalidate(); }
        }

        /// <summary>
        /// Esc clears a selection and Ctrl+A selects everything, while the view is interactive and has the focus. Esc with
        /// nothing selected is not the view's: the view declared Esc an input key in every state,
        /// which kept it from ever reaching a dialog's ProcessDialogKey - Esc did not close the frame editor after a click
        /// on its picture, nor the package gallery, whose pictures had the focus from the start.
        /// </summary>
        protected override bool ProcessCmdKey(Keys keyData)
        {
            if (_interactive && Focused)
            {
                if (keyData == Keys.Escape && _picking) { EndPicking(); return true; }
                if (keyData == Keys.Escape && _selected.Count > 0) { ClearSelection(); return true; }
                if (keyData == (Keys.Control | Keys.A)) { SelectAll(); return true; }
                // the menu key and Shift+F10 - the keyboard's right-click - on the key cursor's LED;
                // without a cursor they stay what they are elsewhere
                if ((keyData == Keys.Apps || keyData == (Keys.Shift | Keys.F10)) && ValidKey(_keyIndex)) { KeyClick(MouseButtons.Right, Keys.None); return true; }
            }
            return base.ProcessCmdKey(keyData);
        }

        /// <summary>
        /// The arrow keys are the view's while it has LEDs - without Alt (a
        /// key with Alt is the window's).
        /// </summary>
        protected override bool IsInputKey(Keys keyData)
        {
            if (_interactive && _leds.Length > 0 && (keyData & Keys.Alt) == 0)
            {
                switch (keyData & Keys.KeyCode)
                {
                    case Keys.Left: case Keys.Right: case Keys.Up: case Keys.Down: return true;
                }
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Handled || !_interactive || e.Alt || _leds.Length == 0) return;
            switch (e.KeyCode)
            {
                case Keys.Left: MoveKey(-1, 0); break;
                case Keys.Right: MoveKey(1, 0); break;
                case Keys.Up: MoveKey(0, -1); break;
                case Keys.Down: MoveKey(0, 1); break;
                case Keys.Space:
                    if (!_spaceDown) { _spaceDown = true; KeyClick(MouseButtons.Left, e.Modifiers); }
                    e.SuppressKeyPress = true;
                    break;
                default: return;
            }
            e.Handled = true;
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            if (e.KeyCode == Keys.Space) _spaceDown = false;
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            _spaceDown = false;
            if (_keyShown) { _keyShown = false; Invalidate(); }   // the cursor is the focus' mark: it goes with the focus
        }

        /// <summary>true when the LED of this index has a place in the picture to stand on (a keyboard view's keys without a picture, a lid's other LEDs have none).</summary>
        bool ValidKey(int index)
        {
            if (index < 0 || index >= _leds.Length) return false;
            RectangleF r = LedRect(index);
            return r.Width > 0 && r.Height > 0;
        }

        /// <summary>
        /// Where the key cursor starts when it has none (or its LED has no place now): the first selected LED with a
        /// place, else the top left one - the top row's leftmost.
        /// </summary>
        int StartKey()
        {
            for (int i = 0; i < _leds.Length; i++) if (_selected.Contains(_leds[i].Id) && ValidKey(i)) return i;
            int top = -1; RectangleF tr = RectangleF.Empty;
            for (int i = 0; i < _leds.Length; i++)
            {
                if (!ValidKey(i)) continue;
                RectangleF r = LedRect(i);
                if (top < 0 || r.Y < tr.Y) { top = i; tr = r; }
            }
            if (top < 0) return -1;
            float line = tr.Y + tr.Height / 2;   // the top row: every LED that the top one's middle line runs through
            int best = top; float bestX = tr.X;
            for (int i = 0; i < _leds.Length; i++)
            {
                if (!ValidKey(i)) continue;
                RectangleF r = LedRect(i);
                if (r.Y <= line && r.Bottom >= line && r.X < bestX) { best = i; bestX = r.X; }
            }
            return best;
        }

        /// <summary>
        /// Moves the key cursor one LED that way (dx, dy: -1, 0 or 1) and shows it; the first key
        /// shows it where it starts (StartKey). The next LED is the nearest one beyond the cursor's middle that way: first
        /// among those that share its row (or its column) - their rectangles overlap across the move -, then any (along
        /// the way plus twice the offset across it). On a keyboard Right goes to the next key of the row, Down to the key
        /// under it (Z under A, not the wide Shift), Up from the space bar to the key above its middle; at a row's end the
        /// cursor stays.
        /// </summary>
        void MoveKey(int dx, int dy)
        {
            int from = ValidKey(_keyIndex) ? _keyIndex : -1;
            int next = from < 0 ? StartKey() : NextKey(from, dx, dy);
            if (next < 0) next = from;
            if (next < 0) return;
            SetKeyCursor(next);
        }

        int NextKey(int from, int dx, int dy)
        {
            RectangleF f = LedRect(from);
            float fx = f.X + f.Width / 2, fy = f.Y + f.Height / 2;
            int bestRow = -1, bestAny = -1;
            float scoreRow = float.MaxValue, scoreAny = float.MaxValue;
            for (int i = 0; i < _leds.Length; i++)
            {
                if (i == from || !ValidKey(i)) continue;
                RectangleF r = LedRect(i);
                float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
                float along = dx != 0 ? (cx - fx) * dx : (cy - fy) * dy;
                // across: from the cursor's middle to the LED's side, nothing for a LED that reaches over it -
                // Down goes to the key under the cursor's middle (from ] to Enter, whose left end is under it; measured
                // between the middles, the ' key beside it came half a unit nearer on the reference keyboard's regular grid)
                float across = dx != 0 ? Math.Max(0, Math.Max(r.Top - fy, fy - r.Bottom)) : Math.Max(0, Math.Max(r.Left - fx, fx - r.Right));
                if (along <= 0.5f) continue;   // not beyond the cursor's middle that way
                bool sameLine = dx != 0 ? r.Y < f.Bottom && r.Bottom > f.Y : r.X < f.Right && r.Right > f.X;
                if (sameLine)
                {
                    float s = along + across * 0.5f;
                    if (s < scoreRow) { scoreRow = s; bestRow = i; }
                }
                float a = along + across * 2f;
                if (a < scoreAny) { scoreAny = a; bestAny = i; }
            }
            if (bestRow >= 0) return bestRow;
            // nothing on the row that way: Left / Right stay at the row's end (the nearest LED of another row would
            // be a jump nobody asked for), Up / Down take the nearest LED that way
            return dx != 0 ? -1 : bestAny;
        }

        /// <summary>Puts the key cursor on a LED and outlines it; a screen reader hears the LED.</summary>
        void SetKeyCursor(int index)
        {
            _keyIndex = index;
            _keyShown = true;
            try { _keyMouse = PointToClient(Application.MousePosition); } catch { _keyMouse = Point.Empty; }
            Invalidate();
            if (IsHandleCreated && Focused) { try { AccessibilityNotifyClients(AccessibleEvents.Focus, index); } catch { } }
        }

        /// <summary>
        /// Space (button Left, with the modifiers held) or the menu key (Right) on the key cursor's LED: what a click with
        /// that button does there - the selection by ClickSelect for the left one, then LedClicked. Without a cursor the
        /// key shows it first (StartKey) and selects nothing: a key pressed to look does not change the layer.
        /// </summary>
        void KeyClick(MouseButtons button, Keys mods)
        {
            if (!ValidKey(_keyIndex))
            {
                int start = StartKey();
                if (start >= 0) SetKeyCursor(start);
                return;
            }
            SetKeyCursor(_keyIndex);
            int id = _leds[_keyIndex].Id;
            if (button == MouseButtons.Left) ClickSelect(id, (mods & Keys.Control) != 0, (mods & Keys.Shift) != 0);
            EventHandler<LedClickEventArgs> h = LedClicked;
            if (h != null) h(this, new LedClickEventArgs(id, button));
        }

        /// <summary>Self-tests: the key cursor's LED id, -1 for none (or not shown).</summary>
        internal int TestKeyCursorId { get { return _keyShown && _keyIndex >= 0 && _keyIndex < _leds.Length ? _leds[_keyIndex].Id : -1; } }

        /// <summary>Self-tests: a key as the view gets it with the focus (arrows, Space with modifiers, the menu key: ProcessCmdKey's) - its down and up.</summary>
        internal void TestKey(Keys keyData)
        {
            Keys code = keyData & Keys.KeyCode;
            if (code == Keys.Apps || keyData == (Keys.Shift | Keys.F10))
            {
                if (ValidKey(_keyIndex)) KeyClick(MouseButtons.Right, Keys.None);
                return;
            }
            OnKeyDown(new KeyEventArgs(keyData));
            OnKeyUp(new KeyEventArgs(keyData));
        }

        /// <summary>A LED's rectangle for the screen reader's picture of it (LedViewAccessible).</summary>
        internal RectangleF LedBounds(int index) { return index >= 0 && index < _leds.Length ? LedRect(index) : RectangleF.Empty; }

        /// <summary>The key cursor's LED, -1 for none - the item a screen reader is on.</summary>
        internal int KeyCursor { get { return ValidKey(_keyIndex) ? _keyIndex : -1; } }

        /// <summary>A screen reader's selection of a LED: take = only it, add, remove; focus = the key cursor on it.</summary>
        internal void AccSelect(int index, AccessibleSelection flags)
        {
            if (!_interactive || index < 0 || index >= _leds.Length) return;
            int id = _leds[index].Id;
            if ((flags & AccessibleSelection.TakeFocus) != 0 && ValidKey(index)) SetKeyCursor(index);
            if ((flags & AccessibleSelection.TakeSelection) != 0) ClickSelect(id, false, false);
            else if ((flags & AccessibleSelection.AddSelection) != 0) { if (_selected.Add(id)) RaiseSelectionChanged(); }
            else if ((flags & AccessibleSelection.RemoveSelection) != 0) { if (_selected.Remove(id)) RaiseSelectionChanged(); }
        }

        // a screen reader sees the LEDs as the items of a list
        protected override AccessibleObject CreateAccessibilityInstance() { return new LedViewAccessible(this); }

        static Rectangle RectFromPoints(Point a, Point b)
        {
            int x = Math.Min(a.X, b.X), y = Math.Min(a.Y, b.Y);
            return new Rectangle(x, y, Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
        }

        /// <summary>Selection = drag base ∪ LEDs intersecting the band. Raises SelectionChanged when it changed.</summary>
        void ApplyBand()
        {
            var next = new HashSet<int>(_dragBase ?? new HashSet<int>());
            RectangleF band = _bandRect;
            for (int i = 0; i < _leds.Length; i++)
            {
                RectangleF r = LedRect(i);
                // a LED without a place in the picture (an empty rectangle: a keyboard view that could
                // not lay itself out, a lid's other LEDs) is in no band: RectangleF.Empty "intersects" every band over the
                // view's top left corner, and a band dragged past it selected every key of a view that showed none
                if (r.Width <= 0 || r.Height <= 0) continue;
                if (r.IntersectsWith(band)) next.Add(_leds[i].Id);
            }
            if (next.SetEquals(_selected)) return;
            _selected.Clear();
            _selected.UnionWith(next);
            RaiseSelectionChanged();
        }

        void SetHover(int index)
        {
            if (!_interactive) index = -1;
            if (index == _hoverIndex) return;
            _hoverIndex = index;
            Invalidate();
        }

        void RaiseSelectionChanged()
        {
            DropOutlines();
            Invalidate();
            // a screen reader hears the new count (the view's value) and the cursor's LED being selected or not
            if (IsHandleCreated)
            {
                try
                {
                    AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
                    if (KeyCursor >= 0) AccessibilityNotifyClients(AccessibleEvents.StateChange, KeyCursor);
                }
                catch { }
            }
            EventHandler h = SelectionChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                FillBrush.Dispose(); LinePen.Dispose(); DropOutlines();
            }
            base.Dispose(disposing);
        }
    }

    /// <summary>
    /// What a screen reader learns of a zone view: its name (the zone's label: ZoneViews.Create),
    /// for a view to select in a list of its LEDs (LedAccessible) whose value is how many are selected; a display-only
    /// view is a picture. The views were an unnamed "client" with nothing in it.
    /// </summary>
    sealed class LedViewAccessible : ControlAccessible
    {
        readonly LedViewBase _view;
        public LedViewAccessible(LedViewBase view) : base(view) { _view = view; }

        public override AccessibleRole Role
        {
            get
            {
                AccessibleRole r = _view.AccessibleRole;
                if (r != AccessibleRole.Default) return r;
                return _view.Interactive ? AccessibleRole.List : AccessibleRole.Graphic;
            }
        }

        public override string Value
        {
            get { return _view.Interactive ? L.Count(_view.Selected.Count, "1 selected", "{0} selected") : base.Value; }
        }

        public override int GetChildCount() { return _view.Interactive ? _view.Leds.Length : 0; }

        public override AccessibleObject GetChild(int index)
        {
            return _view.Interactive && index >= 0 && index < _view.Leds.Length ? new LedAccessible(_view, index) : null;
        }

        public override int FocusedChild { get { return _view.Focused ? _view.KeyCursor : -1; } }
    }

    /// <summary>One LED of a zone view for a screen reader: its name (LedName), selected or not, its place in the window; selecting it selects the LED.</summary>
    sealed class LedAccessible : AccessibleObject
    {
        readonly LedViewBase _view;
        readonly int _index;

        public LedAccessible(LedViewBase view, int index) { _view = view; _index = index; }

        bool Exists { get { return _index >= 0 && _index < _view.Leds.Length; } }

        public override string Name { get { return Exists ? _view.LedName(_index) : null; } }
        public override AccessibleRole Role { get { return AccessibleRole.ListItem; } }

        public override AccessibleStates State
        {
            get
            {
                if (!Exists) return AccessibleStates.Unavailable;
                AccessibleStates s = AccessibleStates.Selectable | AccessibleStates.Focusable;
                if (_view.Selected.Contains(_view.Leds[_index].Id)) s |= AccessibleStates.Selected;
                if (_view.Focused && _view.KeyCursor == _index) s |= AccessibleStates.Focused;
                RectangleF r = _view.LedBounds(_index);
                if (r.Width <= 0 || r.Height <= 0) s |= AccessibleStates.Invisible;   // a LED without a place in the picture
                return s;
            }
        }

        public override Rectangle Bounds
        {
            get
            {
                RectangleF r = _view.LedBounds(_index);
                if (r.Width <= 0 || r.Height <= 0) return Rectangle.Empty;
                Rectangle at = Rectangle.Round(r);
                return _view.RectangleToWindow(at);
            }
        }

        public override string DefaultAction { get { return L.T("Select"); } }
        public override void DoDefaultAction() { _view.AccSelect(_index, AccessibleSelection.TakeFocus | AccessibleSelection.TakeSelection); }
        public override void Select(AccessibleSelection flags) { _view.AccSelect(_index, flags); }
    }
}
