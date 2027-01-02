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
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using RgbManagerForMsiLaptops.Ui;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// The app's icon in the notification area of Windows, added with Shell_NotifyIcon under a GUID of its own (NIF_GUID).
    /// Its menu is the app's own (MenuWindow). UI thread only.
    ///
    /// Why the GUID (measured with test notifications on Windows 11): Windows keeps a picture of a
    /// notification-area icon, taken the first time that icon was added, and a notification of the app (the "still
    /// running in the tray" balloon) shows that picture in its title line. An icon named by window and number is kept
    /// by the program's path: a later icon of the same program - another icon, another number, even another session -
    /// never replaced the first picture there, while an icon under a new GUID showed its own. The app's icon changed
    /// once (build\make-icon.ps1: Windows drew the old, mostly dark one inverted in the notification), and without a
    /// new identity the user's notifications would have gone on showing the old one. The GUID is made from the program's
    /// full path and IdentityGeneration: Windows ties a GUID to the path it was first added from and refuses it from
    /// another (NOTIFYICONDATA's documented caveat; here the build folder and every test copy are other paths), and a new
    /// generation gives the icon a new identity - and a new picture - should the icon change again. A new identity is a
    /// new icon for Windows: what the user set for the old one (shown on the taskbar or in the overflow) does not carry
    /// over.
    /// </summary>
    sealed class NotificationAreaIcon : TrayHost
    {
        /// <summary>Part of the GUID: raised when the icon changes, so that Windows takes a new picture of it (see the class).</summary>
        const string IdentityGeneration = "icon-2026-09-29";

        const int WM_USER = 0x0400;
        const int CallbackMessage = WM_USER + 0x200;   // ours alone: explorer sends the icon's mouse messages with it
        const int WM_LBUTTONUP = 0x0202, WM_LBUTTONDBLCLK = 0x0203, WM_RBUTTONUP = 0x0205, NIN_BALLOONUSERCLICK = 0x0405;
        const int NIM_ADD = 0, NIM_MODIFY = 1, NIM_DELETE = 2;
        const int NIF_MESSAGE = 0x01, NIF_ICON = 0x02, NIF_TIP = 0x04, NIF_INFO = 0x10, NIF_GUID = 0x20;
        const int NIIF_INFO = 0x01;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct NOTIFYICONDATA
        {
            public int cbSize;
            public IntPtr hWnd;
            public int uID;
            public int uFlags;
            public int uCallbackMessage;
            public IntPtr hIcon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
            public int dwState;
            public int dwStateMask;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
            public int uTimeoutOrVersion;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
            public int dwInfoFlags;
            public Guid guidItem;
            public IntPtr hBalloonIcon;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern bool Shell_NotifyIcon(int message, ref NOTIFYICONDATA data);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);
        [DllImport("user32.dll", SetLastError = true)] static extern bool ChangeWindowMessageFilter(uint msg, uint flag);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
        struct POINT { public int X, Y; }
        const uint MSGFLT_ADD = 1;
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint PrivateExtractIcons(string file, int index, int w, int h, IntPtr[] icons, uint[] ids, uint count, uint flags);
        [DllImport("user32.dll")] static extern IntPtr LoadIcon(IntPtr instance, IntPtr name);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
        const int SM_CXSMICON = 49, SM_CYSMICON = 50, IDI_APPLICATION = 32512;

        readonly Guid _guid;
        readonly uint _taskbarCreated;
        readonly Receiver _window;
        readonly IntPtr _icon; readonly bool _ownIcon;
        readonly string _text;
        readonly Timer _again;
        bool _visible, _added, _doubleClicked, _disposed;
        Action _balloonClicked;

        /// <summary>The icon of the running exe, its tooltip (up to 127 characters). Nothing is shown until Visible.</summary>
        public NotificationAreaIcon(string text)
        {
            _text = text ?? "";
            string exe = RgbAppContext.ExePath;
            var one = new IntPtr[1];
            if (PrivateExtractIcons(exe, 0, GetSystemMetrics(SM_CXSMICON), GetSystemMetrics(SM_CYSMICON), one, new uint[1], 1, 0) == 1 && one[0] != IntPtr.Zero) { _icon = one[0]; _ownIcon = true; }
            else _icon = LoadIcon(IntPtr.Zero, (IntPtr)IDI_APPLICATION);
            _guid = IdentityOf(exe);
            // An elevated copy (run as administrator) does not receive Explorer's "TaskbarCreated" broadcast unless it
            // lets that message through UIPI; a copy started at boot before the taskbar existed then never shows its
            // icon
            _taskbarCreated = RegisterWindowMessage("TaskbarCreated");
            if (_taskbarCreated != 0) ChangeWindowMessageFilter(_taskbarCreated, MSGFLT_ADD);
            _window = new Receiver(this);
            if (!Installer.IsElevated) return;
            // belt and braces for the same boot race: an elevated copy adds its icon once more when the shell is surely up
            _again = new Timer { Interval = 30000 };
            _again.Tick += delegate { _again.Stop(); if (_visible) { Visible = false; Visible = true; } };
            _again.Start();
        }

        /// <summary>The hidden window Explorer sends the icon's messages to.</summary>
        sealed class Receiver : MessageWindow
        {
            readonly NotificationAreaIcon _of;
            public Receiver(NotificationAreaIcon of) { _of = of; }
            protected override bool Got(uint msg, IntPtr w, IntPtr l, out IntPtr result) { result = IntPtr.Zero; return _of != null && _of.Got(msg, l); }
        }

        /// <summary>
        /// The icon's GUID for a program path: FNV-1a (64 bits, twice, from two starting values) over IdentityGeneration and
        /// the lower-cased full path, with the version and variant bits of a name-based GUID. The same path gives the same
        /// GUID in every session - Windows keeps the icon's settings under it; no cryptographic hash, which a FIPS-only
        /// Windows refuses.
        /// </summary>
        static Guid IdentityOf(string exePath)
        {
            string full;
            try { full = Path.GetFullPath(exePath); } catch { full = exePath ?? ""; }
            string key = IdentityGeneration + "|" + full.ToLowerInvariant();
            ulong a = 14695981039346656037UL, b = 0x84222325CBF29CE4UL;
            foreach (char ch in key)
            {
                a ^= ch; a *= 1099511628211UL;
                b ^= ch; b *= 1099511628211UL; b ^= b >> 29;
            }
            var bytes = new byte[16];
            Array.Copy(BitConverter.GetBytes(a), 0, bytes, 0, 8);
            Array.Copy(BitConverter.GetBytes(b), 0, bytes, 8, 8);
            bytes[7] = (byte)((bytes[7] & 0x0F) | 0x50);   // version 5 (name-based) in Data3's high nibble
            bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);   // the RFC 4122 variant
            return new Guid(bytes);
        }

        /// <summary>Shown in the notification area (added) or not (deleted).</summary>
        public override bool Visible
        {
            get { return _visible; }
            set
            {
                if (_disposed) return;
                _visible = value;
                if (value) Add();
                else Delete();
            }
        }

        /// <summary>Shows a notification (a balloon; Windows 10 and 11 turn it into a notification of their own) with the information icon.</summary>
        public override void ShowBalloon(string title, string text, Action clicked)
        {
            _balloonClicked = clicked;
            if (!_added) return;
            NOTIFYICONDATA d = Data(NIF_INFO);
            d.szInfoTitle = Clip(title, 63);
            d.szInfo = Clip(text, 255);
            d.dwInfoFlags = NIIF_INFO;
            Shell_NotifyIcon(NIM_MODIFY, ref d);
        }

        void Add()
        {
            NOTIFYICONDATA d = Data(NIF_MESSAGE | NIF_ICON | NIF_TIP);
            if (Shell_NotifyIcon(NIM_ADD, ref d)) { _added = true; return; }
            // Windows may still hold the icon under this GUID - a copy that ended without removing it, or a taskbar that has
            // not yet noticed - and then refuses the add: the icon it holds is taken over, or else dropped and added anew
            if (Shell_NotifyIcon(NIM_MODIFY, ref d)) { _added = true; return; }
            NOTIFYICONDATA del = Data(0);
            Shell_NotifyIcon(NIM_DELETE, ref del);
            _added = Shell_NotifyIcon(NIM_ADD, ref d);
        }

        void Delete()
        {
            if (!_added) return;
            NOTIFYICONDATA d = Data(0);
            Shell_NotifyIcon(NIM_DELETE, ref d);
            _added = false;
        }

        NOTIFYICONDATA Data(int flags)
        {
            var d = new NOTIFYICONDATA();
            d.cbSize = Marshal.SizeOf(typeof(NOTIFYICONDATA));
            d.hWnd = _window.Handle;
            d.uFlags = flags | NIF_GUID;
            d.guidItem = _guid;
            d.uCallbackMessage = CallbackMessage;
            d.hIcon = _icon;
            d.szTip = Clip(_text, 127);
            return d;
        }

        static string Clip(string s, int max) { return s == null ? "" : (s.Length > max ? s.Substring(0, max) : s); }

        /// <summary>
        /// Explorer's messages come in the middle of whatever this thread waits for, the making of the app's own window included:
        /// what a click opens takes its turn after that (Application.Post).
        /// </summary>
        bool Got(uint msg, IntPtr l)
        {
            if (msg == CallbackMessage)
            {
                switch ((int)(long)l)
                {
                    case WM_LBUTTONUP:
                        if (_doubleClicked) _doubleClicked = false;   // (the click that ends a double click is not a second one)
                        else Ui.Application.Post(RaiseActivated);
                        break;
                    case WM_LBUTTONDBLCLK:
                        _doubleClicked = true;
                        Ui.Application.Post(RaiseActivated);
                        break;
                    case WM_RBUTTONUP:
                        Ui.Application.Post(ShowMenu);
                        break;
                    case NIN_BALLOONUSERCLICK:
                        if (_balloonClicked != null) Ui.Application.Post(_balloonClicked);
                        break;
                }
                return true;
            }
            // the taskbar was (re)created - Explorer restarted, or the app started before it: the icon is added again
            if (msg == _taskbarCreated && _taskbarCreated != 0)
            {
                _added = false;
                if (_visible) Add();
            }
            return false;
        }

        MenuWindow _open;

        /// <summary>The right click's menu at the pointer: this window in the foreground first - the click gives the right to it -, else the menu would stay open when the user clicks elsewhere.</summary>
        void ShowMenu()
        {
            if (_open != null && !_open.IsClosed) _open.Close(CloseReason.None);
            if (Menu == null) return;
            POINT p;
            GetCursorPos(out p);
            SetForegroundWindow(_window.Handle);
            _open = new MenuWindow(Menu());
            _open.ShowAt(new Point(p.X, p.Y));
        }

        public override void Dispose()
        {
            if (_disposed) return;
            if (_again != null) _again.Dispose();
            if (_open != null && !_open.IsClosed) _open.Close(CloseReason.None);
            Delete();
            _disposed = true;
            _window.Dispose();
            if (_ownIcon) DestroyIcon(_icon);
        }
    }
}
