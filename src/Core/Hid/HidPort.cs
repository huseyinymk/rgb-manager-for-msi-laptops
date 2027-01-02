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
    /// HID devices as this computer's operating system gives them: WindowsHid or LinuxHid. Everything
    /// above - HidDevice, HidInfo, the drivers, recognition - is the same on both, as far as the interface paths: a path is
    /// Windows' own there ("\\?\hid#vid_1234&amp;pid_5678&amp;mi_00#…"), and on Linux the device file with the same marks behind it
    /// ("/dev/hidraw3#vid_1234&amp;pid_5678&amp;mi_00"), so a driver's path match fits either. Any thread.
    /// </summary>
    abstract class HidPort
    {
        public static readonly HidPort Current = OperatingSystem.IsWindows() ? new WindowsHid() : OperatingSystem.IsLinux() ? new LinuxHid() : (HidPort)new NoHid();

        /// <summary>All HID interfaces present now - one path per top-level collection, as Windows lists them. Never throws; none on a failure.</summary>
        public abstract List<string> Paths();

        /// <summary>What the system knows of an interface, without rights on it and without talking to the device.</summary>
        public abstract HidInfo Look(string path);

        /// <summary>Opens an interface for its reports, shared with the other programs that use it; null with the system's error code.</summary>
        public abstract HidHandle Open(string path, out int error);

        /// <summary>
        /// Starts to tell the input reports of an interface, each length bytes with the report id, until what is returned is
        /// disposed; null with the system's error code (0 without one). See IHidLink.Listen.
        /// </summary>
        public abstract IDisposable Listen(string path, int length, Action<byte[]> report, Action ended, out int error);

        /// <summary>The power states of an interface's device and of what it hangs on, for the log; "?" when they cannot be read.</summary>
        public abstract string PowerStates(string path);

        /// <summary>The system's own words for one of its error codes.</summary>
        public abstract string TextOf(int error);

        /// <summary>The system's error codes for what HidDevice finds itself: a report of a wrong length, a device that is not there, a failure without a code of its own.</summary>
        public abstract int BadLength { get; }
        public abstract int NotConnected { get; }
        public abstract int NotReady { get; }
    }

    /// <summary>An open HID interface. The calls give 0, or the system's error code. Not for two threads at once: HidDevice's lock.</summary>
    abstract class HidHandle
    {
        /// <summary>The report lengths of the interface, the report id included (0: it has none); false when the system does not give them.</summary>
        public abstract bool Lengths(out int output, out int feature);
        public abstract int SetFeature(byte[] report);
        public abstract int GetFeature(byte[] report);
        public abstract int SetOutput(byte[] report);
        public abstract void Close();
    }

    /// <summary>A system the app has no HID access for: no interfaces.</summary>
    sealed class NoHid : HidPort
    {
        public override List<string> Paths() { return new List<string>(); }
        public override HidInfo Look(string path) { return HidInfo.Parse(path); }
        public override HidHandle Open(string path, out int error) { error = NotConnected; return null; }
        public override IDisposable Listen(string path, int length, Action<byte[]> report, Action ended, out int error) { error = NotConnected; return null; }
        public override string PowerStates(string path) { return "?"; }
        public override string TextOf(int error) { return "no HID access on this system"; }
        public override int BadLength { get { return 1; } }
        public override int NotConnected { get { return 2; } }
        public override int NotReady { get { return 3; } }
    }
}
