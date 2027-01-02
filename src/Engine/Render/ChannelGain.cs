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

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// Per-channel output gain of one zone (color correction / white balance): the device gets color × gain,
    /// the on-screen preview keeps the intended color. AppSettings.GainMin (0)..1 per channel; One = no correction.
    /// Every factor a color meets on its way to a device - this gain, the zone's brightness, a
    /// layer's opacity over black - is applied one way, the frames' way: the factor in 256ths (Q), the value times it,
    /// rounded down (Scale), one factor after the other. The colors for a device's memory (StillBuilder) went through
    /// Math.Round - some twice, the programs' with the factors multiplied first - and the same color reached a device one
    /// step apart streamed and from its memory (at a gain of 0.25, 255 was 63 in the frames and 64 in the table).
    /// </summary>
    public struct ChannelGain
    {
        public double R, G, B;

        public ChannelGain(double r, double g, double b) { R = Clamp(r); G = Clamp(g); B = Clamp(b); }

        public static readonly ChannelGain One = new ChannelGain(1, 1, 1);

        public bool IsOne { get { return R >= 0.9995 && G >= 0.9995 && B >= 0.9995; } }

        public bool SameAs(ChannelGain o) { return Math.Abs(R - o.R) < 1e-6 && Math.Abs(G - o.G) < 1e-6 && Math.Abs(B - o.B) < 1e-6; }

        static double Clamp(double v) { return double.IsNaN(v) ? 1 : (v < AppSettings.GainMin ? AppSettings.GainMin : (v > 1 ? 1 : v)); }

        /// <summary>The gain of channel 0 / 1 / 2 (R / G / B) in 256ths (Q).</summary>
        public int QOf(int channel) { return Q(channel == 0 ? R : (channel == 1 ? G : B)); }

        /// <summary>A factor 0..1 in 256ths, as a color on its way to a device is scaled by it (256 = 1, 0 for NaN).</summary>
        public static int Q(double k)
        {
            if (double.IsNaN(k) || k <= 0) return 0;
            if (k >= 1) return 256;
            return (int)Math.Round(k * 256.0);
        }

        /// <summary>A value scaled by a factor in 256ths (Q): v × q / 256 rounded down, within 0..255.</summary>
        public static byte Scale(int v, int q)
        {
            int r = (v * q) >> 8;
            return (byte)(r < 0 ? 0 : (r > 255 ? 255 : r));
        }
    }
}
