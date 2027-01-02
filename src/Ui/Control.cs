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
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using SkiaSharp;

namespace RgbManagerForMsiLaptops.Ui
{
    public enum DockStyle { None, Top, Bottom, Left, Right, Fill }
    public enum ContentAlignment { TopLeft, TopCenter, TopRight, MiddleLeft, MiddleCenter, MiddleRight, BottomLeft, BottomCenter, BottomRight }

    public struct Padding
    {
        public int Left, Top, Right, Bottom;
        public static readonly Padding Empty = new Padding();
        public Padding(int all) { Left = Top = Right = Bottom = all; }
        public Padding(int left, int top, int right, int bottom) { Left = left; Top = top; Right = right; Bottom = bottom; }
        public int Horizontal { get { return Left + Right; } }
        public int Vertical { get { return Top + Bottom; } }
    }

    /// <summary>
    /// A piece of a window: it has a place in its parent, draws itself, and has what the mouse and the keys do to it. The app's
    /// own: one window holds them all - the system knows nothing of them -, so that moving one, fading one in or scrolling a
    /// page is a matter of where its picture is put and costs no painting.
    ///
    /// A control is drawn once when something about it changed (Invalidate) into a picture of its own (SKPicture: what was
    /// drawn, not the pixels); a frame of the window is the pictures of its controls at their places (Form.Compose). The names
    /// and ways are those of the Windows Forms controls the pages were written for: whole device pixels, the first of Controls
    /// on top, an event's method (OnClick) raising the event (Click).
    /// </summary>
    public class Control : IDisposable
    {
        Control _parent;
        readonly ControlCollection _controls;
        Rectangle _bounds;
        DockStyle _dock;
        Padding _padding, _margin = new Padding(3);
        bool _visible = true, _enabled = true, _autoSize, _tabStop = true, _shown;
        int _tabIndex = -1;   // its turn among its siblings when Tab goes on: as they were added, wherever BringToFront puts it (-1 = not in one yet)
        Color _back = Color.Empty, _fore = Color.Empty;
        Font _font;
        CursorShape? _cursor;
        string _text = "";
        int _layoutHeld;      // SuspendLayout
        bool _layoutWanted;
        double _opacity = 1;
        PointF _shift;

        // what the last painting drew, and whether it still holds
        Drawn _drawn;
        bool _dirty = true;

        public Control() { _controls = new ControlCollection(this); }

        // ------------------------------------------------------------------ the tree

        public ControlCollection Controls { get { return _controls; } }
        public Control Parent { get { return _parent; } }
        public virtual Form FindForm() { Control c = this; while (c != null && !(c is Form)) c = c._parent; return (Form)c; }
        public bool Contains(Control c) { while (c != null) { c = c._parent; if (c == this) return true; } return false; }

        /// <summary>The control is part of a window that runs: it can draw, animate and take calls.</summary>
        public virtual bool IsHandleCreated { get { Form f = FindForm(); return f != null && f != this && f.IsHandleCreated; } }
        public bool IsDisposed { get; private set; }
        public bool Disposing { get; private set; }
        public event EventHandler Disposed;
        public void Dispose()
        {
            if (IsDisposed || Disposing) return;
            Disposing = true;
            Dispose(true);
            Disposing = false; IsDisposed = true;
            if (Disposed != null) Disposed(this, EventArgs.Empty);
        }
        protected virtual void Dispose(bool disposing)
        {
            if (!disposing) return;
            while (_controls.Count > 0)
            {
                Control last = _controls[_controls.Count - 1];
                last.Dispose();
                _controls.Remove(last);   // one that is being closed already - it is what closes this one - does not leave by itself
            }
            Form f = FindForm();
            if (f != null) f.Forget(this);
            if (_parent != null) _parent.Controls.Remove(this);
            if (_drawn != null) { _drawn.Let(); _drawn = null; }
        }

        internal void SetParent(Control p)
        {
            Control was = _parent;
            if (was != null && p == null) { Form f = FindForm(); if (f != null) f.Forget(this); }
            _parent = p;
            if (p != null && _tabIndex < 0) { int last = -1; foreach (Control c in p._controls) if (c != this) last = Math.Max(last, c._tabIndex); _tabIndex = last + 1; }
            OnParentChanged(EventArgs.Empty);
            ShownChanged();
            if (p != null && IsHandleCreated) Created();
            if (_back.IsEmpty || _font == null || _fore.IsEmpty) AmbientChanged(true, true);
        }

