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
    /// What Windows' HID driver makes of a device's report descriptor, for Linux, which hands out the
    /// descriptor itself: the top-level collections, each with its usage and the length of its longest report of each kind,
    /// the report id included (0: none of that kind) - the numbers the drivers' match lists were written with on Windows.
    /// (HID 1.11, 6.2.2: items of a tag, a type and 0, 1, 2 or 4 bytes of data.) A descriptor that is cut short gives what
    /// was read until then.
    /// </summary>
    sealed class HidDescriptor
    {
        public int UsagePage = -1, Usage = -1;
        /// <summary>The reports have ids of their own: the first byte of every report is one. Else it is 0, and the device never sees it.</summary>
        public bool Numbered;
        public int InputLength { get { return Length(0); } }
        public int OutputLength { get { return Length(1); } }
        public int FeatureLength { get { return Length(2); } }

        readonly Dictionary<int, long>[] _bits = { new Dictionary<int, long>(), new Dictionary<int, long>(), new Dictionary<int, long>() };   // input, output, feature: report id -> bits

        int Length(int kind)
        {
            long longest = 0;
            foreach (long b in _bits[kind].Values) longest = Math.Max(longest, b);
            return longest == 0 ? 0 : (int)((longest + 7) / 8) + 1;
        }

        HidDescriptor() { }   // (Read makes them)

        struct Globals { public int UsagePage, ReportSize, ReportCount, ReportId; }

        /// <summary>The top-level collections of a report descriptor, in their order.</summary>
        public static List<HidDescriptor> Read(byte[] d)
        {
            var result = new List<HidDescriptor>();
            var g = new Globals();
            var stack = new Stack<Globals>();
            int usage = -1, usagePageOfUsage = -1, depth = 0;
            HidDescriptor top = null;
            for (int i = 0; i < d.Length;)
            {
                int prefix = d[i++];
                if (prefix == 0xFE)   // a long item: its length and a tag of its own, which no device uses
                {
                    if (i >= d.Length) break;
                    i += 2 + d[i];
                    continue;
                }
                int size = prefix & 3; if (size == 3) size = 4;
                if (i + size > d.Length) break;
                long data = 0;
                for (int k = 0; k < size; k++) data |= (long)d[i + k] << (8 * k);
                i += size;
                switch (prefix & 0xFC)
                {
                    case 0x04: g.UsagePage = (int)data; break;
                    case 0x74: g.ReportSize = (int)data; break;
                    case 0x94: g.ReportCount = (int)data; break;
                    case 0x84: g.ReportId = (int)data; if (top != null) top.Numbered = true; break;
                    case 0xA4: stack.Push(g); break;
                    case 0xB4: if (stack.Count > 0) g = stack.Pop(); break;
                    case 0x08: if (usage < 0) { usage = (int)(data & 0xFFFF); usagePageOfUsage = size == 4 ? (int)(data >> 16) : -1; } break;   // the first usage names the collection
                    case 0xA0:
                        if (depth++ == 0)
                        {
                            top = new HidDescriptor { Usage = usage, UsagePage = usagePageOfUsage >= 0 ? usagePageOfUsage : g.UsagePage, Numbered = g.ReportId != 0 };
                            result.Add(top);
                        }
                        usage = -1; usagePageOfUsage = -1;
                        break;
                    case 0xC0:
                        if (depth > 0 && --depth == 0) top = null;
                        usage = -1; usagePageOfUsage = -1;
                        break;
                    case 0x80: case 0x90: case 0xB0:   // Input, Output, Feature: a field of a report
                        if (top != null)
                        {
                            Dictionary<int, long> bits = top._bits[(prefix & 0xFC) == 0x80 ? 0 : (prefix & 0xFC) == 0x90 ? 1 : 2];
                            long before; bits.TryGetValue(g.ReportId, out before);
                            bits[g.ReportId] = before + (long)g.ReportSize * g.ReportCount;
                        }
                        usage = -1; usagePageOfUsage = -1;
                        break;
                }
            }
            return result;
        }
    }
}
