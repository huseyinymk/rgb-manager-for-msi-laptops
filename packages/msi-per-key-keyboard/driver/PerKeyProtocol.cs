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

using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.Packages.MsiKeyboard
{
    /// <summary>
    /// MSI's own per-key keyboard controller (USB 1462:1565, in the Creator A16 AI+): the LED id of a key is its
    /// USB code, as on the SteelSeries one - the bit a key has in the controller's mask.
    /// Feature reports of 64 bytes with the report id 2:
    ///   select keys    02 01, then a mask of 256 bits (bytes 2..33)
    ///   effect         02 02 effect period(low, high) x y length mode direction, then color stops (position 0..100, R, G, B)
    ///                  for the keys selected: effect 1 is steady, two stops of the color, at 0 and at 100; 6 is off
    ///   save           02 A0, twice: what the keys show now is kept in the controller's flash. Each takes a quarter of a second
    /// After every report the controller's report 1 is read before the next one.
    /// A pair takes about 14 ms so, whatever number of keys it is for: an animation is written in few shades
    /// (MaxMovingColors), a picture that stands still in all of its own.
    /// The effect report's fields: the period in hundredths of a second, x and y the center of a wave (0..100 across and
    /// down), length its length x 10, mode and direction the wave's (LoopWave); the stops start at byte 10, each its
    /// position, then red, green and blue. With
    /// them the engine's "H" effects play on the keyboard by itself (PlaysLoops): a loop without a wave is effect 3, "color
    /// cycle", the same loop with a wave effect 4, "wave", with the program's wave in the controller's bytes (PlaysWaves). The
    /// report has 7 stops at most (bytes 10..37): a program of 5 steps at most, the color it begins with and the closing one
    /// being the two others (LoopSteps).
    /// </summary>
    public sealed class PerKeyProtocol : MsiKeyboardProtocol
    {
        const byte Answer = 1;            // the report read back after each command
        const int AfterClearMs = 3;       // "2.18-2.41 ms" between the clear and the first keys
        const int BetweenSavesMs = 640;   // between the two saves

        /// <summary>
        /// The keys with a light, by their HID usages, from and to: every key of the laptop the document was made on but the
        /// space bar (2C). A to Tab: the letters, the digits, Enter, Esc, Backspace; the hyphen to the backslash; the
        /// semicolon to Print Screen; Insert; Delete; the arrows, the number pad and the key beside the left Shift; the
        /// modifiers without the right Windows key; the maker's own two.
        /// </summary>
        static readonly byte[,] Lit =
        {
            { 0x04, 0x2B }, { 0x2D, 0x31 }, { 0x33, 0x46 }, { 0x49, 0x49 }, { 0x4C, 0x4C }, { 0x4F, 0x64 }, { 0xE0, 0xE6 }, { 0xF0, 0xF1 }
        };

        public override string Name { get { return "MSI per-key keyboard"; } }
        public override int Lights { get { return LightMask.Size; } }
        public override int LightOf(int ledId)
        {
            for (int i = 0; i < Lit.GetLength(0); i++) if (ledId >= Lit[i, 0] && ledId <= Lit[i, 1]) return ledId;
            return -1;
        }
        public override int ReportLength { get { return 64; } }
        public override bool KeepsColors { get { return true; } }
        public override bool HasOff { get { return true; } }
        public override int MaxFps { get { return 30; } }
        public override int MaxMovingColors { get { return 10; } }
        /// <summary>A whole picture of many colors takes over a second to write.</summary>
        public override double KeepAliveSeconds { get { return 15.0; } }
        public override bool PlaysLoops { get { return true; } }
        public override bool PlaysWaves { get { return true; } }
        /// <summary>7 stops in the effect report (the summary): the color a loop begins with, 5 fades, the closing one.</summary>
        public override int LoopSteps { get { return 5; } }

        public override bool Takes(HidInfo hid) { return hid != null && hid.Vid == 0x1462 && hid.Pid == 0x1565 && hid.CapsKnown && hid.FeatureLength >= ReportLength; }

        static bool Select(ReportPort port, byte[] mask)
        {
            var r = new byte[34];
            r[0] = 0x02; r[1] = 0x01;
            for (int i = 0; i < mask.Length; i++) r[2 + i] = mask[i];
            return port.SendAndRead(Answer, r);
        }

        static bool SelectAll(ReportPort port)
        {
            var all = new byte[32];
            for (int i = 0; i < all.Length; i++) all[i] = 0xFF;   // every bit: the whole keyboard
            return Select(port, all);
        }

        /// <summary>The "clear" sent before the keys are lit one by one.</summary>
        public override bool Open(ReportPort port)
        {
            if (!SelectAll(port) || !port.SendAndRead(Answer, 0x02, 0x02, 0x06)) return false;
            port.Pause(AfterClearMs);
            return true;
        }

        public override bool Color(ReportPort port, LightMask lights, byte red, byte green, byte blue)
        {
            return Select(port, lights.Bytes)
                   && port.SendAndRead(Answer, 0x02, 0x02, 0x01, 0x64, 0x00, 0x32, 0x32, 0x0A, 0x01, 0x00, 0x00, red, green, blue, 100, red, green, blue, 0);
        }

        /// <summary>
        /// Effect 3 (color cycle) for a loop that every key plays as it is, at the center and with the length, mode
        /// and step that belong to it; effect 4 (wave) for one with the
        /// controller's own wave (LoopWave).
        /// </summary>
        public override bool Loop(ReportPort port, LightMask lights, LightLoop loop)
        {
            LoopWave w = loop.Wave;
            byte[] head = w == null
                ? new byte[] { 0x02, 0x02, 0x03, 0, 0, 0x32, 0x32, 0x0A, 0x01, 0x00 }
                : new byte[] { 0x02, 0x02, 0x04, 0, 0, w.X, w.Y, w.Length, w.Mode, w.Direction };
            return Select(port, lights.Bytes) && port.SendAndRead(Answer, loop.Report(head));
        }

        public override bool Off(ReportPort port) { return SelectAll(port) && port.SendAndRead(Answer, 0x02, 0x02, 0x06, 0x9C, 0xFF, 0x32, 0x32, 0x0A, 0x01); }

        public override bool Save(ReportPort port)
        {
            if (!port.SendAndRead(Answer, 0x02, 0xA0)) return false;
            port.Pause(BetweenSavesMs);
            return port.SendAndRead(Answer, 0x02, 0xA0);
        }
    }
}
