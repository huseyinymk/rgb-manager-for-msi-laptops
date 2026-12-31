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

using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.Packages.SteelSeries
{
    /// <summary>
    /// What the SteelSeries drivers of a machine share (DriverHost): one hub - the writer thread both controllers are
    /// written through, one packet at a time, and the presence of both - and one write group, so a change reaches the
    /// keyboard and the bar within a few milliseconds of each other. Whichever driver opens first makes them; the host
    /// disposes them at the app's exit (DriverHost.DisposeShared). A test may hand in a fake hub first (DriverHost.Put
    /// with HubName). At first the app made the hub itself and knew it by its type.
    /// </summary>
    public static class SteelSeriesShared
    {
        public const string HubName = "steelseries.hub";
        const string GroupName = "steelseries.group";

        /// <summary>
        /// The two controllers' names in the log and Diagnostics - the devices' Name and the hub's
        /// lines -: written once. They stood in four places, and a rename of one left the log and Diagnostics disagreeing.
        /// </summary>
        public const string KlcName = "KLC keyboard", AlcName = "ALC bar+logo";

        /// <summary>
        /// The in-device programs of the KLC and the ALC: 16 steps and the wave block - the
        /// whole program model; 18 programs at once is the compiler's own limit
        /// (SsProtocol.MaxProgramSlots). The key reaction: 100..1000 ms. ruler: where this controller takes its lights to lie (SsProtocol.KeyPlaces, RowPlaces).
        /// </summary>
        public static ProgramLimits Limits(WaveRuler ruler) { return new ProgramLimits(DeviceProgram.MaxSteps, true, 100, 1000, ruler); }

        /// <summary>
        /// The machine's hub, made the first time a SteelSeries driver opens a device: its log is the host's, and the
        /// start's enumeration (DriverHost.HidPaths) tells it at once which of the two controllers are there - before the
        /// first frame, the first page and the first trigger evaluation (its writer thread connects them right after).
        /// </summary>
        public static ISteelSeriesHub Hub(DriverHost host)
        {
            return host.Shared<ISteelSeriesHub>(HubName, delegate
            {
                var hub = new SteelSeriesHub(host.NoHardware, host.Log);
                if (host.HidPaths != null) hub.NotePresence(host.HidPaths);
                return hub;
            });
        }

        public static SteelSeriesGroup Group(DriverHost host)
        {
            return host.Shared<SteelSeriesGroup>(GroupName, delegate { return new SteelSeriesGroup(Hub(host)); });
        }
    }
}
