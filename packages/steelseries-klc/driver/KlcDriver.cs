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
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.Packages.SteelSeries
{
    /// <summary>
    /// The driver of the SteelSeries KLC, the per-key keyboard controller (package steelseries-klc). Its match list
    /// (1038:1122, 113A and 1167; interface 0, feature report 525, output report 65) is the whole test; the
    /// device shares the hub and the write group with the ALC's (SteelSeriesShared).
    /// </summary>
    public sealed class KlcDriver : ILightingDriver
    {
        public string Id { get { return "steelseries-klc"; } }
        public bool Matches(HidInfo hid) { return true; }

        /// <summary>
        /// The keyboard controller's device over the shared hub - for the one controller the hub drives, the KLC at
        /// interface 0 under any of its product ids (SsProtocol.IsKlc: a laptop has one of them), and null
        /// ("cannot drive it") for any other key.
        /// Every controller got a device until then: a second key the settings held (written by hand: recognition makes
        /// none, the match list names interface 0 alone) made a second keyboard zone whose frames and memory writes went to
        /// the same controller as the first's, each overwriting the other.
        /// With the color scale and the light key its device package gives (SteelSeriesDevice.TakeColorScale, KlcDevice.HasLightKey).
        /// </summary>
        public ILightingDevice Open(FoundController controller, DriverHost host)
        {
            int pid = controller != null && controller.Hid != null ? controller.Hid.Pid : 0;
            if (!SsProtocol.IsKlc(pid) || controller.Key != DeviceKeys.Make(Id, 0x1038, pid, 0)) return null;
            var device = new KlcDevice(SteelSeriesShared.Hub(host), SteelSeriesShared.Group(host), controller.Key, pid == SsProtocol.KeyboardWithBar);
            device.TakeColorScale(controller, host);
            object lightKey = controller.Option(host, "lightKey");
            device.HasLightKey = lightKey is bool && (bool)lightKey;
            return device;
        }
    }
}
