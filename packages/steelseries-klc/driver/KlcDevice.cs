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
    /// The SteelSeries per-key keyboard controller (KLC, VID 1038, interface 0; its product ids: SsProtocol.IsKlc). Frames: one 0x0C report
    /// with room for 130 (id, R, G, B) records, of which the controller reads up to 110 (SsProtocol's notes). Memory: four fixed region packets with the 113 table
    /// ids, one more for the lights no region has (SsProtocol.KeyboardTable), programs in 18 slots, key reaction (record mode 8). The display turning off blanks it about a second later
    /// on the GE68 (Modern Standby); a commit lights it again.
    /// </summary>
    public sealed class KlcDevice : SteelSeriesDevice, ILightKey
    {
        readonly byte[] _buf = SsProtocol.NewFrameBuffer();
        int[] _idsOf;          // the LedIds array _ids was made from (the engine keeps one per device)
        byte[] _ids;

        readonly string _key;
        readonly bool _withBar;

        /// <summary>key: the controller's device key, which has the product id it was found under. withBar: it drives the light bar and the lid's logo too (SsProtocol.KeyboardWithBar).</summary>
        public KlcDevice(ISteelSeriesHub hub, SteelSeriesGroup group, string key, bool withBar) : base(hub, group, PhysicalDevice.Klc, 0.4, SsProtocol.KeyPlaces)
        {
            _key = key;
            _withBar = withBar;
            Timing.BlankedWithDisplay = true;
            // the screen-off writes wait until the platform's cut is over: it blanks the keyboard about 1 s
            // after the display goes off (Modern Standby; the app has sent nothing then), and one commit after it lights
            // the keyboard again - measured (a probe: dark at ~1 s, re-sent at 3 s, lit until the
            // wake). 1.5 s: the cut plus a margin. The engine's own constant until then (AppContext).
            Timing.BlankedHoldSeconds = 1.5;
            Timing.MaxFrameLeds = SsProtocol.MaxFrameRecords;
        }

        public override string Key { get { return _key; } }
        public override string Name { get { return SteelSeriesShared.KlcName; } }

        public override LightCaps Caps
        {
            get { return LightCaps.Stream | LightCaps.PersistentTable | LightCaps.DevicePrograms | LightCaps.Reactive | LightCaps.StandbyPrograms | LightCaps.RawReports; }
        }

        /// <summary>
        /// Present from the start, before its interface has been seen: the app opens it for a keyboard controller that
        /// recognition found or that this machine has shown before, and at a boot the app runs seconds before the
        /// controller enumerates. Until it connects its frames fail and its state waits in the writer, which writes it
        /// the moment the controller is there. The bar + logo controller is present only once seen (the
        /// hub's IsPresent: some models have none).
        /// </summary>
        public override bool IsPresent { get { return true; } }

        /// <summary>
        /// The option "lightKey" of the keyboard's device package: true where the keyboard is known to tell its light
        /// key (the reference machine's Fn with F8), so that the key can be the app's (SteelSeriesHub.TakeLightKey).
        /// </summary>
        public bool HasLightKey { get; set; }

        public void TakeLightKey(Action<LightKeyPress> pressed) { if (HasLightKey) Hub.TakeLightKey(pressed); }

        public override bool SendFrame(DeviceFrame frame)
        {
            if (frame == null) return false;
            if (!ReferenceEquals(_idsOf, frame.LedIds))
            {
                var ids = new byte[frame.Count];
                for (int i = 0; i < ids.Length; i++) ids[i] = (byte)frame.LedIds[i];
                _ids = ids; _idsOf = frame.LedIds;
            }
            // the records in the engine's order (the keyboard layout's); ids must be unique - the firmware keeps the first of a duplicate
            SsProtocol.FillFrame(_buf, _ids, frame.Rgb, frame.Count);
            return Hub.SendFrame(_buf);
        }

        protected override HardwareState CompileTable(StillDescription still)
        {
            return SteelSeriesCompiler.CompileKeyboard(still, _withBar);
        }
    }
}
