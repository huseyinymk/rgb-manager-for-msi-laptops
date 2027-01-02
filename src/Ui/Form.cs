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
using System.Threading;
using SkiaSharp;

namespace RgbManagerForMsiLaptops.Ui
{
    /// <summary>
    /// What a control drew last. The control has it, and so has every frame it is in; it is freed with the last of them. (Left to
    /// the garbage collector it stayed for long: a live view draws 60 of them in a second, each with the pixels of its lights, and
    /// the collector sees nothing of memory that is not its own.)
    /// </summary>
    sealed class Drawn
    {
        public readonly SKPicture Picture;
        int _users = 1;
        public Drawn(SKPicture p) { Picture = p; }
        public Drawn Take() { Interlocked.Increment(ref _users); return this; }
        public void Let() { if (Interlocked.Decrement(ref _users) == 0) Picture.Dispose(); }
    }

    /// <summary>
    /// One picture of a window, or of a part of it: what every control drew last and where it stands. Nothing in it changes any
    /// more, so the thread that draws the window can have it while the pages go on. Who asked for it disposes of it.
    /// </summary>
    public sealed class Frame : IDisposable
    {
        Drawn _drawn;
        float _x, _y, _w, _h;
        byte _alpha;
        bool _turned;   // from right to left: the window, and once more what stands straight in it
        Frame[] _children;

        /// <summary>The control and all it holds as they are now; what changed since the last frame is drawn first.</summary>
        public static Frame Of(Control c)
        {
            var f = new Frame { _drawn = c.Paint().Take(), _x = c.Shift.X, _y = c.Shift.Y, _w = c.Width, _h = c.Height, _alpha = (byte)Math.Round(c.Opacity * 255), _turned = c is Form ? Application.RightToLeft : c.Turned };
            if (f._alpha == 0) return f;
            int n = 0;
            ControlCollection kids = c.Controls;
            for (int i = 0; i < kids.Count; i++) if (Seen(kids[i], c)) n++;
            if (n == 0) return f;
            f._children = new Frame[n];
            int j = 0;
            for (int i = kids.Count - 1; i >= 0; i--)   // the first is on top: drawn last
            {
                Control k = kids[i];
                if (!Seen(k, c)) continue;
                Frame child = Of(k);
                child._x += k.Left; child._y += k.Top;
                f._children[j++] = child;
            }
            return f;
        }

        /// <summary>Nothing draws it any more. (From any thread: the window's own drawing lets go of it last.)</summary>
        public void Dispose()
        {
            Drawn d = Interlocked.Exchange(ref _drawn, null);
            if (d == null) return;
            d.Let();
            if (_children != null) foreach (Frame c in _children) c.Dispose();
        }

        static bool Seen(Control k, Control parent)
        {
            return k.OwnVisible && k.Opacity > 0 && k.Width > 0 && k.Height > 0
                   && k.Left + k.Shift.X < parent.Width && k.Top + k.Shift.Y < parent.Height && k.Right + k.Shift.X > 0 && k.Bottom + k.Shift.Y > 0;
        }

        public static void Draw(SKCanvas canvas, Frame f)
        {
            if (f._alpha == 0 || f._drawn == null) return;
            int was = canvas.Save();
            canvas.Translate(f._x, f._y);
            var r = new SKRect(0, 0, f._w, f._h);
            canvas.ClipRect(r);
            if (f._alpha < 255) using (var p = new SKPaint { Color = new SKColor(0, 0, 0, f._alpha) }) canvas.SaveLayer(r, p);
            if (f._turned) { canvas.Translate(f._w, 0); canvas.Scale(-1, 1); }
            canvas.DrawPicture(f._drawn.Picture);
            if (f._children != null) foreach (Frame c in f._children) Draw(canvas, c);
            canvas.RestoreToCount(was);
        }
    }

