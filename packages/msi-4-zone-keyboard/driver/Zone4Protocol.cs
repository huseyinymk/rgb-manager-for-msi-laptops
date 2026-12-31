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
    /// MSI's 4-zone keyboard controllers (USB 1462:1601, 0DB0:1602, 1604, 1606, 1608, 2411 and 2633): LED id n is zone n,
    /// from the WASD side to the numpad's. 0DB0:1801 is a 25-zone keyboard (Zone24Protocol).
    /// Feature reports of 64 bytes with the report id 2:
    ///   select zones   02 01 mask (bit 0 = zone 1; the bits above the fourth do nothing)
    ///   effect         02 02 effect period(low, high) 00 00 0F 01 direction, then up to 10 color blocks (position 0..100, R,
    ///                  G, B): effect 0 off, 1 steady, 3 color cycle, the period in hundredths of a second. A steady color is
    ///                  two blocks of it, at 0 and at 100; a cycle fades from block to block and ends with its first color.
    ///                  Not used: 2 breathing, which a cycle over black is, and 4, a wave whose length is not known
    ///   save           02 A0: what the zones show now is kept in the controller's flash and shown at power-on
    /// Off is effect 0 for all four zones: zones in black leave the keyboard's own dim light on.
    /// </summary>
    public sealed class Zone4Protocol : MsiKeyboardProtocol
    {
        /// <summary>Its report 1 is read after every command (0DB0:1604); the others are written without.</summary>
        readonly bool _answers;

        public Zone4Protocol(bool answers) { _answers = answers; }

        public static bool Answers(HidInfo hid) { return hid != null && hid.Vid == 0x0DB0 && hid.Pid == 0x1604; }

        bool Send(ReportPort port, params byte[] report) { return _answers ? port.SendAndRead(1, report) : port.Send(report); }

        public override string Name { get { return "MSI 4-zone keyboard"; } }
        public override int Lights { get { return 4; } }
        const int ReportBytes = 50;   // an effect with ten colors
        public override int ReportLength { get { return 64; } }
        public override bool KeepsColors { get { return true; } }
        public override bool HasOff { get { return true; } }

        public override bool PlaysLoops { get { return true; } }

        static readonly int[] MsiIds = { 0x1602, 0x1604, 0x1606, 0x1608, 0x2411, 0x2633 };   // under MSI's vendor id 0DB0

        /// <summary>One of these controllers, with feature reports that hold the effect's two color blocks.</summary>
        public override bool Takes(HidInfo hid)
        {
            return hid != null && ((hid.Vid == 0x1462 && hid.Pid == 0x1601) || (hid.Vid == 0x0DB0 && System.Array.IndexOf(MsiIds, hid.Pid) >= 0)) && hid.CapsKnown && hid.FeatureLength >= ReportBytes;
        }

        bool Effect(ReportPort port, LightMask zones, byte effect, byte red, byte green, byte blue)
        {
            return Send(port, 0x02, 0x01, zones.Bytes[0])
                   && Send(port, 0x02, 0x02, effect, 0x64, 0, 0, 0, 0x0F, 0x01, 0, 0, red, green, blue, 100, red, green, blue);
        }

        public override bool Color(ReportPort port, LightMask lights, byte red, byte green, byte blue) { return Effect(port, lights, 1, red, green, blue); }
        public override bool Off(ReportPort port) { return Effect(port, LightMask.First(Lights), 0, 0, 0, 0); }
        public override bool Loop(ReportPort port, LightMask lights, LightLoop loop) { return Send(port, 0x02, 0x01, lights.Bytes[0]) && Send(port, loop.Report(0x02, 0x02, 0x03, 0, 0, 0, 0, 0x0F, 0x01, 0)); }
        public override bool Save(ReportPort port) { return Send(port, 0x02, 0xA0); }
    }
}
