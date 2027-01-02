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
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace RgbManagerForMsiLaptops.Core
{
    /// <summary>
    /// Which laptop this is, as its firmware names it (for recognition): the board code (for example
    /// "MS-1A2B" - the same for every CPU / GPU variant of the chassis), the product name ("Prima 16 HX 1ABC"),
    /// the family ("PR"). Device packages list the boards and products they fit; recognition suggests the package
    /// that names this machine. Windows keeps the firmware's names in HKLM\HARDWARE\DESCRIPTION\System\BIOS, Linux in
    /// /sys/class/dmi/id - the same texts; neither needs administrator rights, and nothing is written. Any thread.
    /// </summary>
    public sealed class MachineIdentity
    {
        public string Board = "", Product = "", Family = "", Sku = "", Manufacturer = "";

        /// <summary>Made by Read and Of only.</summary>
        MachineIdentity() { }

        /// <summary>This machine's identity; empty fields where the system does not say.</summary>
        public static MachineIdentity Read()
        {
            var m = new MachineIdentity();
            if (OperatingSystem.IsLinux())
            {
                const string dmi = "/sys/class/dmi/id/";
                m.Board = Libc.Text(dmi + "board_name") ?? "";
                m.Product = Libc.Text(dmi + "product_name") ?? "";
                m.Family = Libc.Text(dmi + "product_family") ?? "";
                m.Sku = Libc.Text(dmi + "product_sku") ?? "";
                m.Manufacturer = Libc.Text(dmi + "sys_vendor") ?? "";
            }
            else if (OperatingSystem.IsWindows()) ReadRegistry(m);
            return m;
        }

        [SupportedOSPlatform("windows")]
        static void ReadRegistry(MachineIdentity m)
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS"))
                {
                    if (k == null) return;
                    m.Board = Str(k, "BaseBoardProduct");
                    m.Product = Str(k, "SystemProductName");
                    m.Family = Str(k, "SystemFamily");
                    m.Sku = Str(k, "SystemSKU");
                    m.Manufacturer = Str(k, "SystemManufacturer");
                }
            }
            catch { }
        }

        [SupportedOSPlatform("windows")]
        static string Str(RegistryKey k, string name)
        {
            object v = k.GetValue(name);
            return v != null ? v.ToString().Trim() : "";
        }

        /// <summary>A made-up identity (tests; the UI shots' picture of a machine).</summary>
        public static MachineIdentity Of(string board, string product, string family)
        {
            var m = new MachineIdentity();
            m.Board = board ?? ""; m.Product = product ?? ""; m.Family = family ?? "";
            return m;
        }

        /// <summary>
        /// "MS-1A2B · Prima 16 HX 1ABC · PR": the log's "Recognition:" line, the "Machine:" line of the lighting report
        /// (Settings › Developers › Diagnostics, the Setup page, the copied report) and of the driver test bench's and the EC dump tool's
        /// reports. Settings › Hardware and Developers › Hardware information write the fields in sentences of their own.
        /// </summary>
        public override string ToString()
        {
            return (Board.Length > 0 ? Board : "?") + " · " + (Product.Length > 0 ? Product : "?") + " · " + (Family.Length > 0 ? Family : "?");
        }
    }
}
