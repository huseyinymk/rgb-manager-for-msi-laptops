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
using System.Runtime.InteropServices;

namespace RgbManagerForMsiLaptops.Ui
{
    // What the toolkit needs of Windows itself; none of it is called on another system.

    /// <summary>A hidden window of Windows' own for what it tells by messages. They arrive on the thread it is made on, while that thread's loop runs (the interface's).</summary>
    public abstract class MessageWindow : IDisposable
    {
        delegate IntPtr WndProcDelegate(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WNDCLASSEX
        {
            public int Size; public uint Style; public IntPtr WndProc; public int ClassExtra, WindowExtra; public IntPtr Instance, Icon, Cursor, Background;
            [MarshalAs(UnmanagedType.LPWStr)] public string MenuName; [MarshalAs(UnmanagedType.LPWStr)] public string ClassName; public IntPtr SmallIcon;
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern ushort RegisterClassEx(ref WNDCLASSEX c);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool UnregisterClass(string name, IntPtr instance);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateWindowEx(int exStyle, string className, string title, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr hwnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr DefWindowProc(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);

        static int _classes;
        readonly WndProcDelegate _proc;   // held: Windows keeps the address only
        readonly string _class;
        public IntPtr Handle { get; private set; }

        /// <summary>A top-level window, so that it gets what Windows tells all of them (a message-only one would not).</summary>
        protected MessageWindow()
        {
            _proc = Proc;
            _class = "RgbManagerForMsiLaptopsMessages" + System.Threading.Interlocked.Increment(ref _classes);
            var c = new WNDCLASSEX { Size = Marshal.SizeOf<WNDCLASSEX>(), WndProc = Marshal.GetFunctionPointerForDelegate(_proc), Instance = GetModuleHandle(null), ClassName = _class };
            RegisterClassEx(ref c);
            Handle = CreateWindowEx(0, _class, "", 0, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, c.Instance, IntPtr.Zero);
        }

        IntPtr Proc(IntPtr hwnd, uint msg, IntPtr w, IntPtr l)
        {
            IntPtr result;
            try { if (Got(msg, w, l, out result)) return result; } catch (Exception ex) { Application.Failed(ex); }
            return DefWindowProc(hwnd, msg, w, l);
        }

        /// <summary>A message has come: true = dealt with, result is the answer; false = Windows' own answer.</summary>
        protected abstract bool Got(uint msg, IntPtr w, IntPtr l, out IntPtr result);

        public virtual void Dispose()
        {
            if (Handle == IntPtr.Zero) return;
            DestroyWindow(Handle);
            Handle = IntPtr.Zero;
            UnregisterClass(_class, GetModuleHandle(null));
        }
    }

    static class WindowsNative
    {
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")] static extern bool SystemParametersInfo(uint action, uint param, ref int value, uint winIni);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int MessageBoxW(IntPtr owner, string text, string title, uint type);

        /// <summary>The title bar dark, in the color of the window's inside, and the corners round (Windows 11; an older one does what it can).</summary>
        public static void TitleBar(IntPtr hwnd, Color inside)
        {
            if (hwnd == IntPtr.Zero) return;
            int on = 1, color = (inside.B << 16) | (inside.G << 8) | inside.R, round = 2;
            DwmSetWindowAttribute(hwnd, 20, ref on, 4);       // DWMWA_USE_IMMERSIVE_DARK_MODE
            DwmSetWindowAttribute(hwnd, 35, ref color, 4);    // DWMWA_CAPTION_COLOR, 0x00BBGGRR
            DwmSetWindowAttribute(hwnd, 33, ref round, 4);    // DWMWA_WINDOW_CORNER_PREFERENCE: DWMWCP_ROUND
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SetCurrentProcessExplicitAppUserModelID(string id);
        /// <summary>
        /// The taskbar shows this process as a program of its own, by the picture its window has. Without it the taskbar takes the
        /// picture of the Start menu's shortcut to the exe - which an uninstall has just deleted, and it showed an empty sheet
        /// (seen so on Windows 11; the exe itself being gone does not do it).
        /// </summary>
        public static void OnItsOwnInTheTaskbar(string id) { SetCurrentProcessExplicitAppUserModelID(id); }

        public const uint InputLanguageChanged = 0x51;   // WM_INPUTLANGCHANGE

        /// <summary>Settings > Accessibility > Visual effects > Animation effects.</summary>
        public static bool Animations { get { int v = 1; return !SystemParametersInfo(0x1042, 0, ref v, 0) || v != 0; } }   // SPI_GETCLIENTAREAANIMATION

        [DllImport("kernel32.dll")] static extern bool SetProcessWorkingSetSize(IntPtr process, IntPtr least, IntPtr most);
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        public static void TrimMemory() { SetProcessWorkingSetSize(GetCurrentProcess(), (IntPtr)(-1), (IntPtr)(-1)); }

        [DllImport("user32.dll")] static extern uint GetDpiForSystem();
        public static double Scale { get { return Math.Max(96u, GetDpiForSystem()) / 96.0; } }
        [DllImport("user32.dll")] static extern uint GetDoubleClickTime();
        public static int DoubleClickTime { get { return (int)GetDoubleClickTime(); } }

        public static void Error(string text, string title) { MessageBoxW(IntPtr.Zero, text, title, 0x10); }                 // MB_ICONERROR
    }
}
