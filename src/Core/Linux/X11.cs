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

namespace RgbManagerForMsiLaptops.Core
{
    /// <summary>The calls of libX11 the app makes: the picture of the screen (X11Screen) and which program is in front (X11Desktop).</summary>
    [SupportedOSPlatform("linux")]
    static class X11
    {
        const string Lib = "libX11.so.6";
        delegate int ErrorHandler(IntPtr display, IntPtr error);

        [DllImport(Lib)] static extern IntPtr XOpenDisplay(string name);
        [DllImport(Lib)] static extern ErrorHandler XSetErrorHandler(ErrorHandler handler);
        [DllImport(Lib)] public static extern int XCloseDisplay(IntPtr d);
        [DllImport(Lib)] public static extern int XDefaultScreen(IntPtr d);
        [DllImport(Lib)] public static extern nint XRootWindow(IntPtr d, int screen);
        [DllImport(Lib)] public static extern int XGetGeometry(IntPtr d, nint drawable, out nint root, out int x, out int y, out uint width, out uint height, out uint border, out uint depth);
        [DllImport(Lib)] public static extern IntPtr XGetImage(IntPtr d, nint window, int x, int y, uint w, uint h, nuint planes, int format);
        [DllImport(Lib)] public static extern int XDestroyImage(IntPtr image);
        [DllImport(Lib)] public static extern nint XInternAtom(IntPtr d, string name, int onlyIfExists);
        [DllImport(Lib)] public static extern int XSelectInput(IntPtr d, nint window, nint mask);
        [DllImport(Lib)] public static extern int XConnectionNumber(IntPtr d);
        [DllImport(Lib)] public static extern int XPending(IntPtr d);
        [DllImport(Lib)] public static extern int XNextEvent(IntPtr d, byte[] e);
        [DllImport(Lib)] static extern int XFree(IntPtr data);
        [DllImport(Lib)] static extern int XGetWindowProperty(IntPtr d, nint window, nint property, nint offset, nint length, int delete, nint wanted, out nint type, out int format, out nuint items, out nuint after, out IntPtr data);

        public const int EventSize = 192, PropertyNotify = 28;
        public static readonly nint PropertyChangeMask = 1 << 22;

        // Xlib ends the program on an error nobody handles: a window that is gone, a screen that changed its size between two calls
        static readonly ErrorHandler _quiet = delegate { return 0; };

        /// <summary>A connection to the user's display; throws where there is none.</summary>
        public static IntPtr Open()
        {
            IntPtr d;
            try { d = XOpenDisplay(null); }
            catch (DllNotFoundException) { throw new PlatformNotSupportedException("libX11 is not installed"); }
            if (d == IntPtr.Zero) throw new PlatformNotSupportedException("no X display");
            XSetErrorHandler(_quiet);
            return d;
        }

        // ---- the keyboard layout in use, for the keys' legends (KeyLayouts' "the system's layout")

        [DllImport(Lib)] static extern nuint XkbKeycodeToKeysym(IntPtr d, byte keycode, int group, int level);
        [DllImport(Lib)] static extern int XkbGetState(IntPtr d, uint device, byte[] state);
        [DllImport("libxkbcommon.so.0")] static extern uint xkb_keysym_to_utf32(uint keysym);
        const uint XkbUseCoreKbd = 0x0100;
        static readonly object _keymapLock = new object();
        static IntPtr _keymapDisplay;   // one connection for the legends, kept: a keyboard's ~100 keys are asked for at once
        static bool _noKeymap;

        /// <summary>
        /// What a key types in the layout the desktop uses now - plain, with Shift, with AltGr (the third level) -, by its Linux
        /// key code (linux/input-event-codes.h: the PC's scan code for the keys of characters); null where it types no
        /// character or there is no X display. A dead key gives its accent, as Windows' layouts show it.
        /// </summary>
        public static bool Legends(int linuxCode, out string plain, out string shift, out string altGr)
        {
            plain = shift = altGr = null;
            lock (_keymapLock)
            {
                int group = Group();
                if (group < 0) return false;
                byte code = (byte)(linuxCode + 8);   // X's key codes are the kernel's plus 8
                plain = TextOf(XkbKeycodeToKeysym(_keymapDisplay, code, group, 0));
                shift = TextOf(XkbKeycodeToKeysym(_keymapDisplay, code, group, 1));
                altGr = TextOf(XkbKeycodeToKeysym(_keymapDisplay, code, group, 2));
                return true;
            }
        }

