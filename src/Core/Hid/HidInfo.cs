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

namespace RgbManagerForMsiLaptops.Core
{
    /// <summary>
    /// What the operating system knows of one HID interface, read without talking to the device (for recognition): its
    /// path, vendor and product id, USB interface number, top-level usage and report lengths (HidPort.Look): no report
    /// is read from or written to the device. Recognition (Recognition.FindControllers, through
    /// DeviceManager.FindControllers) matches the drivers' "match" lists against these. Any thread; a scan of every
    /// interface of a machine takes a few milliseconds in all, not per interface (the one measured figure is noted where
    /// the app's start scans: AppContext).
    /// </summary>
    public sealed class HidInfo
    {
        public string Path = "";
        public int Vid = -1, Pid = -1;
        /// <summary>The USB interface number ("mi_00" in the path), -1 for a device with one interface.</summary>
        public int Interface = -1;
        public int UsagePage = -1;
        /// <summary>
        /// Report lengths as the HID driver gives them, the report id byte included (e.g. the reference machine's keyboard
        /// controller: feature 525, output 65), -1 = unknown.
        /// </summary>
        public int OutputLength = -1, FeatureLength = -1;
        /// <summary>
        /// The usage within the page and the input report's length, -1 = unknown: what ToString and the device report
        /// (DeviceReport) show. No driver reads them: the light driver guide lists the fields a driver can read.
        /// </summary>
        internal int Usage = -1, InputLength = -1;
        /// <summary>
        /// The device's release number (the USB descriptor's bcdDevice, as the HID driver gives it), -1 = unknown. Shown
        /// with the interface (ToString): in the HID lists (AppContext.AppendHidList: Settings › Developers › Hardware
        /// information, Settings › Developers › Diagnostics and the report it copies, the Setup page), in the drivers' notes and in the
        /// log's "Recognition:" line - until then it was read and shown nowhere; a package author telling two
        /// firmware revisions of one controller apart reads it there.
        /// </summary>
        internal int Version = -1;
        /// <summary>true when the attributes and capabilities could be read (the lengths above are known).</summary>
        public bool CapsKnown;

        // ------------------------------------------------------------------ reading

        /// <summary>Every present HID interface (HidDevice.EnumeratePaths), looked at (HidPort.Look). Never throws.</summary>
        public static List<HidInfo> Scan() { return Scan(HidDevice.EnumeratePaths()); }

        /// <summary>The interfaces of an enumeration the caller already made. Never throws.</summary>
        public static List<HidInfo> Scan(IList<string> paths)
        {
            var list = new List<HidInfo>();
            if (paths == null) return list;
            foreach (string p in paths)
            {
                try { list.Add(HidPort.Current.Look(p)); } catch { }
            }
            return list;
        }

        /// <summary>What the system's HID driver says of the interface (HidPort.Look): the ids and the release number of its device descriptor.</summary>
        internal void SetIds(int vid, int pid, int version) { Vid = vid; Pid = pid; Version = version; }

        /// <summary>...and its capabilities: the top-level usage and the report lengths, the report id included.</summary>
        internal void SetCaps(int usagePage, int usage, int input, int output, int feature)
        {
            UsagePage = usagePage; Usage = usage; InputLength = input; OutputLength = output; FeatureLength = feature;
            CapsKnown = true;
        }

        /// <summary>
        /// The ids a HID path carries (\\?\hid#vid_1234&amp;pid_5678&amp;mi_00#…): vendor, product, interface. Pure.
        /// </summary>
        public static HidInfo Parse(string path)
        {
            var h = new HidInfo();
            h.Path = path ?? "";
            string p = h.Path.ToLowerInvariant();
            h.Vid = HexAfter(p, "vid_");
            h.Pid = HexAfter(p, "pid_");
            h.Interface = HexAfter(p, "mi_");
            return h;
        }

        static int HexAfter(string p, string tag)
        {
            int i = p.IndexOf(tag, StringComparison.Ordinal);
            if (i < 0) return -1;
            i += tag.Length;
            int end = i;
            while (end < p.Length && Uri.IsHexDigit(p[end])) end++;
            int v;
            return end > i && int.TryParse(p.Substring(i, end - i), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v) ? v : -1;
        }

        /// <summary>
        /// "1234:5678 mi_00, usage FF00:0001, reports in 65 / out 65 / feature 525, release 0100": an interface wherever the
        /// app writes one out - the HID lists (Settings › Developers › Hardware information, Settings › Developers › Diagnostics, the
        /// Setup page), the drivers' notes and the log's "Recognition:" line (see Version).
        /// </summary>
        public override string ToString()
        {
            string s = (Vid >= 0 ? Vid.ToString("x4") : "????") + ":" + (Pid >= 0 ? Pid.ToString("x4") : "????");
            if (Interface >= 0) s += " mi_" + Interface.ToString("x2");
            if (CapsKnown)
                s += ", usage " + Hex4(UsagePage) + ":" + Hex4(Usage) + ", reports in " + Len(InputLength) + " / out " + Len(OutputLength) + " / feature " + Len(FeatureLength);
            else s += ", capabilities not readable";
            if (Version >= 0) s += ", release " + Version.ToString("x4");
            return s;
        }

        static string Hex4(int v) { return v >= 0 ? v.ToString("X4") : "????"; }
        static string Len(int v) { return v >= 0 ? v.ToString(CultureInfo.InvariantCulture) : "?"; }
    }
}
