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

namespace RgbManagerForMsiLaptops.Ui
{
    /// <summary>What the toolkit asks of the system it runs on: Avalonia's (AvaloniaPlatform), or nothing but memory (MemoryPlatform, the self-tests and the pictures of --ui-shots).</summary>
    public interface IPlatform
    {
        IWindowHost NewHost(Form form);
        void Post(Action a);                                  // on the interface's thread, after what it does now
        void RunUntil(Func<bool> done);                       // handles events until done() - what a question or a drag waits in
        void DoEvents();                                      // the events that wait now, then back
        void SetClipboard(string text);
        void GetClipboard(Action<string> then);
        /// <summary>all: what "All files" is called, for a second choice in the dialog; null = only those.</summary>
        string OpenFile(Form owner, string title, string filterName, string[] patterns, string all);
        string SaveFile(Form owner, string title, string filterName, string pattern, string proposedName);
        string OpenFolder(Form owner, string title);
        Keys ModifierKeys { get; }
        MouseButtons MouseButtons { get; }
        Point MousePosition { get; }                          // on the screen
        int DoubleClickTime { get; }
        bool Animations { get; }                              // the system's own switch for movements
        double Scale { get; }                                 // of the primary screen: before a window is on one
        Rectangle ScreenAt(Point p);                          // the whole screen a point is on
        void Run();                                           // until Exit
        void Exit();
    }

    public static class Application
    {
        static IPlatform _platform;
        /// <summary>Makes the platform the first time something of it is needed: a command line, an install without a window never need it.</summary>
        public static Func<IPlatform> Starter;
        static Thread _ui;
        static readonly List<IInputFilter> _filters = new List<IInputFilter>();
        static bool _waiting;
        internal static readonly List<Form> Open = new List<Form>();
        /// <summary>
        /// The windows run from right to left, for a language that is written so (Lang.Use): each is drawn turned around as a whole
        /// (Control.Mirrored), so that no page has to know of it.
        /// </summary>
        public static bool RightToLeft { get { return _rightToLeft; } set { if (_rightToLeft == value) return; _rightToLeft = value; foreach (Form f in Open) f.Invalidate(true); } }
        static bool _rightToLeft;
        /// <summary>The key is held down now, as the app's windows have seen it.</summary>
        public static bool IsKeyDown(Keys k) { foreach (Form f in Open) if (f.IsDown(k)) return true; return false; }

        /// <summary>The thread this is called on is the interface's from now on.</summary>
        public static void Start(IPlatform platform) { _platform = platform; _ui = Thread.CurrentThread; }
        public static IPlatform Platform { get { if (_platform == null && Starter != null) Start(Starter()); return _platform; } }
        public static bool OnUiThread { get { return _ui == null || Thread.CurrentThread == _ui; } }

        internal static IWindowHost NewHost(Form f) { return Platform.NewHost(f); }
        public static void Post(Action a) { if (_platform != null) _platform.Post(() => Safe(a)); }
        /// <summary>Runs it on the interface's thread and waits for it.</summary>
        public static void Send(Action a)
        {
            if (OnUiThread) { a(); return; }
            using (var done = new ManualResetEventSlim()) { Exception failed = null; _platform.Post(() => { try { a(); } catch (Exception ex) { failed = ex; } finally { done.Set(); } }); done.Wait(); if (failed != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failed).Throw(); }   // (with the place it failed at)
        }
        static void Safe(Action a) { try { a(); } catch (Exception ex) { Failed(ex); } }
        /// <summary>An exception nobody caught on the interface's thread: the app writes it down and goes on.</summary>
        public static event Action<Exception> ThreadException;
        internal static void Failed(Exception ex) { Action<Exception> h = ThreadException; if (h != null) h(ex); }

        public static void DoEvents() { if (_platform != null) _platform.DoEvents(); }
        public static void RunUntil(Func<bool> done) { Platform.RunUntil(done); }
        /// <summary>Handles what comes until Exit.</summary>
        public static void Run() { Platform.Run(); }
        /// <summary>
        /// Nothing is shown any more, maybe for days: what the collector holds back for later goes to the system, and Windows is
        /// told that the pages the app does not use now may go as well - those it does use come back one by one at once.
        /// </summary>
        public static void GiveBack()
        {
            GC.Collect(2, GCCollectionMode.Aggressive, true, true);
            if (OperatingSystem.IsWindows()) WindowsNative.TrimMemory();
        }
        /// <summary>A message of the system's own, from any thread and without the toolkit: when the app's windows may be what failed.</summary>
        public static void SystemError(string text, string title)
        {
            if (OperatingSystem.IsWindows()) WindowsNative.Error(text, title); else Console.Error.WriteLine(title + ": " + text);
        }
        public static void Exit() { if (_platform != null) _platform.Exit(); }

