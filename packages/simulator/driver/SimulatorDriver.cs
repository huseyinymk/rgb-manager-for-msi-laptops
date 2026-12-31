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

using System.Collections.Generic;
using RgbManagerForMsiLaptops.Core;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.Packages.Simulator
{
    /// <summary>
    /// The simulator's driver (package simulator). It has no match list - no HID interface is ever its. Its one controller
    /// is there on a screenshot machine (--ui-machine simulator, --ui-machine driver:simulator), in the tests, and
    /// in any run whose settings ask for it: with "DriverOptions": { "simulator": { "present": true } } in
    /// settings.json (a development run's, say) the driver finds its controller itself (IControllerFinder), and the
    /// engine, the pages and a device package can be tried on a machine without the hardware. It is also the smallest
    /// example of a driver that finds its own controllers instead of naming HID interfaces.
    /// </summary>
    public sealed class SimulatorDriver : ILightingDriver, IControllerFinder
    {
        /// <summary>The driver option that makes the simulator's controller be there in a run with hardware access.</summary>
        const string PresentOption = "present";

        public string Id { get { return "simulator"; } }
        public bool Matches(HidInfo hid) { return false; }
        /// <summary>
        /// The simulated device: with NoHardware (a screenshot machine, the tests) it is there whatever the locator - a
        /// screenshot machine has its controller as found, with the made-up locator "made-up:simulator"
        /// (DeviceManager.MadeUp) -, else only when it was found in this run (its locator is set): a controller the settings
        /// remember from a run with the option is not there once the option is gone. This said the
        /// screenshot machine expected it by its key, without a locator - as it did at first.
        /// </summary>
        public ILightingDevice Open(FoundController controller, DriverHost host)
        {
            bool found = controller != null && controller.Hid != null && !string.IsNullOrEmpty(controller.Hid.Path);
            var device = new SimulatedDevice(host == null || host.NoHardware || found);
            device.Log = host != null ? host.Log : null;
            return device;
        }

        /// <summary>
        /// IControllerFinder: one controller when the settings ask for it (the option "present": true), else none. Read
        /// only, and quick - it looks at nothing but the options. Never asked with NoHardware: a screenshot machine has the
        /// simulator's controller number 0 as found, with a made-up locator (DeviceManager.MadeUp:
        /// this said the shots expected it by its key).
        /// </summary>
        public IList<HidInfo> FindControllers(DriverHost host)
        {
            var list = new List<HidInfo>();
            if (host == null || host.NoHardware) return list;
            object present;
            if (!host.OptionsOf(Id).TryGetValue(PresentOption, out present) || !(present is bool) || !(bool)present) return list;
            var h = new HidInfo();
            h.Path = "simulated";          // the driver's own locator: nothing to open
            h.Vid = 0; h.Pid = 0;          // no USB ids
            h.Interface = 0;               // its one controller: number 0 (the device key simulator@0000:0000:0)
            list.Add(h);
            return list;
        }
    }
}