    public enum FormWindowState { Normal, Minimized, Maximized }
    public enum DialogResult { None, OK, Cancel, Yes, No }
    public enum CloseReason { None, UserClosing, WindowsShutDown, ApplicationExitCall }
    public class FormClosingEventArgs : EventArgs { public bool Cancel; public readonly CloseReason CloseReason; public FormClosingEventArgs(CloseReason r) { CloseReason = r; } }

    /// <summary>The system's side of a window: what shows its frames and hands it the mouse and the keys. Avalonia's on the screen (AvaloniaHost), a picture in memory for the tests (MemoryHost).</summary>
    public interface IWindowHost
    {
        void Show(); void Hide(); void Close(); void Activate();
        void WantFrame();                                  // call Form.Compose and show it at the next refresh of the screen
        void SetTitle(string title); void SetCursor(CursorShape shape); void SetSize(Size client); void SetMinimum(Size client); void SetLocation(Point p); void SetState(FormWindowState s);
        void SetResizable(bool on);
        void SetEditor(TextBox box);                       // the text box that has the focus, for the system's input methods; null = none
        double Scale { get; }                              // device pixels for each of a screen at 100 %
        Point Location { get; } Size OuterSize { get; } FormWindowState State { get; } bool Active { get; }
        Point ToScreen(Point client);
        Rectangle WorkingArea { get; }                     // of the screen the window is on, without taskbars
    }

    /// <summary>A window as the app's are, or one for a menu: no border, above the others, not on the taskbar, gone when it is left.</summary>
    public enum FormKind { Window, Menu }

    /// <summary>A window: the controls in it, and the way of the mouse and the keys to them.</summary>
    public class Form : ContainerControl
    {
        /// <summary>The app's picture on the windows and the taskbar: an .ico file's bytes.</summary>
        public static byte[] Icon;
        public FormKind Kind;
        /// <summary>false = it comes up without taking the keys from the window in front (the second window of a menu).</summary>
        public bool TakesFocus = true;
        /// <summary>
        /// A window is laid out before it is open: what starts the interface (Application.Starter) runs first, so that the scale
        /// of the screen is known by then.
        /// </summary>
        public Form() { _ = Application.Platform; base.Visible = false; }   // (not seen until Show)
        IWindowHost _host;
        string _title = "";
        Size _minimum;
        bool _closed, _framed, _opening, _resizable = true;
        Control _captured, _under, _pressed, _focused;
        Control _clicked; long _clickedAt; Point _clickedPlace;
        MouseButtons _buttons;
        Point _mouse = new Point(-1, -1);

        public IWindowHost Host { get { return _host; } }
        public override Size ClientSize { get { return base.ClientSize; } set { if (_host != null) _host.SetSize(value); else base.Size = value; } }
        public override bool IsHandleCreated { get { return _host != null && !_closed; } }
        public override Form FindForm() { return this; }
        public override string Text { get { return _title; } set { _title = value ?? ""; if (_host != null) _host.SetTitle(_title); } }

        // ---- the window itself