        /// <summary>The control came into a running window: once for each control of it.</summary>
        internal void Created()
        {
            if (!_created) { _created = true; OnHandleCreated(EventArgs.Empty); }
            for (int i = 0; i < _controls.Count; i++) _controls[i].Created();
        }
        bool _created;

        protected virtual void OnParentChanged(EventArgs e) { }
        protected virtual void OnHandleCreated(EventArgs e) { if (HandleCreated != null) HandleCreated(this, e); }
        public event EventHandler HandleCreated;
        protected virtual void OnControlAdded(Control c) { }
        internal void Added(Control c) { OnControlAdded(c); PerformLayout(); Invalidate(); PartsChanged(); }
        internal void Removed() { PerformLayout(); Invalidate(); PartsChanged(); }

        public void BringToFront() { if (_parent != null) _parent.Controls.SetChildIndex(this, 0); }
        public void SendToBack() { if (_parent != null) _parent.Controls.SetChildIndex(this, _parent.Controls.Count - 1); }

        // ------------------------------------------------------------------ places and sizes

        public Rectangle Bounds { get { return _bounds; } set { SetBounds(value.X, value.Y, value.Width, value.Height); } }
        public int Left { get { return _bounds.X; } }
        public int Top { get { return _bounds.Y; } set { SetBounds(_bounds.X, value, _bounds.Width, _bounds.Height); } }
        public int Width { get { return _bounds.Width; } set { SetBounds(_bounds.X, _bounds.Y, value, _bounds.Height); } }
        public int Height { get { return _bounds.Height; } set { SetBounds(_bounds.X, _bounds.Y, _bounds.Width, value); } }
        public int Right { get { return _bounds.Right; } }
        public int Bottom { get { return _bounds.Bottom; } }
        public Point Location { get { return _bounds.Location; } set { SetBounds(value.X, value.Y, _bounds.Width, _bounds.Height); } }
        public Size Size { get { return _bounds.Size; } set { SetBounds(_bounds.X, _bounds.Y, value.Width, value.Height); } }
        public virtual Size ClientSize { get { return _bounds.Size; } set { Size = value; } }
        public Rectangle ClientRectangle { get { return new Rectangle(Point.Empty, ClientSize); } }
        /// <summary>Where docked children go: the client area within the padding.</summary>
        public virtual Rectangle DisplayRectangle
        {
            get { Size s = ClientSize; return new Rectangle(_padding.Left, _padding.Top, Math.Max(0, s.Width - _padding.Horizontal), Math.Max(0, s.Height - _padding.Vertical)); }
        }
        public Padding Padding { get { return _padding; } set { _padding = value; PerformLayout(); Invalidate(); } }
        public Padding Margin { get { return _margin; } set { _margin = value; if (_parent != null) _parent.PerformLayout(); } }
        public DockStyle Dock { get { return _dock; } set { if (_dock == value) return; _dock = value; if (_parent != null) _parent.PerformLayout(); } }

        public void SetBounds(int x, int y, int w, int h) { SetBoundsCore(x, y, w, h); }
        protected virtual void SetBoundsCore(int x, int y, int w, int h)
        {
            w = Math.Max(0, w); h = Math.Max(0, h);
            if (x == _bounds.X && y == _bounds.Y && w == _bounds.Width && h == _bounds.Height) return;
            bool moved = x != _bounds.X || y != _bounds.Y, sized = w != _bounds.Width || h != _bounds.Height;
            _bounds = new Rectangle(x, y, w, h);
            if (moved) { OnLocationChanged(EventArgs.Empty); Moved(); }
            if (!sized) return;
            _dirty = true;
            Moved();
            OnResize(EventArgs.Empty);
            OnSizeChanged(EventArgs.Empty);
            if (_parent != null) _parent.OnChildResized(this);
        }
        /// <summary>
        /// A child's size changed: a docked one moves what is docked after it. A
        /// container that places its children by their sizes lays them out again for any of them (FlowPanel): Settings'
        /// "Update" became "Update to 1.0.1" once the install card was laid out, grew, and lay over "Uninstall" beside it.
        /// </summary>
        protected virtual void OnChildResized(Control child) { if (child._dock != DockStyle.None) PerformLayout(); }
        protected virtual void OnLocationChanged(EventArgs e) { if (LocationChanged != null) LocationChanged(this, e); }
        /// <summary>What is docked in it has its new place once this has run; whoever overrides it and asks for the places of its parts calls the base first.</summary>
        protected virtual void OnResize(EventArgs e) { PerformLayout(); if (Resize != null) Resize(this, e); }
        protected virtual void OnSizeChanged(EventArgs e) { if (SizeChanged != null) SizeChanged(this, e); }
        public event EventHandler LocationChanged, Resize, SizeChanged;

