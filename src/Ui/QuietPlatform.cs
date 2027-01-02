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
using System.Runtime.InteropServices;

namespace RgbManagerForMsiLaptops.Ui
{
    /// <summary>
    /// Windows' side while no window has been asked for: an app that starts in the tray has a loop of its own for what Windows
    /// tells it and what other threads hand over, and nothing else. Avalonia, Skia and the graphics card's drivers - most of the
    /// memory a window takes - are loaded with the first window (the real platform), which does everything from then on.
    /// </summary>
    public sealed class QuietPlatform : IPlatform
    {
        [StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr Window; public uint Message; public IntPtr W, L; public uint Time; public int X, Y; }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetMessage(out MSG m, IntPtr hwnd, uint first, uint last);
        [DllImport("user32.dll")] static extern bool TranslateMessage(ref MSG m);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr DispatchMessage(ref MSG m);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);

        const uint WM_WAITING = 0x8001;   // something is in the queue

        sealed class Receiver : MessageWindow
        {
            readonly QuietPlatform _of;
            public Receiver(QuietPlatform of) { _of = of; }
            protected override bool Got(uint msg, IntPtr w, IntPtr l, out IntPtr result) { result = IntPtr.Zero; if (msg != WM_WAITING) return false; _of.Next(); return true; }
        }

        readonly Func<IPlatform> _make;
        readonly Queue<Action> _queue = new Queue<Action>();
        readonly Receiver _window;
        IPlatform _real;
        bool _exit;

        /// <summary>make: the real platform, asked for once. The thread this is called on is the interface's.</summary>
        public QuietPlatform(Func<IPlatform> make) { _make = make; _window = new Receiver(this); }

        IPlatform Real
        {
            get
            {
                if (_real != null) return _real;
                IPlatform r = _make();
                lock (_queue)
                {
                    _real = r;
                    while (_queue.Count > 0) r.Post(_queue.Dequeue());   // what waits keeps its turn
                }
                return r;
            }
        }

        public void Post(Action a)
        {
            lock (_queue)
            {
                if (_real == null) { _queue.Enqueue(a); PostMessage(_window.Handle, WM_WAITING, IntPtr.Zero, IntPtr.Zero); return; }
            }
            _real.Post(a);
        }
        void Next()
        {
            Action a = null;
            lock (_queue) if (_real == null && _queue.Count > 0) a = _queue.Dequeue();
            if (a != null) a();
        }

        public void Run()
        {
            MSG m;
            while (_real == null && !_exit && GetMessage(out m, IntPtr.Zero, 0, 0) > 0) { TranslateMessage(ref m); DispatchMessage(ref m); }
            if (_real != null && !_exit) _real.Run();
        }
        public void Exit() { _exit = true; if (_real != null) _real.Exit(); else PostMessage(_window.Handle, WM_WAITING, IntPtr.Zero, IntPtr.Zero); }

        public IWindowHost NewHost(Form form) { return Real.NewHost(form); }
        public void RunUntil(Func<bool> done) { Real.RunUntil(done); }
        public void DoEvents() { if (_real != null) _real.DoEvents(); }
        public void SetClipboard(string text) { Real.SetClipboard(text); }
        public void GetClipboard(Action<string> then) { Real.GetClipboard(then); }
        public string OpenFile(Form owner, string title, string filterName, string[] patterns, string all) { return Real.OpenFile(owner, title, filterName, patterns, all); }
        public string SaveFile(Form owner, string title, string filterName, string pattern, string proposedName) { return Real.SaveFile(owner, title, filterName, pattern, proposedName); }
        public string OpenFolder(Form owner, string title) { return Real.OpenFolder(owner, title); }
        public Keys ModifierKeys { get { return _real != null ? _real.ModifierKeys : Keys.None; } }
        public MouseButtons MouseButtons { get { return _real != null ? _real.MouseButtons : MouseButtons.None; } }
        public Point MousePosition { get { return _real != null ? _real.MousePosition : Point.Empty; } }
        public int DoubleClickTime { get { return WindowsNative.DoubleClickTime; } }
        public bool Animations { get { return WindowsNative.Animations; } }
        public double Scale { get { return _real != null ? _real.Scale : WindowsNative.Scale; } }
        public Rectangle ScreenAt(Point p) { return Real.ScreenAt(p); }
    }
}