        public static void AddFilter(IInputFilter f) { _filters.Remove(f); _filters.Add(f); }
        public static void RemoveFilter(IInputFilter f) { _filters.Remove(f); }
        /// <summary>
        /// The newest filter first: a list opened over a page sees the keys before the page's own filter does. The filters of the
        /// moment the event came: one that goes while another works (a list a click closes) is asked no more, one that comes then
        /// (the explain mode, newest again) waits for the next event.
        /// </summary>
        internal static bool Filtered(InputEvent e)
        {
            if (_filters.Count == 0) return false;
            IInputFilter[] now = _filters.ToArray();
            for (int i = now.Length - 1; i >= 0; i--) if (_filters.Contains(now[i]) && now[i].Filter(e)) return true;
            return false;
        }

        /// <summary>Milliseconds that only ever go up.</summary>
        public static long Now { get { return Environment.TickCount64; } }
        public static int DoubleClickTime { get { return _platform != null ? _platform.DoubleClickTime : 500; } }
        public const int DoubleClickSize = 4, DragSize = 4;
        public static Keys ModifierKeys { get { return _platform != null ? _platform.ModifierKeys : Keys.None; } }
        public static MouseButtons MouseButtons { get { return _platform != null ? _platform.MouseButtons : MouseButtons.None; } }
        public static Point MousePosition { get { return _platform != null ? _platform.MousePosition : Point.Empty; } }
        public static void SetClipboard(string text) { if (_platform != null) _platform.SetClipboard(text ?? ""); }
        public static void GetClipboard(Action<string> then) { if (_platform != null) _platform.GetClipboard(then); }

        /// <summary>The app is at work and takes no click: the hourglass over every window of it.</summary>
        public static bool Waiting { get { return _waiting; } set { _waiting = value; if (WaitingChanged != null) WaitingChanged(); } }
        public static event Action WaitingChanged;
    }

    /// <summary>Calls back on the interface's thread every Interval milliseconds. A tick that comes while the one before is still waiting or at work is left out.</summary>
    public sealed class Timer : IDisposable
    {
        System.Threading.Timer _timer;
        int _interval = 100, _round;
        int _pending;
        bool _on;
        public event EventHandler Tick;
        public int Interval { get { return _interval; } set { _interval = Math.Max(1, value); if (_on) { Stop(); Start(); } } }
        public bool Enabled { get { return _on; } set { if (value) Start(); else Stop(); } }
        public void Start()
        {
            if (_on) return;
            _on = true;
            int round = ++_round;   // a tick of before the last Stop is none any more
            _timer = new System.Threading.Timer(delegate
            {
                if (Interlocked.CompareExchange(ref _pending, 1, 0) != 0) return;
                Application.Post(() => { Interlocked.Exchange(ref _pending, 0); if (_on && round == _round && Tick != null) Tick(this, EventArgs.Empty); });
            }, null, _interval, _interval);
        }
        public void Stop() { if (!_on) return; _on = false; _round++; if (_timer != null) { _timer.Dispose(); _timer = null; } }
        public void Dispose() { Stop(); }
    }

    public enum AccessibleRole { Default, StaticText, PushButton, CheckButton, Slider, ComboBox, List, ListItem, Table, Graphic, Separator, SpinButton, Text, Pane }
    [Flags] public enum AccessibleStates { None = 0, Unavailable = 1, Selected = 2, Focused = 4, Checked = 16, Invisible = 0x8000, Focusable = 0x100000, Selectable = 0x200000 }
    public enum AccessibleEvents { Focus, Selection, StateChange, ValueChange, Parts }

