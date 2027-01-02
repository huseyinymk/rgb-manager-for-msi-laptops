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

using System.Diagnostics;

namespace RgbManagerForMsiLaptops.Ui
{
    /// <summary>What the toolkit needs of a Linux desktop itself; none of it is called on another system.</summary>
    public static class LinuxDesktop
    {
        /// <summary>A notification of the desktop's. One without a program for them shows none.</summary>
        public static void Notify(string title, string text)
        {
            try
            {
                var p = new ProcessStartInfo("notify-send") { UseShellExecute = false };
                p.ArgumentList.Add("--app-name=" + title); p.ArgumentList.Add(title); p.ArgumentList.Add(text);
                using (Process.Start(p)) { }
            }
            catch (System.ComponentModel.Win32Exception) { }
        }
    }
}
