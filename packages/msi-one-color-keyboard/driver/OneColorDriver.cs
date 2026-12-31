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
    /// <summary>MSI's keyboards of one color for all keys (OneColorProtocol), written by MsiKeyboardDevice.</summary>
    public sealed class OneColorDriver : ILightingDriver
    {
        public string Id { get { return "msi-one-color-keyboard"; } }
        public bool Matches(HidInfo hid) { return new OneColorProtocol().Takes(hid); }
        public ILightingDevice Open(FoundController controller, DriverHost host) { return new MsiKeyboardDevice(controller, host, new OneColorProtocol()); }
    }
}
