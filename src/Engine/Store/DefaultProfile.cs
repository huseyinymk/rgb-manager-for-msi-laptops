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

using System.Collections.Generic;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// The one profile the app comes with: "Default", in every language. A fresh installation gets it as a file like any
    /// other (AppStore.FirstProfile), to change, rename or delete. Until then there were also 25 built-in
    /// profiles that could not be changed. Any thread.
    /// </summary>
    public static class DefaultProfile
    {
        public const string Name = "Default";

        /// <summary>
        /// Every zone one disco layer its device plays by itself - the keyboard's keys at very different phases, the
        /// bar in broad bands -, and for three seconds at the app's start the welcome sweep above it. All in Software
        /// mode, which draws both itself: played by the keyboard, the sweep had another pace than the bar's frames. A
        /// zone whose device takes no frames has no Software mode and is in Auto; one that only keeps colors (MSI's
        /// one-color keyboards) is white. Made after recognition: the wait and these two depend on the machine's zones.
        /// </summary>
        public static Profile Build()
        {
            var p = new Profile();
            p.Name = Name;
            p.SetZoneDesign(ZoneIds.Keyboard, Disco(1.5, "repeats", 12.5, "xy", true, KeyboardWaitsForBar() ? KeyboardStartupWait : 0));
            p.SetZoneDesign(ZoneIds.Bar, Disco(2.0, "repeats", 0.5, "x", true, 0));
            p.SetZoneDesign(ZoneIds.Logo, Disco(2.0, "repeats", 0.5, "x", false, 0));
            foreach (string id in ZoneIds.Standard)
            {
                if (OnlyKeepsColors(id)) p.SetZoneDesign(id, DeviceDesign.Single("static", new Dictionary<string, object> { { "color", "#ffffff" } }));
                List<ZoneInfo> shown = Shown(id);
                if (shown.Count == 0 || shown.Exists(z => ZoneInfo.CurrentTakesFrames(z.Id))) p.ZoneDesign(id).Mode = RenderMode.Software;
            }
            return p;
        }

        /// <summary>
        /// The profile a fresh installation had before this one, as its file says it: what AppStore.TakeOverStarter
        /// knows an unchanged one by.
        /// </summary>
        public static Profile Before()
        {
            var p = new Profile();
            p.SetZoneDesign(ZoneIds.Keyboard, Disco(1.5, "wavelength", 2.0, "xy", true, KeyboardWaitsForBar() ? KeyboardStartupWait : 0));
            p.SetZoneDesign(ZoneIds.Bar, Disco(2.0, "wavelength", 15.0, "x", true, 0));
            p.SetZoneDesign(ZoneIds.Logo, Disco(2.0, "wavelength", 15.0, "x", false, 0));
            foreach (string id in ZoneIds.Standard)
                if (OnlyKeepsColors(id)) p.SetZoneDesign(id, DeviceDesign.Single("static", new Dictionary<string, object> { { "color", "#ffffff" } }));
            p.ZoneDesign(ZoneIds.Keyboard).Mode = RenderMode.Hardware;
            return p;
        }

        static DeviceDesign Disco(double stepSeconds, string spacing, double value, string axis, bool sweeps, double sweepDelay)
        {
            DeviceDesign d = DeviceDesign.Single("hwDisco", new Dictionary<string, object> { { "stepSeconds", stepSeconds }, { spacing, value }, { "axis", axis } });
            if (!sweeps) return d;
            Layer start = Layer.NewTrigger(new TriggerCondition(TriggerKinds.Startup, "", 0));
            start.Run = TriggerRun.Seconds; start.RunValue = 3.0;
            var sweep = new Layer();
            sweep.EffectId = "welcomeSweep";
            sweep.Params = new Dictionary<string, object>();
            if (sweepDelay > 0) sweep.Params["delay"] = sweepDelay;
            start.Children.Add(sweep);
            d.Layers.Add(start);
            return d;
        }

        /// <summary>The machine's zones that show the design of a standard zone; none before recognition.</summary>
        static List<ZoneInfo> Shown(string standard)
        {
            List<ZoneInfo> zones = ZoneInfo.CurrentAll();
            return zones == null ? new List<ZoneInfo>() : zones.FindAll(z => ZoneIds.StandardFor(z.Type) == standard);
        }

        /// <summary>
        /// No zone that shows the design of a standard zone can play an animation: its device takes no frames and
        /// plays no programs. False before recognition and where no zone shows it.
        /// </summary>
        static bool OnlyKeepsColors(string standard)
        {
            List<ZoneInfo> shown = Shown(standard);
            return shown.Count > 0 && shown.TrueForAll(z => z.Limits == null && !ZoneInfo.CurrentTakesFrames(z.Id));
        }

        /// <summary>The keyboard's wait for the bar's sweep (KeyboardWaitsForBar), seconds: the bar's memory write until its program runs.</summary>
        const double KeyboardStartupWait = 0.45;

        /// <summary>
        /// Whether the keyboard's start-up sweep waits KeyboardStartupWait for the bar's, so that both bands leave together:
        /// only for a bar that plays in-device programs and takes no frames - a program runs once the memory write that
        /// carries it has been committed. A bar that takes frames streams the sweep, as the keyboard does.
        /// (the reference machine's keyboard left 0.45 s after its bar at every start.)
        /// </summary>
        static bool KeyboardWaitsForBar()
        {
            List<ZoneInfo> zones = ZoneInfo.CurrentAll();
            return zones != null && zones.Exists(z => ZoneIds.StandardFor(z.Type) == ZoneIds.Bar && z.Limits != null && !ZoneInfo.CurrentTakesFrames(z.Id));
        }
    }
}
