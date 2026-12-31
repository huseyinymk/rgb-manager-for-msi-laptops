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
    /// The driver of the SteelSeries ALCs, the light bar (and lid logo) controllers (package steelseries-alc). Its match list
    /// (the product ids of SsProtocol.AlcLights - the reference machine's 1038:1151 and its siblings in other
    /// MSI laptops -, interface 0, feature report 525, output report 65) is the whole test; the device shares the hub and the
    /// write group with the KLC's (SteelSeriesShared).
    /// </summary>
    public sealed class AlcDriver : ILightingDriver
    {
        public string Id { get { return "steelseries-alc"; } }
        public bool Matches(HidInfo hid) { return true; }

        /// <summary>
        /// The bar controller's device over the shared hub - for the one controller the hub drives, the ALC at interface 0
        /// under any of its product ids (a laptop has one of them), and null ("cannot drive it") for any other key.
        /// Every controller got a device until then, so a second key held in the settings drove the
        /// same controller twice (KlcDriver.Open). With the color scale its device package gives (SteelSeriesDevice.TakeColorScale).
        /// </summary>
        public ILightingDevice Open(FoundController controller, DriverHost host)
        {
            int pid = controller != null && controller.Hid != null ? controller.Hid.Pid : 0, lights = SsProtocol.AlcLights(pid);
            if (lights == 0 || controller.Key != DeviceKeys.Make(Id, 0x1038, pid, 0)) return null;
            var device = new AlcDevice(SteelSeriesShared.Hub(host), SteelSeriesShared.Group(host), controller.Key, lights);
            // the GE66's bar stays dark until its global brightness is set; 113C is the GE66's later chip
            if (pid == 0x1132 || pid == 0x1138 || pid == 0x1144 || pid == 0x113C) SteelSeriesShared.Hub(host).SetFullBrightness(PhysicalDevice.Alc);
            device.TakeColorScale(controller, host);
            return device;
        }
    }
}