        public bool AutoSize { get { return _autoSize; } set { if (_autoSize == value) return; _autoSize = value; OnAutoSizeChanged(EventArgs.Empty); if (value) FitToContent(); } }
        protected virtual void OnAutoSizeChanged(EventArgs e) { }
        public virtual Size GetPreferredSize(Size proposed) { return Size; }
        protected void FitToContent() { if (_autoSize) Size = GetPreferredSize(Size.Empty); }

        public void SuspendLayout() { _layoutHeld++; }
        public void ResumeLayout(bool perform) { if (_layoutHeld > 0 && --_layoutHeld == 0 && perform && _layoutWanted) PerformLayout(); }
        public void PerformLayout()
        {
            if (_layoutHeld > 0) { _layoutWanted = true; return; }
            _layoutWanted = false;
            _layoutHeld++;   // what the layout moves does not lay out again
            try { OnLayout(); } finally { _layoutHeld--; }
        }
        /// <summary>Puts the docked children at their sides, from the last of Controls to the first (as they were added), and what fills the rest last.</summary>
        protected virtual void OnLayout()
        {
            Rectangle r = DisplayRectangle;
            for (int i = _controls.Count - 1; i >= 0; i--)
            {
                Control c = _controls[i];
                if (c._dock == DockStyle.None || !c._visible) continue;
                switch (c._dock)
                {
                    case DockStyle.Top: c.SetBounds(r.X, r.Y, r.Width, c.Height); r.Y += c.Height; r.Height = Math.Max(0, r.Height - c.Height); break;
                    case DockStyle.Bottom: c.SetBounds(r.X, r.Bottom - c.Height, r.Width, c.Height); r.Height = Math.Max(0, r.Height - c.Height); break;
                    case DockStyle.Left: c.SetBounds(r.X, r.Y, c.Width, r.Height); r.X += c.Width; r.Width = Math.Max(0, r.Width - c.Width); break;
                    case DockStyle.Right: c.SetBounds(r.Right - c.Width, r.Y, c.Width, r.Height); r.Width = Math.Max(0, r.Width - c.Width); break;
                    default: c.SetBounds(r.X, r.Y, r.Width, r.Height); break;
                }
            }
        }

        // ---- a window from right to left (Application.RightToLeft)

        /// <summary>
        /// Drawn as it is where the rest of the window runs from right to left: a keyboard, a light bar, a table of bytes, a text
        /// box (which has its own way with the direction). Holds for everything in it.
        /// </summary>
        public bool Straight;
        /// <summary>
        /// The control is turned around when it is drawn, with all but its texts and pictures (Graphics.Mirrored). It knows nothing
        /// of it: its places, its parts' and the mouse's are counted from its left end as ever - which is the right one on the screen.
        /// </summary>
        public bool Mirrored
        {
            get
            {
                if (!Application.RightToLeft) return false;
                for (Control c = this; c != null; c = c._parent) if (c.Straight) return false;
                return true;
            }
        }
        /// <summary>The control counts from the other side than what it is in.</summary>
        internal bool Turned { get { return Straight && _parent != null && _parent.Mirrored; } }
        /// <summary>A part of the control as its picture has it (Frame), counted as what it is in counts.</summary>
        internal Rectangle AsDrawn(Rectangle r) { if (Turned) r.X = Width - r.Right; return r; }
        /// <summary>The key as the control means it: "on" and "back" are the other arrows where it is turned around.</summary>
        protected Keys Onward(Keys k)
        {
            if (!Mirrored) return k;
            Keys code = k & Keys.KeyCode;
            return code == Keys.Left ? (k & ~Keys.KeyCode) | Keys.Right : code == Keys.Right ? (k & ~Keys.KeyCode) | Keys.Left : k;
        }