    /// <summary>What a screen reader is told of a part of a window: a control's, or one of the rows or keys a control draws. The host hands it on to the system's own way (ScreenReader.cs).</summary>
    public class AccessibleObject
    {
        public virtual string Name { get { return null; } }
        public virtual string Description { get { return null; } }
        public virtual string Value { get { return null; } }
        public virtual AccessibleRole Role { get { return AccessibleRole.Default; } }
        public virtual AccessibleStates State { get { return AccessibleStates.None; } }
        /// <summary>What a press on it does; null = nothing.</summary>
        public virtual string DefaultAction { get { return null; } }
        public virtual void DoDefaultAction() { }
        /// <summary>Its place in the window.</summary>
        public virtual Rectangle Bounds { get { return Rectangle.Empty; } }
        /// <summary>The parts it draws itself (a list's rows, a keyboard's keys).</summary>
        public virtual int GetChildCount() { return 0; }
        public virtual AccessibleObject GetChild(int i) { return null; }
        /// <summary>Which of them the keyboard is on; -1 = none.</summary>
        public virtual int FocusedChild { get { return -1; } }
        public virtual void Select(AccessibleSelection how) { }
    }
    [Flags] public enum AccessibleSelection { None = 0, TakeFocus = 1, TakeSelection = 2, AddSelection = 8, RemoveSelection = 16 }

    public class ControlAccessible : AccessibleObject
    {
        public readonly Control Owner;
        public ControlAccessible(Control c) { Owner = c; }
        public override string Name
        {
            get
            {
                if (!string.IsNullOrEmpty(Owner.AccessibleName)) return Owner.AccessibleName;
                if (!(Owner is TextBox)) return Owner.Text;
                // the text box within a control of several parts (a number box) is called what that one is
                return Owner.Parent != null && !string.IsNullOrEmpty(Owner.Parent.AccessibleName) ? Owner.Parent.AccessibleName : null;
            }
        }
        public override string Description { get { return Owner.AccessibleDescription; } }
        public override string Value { get { return Owner is TextBox ? Owner.Text : null; } }
        public override AccessibleRole Role { get { return Owner.AccessibleRole != AccessibleRole.Default ? Owner.AccessibleRole : Owner is TextBox ? AccessibleRole.Text : AccessibleRole.Pane; } }
        public override AccessibleStates State
        {
            get
            {
                AccessibleStates s = AccessibleStates.None;
                if (!Owner.Enabled) s |= AccessibleStates.Unavailable;
                if (!Owner.Visible) s |= AccessibleStates.Invisible;
                if (Owner.IsSelectable) s |= AccessibleStates.Focusable;
                if (Owner.Focused) s |= AccessibleStates.Focused;
                return s;
            }
        }
        public override Rectangle Bounds { get { return Owner.RectangleToWindow(new Rectangle(Point.Empty, Owner.Size)); } }

        /// <summary>Whether a screen reader hears of the control: a panel that only holds others together is left out, and so are a line and a picture or text that says nothing.</summary>
        public bool Told
        {
            get
            {
                AccessibleRole r = Role;
                if (r == AccessibleRole.Separator) return false;
                return r != AccessibleRole.Pane && r != AccessibleRole.Graphic && r != AccessibleRole.StaticText || !string.IsNullOrEmpty(Name);
            }
        }

        /// <summary>The controls a screen reader finds within this one, in the order Tab goes through them; those of a panel it does not hear of stand in its place.</summary>
        public List<ControlAccessible> Parts() { var all = new List<ControlAccessible>(); Collect(Owner, all); return all; }
        static void Collect(Control c, List<ControlAccessible> all)
        {
            foreach (Control k in c.InOrder())
            {
                if (!k.OwnVisible) continue;
                var a = k.AccessibilityObject as ControlAccessible;
                if (a != null && a.Told) all.Add(a); else Collect(k, all);
            }
        }
        /// <summary>The nearest one around the control, or itself, that a screen reader hears of; null = the window.</summary>
        public static ControlAccessible Around(Control c)
        {
            for (; c != null && !(c is Form); c = c.Parent) { var a = c.AccessibilityObject as ControlAccessible; if (a != null && a.Told) return a; }
            return null;
        }
    }

    // ------------------------------------------------------------------ the two layouts beside docking

    /// <summary>Its controls in a row from the left, each in the middle of the height, as wide and as high as they need.</summary>
    public class FlowPanel : Panel
    {
        int _wrap;
        /// <summary>Controls that go past this width start another row; 0 = one row, however long.</summary>
        public int WrapWidth { get { return _wrap; } set { if (_wrap == value) return; _wrap = value; PerformLayout(); } }