        /// <summary>Opens the window on a host of the running system (Application.NewHost), or on the one given.</summary>
        public void Open(IWindowHost host = null)
        {
            if (_host != null) return;
            Size size = Size;   // (the host may have one of its own before it is told)
            _host = host ?? Application.NewHost(this);
            _host.SetTitle(_title); _host.SetResizable(_resizable);
            if (!_minimum.IsEmpty) _host.SetMinimum(_minimum);
            _host.SetSize(size);
            Application.Open.Add(this);
            Created();
            OnLoad(EventArgs.Empty);
            FrameWanted();
        }
        public void Show()
        {
            // asked once more while the system is still making the window (it hands over messages meanwhile): the first call shows it
            if (_opening) return;
            _opening = true;
            try { Open(); } finally { _opening = false; }
            base.Visible = true;
            _host.Show();
            OnShown(EventArgs.Empty);
            FrameWanted();
        }
        /// <summary>The window goes off the screen and stays what it is. What its pictures take of the memory is given back.</summary>
        public new void Hide()
        {
            base.Visible = false;
            if (_host == null) return;
            _host.Hide();
            Rest();
            Application.GiveBack();
        }
        public void Activate() { if (_host != null) _host.Activate(); }
        /// <summary>Shows the window and waits until it is closed.</summary>
        public void ShowDialog() { Show(); Application.RunUntil(() => _closed); }
        public void Close() { Close(CloseReason.UserClosing); }
        /// <summary>Asks the pages, then closes; false when one of them keeps the window.</summary>
        public bool Close(CloseReason reason)
        {
            if (_closed) return true;
            var e = new FormClosingEventArgs(reason);
            OnFormClosing(e);
            if (e.Cancel) return false;
            _closed = true;
            if (_host != null) _host.Close();
            Application.Open.Remove(this);
            OnFormClosed(EventArgs.Empty);
            Dispose();
            return true;
        }
        protected virtual void OnLoad(EventArgs e) { }
        protected virtual void OnShown(EventArgs e) { if (Shown != null) Shown(this, e); }
        protected virtual void OnFormClosing(FormClosingEventArgs e) { if (FormClosing != null) FormClosing(this, e); }
        protected virtual void OnFormClosed(EventArgs e) { if (FormClosed != null) FormClosed(this, e); }
        protected virtual void OnActivated(EventArgs e) { }
        protected virtual void OnDeactivate(EventArgs e) { if (Deactivate != null) Deactivate(this, e); }
        protected virtual void OnScaleChanged(double scale) { }
        protected virtual void OnWindowStateChanged(EventArgs e) { }
        public event EventHandler Shown, Deactivate, FormClosed;
        public event EventHandler<FormClosingEventArgs> FormClosing;
        public bool IsClosed { get { return _closed; } }
        public bool Resizable { get { return _resizable; } set { _resizable = value; if (_host != null) _host.SetResizable(value); } }
        public Size MinimumSize { get { return _minimum; } set { _minimum = value; if (_host != null) _host.SetMinimum(value); } }
        public FormWindowState WindowState { get { return _host != null ? _host.State : FormWindowState.Normal; } set { if (_host != null) _host.SetState(value); } }
        public bool IsActive { get { return _host != null && _host.Active; } }
        /// <summary>A point as the system counts it, from the left, and back: the same but where the window runs from right to left.</summary>
        public Point Across(Point p) { if (Application.RightToLeft) p.X = Width - 1 - p.X; return p; }
        public Rectangle Across(Rectangle r) { if (Application.RightToLeft) r.X = Width - r.Right; return r; }
        public Point WindowToScreen(Point p) { return _host != null ? _host.ToScreen(Across(p)) : p; }
        public Rectangle WindowToScreen(Rectangle r) { return _host != null ? new Rectangle(_host.ToScreen(Across(r).Location), r.Size) : r; }
        public Point ScreenToWindow(Point p) { if (_host == null) return p; Point o = _host.ToScreen(Point.Empty); return Across(new Point(p.X - o.X, p.Y - o.Y)); }
        public Rectangle ScreenToWindow(Rectangle r) { if (_host == null) return r; Point o = _host.ToScreen(Point.Empty); return Across(new Rectangle(r.X - o.X, r.Y - o.Y, r.Width, r.Height)); }

        // ---- told by the host
        public void HostResized(Size client) { SetBounds(0, 0, client.Width, client.Height); FrameWanted(); }
        public void HostMoved() { OnLocationChanged(EventArgs.Empty); }
        public void HostScaled(double scale) { OnScaleChanged(scale); Invalidate(true); }
        public void HostLanguageChanged() { InputLanguageChanged(); }
        public void HostStateChanged() { OnWindowStateChanged(EventArgs.Empty); }
        public void HostActive(bool on)
        {
            if (on) OnActivated(EventArgs.Empty); else { _down.Clear(); MouseTaken(); OnDeactivate(EventArgs.Empty); }
            if (_focused != null) _focused.RaiseFocus(on);
        }
        /// <summary>
        /// The screen is about to show another picture of the window: whatever moves takes its next step (FrameStarts), then the
        /// frame is composed. What a step changes is in this very frame, so it asks for none.
        /// </summary>
        public void StartFrame()
        {
            _framed = true;
            try { if (FrameStarts != null) FrameStarts(); } catch (Exception ex) { Application.Failed(ex); }
            _framed = false;
        }
        public static event Action FrameStarts;
        /// <summary>Another frame after the one under way.</summary>
        public void NextFrame() { if (_host != null && !_closed) _host.WantFrame(); }
        /// <summary>The frames put together so far.</summary>
        public int FramesShown { get; private set; }
        public Frame Compose() { _framed = false; FramesShown++; return Frame.Of(this); }

