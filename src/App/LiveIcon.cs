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

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// The app's icon in motion: its three rows of color drift on around the color wheel, one row after the
    /// other, and come back to where they were. On Settings › About alone (AppIcon): the small ones beside the clock
    /// and in the title bar and the setup's, which moved too, are still pictures again.
    /// </summary>
    static class LiveIcon
    {
        internal const double Drift = 6;             // seconds
        const double Reach = 100;                        // how far around the wheel a color goes, degrees

        /// <summary>The icon's pixels (0xAARRGGBB, a square) at that point of its drift, written into p where one is given.</summary>
        public static int[] At(int[] rest, double phase, int[] p = null)
        {
            int size = (int)Math.Sqrt(rest.Length);
            if (phase <= 0) return rest;
            if (p == null) p = new int[rest.Length];
            for (int y = 0; y < size; y++)
            {
                // the rows of build\make-icon.ps1: the gaps between them lie at 0.37 and 0.63 of the height
                double at = (y + 0.5) / size, turn = Turn(at < 0.37 ? 0 : at < 0.63 ? 1 : 2, phase);
                for (int x = 0; x < size; x++) p[y * size + x] = Turned(rest[y * size + x], turn);
            }
            return p;
        }

        /// <summary>How far a row has gone: out and back on one soft wave, each row a little after the one above it.</summary>
        static double Turn(int row, double phase)
        {
            double t = (phase - 0.15 * row) / 0.7;
            if (t <= 0 || t >= 1) return 0;
            double s = Math.Sin(Math.PI * t);
            return Reach * s * s;
        }

        /// <summary>A pixel's color so many degrees further around the wheel, as bright and as full as it was; the dark ground stays.</summary>
        static int Turned(int argb, double degrees)
        {
            int r = (argb >> 16) & 255, g = (argb >> 8) & 255, b = argb & 255;
            int max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), span = max - min;
            if (degrees == 0 || span < 24) return argb;
            double h = max == r ? (double)(g - b) / span : max == g ? 2 + (double)(b - r) / span : 4 + (double)(r - g) / span;   // in sixths of the wheel
            h = (h + degrees / 60 + 6) % 6;
            return (argb & unchecked((int)0xFF000000)) | (Part(5 + h, max, span) << 16) | (Part(3 + h, max, span) << 8) | Part(1 + h, max, span);
        }

        static int Part(double at, int max, int span)
        {
            double k = at % 6;
            return max - (int)Math.Round(span * Math.Max(0, Math.Min(1, Math.Min(k, 4 - k))));
        }
    }
}