        /// <summary>Where a point of this control is in the window.</summary>
        public Point PointToWindow(Point p)
        {
            for (Control c = this; c != null && !(c is Form); c = c._parent) { if (c.Turned) p.X = c.Width - 1 - p.X; p.Offset(c._bounds.Location); }
            return p;
        }
        public Point PointFromWindow(Point p)
        {
            if (this is Form) return p;
            if (_parent != null) p = _parent.PointFromWindow(p);
            p.Offset(-_bounds.X, -_bounds.Y);
            if (Turned) p.X = Width - 1 - p.X;
            return p;
        }
        public Rectangle RectangleToWindow(Rectangle r)
        {
            for (Control c = this; c != null && !(c is Form); c = c._parent) { r = c.AsDrawn(r); r.Offset(c._bounds.Location); }
            return r;
        }
        Rectangle RectangleFromWindow(Rectangle r)
        {
            if (this is Form) return r;
            if (_parent != null) r = _parent.RectangleFromWindow(r);
            r.Offset(-_bounds.X, -_bounds.Y);
            return AsDrawn(r);
        }
        public Point PointToScreen(Point p) { p = PointToWindow(p); Form f = FindForm(); return f != null ? f.WindowToScreen(p) : p; }
        public Point PointToClient(Point screen) { Form f = FindForm(); return PointFromWindow(f != null ? f.ScreenToWindow(screen) : screen); }
        public Rectangle RectangleToScreen(Rectangle r) { r = RectangleToWindow(r); Form f = FindForm(); return f != null ? f.WindowToScreen(r) : r; }
        public Rectangle RectangleToClient(Rectangle r) { Form f = FindForm(); return RectangleFromWindow(f != null ? f.ScreenToWindow(r) : r); }

        // ------------------------------------------------------------------ to be seen, to be used

        /// <summary>true when the control and everything it is in are to be seen.</summary>
        public bool Visible
        {
            get { return _visible && (_parent == null || _parent.Visible); }
            set
            {
                if (_visible == value) return;
                _visible = value;
                if (!value) { Form f = FindForm(); if (f != null) f.Hidden(this); }
                ShownChanged();
                if (_parent != null) { _parent.PerformLayout(); _parent.Moved(); _parent.PartsChanged(); }
                Moved();
            }
        }
        internal bool OwnVisible { get { return _visible; } }
        void ShownChanged()
        {
            bool now = Visible;
            if (now == _shown) return;
            _shown = now;
            OnVisibleChanged(EventArgs.Empty);
            for (int i = 0; i < _controls.Count; i++) _controls[i].ShownChanged();
        }
        protected virtual void OnVisibleChanged(EventArgs e) { if (VisibleChanged != null) VisibleChanged(this, e); }
        public event EventHandler VisibleChanged;
        public void Hide() { Visible = false; }

        public bool Enabled
        {
            get { return _enabled && (_parent == null || _parent.Enabled); }
            set { if (_enabled == value) return; _enabled = value; EnabledNowChanged(); }
        }
        void EnabledNowChanged() { OnEnabledChanged(EventArgs.Empty); Invalidate(); for (int i = 0; i < _controls.Count; i++) if (_controls[i]._enabled) _controls[i].EnabledNowChanged(); }
        protected virtual void OnEnabledChanged(EventArgs e) { if (EnabledChanged != null) EnabledChanged(this, e); }
        public event EventHandler EnabledChanged;

        // ------------------------------------------------------------------ looks