        internal void FrameWanted()
        {
            if (_framed || _host == null || _closed) return;
            _framed = true;
            _host.WantFrame();
        }

        // ---- a control leaves, or is not to be seen any more

        internal void Forget(Control c)
        {
            if (_captured != null && (_captured == c || c.Contains(_captured))) SetCapture(null);
            if (_under != null && (_under == c || c.Contains(_under))) _under = null;
            if (_pressed != null && (_pressed == c || c.Contains(_pressed))) _pressed = null;
            if (_clicked != null && (_clicked == c || c.Contains(_clicked))) _clicked = null;
            if (_focused != null && (_focused == c || c.Contains(_focused))) SetFocus(null);
        }
        internal void Hidden(Control c)
        {
            Control was = _focused;
            if (_under != null && (_under == c || c.Contains(_under))) { Control u = _under; _under = null; u.RaiseEnter(false); }
            Forget(c);
            // the focus goes to what is next, as the system's own windows do: the keys stay in the window
            if (was != null && _focused == null) { Control next = Next(was, true); if (next != null && next != was && next.CanFocus) SetFocus(next); }
        }

        // ---- the focus

        public Control FocusedControl { get { return _focused; } }
        public void SetFocus(Control c)
        {
            if (_focused == c) return;
            Control was = _focused;
            _focused = c;
            if (_host != null) _host.SetEditor(c as TextBox);
            if (!IsActive) return;
            if (was != null) was.RaiseFocus(false);
            if (_focused == c && c != null) c.RaiseFocus(true);
            if (_focused == c && c != null) AccessibleChanged(c, AccessibleEvents.Focus, -1);
        }

        // ---- the mouse

        internal Control Captured { get { return _captured; } }
        internal void SetCapture(Control c)
        {
            if (_captured == c) return;
            Control was = _captured;
            _captured = c;
            if (was != null) was.RaiseCaptureChanged();
            if (c == null && _mouse.X >= 0) Over(At(_mouse));
        }
        /// <summary>Where the mouse is in the window; (-1, -1) = not over it.</summary>
        public Point MousePoint { get { return _mouse; } }

        /// <summary>The control the mouse would find at a point of the window: the innermost one that is seen, switched on and says the point is its own.</summary>
        public Control At(Point p) { return At(this, p); }
        static Control At(Control c, Point p)
        {
            ControlCollection kids = c.Controls;
            for (int i = 0; i < kids.Count; i++)
            {
                Control k = kids[i];
                if (!k.OwnVisible || !k.Enabled || !k.Bounds.Contains(p)) continue;
                var inner = new Point(p.X - k.Left, p.Y - k.Top);
                if (k.Turned) inner.X = k.Width - 1 - inner.X;
                if (k.HitTest(inner)) return At(k, inner);
            }
            return c;
        }

        void Over(Control c)
        {
            if (_under == c) return;
            Control was = _under;
            _under = c;
            if (was != null && !was.IsDisposed) was.RaiseEnter(false);
            if (_under == c && c != null) c.RaiseEnter(true);
            CursorChanged();
        }
        internal void CursorChanged() { Control c = _captured ?? _under; if (_host != null) _host.SetCursor(Application.Waiting ? CursorShape.Wait : _cursorOverride ?? (c != null ? c.Cursor : CursorShape.Default)); }
        CursorShape? _cursorOverride;
        /// <summary>One pointer over the whole window, whatever is under it (the explain mode's question mark); null = each control's own.</summary>
        public CursorShape? CursorOverride { get { return _cursorOverride; } set { _cursorOverride = value; CursorChanged(); } }

