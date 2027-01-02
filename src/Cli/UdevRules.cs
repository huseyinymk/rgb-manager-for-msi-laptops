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
using System.Globalization;
using System.Text;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// On Linux a device file belongs to the administrator until a rule of udev says otherwise. This one
    /// gives the lighting controllers the light drivers name (their packages' "match" lists: ids and USB interface), and no
    /// other device, to whoever sits at the computer ("uaccess"), and to the group "plugdev", which Debian's installers put the
    /// first user into (where there is none, Arch's package and install.sh make it): a service that starts with the computer has
    /// nobody sitting there. The driver packages are the one list: every Linux package installs what "rmfml udev" prints.
    /// </summary>
    static class UdevRules
    {
        /// <summary>Its name sorts before systemd's own 73-seat-late.rules, which hands out what is marked with "uaccess".</summary>
        public const string File = "/etc/udev/rules.d/60-" + Installer.FileName + ".rules";

        public static string Text()
        {
            var rules = new SortedSet<string>(StringComparer.Ordinal);
            var kernel = new SortedSet<string>(StringComparer.Ordinal);   // lights of the kernel: a file in /sys has no uaccess, its group is changed - also at the news the package's installation makes ("change"), not at the next start alone
            foreach (Package p in PackageStore.BuiltIn.OfType(PackageTypes.LightDriver))
            {
                foreach (object o in PackageJson.GetArray(p.Manifest, "kernelLights") ?? new List<object>())
                    kernel.Add("ACTION==\"add|change\", SUBSYSTEM==\"leds\", KERNEL==\"" + o + "\", RUN+=\"/bin/chgrp plugdev /sys%p/brightness\", RUN+=\"/bin/chmod g+w /sys%p/brightness\"\n");
                List<object> match = PackageJson.GetArray(p.Manifest, "match");
                if (match == null) continue;   // a driver that finds its devices in code has no USB device (the simulator)
                foreach (object o in match)
                {
                    var m = (Dictionary<string, object>)o;
                    int at;
                    if (!PackageJson.TryInt(PackageJson.Get(m, "interface"), out at)) at = 0;
                    rules.Add(string.Format(CultureInfo.InvariantCulture, "ENV{{RMFML_INTERFACE}}==\"{0:x2}\", ATTRS{{idVendor}}==\"{1}\", ATTRS{{idProduct}}==\"{2}\", GROUP=\"plugdev\", MODE=\"0660\", TAG+=\"uaccess\"\n",
                                            at, PackageJson.GetString(m, "vid").ToLowerInvariant(), PackageJson.GetString(m, "pid").ToLowerInvariant()));
                }
            }
            var s = new StringBuilder();
            s.Append("# ").Append(Installer.AppName).Append(' ').Append(Installer.Version).Append(": the lighting controllers it knows, for whoever sits at the computer and the group plugdev.\n");
            s.Append("# Written by \"rmfml udev\".\n");
            foreach (string r in kernel) s.Append(r);
            s.Append("SUBSYSTEM!=\"hidraw\", GOTO=\"rmfml_end\"\n");
            // the interface's number and the device's ids are of two different parents: a rule can ask one of them alone
            s.Append("ATTRS{bInterfaceNumber}==\"?*\", ENV{RMFML_INTERFACE}=\"$attr{bInterfaceNumber}\"\n");
            foreach (string r in rules) s.Append(r);
            return s.Append("LABEL=\"rmfml_end\"\n").ToString();
        }
    }
}