        /// <summary>Its children stand side by side by their widths: one that grows or shrinks moves the others (Control.OnChildResized).</summary>
        protected override void OnChildResized(Control child) { PerformLayout(); }

        protected override void OnLayout()
        {
            int y = Padding.Top, widest = 0, i = 0;
            while (i < Controls.Count)
            {
                // a row: as many as fit, at least one
                int x = Padding.Left, h = 0, from = i;
                for (; i < Controls.Count; i++)
                {
                    Control c = Controls[i];
                    if (!c.OwnVisible) continue;
                    int w = c.Margin.Left + c.Width;
                    if (_wrap > 0 && h > 0 && x + w > _wrap - Padding.Right) break;
                    x += w + c.Margin.Right;
                    h = Math.Max(h, c.Height + c.Margin.Vertical);
                }
                int at = Padding.Left;
                for (int k = from; k < i; k++)
                {
                    Control c = Controls[k];
                    if (!c.OwnVisible) continue;
                    at += c.Margin.Left;
                    c.Location = new Point(at, y + c.Margin.Top + (h - c.Margin.Vertical - c.Height) / 2);
                    at += c.Width + c.Margin.Right;
                }
                widest = Math.Max(widest, x);
                y += h;
            }
            if (AutoSize) Size = new Size(widest + Padding.Right, y + Padding.Bottom);
        }
    }

    public enum Orientation { Horizontal, Vertical }

    /// <summary>Two panels with a bar between them that is dragged: one above the other (Horizontal), or side by side.</summary>
    public class SplitPanel : Panel
    {
        public readonly Panel Panel1 = new Panel(), Panel2 = new Panel();
        Orientation _orientation = Orientation.Horizontal;
        int _distance = 100, _bar = 4, _grab;
        bool _drag;
        public int Panel1MinSize = 25, Panel2MinSize = 25;
        public event EventHandler SplitterMoved;
        public SplitPanel()
        {
            Controls.Add(Panel1); Controls.Add(Panel2);
            // the bar's pointer is this container's own, and a control without
            // a pointer of its own takes its parent's: the panels have the plain one, or everything in them showed the
            // up-and-down pointer once the mouse had touched the bar - the whole zone page
            Panel1.Cursor = Panel2.Cursor = CursorShape.Default;
        }
        public Orientation Orientation { get { return _orientation; } set { _orientation = value; PerformLayout(); } }
        public int SplitterWidth { get { return _bar; } set { _bar = value; PerformLayout(); } }
        int Room { get { return _orientation == Orientation.Horizontal ? Height : Width; } }
        /// <summary>Where the bar stands; another place raises SplitterMoved, whoever moved it.</summary>
        public int SplitterDistance
        {
            get { return _distance; }
            set { int was = _distance; _distance = value; PerformLayout(); if (_distance != was && SplitterMoved != null) SplitterMoved(this, EventArgs.Empty); }
        }
        protected override void OnLayout()
        {
            if (Room <= 0) return;
            int d = Math.Max(Panel1MinSize, Math.Min(_distance, Room - _bar - Panel2MinSize));
            d = Math.Max(0, Math.Min(d, Room - _bar));
            _distance = d;
            if (_orientation == Orientation.Horizontal) { Panel1.SetBounds(0, 0, Width, d); Panel2.SetBounds(0, d + _bar, Width, Math.Max(0, Height - d - _bar)); }
            else { Panel1.SetBounds(0, 0, d, Height); Panel2.SetBounds(d + _bar, 0, Math.Max(0, Width - d - _bar), Height); }
        }
        CursorShape Bar { get { return _orientation == Orientation.Horizontal ? CursorShape.SizeNS : CursorShape.SizeWE; } }
        protected override void OnMouseEnter(EventArgs e) { Cursor = Bar; base.OnMouseEnter(e); }   // the panels cover the rest: the mouse on this one is on the bar
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { _drag = true; _grab = (_orientation == Orientation.Horizontal ? e.Y : e.X) - _distance; } }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_drag) return;
            SplitterDistance = (_orientation == Orientation.Horizontal ? e.Y : e.X) - _grab;
        }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _drag = false; }
        protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if (!Capture) _drag = false; }
    }
}
