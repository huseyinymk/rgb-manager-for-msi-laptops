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

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// What the driver test bench makes of the hand-over times of a run of pictures (RenderLoop.TakeDeviceFrameTimes: ms per
    /// picture the device took, -1 for one it did not): how many went out, how many failed, and the median, the 95th
    /// percentile and the longest of the ones it took. The frame rate test passes (docs/guides/light-drivers.md, section 8)
    /// with no failure, a median below 5 ms and a 95th percentile below 16 ms (one frame at 60 fps). Pure.
    /// </summary>
    public sealed class FrameStats
    {
        public int Sent, Failed;
        public double Median, P95, Max;

        public const double MedianLimitMs = 5, P95LimitMs = 16;

        /// <summary>Made by Of only.</summary>
        FrameStats() { }

        public static FrameStats Of(IList<double> times)
        {
            var s = new FrameStats();
            var ok = new List<double>();
            if (times != null)
                foreach (double t in times)
                {
                    s.Sent++;
                    if (t < 0) s.Failed++;
                    else ok.Add(t);
                }
            if (ok.Count > 0)
            {
                ok.Sort();
                s.Median = Percentile(ok, 0.5);
                s.P95 = Percentile(ok, 0.95);
                s.Max = ok[ok.Count - 1];
            }
            return s;
        }

        /// <summary>The value below which the part p (0..1) of the sorted values lies (nearest rank).</summary>
        static double Percentile(List<double> sorted, double p)
        {
            int rank = (int)Math.Ceiling(p * sorted.Count);
            return sorted[Math.Max(0, Math.Min(sorted.Count - 1, rank - 1))];
        }

        /// <summary>The frame rate test's rule: pictures went out, none failed, the hand-over quick enough.</summary>
        public bool Passes { get { return Sent > 0 && Failed == 0 && Median < MedianLimitMs && P95 < P95LimitMs; } }
    }
}
