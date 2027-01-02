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

// The reference machine of the self-tests and the golden traces (compiled into loop-selftest, effect-selftest and
// golden-trace; never into the app). The app itself knows no machine: its zones come from recognition. The tools
// test the one machine whose behaviour the traces keep byte for byte - the laptop the SteelSeries drivers were
// written on (a Raider GE68 HX 14VIG, board MS-15M1): its keyboard (the built-in package steelseries-per-key-rgb-
// keyboard-1st-version) on the SteelSeries KLC, its light bar and lid logo (matrix-bar-logo-1st-version) on the ALC.
// At first this lived in the app as ZoneInfo.Ge68, KeyboardLayout.Ge68 and App.Ge68Lighting.
using System.Collections.Generic;
using RgbManagerForMsiLaptops.Core;
using RgbManagerForMsiLaptops.Engine;
using RgbManagerForMsiLaptops.Packages.SteelSeries;

static class ReferenceMachine
{
    public const string KeyboardPackage = "steelseries-per-key-rgb-keyboard-1st-version";
    public const string BarLogoPackage = "matrix-bar-logo-1st-version";

    /// <summary>The device keys of its two controllers, as recognition makes them from the drivers' match lists.</summary>
    public static readonly string KlcKey = DeviceKeys.Make("steelseries-klc", 0x1038, 0x1122, 0);
    public static readonly string AlcKey = DeviceKeys.Make("steelseries-alc", 0x1038, 0x1151, 0);

    /// <summary>Its board, product and family, as Windows gives them (the packages name it by these).</summary>
    public static MachineIdentity Identity { get { return MachineIdentity.Of("MS-15M1", "Raider GE68 HX 14VIG", "GE"); } }

    // each with the limits of the controller that drives it, as recognition makes them: a wave's preview and packet
    // are measured with its ruler (the zones had the bare program model's, and what was tested was no controller's wave)
    public static readonly ZoneInfo Keyboard = Driven(KeyboardPackage, ZoneIds.Keyboard, SsProtocol.KeyPlaces);
    public static readonly ZoneInfo Bar = Driven(BarLogoPackage, ZoneIds.Bar, SsProtocol.RowPlaces(SsProtocol.AlcReferenceLights));
    public static readonly ZoneInfo Logo = Driven(BarLogoPackage, ZoneIds.Logo, SsProtocol.RowPlaces(SsProtocol.AlcReferenceLights));

    static ZoneInfo Driven(string package, string id, WaveRuler ruler)
    {
        ZoneInfo z = ZoneInfo.OfPackage(package, id);
        return new ZoneInfo(z.Id, z.Type, z.Leds, z.Width, z.Height, z.Rows, z.Columns, SteelSeriesShared.Limits(ruler), z.Layout, z.Name, z.Package);
    }

    /// <summary>The ids of its three zones, in the order the checks and the traces walk them (keyboard, bar, logo).</summary>
    public static readonly string[] Ids = { ZoneIds.Keyboard, ZoneIds.Bar, ZoneIds.Logo };

    /// <summary>
    /// Its zone with this id (ZoneIds.Keyboard, .Bar or .Logo). The LED array is shared: CopyLeds for one of your own.
    /// By zone id, as the app names its zones: until then by the enum of the three standard zones,
    /// which went. Another id throws: a mistyped id must not quietly give the keyboard (the enum's fallback for a value
    /// it did not name).
    /// </summary>
    public static ZoneInfo Zone(string zoneId)
    {
        switch (zoneId)
        {
            case ZoneIds.Keyboard: return Keyboard;
            case ZoneIds.Bar: return Bar;
            case ZoneIds.Logo: return Logo;
            default: throw new System.ArgumentException("the reference machine has no zone '" + zoneId + "'", "zoneId");
        }
    }

    /// <summary>Its zone with this id and the given LEDs (a compositor keeps the array it is given).</summary>
    public static ZoneInfo Zone(string zoneId, LedPoint[] leds) { return Zone(zoneId).WithLeds(leds); }

    /// <summary>
    /// Its three zones and the devices that drive them over one hub (a fake one, or a trace link): the keyboard on the
    /// KLC, the bar and the logo on the ALC - bar first, its programs take the first slots. Wired by hand, not by
    /// recognition (the self-tests had it so before recognition came); the loop self-test checks that recognition gives
    /// these very zones.
    /// </summary>
    public static List<LightingZone> Zones(ISteelSeriesHub hub)
    {
        var group = new SteelSeriesGroup(hub);
        var klc = new KlcDevice(hub, group, KlcKey, false);
        var alc = new AlcDevice(hub, group, AlcKey, SsProtocol.AlcReferenceLights);
        var zones = new List<LightingZone>(3);
        zones.Add(new LightingZone(Keyboard, klc));
        zones.Add(new LightingZone(Bar, alc));
        zones.Add(new LightingZone(Logo, alc));
        return zones;
    }

    /// <summary>A still picture as the loop makes it (StillBuilder.Build), the whole color correction done here: the zone's lowest level counts.</summary>
    public static StillZone Still(Compositor c, double brightness, ChannelGain gain, bool allowApprox)
    {
        return StillBuilder.Build(c, new Dimmer(brightness, DevicePackages.Dimmest(c.Zone), gain), gain, allowApprox);
    }

    /// <summary>
    /// Makes its zones the machine's (ZoneInfo.SetCurrent), as the app does after recognition: the trigger engine
    /// counts its effects' passes on them, and the default profile is made for them.
    /// </summary>
    public static void MakeCurrent() { ZoneInfo.SetCurrent(new[] { Keyboard, Bar, Logo }); }
}