        public virtual Color BackColor { get { return !_back.IsEmpty ? _back : _parent != null ? _parent.BackColor : Color.Black; } set { if (_back == value) return; _back = value; AmbientChanged(true, false); } }
        public virtual Color ForeColor { get { return !_fore.IsEmpty ? _fore : _parent != null ? _parent.ForeColor : Color.White; } set { _fore = value; AmbientChanged(false, false); } }
        /// <summary>The font of a control that has none of its own and stands in none that has.</summary>
        public static Font DefaultFont { get { return _default ?? (_default = new Font("Segoe UI", 13)); } }
        static Font _default;
        public virtual Font Font { get { return _font ?? (_parent != null ? _parent.Font : DefaultFont); } set { if (ReferenceEquals(_font, value)) return; _font = value; AmbientChanged(false, true); } }
        void AmbientChanged(bool back, bool font)
        {
            if (back) OnBackColorChanged(EventArgs.Empty);
            if (font) OnFontChanged(EventArgs.Empty);
            Invalidate();
            for (int i = 0; i < _controls.Count; i++)
            {
                Control c = _controls[i];
                bool b = back && c._back.IsEmpty, f = font && c._font == null;
                if (b || f || c._fore.IsEmpty) c.AmbientChanged(b, f);
            }
        }
        protected virtual void OnBackColorChanged(EventArgs e) { }
        protected virtual void OnFontChanged(EventArgs e) { }
        public virtual string Text { get { return _text; } set { string v = value ?? ""; if (_text == v) return; _text = v; OnTextChanged(EventArgs.Empty); Invalidate(); } }
        protected virtual void OnTextChanged(EventArgs e) { if (TextChanged != null) TextChanged(this, e); }
        public event EventHandler TextChanged;
        public CursorShape Cursor { get { return _cursor ?? (_parent != null ? _parent.Cursor : CursorShape.Default); } set { if (_cursor == value) return; _cursor = value; Form f = FindForm(); if (f != null) f.CursorChanged(); } }

        /// <summary>How much of the control and all it holds is seen, 0 to 1, and how far from its place it is drawn: for movements. Neither draws anything again, and the mouse finds the control where it belongs.</summary>
        public double Opacity { get { return _opacity; } set { double v = value < 0 ? 0 : value > 1 ? 1 : value; if (_opacity == v) return; _opacity = v; Moved(); } }
        public PointF Shift { get { return _shift; } set { if (_shift == value) return; _shift = value; Moved(); } }

        // ------------------------------------------------------------------ painting

        public void Invalidate()
        {
            _dirty = true;
            Moved();
            if (Invalidated != null) Invalidated(this, EventArgs.Empty);
        }
        public void Invalidate(bool children) { Invalidate(); if (children) for (int i = 0; i < _controls.Count; i++) _controls[i].Invalidate(true); }
        public event EventHandler Invalidated;
        /// <summary>The window's next frame is another one.</summary>
        internal void Moved() { Form f = FindForm(); if (f != null) f.FrameWanted(); }

        /// <summary>Draws the control anew if it has to be, and says what it looks like.</summary>
        internal Drawn Paint()
        {
            if (!_dirty && _drawn != null) return _drawn;
            _dirty = false;
            using (var rec = new SKPictureRecorder())
            {
                SKCanvas canvas = rec.BeginRecording(new SKRect(0, 0, Math.Max(1, Width), Math.Max(1, Height)));
                using (var g = new Graphics(canvas, Mirrored))
                {
                    var e = new PaintEventArgs(g, ClientRectangle);
                    try { OnPaintBackground(e); OnPaint(e); }
                    catch (Exception ex) { Application.Failed(ex); }
                }
                if (_drawn != null) _drawn.Let();
                _drawn = new Drawn(rec.EndRecording());
            }
            return _drawn;
        }
        /// <summary>The window is away: what was drawn goes, and is drawn again when it comes back.</summary>
        internal void Rest()
        {
            _dirty = true;
            if (_drawn != null) { _drawn.Let(); _drawn = null; }
            OnRest();
            for (int i = 0; i < _controls.Count; i++) _controls[i].Rest();
        }
        /// <summary>...and what the control keeps for its drawing and can make again.</summary>
        protected virtual void OnRest() { }
        protected virtual void OnPaintBackground(PaintEventArgs e) { if (!_back.IsEmpty && BackColor.A > 0) using (var b = new SolidBrush(BackColor)) e.Graphics.FillRectangle(b, e.ClipRectangle); }
        protected virtual void OnPaint(PaintEventArgs e) { }