        static MouseEventArgs For(Control c, Point p, MouseButtons b, int clicks, int delta) { Point o = c.PointFromWindow(p); return new MouseEventArgs(b, clicks, o.X, o.Y, delta); }

        public void MouseMoved(Point p)
        {
            _mouse = p;
            Control c = _captured ?? At(p);
            if (Application.Filtered(new InputEvent { Kind = InputKind.MouseMove, Window = this, Target = c, At = p })) return;
            if (_captured == null) Over(c);
            if (c != null && !c.IsDisposed) c.Raise(InputKind.MouseMove, For(c, p, _buttons, 0, 0));
        }
        public void MouseGone() { _mouse = new Point(-1, -1); if (_captured == null) Over(null); }

        public void MousePressed(Point p, MouseButtons b)
        {
            _mouse = p; _buttons |= b;
            Control c = _captured ?? At(p);
            if (Application.Filtered(new InputEvent { Kind = InputKind.MouseDown, Window = this, Target = c, At = p })) return;
            if (c == null || c.IsDisposed) return;
            if (_captured == null) Over(c);
            bool twice = b == MouseButtons.Left && _clicked == c && c.WantsDoubleClicks && Application.Now - _clickedAt <= Application.DoubleClickTime
                         && Math.Abs(p.X - _clickedPlace.X) <= Application.DoubleClickSize && Math.Abs(p.Y - _clickedPlace.Y) <= Application.DoubleClickSize;
            _clicked = twice || b != MouseButtons.Left ? null : c; _clickedAt = Application.Now; _clickedPlace = p;
            _pressed = c;
            if (b == MouseButtons.Left && c.IsSelectable && c.FocusOnPress && c.CanFocus) SetFocus(c);
            if (c.IsDisposed) return;
            if (_captured == null) SetCapture(c);   // what is pressed has the mouse until it is let go
            c.Raise(InputKind.MouseDown, For(c, p, b, twice ? 2 : 1, 0));
            if (twice && !c.IsDisposed) c.RaiseDoubleClick(For(c, p, b, 2, 0));
        }

        public void MouseReleased(Point p, MouseButtons b)
        {
            _mouse = p; _buttons &= ~b;
            Control c = _captured ?? At(p);
            if (Application.Filtered(new InputEvent { Kind = InputKind.MouseUp, Window = this, Target = c, At = p })) return;
            Control pressed = _pressed;
            if (_buttons == MouseButtons.None) _pressed = null;
            if (c == null || c.IsDisposed) { if (_buttons == MouseButtons.None) SetCapture(null); return; }
            MouseEventArgs e = For(c, p, b, 1, 0);
            if (pressed == c && c.ClientRectangle.Contains(e.Location) && c.HitTest(e.Location)) c.RaiseClick(e);
            if (!c.IsDisposed) c.Raise(InputKind.MouseUp, e);
            if (_buttons == MouseButtons.None && _captured == c) SetCapture(null);
        }

        /// <summary>
        /// The mouse is this window's no more, though a button may still be down (Win + L, another program's dialog, the window goes to the
        /// back): what was pressed is let go without a click. Its release never comes, and the button stayed "held" for good.
        /// </summary>
        public void MouseTaken() { _buttons = MouseButtons.None; _pressed = null; SetCapture(null); }

        /// <summary>A turn of the wheel: to the control under the mouse, and outward from it until one uses it.</summary>
        public void Wheel(Point p, int delta)
        {
            _mouse = p;
            Control c = At(p);
            if (Application.Filtered(new InputEvent { Kind = InputKind.Wheel, Window = this, Target = c, At = p, Delta = delta })) return;
            WheelTo(c, p, delta);
        }
        public static void WheelTo(Control c, Point p, int delta)
        {
            for (; c != null; c = c.Parent)
            {
                MouseEventArgs e = For(c, p, MouseButtons.None, 0, delta);
                c.Raise(InputKind.Wheel, e);
                if (e.Handled) return;
            }
        }