        static readonly byte[] _keyState = new byte[32];   // XkbStateRec: the group in use is its first byte

        /// <summary>Which of the display's layouts (its groups) is in use, -1 without a display. The question brings the news of a changed layout along, which Xlib reads the keys anew for. Under the lock.</summary>
        static int Group()
        {
            if (_noKeymap) return -1;
            if (_keymapDisplay == IntPtr.Zero)
            {
                try { _keymapDisplay = Open(); }
                catch (PlatformNotSupportedException) { _noKeymap = true; return -1; }
            }
            return XkbGetState(_keymapDisplay, XkbUseCoreKbd, _keyState) == 0 ? _keyState[0] : 0;
        }

        /// <summary>
        /// A number for the layout the desktop uses now, 0 without an X display: the user switched to another one, or
        /// changed it, when it is another number. Made of what the keys of characters type, as X has no name for it: one question to the display.
        /// </summary>
        public static nint LayoutNow()
        {
            lock (_keymapLock)
            {
                int group = Group();
                if (group < 0) return 0;
                ulong sum = 14695981039346656037;   // FNV-1a
                for (int code = 1; code <= 88; code++)
                    for (int level = 0; level < 3; level++) sum = unchecked((sum ^ XkbKeycodeToKeysym(_keymapDisplay, (byte)(code + 8), group, level)) * 1099511628211);
                return unchecked((nint)(sum | 1));
            }
        }

        static bool _noXkbCommon;

        /// <summary>A keysym's character: Latin-1 and the Unicode keysyms as they are, the dead keys' accents, the rest by libxkbcommon.</summary>
        static string TextOf(nuint keysym)
        {
            ulong k = keysym;
            if (k == 0) return null;
            if (k >= 0x20 && k <= 0x7E || k >= 0xA0 && k <= 0xFF) return ((char)k).ToString();
            if (k >= 0x01000100 && k <= 0x0110FFFF) return char.ConvertFromUtf32((int)(k - 0x01000000));
            switch (k)
            {
                case 0xFE50: return "`"; case 0xFE51: return "\u00B4"; case 0xFE52: return "^"; case 0xFE53: return "~";
                case 0xFE57: return "\u00A8"; case 0xFE5A: return "\u02C7"; case 0xFE5B: return "\u00B8"; case 0xFE58: return "\u02DA";
            }
            if (!_noXkbCommon)
            {
                try { uint u = xkb_keysym_to_utf32((uint)k); return u >= 0x20 && u != 0x7F ? char.ConvertFromUtf32((int)u) : null; }
                catch (DllNotFoundException) { _noXkbCommon = true; }
                catch (EntryPointNotFoundException) { _noXkbCommon = true; }
            }
            // without libxkbcommon: the Turkish letters and the euro of the old keysyms, the number pad's digits and marks
            switch (k)
            {
                case 0x2B9: return "\u0131"; case 0x2A9: return "\u0130"; case 0x2BB: return "\u011F"; case 0x2AB: return "\u011E";
                case 0x1BA: return "\u015F"; case 0x1AA: return "\u015E"; case 0x20AC: return "\u20AC"; case 0xFFAE: return "."; case 0xFFAC: return ",";
            }
            return k >= 0xFFB0 && k <= 0xFFB9 ? ((char)('0' + (int)(k - 0xFFB0))).ToString() : null;
        }

        /// <summary>The numbers of a window's property (windows, atoms, cardinals); none when it has no such property.</summary>
        public static nint[] Numbers(IntPtr d, nint window, nint property)
        {
            nint type; int format; nuint items, after; IntPtr data;
            if (XGetWindowProperty(d, window, property, 0, 4096, 0, 0, out type, out format, out items, out after, out data) != 0 || data == IntPtr.Zero) return new nint[0];
            try
            {
                if (format != 32) return new nint[0];   // (a number of 32 bits comes as a C long)
                var all = new IntPtr[(int)items];
                Marshal.Copy(data, all, 0, all.Length);
                return Array.ConvertAll(all, p => (nint)p);
            }
            finally { XFree(data); }
        }
    }
}
