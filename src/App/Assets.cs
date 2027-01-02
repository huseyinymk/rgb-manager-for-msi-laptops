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

using System.IO;
using System.Text;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>What travels in the exe besides the language packs and the device packages.</summary>
    public static class Assets
    {
        static byte[] Read(string name)
        {
            using (Stream s = typeof(Assets).Assembly.GetManifestResourceStream("RgbManagerForMsiLaptops.App." + name))
            {
                if (s == null) return null;
                var b = new byte[s.Length];
                s.ReadExactly(b);
                return b;
            }
        }

        /// <summary>The app's icon (build/app.ico), for its windows and the desktop's tray.</summary>
        public static byte[] Icon { get { return Read("app.ico"); } }

        /// <summary>The license (LICENSE) and the licenses of the parts made by others (THIRD-PARTY-NOTICES.md): whoever has the exe has them too.</summary>
        public static string License { get { return Encoding.UTF8.GetString(Read("LICENSE")); } }
        public static string ThirdParty { get { return Encoding.UTF8.GetString(Read("THIRD-PARTY-NOTICES.md")); } }
    }
}
