// RGB Manager for MSI Laptops - lighting for the keyboards, light bars and lid logos of MSI laptops
// Copyright (C) 2026 Hüseyin Yamakoğlu <huseyin@yamakoglu.com>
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
using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.Packages.MsiKeyboard
{
    /// <summary>
    /// MSI's keyboard controllers that give the whole keyboard one color (USB 1462:1562, 1462:1563, 1462:1564 -
    /// GL66, Delta 15 and laptops other brands sell on MSI's chassis): LED id 1 is the keyboard. Its one command is a feature
    /// report of 64 bytes with the report id 2:
    ///   02 00 mode speed brightness colors, then that many colors (R, G, B): mode 0 off, 1 steady; brightness 0..10
    /// The controller keeps every setting by itself. So a picture after picture could wear its memory
    /// out, and the driver takes none (Streams): the keyboard gets its color through a memory write, which the engine makes
    /// when a lighting changes and has settled.
    /// Its own effects:
    ///   02 00 mode speed brightness count, then count colors (R, G, B), 7 at most: mode 2 breathing, 3 flashing,
    ///   4 double flashing, 5 cycle, 6 smooth cycle, 10 rainbow (without colors); speed 0 slow,
    ///   1 medium, 2 fast
    /// The engine's "H" effects reach the keyboard so (PlaysLoops, Loop): each program as the nearest of these modes, its
    /// colors in their order. The three speeds' times nobody has measured: a loop of 6 s or more is slow, of 3 s or more
    /// medium, a shorter one fast - a choice, and the preview keeps the program's own time.
    /// </summary>
    public sealed class OneColorProtocol : MsiKeyboardProtocol
    {
        const byte FullBrightness = 10;   // the app's own brightness is in the color it sends

        public override string Name { get { return "MSI one-color keyboard"; } }
        public override int Lights { get { return 1; } }
        public override int ReportLength { get { return 64; } }
        public override bool Streams { get { return false; } }
        public override bool KeepsColors { get { return true; } }
        public override bool HasOff { get { return true; } }

        public override bool Takes(HidInfo hid) { return hid != null && hid.Vid == 0x1462 && hid.Pid >= 0x1562 && hid.Pid <= 0x1564 && hid.CapsKnown && hid.FeatureLength >= 9; }

        public override bool Color(ReportPort port, LightMask lights, byte red, byte green, byte blue) { return port.Send(0x02, 0x00, 0x01, 0x00, FullBrightness, 0x01, red, green, blue); }

        public override bool PlaysLoops { get { return true; } }

        const int MaxColors = 7;           // the colors a mode takes
        // a color whose brightest part is at most this share of the loop's brightest is black: the light is off there - a
        // share, so that a loop the app's brightness has made dim is not taken for one that is all dark
        const int DarkShare = 32;
        const int SameColor = 8;           // two colors whose parts all differ by at most this are one
        // a change within this many hundredths of a second is a jump, not a fade: the engine moves a
        // channel by 127 at most in a tick of 0.16 s (DeviceProgram.MaxTickChange), so its quickest full change takes three
        const int JumpWithin = 50;
        const int SlowFrom = 600, MediumFrom = 300;   // the loop's time in hundredths of a second (the summary: a choice)

        /// <summary>The loop as the keyboard's nearest own mode (the summary).</summary>
        public override bool Loop(ReportPort port, LightMask lights, LightLoop loop)
        {
            var colors = new List<int>();
            bool dark = false, jumps = false;
            int runs = 0, n = loop.Count - 1;   // the last color closes the loop: it is the first one's
            int brightest = 0;
            for (int i = 0; i < n; i++) brightest = Math.Max(brightest, Peak(loop.ColorAt(i)));
            Func<int, bool> IsDark = c => Peak(c) * DarkShare <= brightest;
            for (int i = 0; i < n; i++)
            {
                int c = loop.ColorAt(i), next = loop.ColorAt(i + 1);
                bool lit = !IsDark(c);
                if (!lit) dark = true;
                else if (!colors.Exists(k => Same(k, c))) colors.Add(c);
                if (lit && IsDark(loop.ColorAt(i == 0 ? n - 1 : i - 1))) runs++;   // a run of light begins here
                // a place is a hundredth of the loop's time, each rounded: one of them may be the rounding's
                int places = loop.PlaceAt(i + 1) - loop.PlaceAt(i);
                if (!Same(c, next) && (places - 1) * loop.Period <= JumpWithin * 100) jumps = true;
            }
            byte mode;
            if (colors.Count == 0) mode = 0;
            else if (!dark) mode = colors.Count == 1 ? (byte)1 : colors.Count > MaxColors ? (byte)10 : jumps ? (byte)5 : (byte)6;
            else if (!jumps) mode = 2;
            else mode = runs >= 2 * Math.Min(colors.Count, MaxColors) ? (byte)4 : (byte)3;
            if (mode == 10) colors.Clear();   // the keyboard's own rainbow has its own colors
            if (colors.Count > MaxColors) colors.RemoveRange(MaxColors, colors.Count - MaxColors);
            byte speed = (byte)(loop.Period >= SlowFrom ? 0 : loop.Period >= MediumFrom ? 1 : 2);
            var r = new byte[6 + 3 * colors.Count];
            r[0] = 0x02; r[2] = mode; r[3] = speed; r[4] = FullBrightness; r[5] = (byte)colors.Count;
            for (int i = 0; i < colors.Count; i++) { r[6 + 3 * i] = (byte)(colors[i] >> 16); r[7 + 3 * i] = (byte)(colors[i] >> 8); r[8 + 3 * i] = (byte)colors[i]; }
            return port.Send(r);
        }

        static int Peak(int c) { return Math.Max(c >> 16 & 0xFF, Math.Max(c >> 8 & 0xFF, c & 0xFF)); }

        static bool Same(int a, int b)
        {
            return Math.Abs((a >> 16 & 0xFF) - (b >> 16 & 0xFF)) <= SameColor && Math.Abs((a >> 8 & 0xFF) - (b >> 8 & 0xFF)) <= SameColor
                   && Math.Abs((a & 0xFF) - (b & 0xFF)) <= SameColor;
        }
        public override bool Off(ReportPort port) { return port.Send(0x02, 0x00, 0x00); }
    }
}
