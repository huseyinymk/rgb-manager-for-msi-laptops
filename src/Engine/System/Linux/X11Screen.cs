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
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// The desktop on an X display, picked pixel by pixel from a picture of the root window - row by
    /// row, as only the rows that are looked at are fetched. Wayland shows no program the screen by itself: there only what
    /// runs through XWayland would be seen, which is not the desktop, so there the picture is refused.
    /// </summary>
    [SupportedOSPlatform("linux")]
    sealed class X11Screen : ScreenPicture
    {
        const int ZPixmap = 2;

        readonly int _width, _height;
        IntPtr _display;
        byte[] _row = new byte[0];

        public X11Screen(int width, int height)
        {
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"))) throw new PlatformNotSupportedException("Wayland shows no program the screen");
            _width = width; _height = height;
            _display = X11.Open();
        }

        public override bool Take(int[] pixels)
        {
            // the root window's size of now: XDisplayWidth and XDisplayHeight are the ones the connection began with, and
            // after another resolution the pictures were of a part of the screen, or failed until the app started again
            var desktop = X11.XRootWindow(_display, X11.XDefaultScreen(_display));
            nint root; int left, top; uint across, down, border, depth;
            if (X11.XGetGeometry(_display, desktop, out root, out left, out top, out across, out down, out border, out depth) == 0) return false;
            int sw = (int)across, sh = (int)down;
            if (sw < _width || sh < _height) return false;
            for (int y = 0; y < _height; y++)
            {
                IntPtr image = X11.XGetImage(_display, desktop, 0, (int)((y + 0.5) * sh / _height), (uint)sw, 1, unchecked((nuint)(nint)(-1)), ZPixmap);
                if (image == IntPtr.Zero) return false;
                try
                {
                    // XImage: width 0, height 4, xoffset 8, format 12, data 16, byte_order 24, unit 28, bit_order 32, pad 36, depth 40, bytes_per_line 44, bits_per_pixel 48
                    int stride = Marshal.ReadInt32(image, 44);
                    if (Marshal.ReadInt32(image, 48) != 32) return false;   // (every desktop of today is)
                    if (_row.Length < stride) _row = new byte[stride];
                    Marshal.Copy(Marshal.ReadIntPtr(image, 16), _row, 0, stride);
                }
                finally { X11.XDestroyImage(image); }
                for (int x = 0; x < _width; x++)
                {
                    int o = (int)((x + 0.5) * sw / _width) * 4;   // blue, green, red, nothing
                    pixels[y * _width + x] = _row[o + 2] << 16 | _row[o + 1] << 8 | _row[o];
                }
            }
            return true;
        }

        public override void Dispose()
        {
            if (_display != IntPtr.Zero) X11.XCloseDisplay(_display);
            _display = IntPtr.Zero;
        }
    }
}
