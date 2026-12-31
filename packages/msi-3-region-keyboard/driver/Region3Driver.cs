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

namespace RgbManagerForMsiLaptops.Packages.MsiKeyboard
{
    /// <summary>The 3-region SteelSeries keyboard of MSI's older laptops (Region3Protocol), written by MsiKeyboardDevice.</summary>
    public sealed class Region3Driver : ILightingDriver
    {
        public string Id { get { return "msi-3-region-keyboard"; } }
        public bool Matches(HidInfo hid) { return new Region3Protocol(false).Takes(hid); }
        /// <summary>With the colors the keyboard knows itself where its device package says so ("presetColors": Region3Protocol).</summary>
        public ILightingDevice Open(FoundController controller, DriverHost host)
        {
            object presets = controller != null ? controller.Option(host, "presetColors") : null;
            return new MsiKeyboardDevice(controller, host, new Region3Protocol(presets is bool && (bool)presets));
        }
    }
}