        /// <summary>The control with all it holds as a picture, as it is seen now.</summary>
        public void DrawToBitmap(Bitmap b, Rectangle r)
        {
            using (Graphics g = Graphics.FromImage(b)) using (Frame f = Frame.Of(this)) { g.Canvas.Translate(r.X, r.Y); Frame.Draw(g.Canvas, f); }
        }

        // ------------------------------------------------------------------ the mouse

        protected virtual void OnMouseEnter(EventArgs e) { if (MouseEnter != null) MouseEnter(this, e); }
        protected virtual void OnMouseLeave(EventArgs e) { if (MouseLeave != null) MouseLeave(this, e); }
        protected virtual void OnMouseMove(MouseEventArgs e) { }
        protected virtual void OnMouseDown(MouseEventArgs e) { if (MouseDown != null) MouseDown(this, e); }
        protected virtual void OnMouseUp(MouseEventArgs e) { if (MouseUp != null) MouseUp(this, e); }
        protected virtual void OnMouseDoubleClick(MouseEventArgs e) { if (MouseDoubleClick != null) MouseDoubleClick(this, e); }
        protected virtual void OnMouseWheel(MouseEventArgs e) { if (MouseWheel != null) MouseWheel(this, e); }
        protected virtual void OnMouseCaptureChanged(EventArgs e) { }
        protected virtual void OnClick(EventArgs e) { if (Click != null) Click(this, e); }
        public event EventHandler MouseEnter, MouseLeave, Click;
        /// <summary>Any button pressed and let go on the control, with where; Click is the left one's.</summary>
        public event EventHandler<MouseEventArgs> MouseClick;
        public event EventHandler<MouseEventArgs> MouseDown, MouseUp, MouseDoubleClick, MouseWheel;
        /// <summary>A second press in quick succession is a double click (false: a press like the first).</summary>
        protected bool DoubleClicks = true;
        internal bool WantsDoubleClicks { get { return DoubleClicks; } }
        /// <summary>Whether the mouse at this point is the control's: one with round corners or holes says so here.</summary>
        public virtual bool HitTest(Point p) { return true; }

        public bool Capture
        {
            get { Form f = FindForm(); return f != null && f.Captured == this; }
            set { Form f = FindForm(); if (f != null) f.SetCapture(value ? this : f.Captured == this ? null : f.Captured); }
        }

        internal void Raise(InputKind kind, MouseEventArgs e)
        {
            switch (kind)
            {
                case InputKind.MouseDown: OnMouseDown(e); break;
                case InputKind.MouseUp: OnMouseUp(e); break;
                case InputKind.MouseMove: OnMouseMove(e); break;
                case InputKind.Wheel: OnMouseWheel(e); break;
            }
        }
        internal void RaiseEnter(bool over) { if (over) OnMouseEnter(EventArgs.Empty); else OnMouseLeave(EventArgs.Empty); }
        internal void RaiseClick(MouseEventArgs e) { if (e.Button == MouseButtons.Left) OnClick(EventArgs.Empty); if (!IsDisposed && MouseClick != null) MouseClick(this, e); }
        internal void RaiseDoubleClick(MouseEventArgs e) { OnMouseDoubleClick(e); }
        internal void RaiseCaptureChanged() { OnMouseCaptureChanged(EventArgs.Empty); }

        // ------------------------------------------------------------------ the keys and the focus

        /// <summary>The control can have the focus (it takes it with a press of the mouse, too).</summary>
        protected bool Selectable;
        public bool CanFocus { get { return Selectable && Visible && Enabled && IsHandleCreated; } }
        internal bool IsSelectable { get { return Selectable; } }
        /// <summary>
        /// false: a press of the mouse on it leaves the focus where it is. For what belongs to a control that has the focus and
        /// closes when it loses it - the list of a drop-down, and the question mark that explains what is in the list: the press
        /// took the focus, the drop-down closed its list, and the click went to nothing.
        /// </summary>
        public bool FocusOnPress = true;
        public bool TabStop { get { return _tabStop; } set { _tabStop = value; } }
        public bool Focused { get { Form f = FindForm(); return f != null && f.FocusedControl == this && f.IsActive; } }
        public bool ContainsFocus { get { Form f = FindForm(); return f != null && f.IsActive && f.FocusedControl != null && (f.FocusedControl == this || Contains(f.FocusedControl)); } }
        public bool Focus() { Form f = FindForm(); if (f == null || !CanFocus) return false; f.SetFocus(this); return f.FocusedControl == this; }
        public void Select() { if (!Focus()) { Control c = Next(null, true); if (c != null) c.Focus(); } }

