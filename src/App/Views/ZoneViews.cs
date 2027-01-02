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

using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// The live view of a zone, chosen by its shape: a keyboard - drawn from its package's drawing, else its package's
    /// picture where it has one, else drawn plainly from its keys (KeyboardView; no built-in keyboard package has a
    /// picture) -, a strip (columns of squares, one or more per LED), a matrix (a square per cell) or a point (a lid
    /// with the package's emblem, or - without a logo - a round lamp). Every view takes what it shows
    /// from the zone and its device package; nothing of a particular laptop is in the views.
    /// </summary>
    public static class ZoneViews
    {
        public static LedViewBase Create(ZoneInfo zone)
        {
            LedViewBase view;
            if (DevicePackages.Look(zone) != null) view = new SmoothView(zone);
            else switch (zone.Type)
            {
                case ZoneType.Strip: view = new BarView(zone); break;
                case ZoneType.Matrix: view = new MatrixView(zone); break;
                case ZoneType.Point: view = new LogoView(zone); break;
                default: view = new KeyboardView(zone); break;
            }
            // a screen reader names the view by its zone's label, the word the pages call it by
            view.AccessibleName = ZoneText.Label(zone);
            return view;
        }
    }
}
