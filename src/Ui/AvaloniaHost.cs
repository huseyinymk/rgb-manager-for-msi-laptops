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
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Input.TextInput;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.Styling;
using Avalonia.Threading;
using AvKey = Avalonia.Input.Key;
using Point = System.Drawing.Point;
using Size = System.Drawing.Size;

namespace RgbManagerForMsiLaptops.Ui
{
    // The toolkit on a real system: Avalonia opens the windows, shows the frames with the graphics card and brings the mouse, the
    // keys, the clipboard and the file dialogs - the same way on Windows and Linux. Nothing else of it is used.

    sealed class UiApp : Avalonia.Application { public UiApp() { RequestedThemeVariant = ThemeVariant.Dark; } }   // (the title bars and the system's own parts)

    public sealed class AvaloniaPlatform : IPlatform
    {
        internal static Keys Modifiers; internal static MouseButtons Buttons; internal static Point Mouse;
        static readonly List<AvaloniaHost> Hosts = new List<AvaloniaHost>();
        readonly System.Threading.CancellationTokenSource _end = new System.Threading.CancellationTokenSource();

        /// <summary>The interface's thread: the one this is called on.</summary>
        public AvaloniaPlatform()
        {
            AppBuilder b = AppBuilder.Configure(() => new UiApp()).UsePlatformDetect().With(new SkiaOptions { MaxGpuResourceSizeBytes = 128 * 1024 * 1024 });
            // without a lifetime of Avalonia's: it would close the app's windows while Windows only asks whether the session may end
            b.SetupWithoutStarting();
            Dispatcher.UIThread.UnhandledException += (s, e) => { Ui.Application.Failed(e.Exception); e.Handled = true; };
        }

        public void Run() { Dispatcher.UIThread.MainLoop(_end.Token); }
        public void Exit() { _end.Cancel(); }
        public IWindowHost NewHost(Form form) { var h = new AvaloniaHost(form, this); Hosts.Add(h); return h; }
        internal void Gone(AvaloniaHost h) { Hosts.Remove(h); }
        public void Post(Action a) { Dispatcher.UIThread.Post(a, DispatcherPriority.Normal); }
        public void DoEvents() { Dispatcher.UIThread.RunJobs(); }
        public void RunUntil(Func<bool> done)
        {
            if (done()) return;
            var frame = new DispatcherFrame();
            var t = new DispatcherTimer(TimeSpan.FromMilliseconds(10), DispatcherPriority.Background, (s, e) => { if (done()) frame.Continue = false; });
            t.Start();
            try { Dispatcher.UIThread.PushFrame(frame); } finally { t.Stop(); }
        }

        static Window AnyWindow { get { foreach (AvaloniaHost h in Hosts) if (h.Window != null && h.Window.IsActive) return h.Window; return Hosts.Count > 0 ? Hosts[0].Window : null; } }
        public void SetClipboard(string text) { Window w = AnyWindow; if (w != null && w.Clipboard != null) _ = w.Clipboard.SetValueAsync(DataFormat.Text, text); }
        public void GetClipboard(Action<string> then)
        {
            Window w = AnyWindow;
            if (w == null || w.Clipboard == null) { then(null); return; }
            w.Clipboard.TryGetTextAsync().ContinueWith(t => Post(() => then(t.IsCompletedSuccessfully ? t.Result : null)));
        }

