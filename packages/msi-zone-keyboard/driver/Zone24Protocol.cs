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
    /// MSI's zone keyboard controllers with 24 zones (USB 1462:1603, 0DB0:1607), 26 (0DB0:1605) and 25 (0DB0:1801, 0DB0:2654
    /// and 0DB0:2655: the 24 of the keys and the lid's logo): LED id n is zone n. Their commands are the same, feature
    /// reports of 64 bytes with the report id 2:
    ///   select zones   02 01, then the zones' bit mask (bit 0 = zone 1) in bytes 2..33: the mask's four bytes, eight times
    ///   effect         02 02 effect period(low, high) 00 00 0A 00 00, then up to 10 color blocks (position 0..100, R, G,
    ///                  B), for the zones selected: effect 0 off, 1 steady, 2 breathing, 3 color cycle. Byte 7 is 10, the
    ///                  number of blocks, and a period of 0 is not allowed. A steady
    ///                  color is one block at position 0 with a period of 600.
    ///   save           02 A0: what the zones show now is kept in the controller's flash and shown at power-on
    /// Off is a command of its own (effect 0): a zone in black may still glow a little. Its color cycle (effect 3) is the
    /// 4-zone controllers', whose period is in hundredths of a second. Every zone can have a loop of its own (LightLoop).
    /// </summary>
    public sealed class Zone24Protocol : MsiKeyboardProtocol
    {
        /// <summary>The shortest feature report that holds the zone mask (bytes 2..33).</summary>
        const int MinReportLength = 34;

        readonly int _zones;

        public Zone24Protocol(int zones) { _zones = zones; }

        /// <summary>The zones of this controller.</summary>
        public static int ZonesOf(HidInfo hid) { return hid != null && hid.Pid == 0x1605 ? 26 : hid != null && (hid.Pid == 0x1801 || hid.Pid == 0x2654 || hid.Pid == 0x2655) ? 25 : 24; }

        public override string Name { get { return "MSI " + _zones + "-zone keyboard"; } }
        public override int Lights { get { return _zones; } }
        public override bool PlaysLoops { get { return true; } }
        public override int ReportLength { get { return 64; } }
        public override bool KeepsColors { get { return true; } }
        public override bool HasOff { get { return true; } }

        /// <summary>The match list took the ids: its feature reports must hold the zone mask. An interface whose lengths Windows does not give is left: what the device would send is not known.</summary>
        public override bool Takes(HidInfo hid)
        {
            return hid != null && ((hid.Vid == 0x1462 && hid.Pid == 0x1603) || (hid.Vid == 0x0DB0 && (hid.Pid == 0x1607 || ZonesOf(hid) != 24))) && hid.CapsKnown && hid.FeatureLength >= MinReportLength;
        }

        static bool Select(ReportPort port, LightMask zones)
        {
            var r = new byte[MinReportLength];
            r[0] = 0x02; r[1] = 0x01;
            for (int i = 0; i < 32; i++) r[2 + i] = zones.Bytes[i % 4];   // MSI's wrap: the mask's 4 bytes eight times
            return port.Send(r);
        }

        public override bool Color(ReportPort port, LightMask lights, byte red, byte green, byte blue)
        {
            return Select(port, lights) && port.Send(0x02, 0x02, 0x01, 0x58, 0x02, 0, 0, 0x0A, 0, 0, 0, red, green, blue);   // steady, a period of 600, one block at position 0
        }

        public override bool Loop(ReportPort port, LightMask lights, LightLoop loop) { return Select(port, lights) && port.Send(loop.Report(0x02, 0x02, 0x03, 0, 0, 0, 0, 0x0A, 0, 0)); }

        public override bool Off(ReportPort port) { return Select(port, LightMask.First(Lights)) && port.Send(0x02, 0x02, 0x00, 0x64, 0, 0, 0, 0xFF, 0x01); }

        public override bool Save(ReportPort port) { return port.Send(0x02, 0xA0); }
    }
}