        protected virtual void OnGotFocus(EventArgs e) { if (GotFocus != null) GotFocus(this, e); }
        protected virtual void OnLostFocus(EventArgs e) { if (LostFocus != null) LostFocus(this, e); OnLeave(e); }
        protected virtual void OnLeave(EventArgs e) { if (Leave != null) Leave(this, e); }
        public event EventHandler GotFocus, LostFocus, Leave;
        internal void RaiseFocus(bool got) { if (got) OnGotFocus(EventArgs.Empty); else OnLostFocus(EventArgs.Empty); }

        protected virtual void OnKeyDown(KeyEventArgs e) { if (KeyDown != null) KeyDown(this, e); }
        protected virtual void OnKeyUp(KeyEventArgs e) { if (KeyUp != null) KeyUp(this, e); }
        protected virtual void OnKeyPress(KeyPressEventArgs e) { if (KeyPress != null) KeyPress(this, e); }
        public event EventHandler<KeyEventArgs> KeyDown, KeyUp;
        public event EventHandler<KeyPressEventArgs> KeyPress;
        /// <summary>The key is the control's own, not the window's (the arrows of a list, Enter of a button).</summary>
        protected virtual bool IsInputKey(Keys keyData) { return false; }
        /// <summary>Shortcuts: asked from the focused control outward before the key goes to it. true = used.</summary>
        protected virtual bool ProcessCmdKey(Keys keyData) { return _parent != null && _parent.ProcessCmdKey(keyData); }
        /// <summary>Tab, Enter, Escape and the arrows of a page, from the focused control outward, when the key is not the control's own. true = used.</summary>
        protected virtual bool ProcessDialogKey(Keys keyData) { return _parent != null && _parent.ProcessDialogKey(keyData); }
        internal bool AskCmd(Keys k) { return ProcessCmdKey(k); }
        internal bool AskDialog(Keys k) { return ProcessDialogKey(k); }
        internal bool AskInput(Keys k) { return IsInputKey(k); }
        internal void RaiseKey(InputKind kind, KeyEventArgs e) { if (kind == InputKind.KeyDown) OnKeyDown(e); else OnKeyUp(e); }
        internal void RaisePress(KeyPressEventArgs e) { OnKeyPress(e); }

        /// <summary>The next control Tab goes to after `from` among everything this one holds, as they were added (_tabIndex).</summary>
        public bool SelectNextControl(Control from, bool forward)
        {
            Control c = Next(from, forward);
            return c != null && c.Focus();
        }
        internal Control Next(Control from, bool forward)
        {
            var all = new List<Control>();
            Collect(all);
            if (all.Count == 0) return null;
            int at = from != null ? all.IndexOf(from) : -1;
            if (at < 0 && from != null) { /* the focus is on something that is no stop: the nearest one behind it */ for (int i = 0; i < all.Count; i++) if (After(all[i], from)) return forward ? all[i] : all[(i + all.Count - 1) % all.Count]; return forward ? all[0] : all[all.Count - 1]; }
            if (at < 0) return forward ? all[0] : all[all.Count - 1];
            return all[(at + (forward ? 1 : all.Count - 1)) % all.Count];
        }
        static bool After(Control a, Control b) { Point p = a.PointToWindow(Point.Empty), q = b.PointToWindow(Point.Empty); return p.Y > q.Y || (p.Y == q.Y && p.X > q.X); }
        /// <summary>Its controls in the order Tab goes through them.</summary>
        internal List<Control> InOrder()
        {
            var kids = new List<Control>();
            for (int i = _controls.Count - 1; i >= 0; i--) kids.Add(_controls[i]);
            kids.Sort((a, b) => a._tabIndex != b._tabIndex ? a._tabIndex.CompareTo(b._tabIndex) : _controls.GetChildIndex(b).CompareTo(_controls.GetChildIndex(a)));
            return kids;
        }
        void Collect(List<Control> all)
        {
            foreach (Control c in InOrder())
            {
                if (!c._visible || !c._enabled) continue;
                if (c._tabStop && c.Selectable) all.Add(c);
                c.Collect(all);
            }
        }

