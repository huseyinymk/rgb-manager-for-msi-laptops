// RGB Manager for MSI Laptops - lighting for the keyboards, light bars and lid logos of MSI laptops
// Copyright (C) 2026 Hüseyin Yamakoğlu <huseyin@yamakoglu.com>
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
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.Packages.SteelSeries
{
    /// <summary>
    /// A SteelSeries bar controller (ALC, VID 1038, interface 0; SsProtocol.AlcLights has the product ids and their lights).
    /// The reference machine's, PID 1151: 53 LEDs, index 0 = the lid logo, 1..52 = the light bar. Not every model has one; it
    /// can also enumerate seconds after the keyboard. Frames: one 0x0C report whose byte 3 is the record count, records (index, R, G, B) in index order - the shape verified
    /// on the device (every record lights its own LED, a count above 53 lights nothing, a commit wipes
    /// the frame). Memory: a record for each light (53 in two packets, 30 + 23), programs in 18 slots shared by its zones.
    /// </summary>
    public sealed class AlcDevice : SteelSeriesDevice
    {
        readonly byte[] _buf = new byte[SsProtocol.FeatureLength];
        int[] _orderOf;        // the LedIds array _order was made from
        int[] _order;          // frame positions in LED index order
        byte[] _ids, _rgb;
        readonly string _key;
        readonly int _lights;

        /// <summary>
        /// The memory settle time, 0.8 s - twice the keyboard's 0.4 (KlcDevice, DeviceTiming's default) - is the value the app has always
        /// gave the bar + logo (SettleAlc = 0.8), a choice carried over: no measurement of the controller asks for it.
        /// A driver copied from this one may take the engine's 0.4.
        /// </summary>
        public AlcDevice(ISteelSeriesHub hub, SteelSeriesGroup group, string key, int lights) : base(hub, group, PhysicalDevice.Alc, 0.8, SsProtocol.RowPlaces(lights))
        {
            _key = key;
            _lights = lights;
            Timing.MaxFrameLeds = lights;   // a frame with more records lights none
        }

        public override string Key { get { return _key; } }
        public override string Name { get { return SteelSeriesShared.AlcName; } }

        public override LightCaps Caps
        {
            get { return LightCaps.Stream | LightCaps.PersistentTable | LightCaps.DevicePrograms | LightCaps.StandbyPrograms | LightCaps.RawReports; }
        }

        public override bool SendFrame(DeviceFrame frame)
        {
            if (frame == null) return false;
            if (!ReferenceEquals(_orderOf, frame.LedIds))
            {
                // the engine hands the zones in the device's order (bar, logo); the controller takes the records by index
                int[] ids = frame.LedIds;
                int n = 0;
                var order = new int[frame.Count];
                for (int i = 0; i < order.Length; i++) if (ids[i] >= 0 && ids[i] < _lights) order[n++] = i;   // (a tool's picture may name more lights than this controller has)
                Array.Resize(ref order, n);
                Array.Sort(order, delegate(int a, int b) { int c = ids[a].CompareTo(ids[b]); return c != 0 ? c : a.CompareTo(b); });
                _order = order; _orderOf = frame.LedIds;
                _ids = new byte[n]; _rgb = new byte[n * 3];
                for (int j = 0; j < n; j++) _ids[j] = (byte)ids[order[j]];
            }
            int count = _ids.Length;
            byte[] src = frame.Rgb;
            for (int j = 0; j < count; j++)
            {
                int o = _order[j] * 3, p = j * 3;
                _rgb[p] = src[o]; _rgb[p + 1] = src[o + 1]; _rgb[p + 2] = src[o + 2];
            }
            SsProtocol.FillAlcFrame(_buf, _ids, _rgb, count);
            return Hub.SendAlcFrame(_buf);
        }

        protected override HardwareState CompileTable(StillDescription still) { return SteelSeriesCompiler.CompileAlc(still, _lights); }
    }
}