        /// <summary>The system's dialog is asked and waited for: the pages were written for an answer, not for a promise of one.</summary>
        T Wait<T>(Task<T> task) { RunUntil(() => task.IsCompleted); return task.IsCompletedSuccessfully ? task.Result : default; }
        static IStorageProvider Files(Form owner) { var h = owner != null ? owner.Host as AvaloniaHost : null; return h != null && h.Window != null ? h.Window.StorageProvider : null; }
        public string OpenFile(Form owner, string title, string filterName, string[] patterns, string all)
        {
            IStorageProvider p = Files(owner); if (p == null) return null;
            var types = new List<FilePickerFileType> { new FilePickerFileType(filterName) { Patterns = patterns } };
            if (all != null) types.Add(new FilePickerFileType(all) { Patterns = new[] { "*" } });
            var list = Wait(p.OpenFilePickerAsync(new FilePickerOpenOptions { Title = title, AllowMultiple = false, FileTypeFilter = types }));
            return list != null && list.Count > 0 ? list[0].TryGetLocalPath() : null;
        }
        public string SaveFile(Form owner, string title, string filterName, string pattern, string proposedName)
        {
            IStorageProvider p = Files(owner); if (p == null) return null;
            var o = new FilePickerSaveOptions { Title = title, SuggestedFileName = proposedName, ShowOverwritePrompt = true };
            // Windows' dialog adds the ending itself and then asks about the file of that name. On Linux Avalonia adds it after the
            // dialog has asked about the name without it: there the name comes back as typed, and Dialogs.SaveFile adds and asks
            if (OperatingSystem.IsWindows()) { o.DefaultExtension = pattern.TrimStart('*', '.'); o.FileTypeChoices = new[] { new FilePickerFileType(filterName) { Patterns = new[] { pattern } } }; }
            IStorageFile f = Wait(p.SaveFilePickerAsync(o));
            return f != null ? f.TryGetLocalPath() : null;
        }
        public string OpenFolder(Form owner, string title)
        {
            IStorageProvider p = Files(owner); if (p == null) return null;
            var list = Wait(p.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title, AllowMultiple = false }));
            return list != null && list.Count > 0 ? list[0].TryGetLocalPath() : null;
        }

        public Keys ModifierKeys { get { return Modifiers; } }
        public MouseButtons MouseButtons { get { return Buttons; } }
        public Point MousePosition { get { return Mouse; } }
        public int DoubleClickTime { get { IPlatformSettings s = Avalonia.Application.Current != null ? Avalonia.Application.Current.PlatformSettings : null; return s != null ? (int)s.GetDoubleTapTime(PointerType.Mouse).TotalMilliseconds : 500; } }
        public bool Animations { get { return !OperatingSystem.IsWindows() || WindowsNative.Animations; } }

        static Window _probe;   // never shown: a window is what Avalonia tells the screens to
        static Screens Screens { get { Window w = AnyWindow ?? (_probe ?? (_probe = new Window())); return w.Screens; } }
        public double Scale { get { Screen s = Screens.Primary ?? Screens.All.FirstOrDefault(); return s != null ? s.Scaling : 1; } }
        public Rectangle ScreenAt(Point p)
        {
            Screen s = Screens.ScreenFromPoint(new PixelPoint(p.X, p.Y)) ?? Screens.Primary;
            return s == null ? new Rectangle(0, 0, 1280, 720) : new Rectangle(s.Bounds.X, s.Bounds.Y, s.Bounds.Width, s.Bounds.Height);
        }

        // ---- the keys, by the numbers Windows gives them

        static readonly Dictionary<AvKey, Keys> Map = Build();
        static Dictionary<AvKey, Keys> Build()
        {
            var d = new Dictionary<AvKey, Keys>();
            // the names the two have in common first (letters, digits, F1 to F24, the numpad, the media keys)
            foreach (AvKey k in Enum.GetValues(typeof(AvKey))) { Keys v; if (Enum.TryParse(k.ToString(), out v)) d[k] = v; }
            d[AvKey.LeftShift] = Keys.ShiftKey; d[AvKey.RightShift] = Keys.ShiftKey; d[AvKey.LeftCtrl] = Keys.ControlKey; d[AvKey.RightCtrl] = Keys.ControlKey;
            d[AvKey.LeftAlt] = Keys.Menu; d[AvKey.RightAlt] = Keys.Menu; d[AvKey.Back] = Keys.Back; d[AvKey.Enter] = Keys.Enter; d[AvKey.Escape] = Keys.Escape;
            d[AvKey.PageUp] = Keys.PageUp; d[AvKey.PageDown] = Keys.PageDown; d[AvKey.CapsLock] = Keys.Capital; d[AvKey.PrintScreen] = Keys.Snapshot; d[AvKey.Apps] = Keys.Apps;
            d[AvKey.OemPlus] = Keys.Oemplus; d[AvKey.OemComma] = Keys.Oemcomma; d[AvKey.OemTilde] = Keys.Oemtilde;
            return d;
        }
        // ---- which key of the keyboard it is: the USB usage code of each, by the name the W3C gives its place
        static readonly Dictionary<PhysicalKey, int> Usages = BuildUsages();
        static Dictionary<PhysicalKey, int> BuildUsages()
        {
            var d = new Dictionary<PhysicalKey, int>();
            string[] row =
            {
                // 4 ...
                "A", "B", "C", "D", "E", "F", "G", "H", "I", "J", "K", "L", "M", "N", "O", "P", "Q", "R", "S", "T", "U", "V", "W", "X", "Y", "Z",
                "Digit1", "Digit2", "Digit3", "Digit4", "Digit5", "Digit6", "Digit7", "Digit8", "Digit9", "Digit0",
                "Enter", "Escape", "Backspace", "Tab", "Space", "Minus", "Equal", "BracketLeft", "BracketRight", "Backslash", "", "Semicolon", "Quote", "Backquote",
                "Comma", "Period", "Slash", "CapsLock", "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12",
                "PrintScreen", "ScrollLock", "Pause", "Insert", "Home", "PageUp", "Delete", "End", "PageDown", "ArrowRight", "ArrowLeft", "ArrowDown", "ArrowUp",
                "NumLock", "NumPadDivide", "NumPadMultiply", "NumPadSubtract", "NumPadAdd", "NumPadEnter",
                "NumPad1", "NumPad2", "NumPad3", "NumPad4", "NumPad5", "NumPad6", "NumPad7", "NumPad8", "NumPad9", "NumPad0", "NumPadDecimal",
                "IntlBackslash", "ContextMenu", "", "NumPadEqual", "F13", "F14", "F15", "F16", "F17", "F18", "F19", "F20", "F21", "F22", "F23", "F24"
            };
            for (int i = 0; i < row.Length; i++) Add(d, row[i], 4 + i);
            Add(d, "NumPadComma", 0x85); Add(d, "IntlRo", 0x87); Add(d, "KanaMode", 0x88); Add(d, "IntlYen", 0x89); Add(d, "Convert", 0x8A); Add(d, "NonConvert", 0x8B); Add(d, "Lang1", 0x90); Add(d, "Lang2", 0x91);
            string[] mods = { "ControlLeft", "ShiftLeft", "AltLeft", "MetaLeft", "ControlRight", "ShiftRight", "AltRight", "MetaRight" };
            for (int i = 0; i < mods.Length; i++) Add(d, mods[i], 0xE0 + i);
            return d;
        }
        static void Add(Dictionary<PhysicalKey, int> d, string name, int usage) { PhysicalKey k; if (name.Length > 0 && Enum.TryParse(name, out k)) d[k] = usage; }
        internal static int UsageOf(PhysicalKey k) { int u; return Usages.TryGetValue(k, out u) ? u : 0; }

        internal static Keys Of(AvKey k) { Keys v; return Map.TryGetValue(k, out v) ? v : Keys.None; }
        internal static Keys Of(KeyModifiers m)
        {
            return ((m & KeyModifiers.Shift) != 0 ? Keys.Shift : 0) | ((m & KeyModifiers.Control) != 0 ? Keys.Control : 0) | ((m & KeyModifiers.Alt) != 0 ? Keys.Alt : 0);
        }
    }

    /// <summary>One window of the app on the screen.</summary>
    public sealed class AvaloniaHost : IWindowHost
    {
        readonly Form _form;
        readonly AvaloniaPlatform _platform;
        internal readonly Window Window;
        readonly Surface _surface;
        bool _closing, _shown;
        double _scale = 1;
        TextBox _editor;

        internal AvaloniaHost(Form form, AvaloniaPlatform platform)
        {
            _form = form; _platform = platform;
            _surface = new Surface(this);
            Window = new FormWindow(this) { Content = _surface, Background = Avalonia.Media.Brushes.Black, SizeToContent = SizeToContent.Manual, WindowStartupLocation = WindowStartupLocation.CenterScreen };
            if (Form.Icon != null) using (var s = new System.IO.MemoryStream(Form.Icon)) Window.Icon = new WindowIcon(s);
            if (form.Kind == FormKind.Menu) { Window.WindowDecorations = WindowDecorations.None; Window.ShowInTaskbar = false; Window.Topmost = true; Window.CanResize = false; }
            Window.ShowActivated = form.TakesFocus;
            _scale = Window.RenderScaling;
            // (the keyboard layout the user switched to: the keys drawn on the pages go with it)
            if (OperatingSystem.IsWindows()) Win32Properties.AddWndProcHookCallback(Window, (IntPtr w, uint msg, IntPtr wp, IntPtr lp, ref bool handled) => { if (msg == WindowsNative.InputLanguageChanged) _form.HostLanguageChanged(); return IntPtr.Zero; });
            Window.ScalingChanged += (s, e) => { _scale = Window.RenderScaling; _form.HostScaled(_scale); Resized(); };
            Window.Activated += (s, e) => _form.HostActive(true);
            Window.Deactivated += (s, e) => _form.HostActive(false);
            Window.PositionChanged += (s, e) => _form.HostMoved();
            Window.PropertyChanged += (s, e) => { if (e.Property == Window.WindowStateProperty) _form.HostStateChanged(); };
            Window.Closing += (s, e) =>
            {
                if (_closing) return;
                e.Cancel = true;   // the form decides, and closes the window itself
                Ui.CloseReason why = e.CloseReason == WindowCloseReason.OSShutdown ? Ui.CloseReason.WindowsShutDown : e.CloseReason == WindowCloseReason.ApplicationShutdown ? Ui.CloseReason.ApplicationExitCall : Ui.CloseReason.UserClosing;
                _form.Close(why);
            };
        }

        /// <summary>Avalonia's window, but for what it tells a screen reader (ScreenReader.cs).</summary>
        sealed class FormWindow : Window
        {
            readonly AvaloniaHost _h;
            public FormWindow(AvaloniaHost h) { _h = h; }
            protected override Type StyleKeyOverride { get { return typeof(Window); } }
            protected override Avalonia.Automation.Peers.AutomationPeer OnCreateAutomationPeer() { return new WindowPeer(_h, _h._form); }
        }

        // ---- the window
        public void Show()
        {
            _shown = true;
            if (OperatingSystem.IsWindows() && _form.Kind == FormKind.Window) WindowsNative.TitleBar(Handle, _form.BackColor);
            Window.Show();
            Resized();
        }
        public void Hide() { Window.Hide(); }
        public void Close() { _closing = true; try { Window.Close(); } catch (InvalidOperationException) { } _platform.Gone(this); }
        public void Activate() { if (Window.WindowState == WindowState.Minimized) Window.WindowState = WindowState.Normal; Window.Activate(); }
        public void SetTitle(string title) { Window.Title = title; }
        public void SetSize(System.Drawing.Size client) { Window.Width = client.Width / _scale; Window.Height = client.Height / _scale; }
        public void SetMinimum(System.Drawing.Size client) { Window.MinWidth = client.Width / _scale; Window.MinHeight = client.Height / _scale; }
        public void SetLocation(System.Drawing.Point p) { Window.WindowStartupLocation = WindowStartupLocation.Manual; Window.Position = new PixelPoint(p.X, p.Y); }
        public void SetResizable(bool on) { Window.CanResize = on; }
        public void SetState(FormWindowState s) { Window.WindowState = s == FormWindowState.Maximized ? WindowState.Maximized : s == FormWindowState.Minimized ? WindowState.Minimized : WindowState.Normal; }
        public FormWindowState State { get { return Window.WindowState == WindowState.Minimized ? FormWindowState.Minimized : Window.WindowState == WindowState.Normal ? FormWindowState.Normal : FormWindowState.Maximized; } }
        public bool Active { get { return Window.IsActive; } }
        public double Scale { get { return _scale; } }
        public System.Drawing.Point Location { get { return new System.Drawing.Point(Window.Position.X, Window.Position.Y); } }
        public System.Drawing.Size OuterSize { get { Avalonia.Size s = Window.FrameSize ?? Window.ClientSize; return new System.Drawing.Size((int)Math.Round(s.Width * _scale), (int)Math.Round(s.Height * _scale)); } }
        public System.Drawing.Point ToScreen(System.Drawing.Point p) { if (!_shown) return p; PixelPoint q = _surface.PointToScreen(new Avalonia.Point(p.X / _scale, p.Y / _scale)); return new System.Drawing.Point(q.X, q.Y); }
        Screen ScreenNow { get { return Window.Screens.ScreenFromWindow(Window) ?? Window.Screens.Primary ?? Window.Screens.All.FirstOrDefault(); } }
        public Rectangle WorkingArea { get { Screen s = ScreenNow; return s == null ? new Rectangle(0, 0, 1280, 720) : new Rectangle(s.WorkingArea.X, s.WorkingArea.Y, s.WorkingArea.Width, s.WorkingArea.Height); } }
        /// <summary>The system's own window (Windows: its HWND), IntPtr.Zero = none.</summary>
        IntPtr Handle { get { IPlatformHandle h = Window.TryGetPlatformHandle(); return h != null ? h.Handle : IntPtr.Zero; } }

        void Resized()
        {
            Avalonia.Size s = _surface.Bounds.Size;
            if (s.Width < 1 || s.Height < 1) return;
            _form.HostResized(new System.Drawing.Size((int)Math.Round(s.Width * _scale), (int)Math.Round(s.Height * _scale)));
        }

        static readonly Dictionary<CursorShape, Cursor> Cursors = new Dictionary<CursorShape, Cursor>();
        public void SetCursor(CursorShape shape)
        {
            Cursor c;
            if (!Cursors.TryGetValue(shape, out c))
            {
                StandardCursorType t = StandardCursorType.Arrow;
                switch (shape)
                {
                    case CursorShape.Hand: t = StandardCursorType.Hand; break; case CursorShape.Help: t = StandardCursorType.Help; break; case CursorShape.Wait: t = StandardCursorType.Wait; break;
                    case CursorShape.SizeAll: t = StandardCursorType.SizeAll; break; case CursorShape.Cross: t = StandardCursorType.Cross; break; case CursorShape.SizeWE: t = StandardCursorType.SizeWestEast; break; case CursorShape.SizeNS: t = StandardCursorType.SizeNorthSouth; break;
                    case CursorShape.SizeNWSE: t = StandardCursorType.TopLeftCorner; break; case CursorShape.SizeNESW: t = StandardCursorType.TopRightCorner; break;
                    case CursorShape.IBeam: t = StandardCursorType.Ibeam; break; case CursorShape.No: t = StandardCursorType.No; break;
                }
                Cursors[shape] = c = new Cursor(t);
            }
            _surface.Cursor = c;
        }

        // ---- the frames
        bool _wanted;
        public void WantFrame()
        {
            if (_wanted) return;
            _wanted = true;
            // at the screen's next refresh: whatever moves until then goes into one picture
            Window.RequestAnimationFrame(t => { _wanted = false; _form.StartFrame(); _surface.InvalidateVisual(); });
        }

        // ---- the input methods of the system (a Chinese or Japanese keyboard, dead keys on Linux)
        public void SetEditor(TextBox box) { _editor = box; _surface.EditorChanged(); }

        sealed class Ime : TextInputMethodClient
        {
            readonly AvaloniaHost _h;
            public Ime(AvaloniaHost h) { _h = h; }
            public override Visual TextViewVisual { get { return _h._surface; } }
            public override bool SupportsPreedit { get { return true; } }
            public override bool SupportsSurroundingText { get { return false; } }
            public override string SurroundingText { get { return ""; } }
            public override TextSelection Selection { get { return new TextSelection(0, 0); } set { } }
            public override Rect CursorRectangle
            {
                get
                {
                    TextBox b = _h._editor; if (b == null) return new Rect();
                    Rectangle r = _h._form.Across(b.RectangleToWindow(b.CaretRectangle));
                    return new Rect(r.X / _h._scale, r.Y / _h._scale, 1, r.Height / _h._scale);
                }
            }
            public override void SetPreeditText(string text) { if (_h._editor != null) _h._editor.Composing = text; RaiseCursorRectangleChanged(); }
            public void Moved() { RaiseCursorRectangleChanged(); }
        }

        /// <summary>The one Avalonia control of a window: it shows the form's frames and hands it what the mouse and the keys do.</summary>
        sealed class Surface : Avalonia.Controls.Control
        {
            readonly AvaloniaHost _h;
            readonly Ime _ime;
            public Surface(AvaloniaHost h)
            {
                _h = h; _ime = new Ime(h);
                Focusable = true; ClipToBounds = true;
                TextInputMethodClientRequested += (s, e) => { if (_h._editor != null && !_h._editor.ReadOnly) e.Client = _ime; };
            }
            public void EditorChanged() { InputMethod.SetIsInputMethodEnabled(this, _h._editor != null); _ime.Moved(); }
            protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); Focus(); }
            protected override void OnSizeChanged(SizeChangedEventArgs e) { base.OnSizeChanged(e); _h.Resized(); }

            public override void Render(DrawingContext context)
            {
                var r = new Rect(Bounds.Size);
                context.FillRectangle(Avalonia.Media.Brushes.Transparent, r);   // the mouse finds the surface everywhere
                context.Custom(new FrameOp(_h._form.Compose(), r, _h._scale));
            }

            sealed class FrameOp : ICustomDrawOperation
            {
                readonly Frame _frame; readonly double _scale;
                public FrameOp(Frame f, Rect bounds, double scale) { _frame = f; Bounds = bounds; _scale = scale; }
                public Rect Bounds { get; }
                public bool HitTest(Avalonia.Point p) { return true; }
                public bool Equals(ICustomDrawOperation other) { return ReferenceEquals(this, other); }
                public void Dispose() { _frame.Dispose(); }   // (Avalonia: when another one took its place and nothing draws it any more)
                public void Render(ImmediateDrawingContext context)
                {
                    var skia = context.TryGetFeature<ISkiaSharpApiLeaseFeature>();
                    if (skia == null) return;
                    using (ISkiaSharpApiLease lease = skia.Lease())
                    {
                        SkiaSharp.SKCanvas c = lease.SkCanvas;
                        int was = c.Save();
                        c.Scale((float)(1 / _scale));   // the frame is in device pixels
                        Frame.Draw(c, _frame);
                        c.RestoreToCount(was);
                    }
                }
            }

            // ---- the mouse
            System.Drawing.Point P(PointerEventArgs e) { Avalonia.Point p = e.GetPosition(this); return new System.Drawing.Point((int)Math.Floor(p.X * _h._scale), (int)Math.Floor(p.Y * _h._scale)); }
            void Note(PointerEventArgs e, System.Drawing.Point p)
            {
                PointerPointProperties q = e.GetCurrentPoint(this).Properties;
                AvaloniaPlatform.Buttons = (q.IsLeftButtonPressed ? MouseButtons.Left : 0) | (q.IsRightButtonPressed ? MouseButtons.Right : 0) | (q.IsMiddleButtonPressed ? MouseButtons.Middle : 0);
                AvaloniaPlatform.Modifiers = AvaloniaPlatform.Of(e.KeyModifiers);
                AvaloniaPlatform.Mouse = _h.ToScreen(p);
            }
            protected override void OnPointerMoved(PointerEventArgs e) { base.OnPointerMoved(e); System.Drawing.Point p = P(e); Note(e, p); _h._form.MouseMoved(_h._form.Across(p)); }
            protected override void OnPointerExited(PointerEventArgs e) { base.OnPointerExited(e); _h._form.MouseGone(); }
            protected override void OnPointerPressed(PointerPressedEventArgs e)
            {
                base.OnPointerPressed(e);
                System.Drawing.Point p = P(e); Note(e, p);
                e.Pointer.Capture(this); Focus();
                MouseButtons b = Button(e.GetCurrentPoint(this).Properties.PointerUpdateKind);
                if (b != MouseButtons.None) { e.Handled = true; _h._form.MousePressed(_h._form.Across(p), b); }
            }
            protected override void OnPointerReleased(PointerReleasedEventArgs e)
            {
                base.OnPointerReleased(e);
                System.Drawing.Point p = P(e); Note(e, p);
                MouseButtons b = Button(e.GetCurrentPoint(this).Properties.PointerUpdateKind);
                if (AvaloniaPlatform.Buttons == MouseButtons.None) e.Pointer.Capture(null);
                if (b != MouseButtons.None) { e.Handled = true; _h._form.MouseReleased(_h._form.Across(p), b); }
            }
            /// <summary>The capture ends at every release too (OnPointerReleased, after the buttons are noted); with a button still down the system took it.</summary>
            protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
            {
                base.OnPointerCaptureLost(e);
                if (AvaloniaPlatform.Buttons == MouseButtons.None) return;
                AvaloniaPlatform.Buttons = MouseButtons.None; _h._form.MouseTaken();
            }
            static MouseButtons Button(PointerUpdateKind k)
            {
                switch (k)
                {
                    case PointerUpdateKind.LeftButtonPressed: case PointerUpdateKind.LeftButtonReleased: return MouseButtons.Left;
                    case PointerUpdateKind.RightButtonPressed: case PointerUpdateKind.RightButtonReleased: return MouseButtons.Right;
                    case PointerUpdateKind.MiddleButtonPressed: case PointerUpdateKind.MiddleButtonReleased: return MouseButtons.Middle;
                    case PointerUpdateKind.XButton1Pressed: case PointerUpdateKind.XButton1Released: return MouseButtons.XButton1;
                    case PointerUpdateKind.XButton2Pressed: case PointerUpdateKind.XButton2Released: return MouseButtons.XButton2;
                    default: return MouseButtons.None;
                }
            }
            protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
            {
                base.OnPointerWheelChanged(e);
                System.Drawing.Point p = P(e); Note(e, p);
                int d = (int)Math.Round(e.Delta.Y * 120);
                if (d != 0) { e.Handled = true; _h._form.Wheel(_h._form.Across(p), d); }
            }

            // ---- the keys
            protected override void OnKeyDown(Avalonia.Input.KeyEventArgs e)
            {
                base.OnKeyDown(e);
                Keys k = AvaloniaPlatform.Of(e.Key); AvaloniaPlatform.Modifiers = AvaloniaPlatform.Of(e.KeyModifiers);
                _h._form.KeyUsage = AvaloniaPlatform.UsageOf(e.PhysicalKey);
                if (k != Keys.None && _h._form.KeyPressed(k | AvaloniaPlatform.Modifiers)) e.Handled = true;
            }
            protected override void OnKeyUp(Avalonia.Input.KeyEventArgs e)
            {
                base.OnKeyUp(e);
                Keys k = AvaloniaPlatform.Of(e.Key); AvaloniaPlatform.Modifiers = AvaloniaPlatform.Of(e.KeyModifiers);
                if (k != Keys.None) _h._form.KeyReleased(k | AvaloniaPlatform.Modifiers);
            }
            protected override void OnTextInput(TextInputEventArgs e) { base.OnTextInput(e); if (!string.IsNullOrEmpty(e.Text)) { e.Handled = true; _h._form.Typed(e.Text); _ime.Moved(); } }
        }
    }
}