        // ------------------------------------------------------------------ the interface's thread

        /// <summary>The system types in another keyboard layout now.</summary>
        protected virtual void OnInputLanguageChanged(EventArgs e) { }
        internal void InputLanguageChanged() { OnInputLanguageChanged(EventArgs.Empty); for (int i = 0; i < _controls.Count; i++) _controls[i].InputLanguageChanged(); }

        public bool InvokeRequired { get { return !Application.OnUiThread; } }
        public void BeginInvoke(Action a) { Application.Post(() => { if (!IsDisposed) a(); }); }
        public object Invoke(Action a) { if (InvokeRequired) Application.Send(a); else a(); return null; }

        // ------------------------------------------------------------------ for a screen reader

        public string AccessibleName, AccessibleDescription;
        public AccessibleRole AccessibleRole = AccessibleRole.Default;
        public AccessibleObject AccessibilityObject { get { return _accessible ?? (_accessible = CreateAccessibilityInstance()); } }
        AccessibleObject _accessible;
        protected virtual AccessibleObject CreateAccessibilityInstance() { return new ControlAccessible(this); }
        void PartsChanged() { Form f = FindForm(); if (f != null) f.PartsChanged(); }
        protected void AccessibilityNotifyClients(AccessibleEvents e, int child) { Form f = FindForm(); if (f != null) f.AccessibleChanged(this, e, child); }
    }

    /// <summary>What a control holds: the first on top of the others, so one that is added goes to the back.</summary>
    public sealed class ControlCollection : IEnumerable<Control>
    {
        readonly Control _owner;
        readonly List<Control> _list = new List<Control>();
        internal ControlCollection(Control owner) { _owner = owner; }
        public int Count { get { return _list.Count; } }
        public Control this[int i] { get { return _list[i]; } }
        public void Add(Control c)
        {
            if (c == null || c.Parent == _owner) return;
            if (c.Parent != null) c.Parent.Controls.Remove(c);
            _list.Add(c);
            c.SetParent(_owner);
            _owner.Added(c);
        }
        public void Remove(Control c) { if (c == null || !_list.Contains(c)) return; c.SetParent(null); _list.Remove(c); _owner.Removed(); }
        public void Clear() { while (_list.Count > 0) Remove(_list[_list.Count - 1]); }
        public int GetChildIndex(Control c) { return _list.IndexOf(c); }
        public void SetChildIndex(Control c, int at)
        {
            int was = _list.IndexOf(c);
            if (was < 0 || was == at) return;
            _list.RemoveAt(was);
            _list.Insert(Math.Max(0, Math.Min(_list.Count, at)), c);
            _owner.PerformLayout(); _owner.Moved();
        }
        public IEnumerator<Control> GetEnumerator() { return _list.GetEnumerator(); }
        IEnumerator IEnumerable.GetEnumerator() { return _list.GetEnumerator(); }
    }

    /// <summary>A plain surface that holds other controls.</summary>
    public class Panel : Control { }

    /// <summary>A part of a window with a round of Tab of its own - a dialog, a page of settings -, which can see the keys of what it holds first (KeyPreview).</summary>
    public class ContainerControl : Panel
    {
        public bool KeyPreview;
        /// <summary>What has the focus in it, or null.</summary>
        public Control ActiveControl { get { Form f = FindForm(); Control c = f != null ? f.FocusedControl : null; return c != null && Contains(c) ? c : null; } }
        protected virtual bool ProcessTabKey(bool forward) { return SelectNextControl(ActiveControl, forward); }
        protected override bool ProcessDialogKey(Keys keyData)
        {
            if ((keyData & Keys.KeyCode) == Keys.Tab && (keyData & (Keys.Control | Keys.Alt)) == 0 && ProcessTabKey((keyData & Keys.Shift) == 0)) return true;
            return base.ProcessDialogKey(keyData);
        }
    }
}
