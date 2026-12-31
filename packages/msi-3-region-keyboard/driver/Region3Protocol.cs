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
using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.Packages.MsiKeyboard
{
    /// <summary>
    /// The SteelSeries keyboard of MSI's older gaming laptops (USB 1770:FF00), whose keys light in three regions:
    /// LED id 1 is the left one, 2 the middle, 3 the right; 4 the lid's logo, 5 and 6 the front's left and right, 7 the touch
    /// pad, on the laptops that have them; one that is not there does nothing. Its commands are feature
    /// reports of 8 bytes with the report id 1:
    ///   color   01 02 40 region R G B EC
    ///   mode    01 02 41 mode 00 00 00 EC: 1 = normal, the regions show their colors (2..5 are animations of its own, and
    ///           one that lights the left region alone)
    /// A color shows at once, and color reports may follow each other 5 to 10 ms apart.
    /// The mode is sent once, when the controller is opened, so that an animation another program left does not go on over
    /// the colors. It keeps nothing: after a restart or a sleep it shows its own colors until it gets new ones.
    ///
    /// Some of these keyboards take the color report and do nothing with it. They know eight colors of their own, by the
    /// older report:
    ///   preset  01 02 42 region color level 00 EC: color 0 off, 1 red, 2 orange, 3 yellow, 4 green, 5 sky, 6 blue, 7 purple,
    ///           8 white; level 1 the full color, 0 a dim one (2 and 3 are these two mixed with white)
    /// and the colors show once the mode is sent after them. A device package says that its keyboard is one ("driverOptions":
    /// { "presetColors": true }); every color becomes the nearest of these. There, a report in ten may fail for no reason
    /// (MissesAllowed), and 15 pictures a second are the most that look even.
    /// </summary>
    public sealed class Region3Protocol : MsiKeyboardProtocol
    {
        const byte End = 0xEC;
        /// <summary>The eight colors as the LEDs' parts, from 1 = red; a dim one is taken for a third of it.</summary>
        static readonly int[] Presets = { 0xFF0000, 0xFF8000, 0xFFFF00, 0x00FF00, 0x00C0FF, 0x0000FF, 0xA000FF, 0xFFFFFF };
        const int DimBelow = 170, DarkBelow = 40;   // of 255: the brightest part of a color that is shown dim, and of one that is not shown

        readonly bool _presets;

        public Region3Protocol(bool presets) { _presets = presets; }

        public override string Name { get { return "SteelSeries 3-region keyboard"; } }
        public override int Lights { get { return 7; } }
        public override int ReportLength { get { return 8; } }
        /// <summary>Three reports a picture, 33 ms apart; 15 a second with the colors of its own.</summary>
        public override int MaxFps { get { return _presets ? 15 : 30; } }
        public override int MissesAllowed { get { return 8; } }

        public override bool Takes(HidInfo hid) { return hid != null && hid.Vid == 0x1770 && hid.Pid == 0xFF00 && hid.CapsKnown && hid.FeatureLength >= ReportLength; }

        static bool Normal(ReportPort port) { return port.Send(0x01, 0x02, 0x41, 0x01, 0, 0, 0, End); }
        public override bool Open(ReportPort port) { return Normal(port); }
        public override bool Show(ReportPort port) { return !_presets || Normal(port); }

        /// <summary>With the keyboard's own colors: the nearest of them, by its hue and its whiteness, full or dim; black under DarkBelow.</summary>
        public override void Nearest(ref byte red, ref byte green, ref byte blue)
        {
            if (!_presets) return;
            int most = Math.Max(red, Math.Max(green, blue)), color = 0;
            if (most >= DarkBelow)
            {
                long best = long.MaxValue;
                foreach (int p in Presets)
                {
                    int r = red * 255 / most - (p >> 16), g = green * 255 / most - ((p >> 8) & 255), b = blue * 255 / most - (p & 255);
                    long d = r * r + g * g + b * b;
                    if (d < best) { best = d; color = p; }
                }
                if (most < DimBelow) color = (color >> 16) / 3 << 16 | ((color >> 8) & 255) / 3 << 8 | (color & 255) / 3;
            }
            red = (byte)(color >> 16); green = (byte)(color >> 8); blue = (byte)color;
        }

        public override bool Color(ReportPort port, LightMask lights, byte red, byte green, byte blue)
        {
            byte preset = 0, level = 1;   // black: the color 0, "off"
            if (_presets && (red | green | blue) != 0)
            {
                // the color is one of Nearest's: the full or the dim one of Presets
                if (Math.Max(red, Math.Max(green, blue)) < DimBelow) { level = 0; red *= 3; green *= 3; blue *= 3; }
                preset = (byte)(Array.FindIndex(Presets, p => Math.Abs((p >> 16) - red) < 3 && Math.Abs(((p >> 8) & 255) - green) < 3 && Math.Abs((p & 255) - blue) < 3) + 1);
            }
            for (int i = 0; i < Lights; i++)
                if (lights[i] && !(_presets ? port.Send(0x01, 0x02, 0x42, (byte)(i + 1), preset, level, 0, End) : port.Send(0x01, 0x02, 0x40, (byte)(i + 1), red, green, blue, End))) return false;
            return true;
        }
    }
}
