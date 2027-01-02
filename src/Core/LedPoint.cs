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

namespace RgbManagerForMsiLaptops.Core
{
    /// <summary>
    /// A LED with normalised coordinates, as effects and views use it: X across the zone 0..1, PY the physical
    /// height 0..1, Y the height effects draw with (a keyboard's logical row centre when its layout snaps rows,
    /// else PY), Row the logical row (keyboards, matrices - and a deck's front strips, the rows below its keyboard's;
    /// 0 elsewhere). Most are built from a device package's positions (DevicePackages, KeyboardLayout.Leds); code makes
    /// some too - the place of a key without a LED (KeyboardLayout.VirtualPoint), the simulator's matrix, the trigger
    /// engine's stand-in zones, and (missing from this list) the deck of a keyboard and the strips
    /// along its front edge (DeckScenes: the keyboard's points pressed together, each strip a row below its last, with
    /// ids past every package's).
    /// </summary>
    public class LedPoint
    {
        public int Id;       // the LED id, numbered by its driver (e.g. the reference keyboard's: the key's HID usage)
        public float X, Y;   // 0..1; Y = logical row centre when the layout snaps rows, else physical
        public float PY;     // 0..1 physical vertical position (always)
        public int Row;      // logical row (keyboards, matrices) or 0

        // (a line lights every key it touches, by the area of the key and not by its middle) the area the
        // LED lights - its key, or the keys of its zone on a zone keyboard. 0: a point, as every LED of a strip, a matrix and a
        // single light is, and the one LED of a keyboard that has no more
        /// <summary>How far the area reaches from X and Y to each side, in their units.</summary>
        public float Left, Right, Top, Bottom;
        /// <summary>The places of an area wider or taller than a letter key, about a letter key apart (WideKeys); null = X and Y alone.</summary>
        public LedPoint[] Parts;

        /// <summary>The same LED; squeeze: its heights multiplied (DeckScenes: a keyboard in the upper part of a higher picture).</summary>
        public LedPoint Copy(double squeeze = 1)
        {
            var p = (LedPoint)MemberwiseClone();
            if (squeeze != 1) { p.Y = (float)(Y * squeeze); p.PY = (float)(PY * squeeze); p.Top = (float)(Top * squeeze); p.Bottom = (float)(Bottom * squeeze); }
            if (Parts != null) { p.Parts = new LedPoint[Parts.Length]; for (int i = 0; i < Parts.Length; i++) p.Parts[i] = Parts[i].Copy(squeeze); }
            return p;
        }
    }
}