        // ---- the keys

        readonly HashSet<Keys> _down = new HashSet<Keys>();
        internal bool IsDown(Keys k) { return _down.Contains(k); }
        /// <summary>The USB usage code of the key on its way - which key of the keyboard it is, whatever it types -, 0 = not known.</summary>
        public int KeyUsage;
        /// <summary>The key on its way is the keyboard's repeat of one that is held, no new press.</summary>
        public bool KeyRepeats { get; private set; }

        /// <summary>The containers around the control that want to see its keys first (KeyPreview), from the outermost in.</summary>
        static bool Previewed(Control c, InputKind kind, KeyEventArgs e)
        {
            if (c == null) return false;
            if (Previewed(c.Parent, kind, e)) return true;
            var p = c as ContainerControl;
            if (p == null || !p.KeyPreview) return false;
            p.RaiseKey(kind, e);
            return e.Handled;
        }

        public bool KeyPressed(Keys k)
        {
            KeyRepeats = !_down.Add(k & Keys.KeyCode);
            Control c = _focused ?? this;
            if (Application.Filtered(new InputEvent { Kind = InputKind.KeyDown, Window = this, Target = c, Key = k })) return true;
            if (c.IsDisposed) return true;
            if (c.AskCmd(k)) return true;
            if (!c.AskInput(k) && c.AskDialog(k)) return true;
            var e = new KeyEventArgs(k);
            if (!Previewed(c.Parent, InputKind.KeyDown, e) && !c.IsDisposed) c.RaiseKey(InputKind.KeyDown, e);
            return e.Handled || e.SuppressKeyPress;
        }
        public void KeyReleased(Keys k)
        {
            _down.Remove(k & Keys.KeyCode);
            Control c = _focused ?? this;
            if (Application.Filtered(new InputEvent { Kind = InputKind.KeyUp, Window = this, Target = c, Key = k })) return;
            var e = new KeyEventArgs(k);
            if (!c.IsDisposed && !Previewed(c.Parent, InputKind.KeyUp, e) && !c.IsDisposed) c.RaiseKey(InputKind.KeyUp, e);
        }
        public void Typed(string text)
        {
            Control c = _focused ?? this;
            foreach (char ch in text)
            {
                if (Application.Filtered(new InputEvent { Kind = InputKind.KeyPress, Window = this, Target = c })) continue;
                if (!c.IsDisposed) c.RaisePress(new KeyPressEventArgs(ch));
            }
        }

        protected override bool ProcessCmdKey(Keys keyData) { return false; }
        protected override bool ProcessDialogKey(Keys keyData)
        {
            if ((keyData & Keys.KeyCode) != Keys.Tab || (keyData & (Keys.Control | Keys.Alt)) != 0) return false;
            Control next = Next(_focused, (keyData & Keys.Shift) == 0);
            if (next == null) return false;
            next.Focus();
            return true;
        }

        // ---- a screen reader
        internal void AccessibleChanged(Control c, AccessibleEvents e, int child) { if (AccessibleEvent != null) AccessibleEvent(c, e, child); }
        /// <summary>Something a screen reader is told of changed: the control, what about it, and which of the parts it draws (-1 = itself). Listened to only while a screen reader asks.</summary>
        public event Action<Control, AccessibleEvents, int> AccessibleEvent;
        bool _partsDue;
        /// <summary>Controls came, went or were hidden: told once for all of them that do so together.</summary>
        internal void PartsChanged()
        {
            if (AccessibleEvent == null || _partsDue) return;
            _partsDue = true;
            Application.Post(delegate { _partsDue = false; if (!_closed) AccessibleChanged(this, AccessibleEvents.Parts, -1); });
        }
    }
}
