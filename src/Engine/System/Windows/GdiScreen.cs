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
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// The desktop of the primary screen, shrunk by one GDI StretchBlt to a small picture (nearest neighbour: cheap even on
    /// a 4K desktop). Exclusive-fullscreen games are not visible to GDI (the picture stays black); everything composed by
    /// the desktop is.
    /// </summary>
    [SupportedOSPlatform("windows")]
    sealed class GdiScreen : ScreenPicture
    {
        [StructLayout(LayoutKind.Sequential)]
        struct BITMAPINFOHEADER
        {
            public uint biSize; public int biWidth; public int biHeight; public ushort biPlanes; public ushort biBitCount;
            public uint biCompression; public uint biSizeImage; public int biXPelsPerMeter; public int biYPelsPerMeter;
            public uint biClrUsed; public uint biClrImportant;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct BITMAPINFO { public BITMAPINFOHEADER bmiHeader; public uint bmiColors; }

        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFO bmi, uint usage, out IntPtr bits, IntPtr section, uint offset);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hdc, IntPtr h);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr hdc, int mode);
        [DllImport("gdi32.dll")] static extern bool StretchBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int sw, int sh, uint rop);

        const int SM_CXSCREEN = 0, SM_CYSCREEN = 1;
        const int COLORONCOLOR = 3;
        const uint SRCCOPY = 0x00CC0020, CAPTUREBLT = 0x40000000;

        readonly int _width, _height;
        IntPtr _memDc, _dib, _bits, _old;

        public GdiScreen(int width, int height)
        {
            _width = width; _height = height;
            var bmi = new BITMAPINFO();
            bmi.bmiHeader.biSize = 40; bmi.bmiHeader.biWidth = width; bmi.bmiHeader.biHeight = -height;
            bmi.bmiHeader.biPlanes = 1; bmi.bmiHeader.biBitCount = 32;
            _memDc = CreateCompatibleDC(IntPtr.Zero);
            _dib = CreateDIBSection(_memDc, ref bmi, 0, out _bits, IntPtr.Zero, 0);
            if (_memDc == IntPtr.Zero || _dib == IntPtr.Zero || _bits == IntPtr.Zero) { Dispose(); throw new Win32Exception("no GDI picture to copy the screen to"); }
            _old = SelectObject(_memDc, _dib);
            SetStretchBltMode(_memDc, COLORONCOLOR);
        }

        public override bool Take(int[] pixels)
        {
            int sw = GetSystemMetrics(SM_CXSCREEN), sh = GetSystemMetrics(SM_CYSCREEN);
            if (sw <= 0 || sh <= 0) return false;
            IntPtr screen = GetDC(IntPtr.Zero);
            if (screen == IntPtr.Zero) return false;
            bool ok;
            try { ok = StretchBlt(_memDc, 0, 0, _width, _height, screen, 0, 0, sw, sh, SRCCOPY | CAPTUREBLT); }
            finally { ReleaseDC(IntPtr.Zero, screen); }
            if (ok) Marshal.Copy(_bits, pixels, 0, _width * _height);
            return ok;
        }

        public override void Dispose()
        {
            if (_memDc != IntPtr.Zero) { if (_old != IntPtr.Zero) SelectObject(_memDc, _old); DeleteDC(_memDc); }
            if (_dib != IntPtr.Zero) DeleteObject(_dib);
            _memDc = _dib = _bits = _old = IntPtr.Zero;
        }
    }
}
