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
    /// A zone's brightness, put on a color - a frame's, a still picture's, a program's. Simply multiplied, the dark end
    /// of the brightness was no light at all: a controller squares what it gets and drops the rest, and a light driver has a least
    /// step, so a color below some level lights nothing. The reference machine's keyboard and lid logo went out at 2% and its bar at 8%
    /// (the keyboard controller's program gives level × level / 20, rounded down). Where a zone's
    /// device package names that level ("dimmest", DevicePackages.Dimmest) the brightness runs from it to the full color,
    /// evenly in light - the square of the level, which is what the LEDs give off -, so that half the brightness looks as it did
    /// and one percent is the faintest the lights can do. What its LEDs do not show at full brightness either is not raised: a
    /// fade goes dark where it did. The colors keep their hue: all three channels are scaled alike, by the largest of the three
    /// as it reaches the LED (the color correction is in it).
    /// </summary>
    public sealed class Dimmer
    {
        readonly int _q;              // the brightness in 256ths: the whole of it where the package names no level
        readonly byte[] _shown;       // what a color's largest channel becomes, by what it is at full brightness; null = multiplied by _q
        readonly int _qr, _qg, _qb;   // the color correction that reaches the LED, the controller's part of it too

        public readonly double Brightness;
        public readonly ChannelGain Correction;

        public Dimmer(double brightness, int dimmest, ChannelGain correction)
        {
            Brightness = brightness; Correction = correction;
            _q = ChannelGain.Q(brightness);
            _qr = correction.QOf(0); _qg = correction.QOf(1); _qb = correction.QOf(2);
            if (dimmest <= 1 || _q <= 0 || _q >= 256) return;
            int least = Math.Min(255, dimmest + (correction.IsOne ? 0 : 1));   // (a correction rounds down after this: one level of room)
            double part = _q / 256.0 * (_q / 256.0);
            _shown = new byte[256];
            for (int v = 0; v < 256; v++)
                _shown[v] = v < least ? ChannelGain.Scale(v, _q) : (byte)Math.Min(v, (int)Math.Ceiling(Math.Sqrt(least * least + (v * v - least * least) * part) - 1e-9));
        }

        /// <summary>One color at the brightness, its three channels in place.</summary>
        public void Apply(ref byte r, ref byte g, ref byte b)
        {
            if (_shown == null) { r = ChannelGain.Scale(r, _q); g = ChannelGain.Scale(g, _q); b = ChannelGain.Scale(b, _q); return; }
            int most = Math.Max(ChannelGain.Scale(r, _qr), Math.Max(ChannelGain.Scale(g, _qg), ChannelGain.Scale(b, _qb)));
            if (most == 0) { r = ChannelGain.Scale(r, _q); g = ChannelGain.Scale(g, _q); b = ChannelGain.Scale(b, _q); return; }
            int to = _shown[most], half = most >> 1;
            r = (byte)((r * to + half) / most); g = (byte)((g * to + half) / most); b = (byte)((b * to + half) / most);
        }

        /// <summary>A whole picture at the brightness (r, g, b of each LED); src may be dst.</summary>
        public void Apply(byte[] dst, byte[] src)
        {
            int n = dst.Length;
            if (_q >= 256) { if (!ReferenceEquals(src, dst)) Buffer.BlockCopy(src, 0, dst, 0, n); return; }
            if (_q <= 0) { Array.Clear(dst, 0, n); return; }
            if (_shown == null) { for (int i = 0; i < n; i++) dst[i] = ChannelGain.Scale(src[i], _q); return; }
            for (int i = 0; i + 2 < n; i += 3)
            {
                byte r = src[i], g = src[i + 1], b = src[i + 2];
                Apply(ref r, ref g, ref b);
                dst[i] = r; dst[i + 1] = g; dst[i + 2] = b;
            }
        }
    }
}
