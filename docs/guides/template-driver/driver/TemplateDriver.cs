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

using RgbManagerForMsiLaptops.Core;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.Packages.Template
{
    /// <summary>
    /// TEMPLATE (docs/guides/light-drivers.md): the driver class of a light driver package. The engine finds it by
    /// reflection - it needs a public constructor without parameters - and knows it by its Id, which MUST be the "id"
    /// of the package.json beside the driver folder.
    ///
    /// Copy the folder to packages/&lt;your-driver-id&gt;/, then rename the namespace, the classes and the id - or let
    /// tools/new-driver.ps1 do all of it. The build compiles this file against the engine every time, so the template
    /// always matches the engine it is copied into.
    /// </summary>
    public sealed class TemplateDriver : ILightingDriver
    {
        // TODO: your driver's id - the same string as "id" in package.json
        public string Id { get { return "template-driver"; } }

        /// <summary>
        /// A closer look at an interface the package's match list accepted (its vid, pid, interface and report lengths
        /// already fit). READ ONLY: it MUST NOT send anything to the device. Return false to leave an interface that
        /// has your ids but is another device.
        /// </summary>
        public bool Matches(HidInfo hid)
        {
            return hid != null && hid.OutputLength == TemplateDevice.OutputLength;
        }

        /// <summary>The device for a controller recognition found. It MUST return at once: the device connects later, on its own.</summary>
        public ILightingDevice Open(FoundController controller, DriverHost host)
        {
            return new TemplateDevice(controller, host);
        }
    }
}
