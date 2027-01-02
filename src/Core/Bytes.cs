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
    /// Byte arrays compared, for the render loop's "is this frame the one it sent last?", a driver's
    /// "is this memory image the one it wrote last?" and the checks. One comparison: the render loop, the SteelSeries
    /// driver's protocol class and the loop self-test had one each.
    /// </summary>
    public static class Bytes
    {
        /// <summary>true when both hold the same bytes; two nulls are the same, a null and an array are not.</summary>
        public static bool Same(byte[] a, byte[] b)
        {
            if (ReferenceEquals(a, b)) return true;
            return a != null && b != null && a.AsSpan().SequenceEqual(b);   // (many bytes at a time: every frame of every device is compared)
        }
    }
}
