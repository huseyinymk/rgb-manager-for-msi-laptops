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

namespace RgbManagerForMsiLaptops.Core
{
    /// <summary>
    /// The app's one clock for "did this happen within the last N ms?": Now is Environment.TickCount64, milliseconds since
    /// the computer started, which never wraps (292 million years), and Since gives the age of a stamp taken from it.
    /// Before, the stamps were the 32-bit Environment.TickCount, which wraps every 49.7 days: Since was
    /// right across one wrap only, and a stamp older than a whole cycle read "just now" for a minute once every
    /// 49.7 days - a tray app on a laptop that sleeps instead of shutting down lives that long, and some stamps are only
    /// renewed when something happens (the battery gauge's last charging light, the last look at the lock keys, the last
    /// scan for the controllers, the last failed connect). Windows' own 32-bit tick (GetLastInputInfo) is compared with
    /// the 32-bit counter where it is read; nothing else stamps with it.
    /// </summary>
    public static class Ticks
    {
        /// <summary>Milliseconds since the computer started (Environment.TickCount64).</summary>
        public static long Now { get { return Environment.TickCount64; } }

        /// <summary>Milliseconds since the stamp (a Now of earlier); int.MaxValue for one older than that.</summary>
        public static int Since(long stamp) { return Since(stamp, Now); }

        /// <summary>
        /// The same against a Now the caller took already. A stamp ahead of it - one another thread set a moment after that -
        /// reads 0; one older than int.MaxValue ms (24.9 days), or a "never" of long.MinValue, reads int.MaxValue.
        /// </summary>
        public static int Since(long stamp, long now)
        {
            if (stamp > now) return 0;
            long d = unchecked(now - stamp);   // negative only when it overflowed (a stamp near long.MinValue)
            return d < 0 || d >= int.MaxValue ? int.MaxValue : (int)d;
        }
    }
}
