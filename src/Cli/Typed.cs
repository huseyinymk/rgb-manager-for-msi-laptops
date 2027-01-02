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
using System.Globalization;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// Numbers as a command line has them: with a dot in every language, so that what is shown can be
    /// typed again and a script reads the same everywhere. The one place of the command line that writes a number so; a
    /// number inside a sentence follows the language (L.Num).
    /// </summary>
    static class Typed
    {
        public static string Number(double v) { return v.ToString("0.###", CultureInfo.InvariantCulture); }
        public static string Percent(double share) { return Math.Round(share * 100).ToString(CultureInfo.InvariantCulture) + "%"; }
        public static string Seconds(double s) { return s.ToString("0.##", CultureInfo.InvariantCulture) + "s"; }
        public static string Times(double n) { return n.ToString("0", CultureInfo.InvariantCulture) + "x"; }
        /// <summary>"=10...90 %": what a condition takes.</summary>
        public static string Range(double min, double max, string unit) { return (Number(min) + "..." + Number(max) + " " + unit).TrimEnd(); }
        /// <summary>A place in a list, as it is typed to name it: from 1.</summary>
        public static string Place(int index) { return (index + 1).ToString(CultureInfo.InvariantCulture); }
    }
}
