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
    /// <summary>
    /// The toolkit without a window system: the windows are pictures in memory. The self-tests and the pictures of --ui-shots
    /// run on it, on Windows and Linux, with no window on the screen and nothing taken from the one who works at the computer.
    /// What the mouse and the keyboard do comes from the test (Form.MousePressed, KeyPressed ...).
    /// </summary>
    public sealed class MemoryPlatform : IPlatform
    {
        readonly Queue<Action> _queue = new Queue<Action>();
        readonly AutoResetEvent _more = new AutoResetEvent(false);
        readonly List<MemoryHost> _hosts = new List<MemoryHost>();
        bool _exit;
        string _clipboard = "";
        public double Scale { get; set; } = 1;
        public Size Screen { get; set; } = new Size(3840, 2160);
        public Rectangle ScreenAt(Point p) { return new Rectangle(Point.Empty, Screen); }

        public IWindowHost NewHost(Form form) { var h = new MemoryHost(form, this); _hosts.Add(h); return h; }
        internal void Gone(MemoryHost h) { _hosts.Remove(h); }
        internal MemoryHost ActiveHost;

        public void Post(Action a) { lock (_queue) _queue.Enqueue(a); _more.Set(); }
        bool Next()
        {
            Action a = null;
            lock (_queue) if (_queue.Count > 0) a = _queue.Dequeue();
            if (a == null) return false;
            a();
            return true;
        }
        /// <summary>What waits now, and the frames it made necessary.</summary>
        public void DoEvents()
        {
            int n; lock (_queue) n = _queue.Count;
            while (n-- > 0 && Next()) { }
            foreach (MemoryHost h in _hosts.ToArray()) h.Render();
        }
        public void RunUntil(Func<bool> done) { while (!_exit && !done()) { _more.WaitOne(2); DoEvents(); } }
        public void Run() { RunUntil(() => false); }
        public void Exit() { _exit = true; _more.Set(); }

        public void SetClipboard(string text) { _clipboard = text; }
        public void GetClipboard(Action<string> then) { then(_clipboard); }
        // (a file dialog here is one that was closed without a file)
        public string OpenFile(Form owner, string title, string filterName, string[] patterns, string all) { return null; }
        public string SaveFile(Form owner, string title, string filterName, string pattern, string proposedName) { return null; }
        public string OpenFolder(Form owner, string title) { return null; }
        public Keys ModifierKeys { get { return Keys.None; } }
        public MouseButtons MouseButtons { get { return MouseButtons.None; } }
        public Point MousePosition { get { return Point.Empty; } }
        public int DoubleClickTime { get { return 500; } }
        public bool Animations { get { return false; } }
    }

    public sealed class MemoryHost : IWindowHost
    {
        readonly Form _form; readonly MemoryPlatform _platform;
        bool _wanted;
        Size _client = new Size(1280, 800), _minimum;
        FormWindowState _state;
        Point _at;
        internal MemoryHost(Form form, MemoryPlatform platform) { _form = form; _platform = platform; }
        /// <summary>The frames composed so far, and the last one.</summary>
        public int Frames { get; private set; }
        public Frame Last { get; private set; }
        internal void Render() { if (!_wanted) return; _wanted = false; _form.StartFrame(); if (Last != null) Last.Dispose(); Last = _form.Compose(); Frames++; }

        public void Show() { Activate(); _form.HostResized(_client); }
        public void Hide() { if (_platform.ActiveHost == this) { _platform.ActiveHost = null; _form.HostActive(false); } }
        public void Close() { Hide(); _platform.Gone(this); if (Last != null) { Last.Dispose(); Last = null; } }
        public void Activate()
        {
            MemoryHost was = _platform.ActiveHost;
            if (was == this) return;
            _platform.ActiveHost = this;
            if (was != null) was._form.HostActive(false);
            _form.HostActive(true);
        }
        public void WantFrame() { _wanted = true; }
        public void SetTitle(string title) { }
        public void SetCursor(CursorShape shape) { Cursor = shape; }
        public CursorShape Cursor { get; private set; }
        public void SetSize(Size client) { _client = new Size(Math.Max(client.Width, _minimum.Width), Math.Max(client.Height, _minimum.Height)); _form.HostResized(_client); }
        public void SetMinimum(Size client) { _minimum = client; if (_client.Width < client.Width || _client.Height < client.Height) SetSize(_client); }
        public void SetLocation(Point p) { _at = p; _form.HostMoved(); }
        public void SetState(FormWindowState s) { if (_state == s) return; _state = s; _form.HostStateChanged(); }
        public void SetResizable(bool on) { }
        public void SetEditor(TextBox box) { }
        public double Scale { get { return _platform.Scale; } }
        public Point Location { get { return _at; } }
        public Size OuterSize { get { return _client; } }
        public FormWindowState State { get { return _state; } }
        public bool Active { get { return _platform.ActiveHost == this; } }
        public Point ToScreen(Point client) { return new Point(_at.X + client.X, _at.Y + client.Y); }
        public Rectangle WorkingArea { get { return new Rectangle(Point.Empty, _platform.Screen); } }
    }
}
