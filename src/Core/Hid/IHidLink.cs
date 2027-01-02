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

using System;
using System.Collections.Generic;

namespace RgbManagerForMsiLaptops.Core
{
    /// <summary>
    /// One HID interface as a driver's writer uses it: find it among the machine's interfaces, open
    /// it, send feature and output reports to it, close it. HidDevice is the real one. The SteelSeries hub writes through
    /// this, so that the loop self-test can plug a recorder in where a controller would be and check what the real writer
    /// sends - the packets, their order, the pauses between them, the repeats it skips - without any hardware. Until then
    /// the hub held HidDevice objects, and the only check of its writer was the golden traces' copy of it, which no change
    /// of the real one reached. Every member is safe to call from any thread.
    /// </summary>
    public interface IHidLink
    {
        /// <summary>The path among these that this link opens (null when none of them is its interface). Read only: nothing is sent.</summary>
        string Find(IList<string> paths);

        /// <summary>The path of the open interface, or null when not connected.</summary>
        string Path { get; }

        /// <summary>A handle to the interface is open.</summary>
        bool Connected { get; }

        /// <summary>Why the last call failed, in words with its code ("no error" before the first failure).</summary>
        string LastErrorText { get; }

        /// <summary>Opens the interface among knownPaths (null: the machine's interfaces now); true when it is open afterwards.</summary>
        bool Connect(IList<string> knownPaths);

        /// <summary>Closes the handle (nothing when none is open).</summary>
        void Close();

        /// <summary>One feature report; false when it did not go out.</summary>
        bool SetFeature(byte[] report);

        /// <summary>Reads the feature report of the id in report[0] into report; false when none came.</summary>
        bool GetFeature(byte[] report);

        /// <summary>One output report; false when it did not go out.</summary>
        bool SetOutputReport(byte[] report);

        /// <summary>
        /// Tells the input reports the controller sends by itself, each length bytes with the report id, from now
        /// on - until StopListening, Close or the next Listen. report: each one, in order, on a thread of its own; the
        /// array is used again for the next one. ended: the reading stopped by itself, the device being gone. Nothing is
        /// sent. false: not connected, or the interface cannot be read.
        /// </summary>
        bool Listen(int length, Action<byte[]> report, Action ended);

        /// <summary>Ends Listen (nothing when it is not listening): no report is told any more.</summary>
        void StopListening();
    }
}
