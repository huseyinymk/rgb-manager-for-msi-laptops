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
using RgbManagerForMsiLaptops.Core;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>A part of the laptop the welcome lights to ask about it: a zone, and its controller's package.</summary>
    public sealed class WelcomePart
    {
        public PackageChoice Choice;
        public ZoneInfo Zone;
        /// <summary>Every light of it, and the few that show whether the package has them in their places - null where there is nothing to tell: one light alone, or a controller that takes no frames.</summary>
        public List<int> All, Place;
        /// <summary>Its controller takes no frames: the color has to be written into its memory, which the user is asked for.</summary>
        public bool InMemory;
        /// <summary>Its lights have one color of their own, R G B (DevicePackages.FixedColor), else null: it is lit, then made dark (Place is empty), and there is no memory to ask for.</summary>
        public int[] OwnColor;

        public string AskLit(string name) { return OwnColor != null ? L.F("{0}: is it lit now?", name) : L.F("{0}: is all of it green now?", name); }
        public string AskPlace(string name) { return OwnColor != null ? L.F("{0}: is it dark now?", name) : L.F("{0}: is only {1} green now?", name, WelcomeRules.PlaceName(this)); }
    }

    /// <summary>What the welcome (WelcomePage) decides without a window: the keyboard it suggests, what it lights, and whether it shows the report. Any thread.</summary>
    public static class WelcomeRules
    {
        /// <summary>The controller the keyboard is asked for: the first that has a keyboard among its packages, else one no package describes; null: the app knows none.</summary>
        public static PackageChoice KeyboardOf(IList<PackageChoice> choices)
        {
            foreach (PackageChoice ch in choices) if (ch.Controller != null && ch.Candidates.Exists(HardwareText.HasKeyboard)) return ch;
            foreach (PackageChoice ch in choices) if (ch.Controller != null && ch.Candidates.Count == 0) return ch;
            return null;
        }

        /// <summary>The package that names this laptop, or null: none does, or two do equally well. The packages are in the gallery's order, the best fit first.</summary>
        public static Package Suggested(IList<Package> packages, MachineIdentity machine)
        {
            int best = packages.Count > 0 ? Recognition.Score(packages[0], machine) : 0;
            return best > 0 && (packages.Count == 1 || Recognition.Score(packages[1], machine) < best) ? packages[0] : null;
        }

        /// <summary>Every keyboard there is, the ones that name this laptop first: what a laptop whose controller the app does not know chooses from. The ones that are drawn and not mapped yet are there too.</summary>
        public static List<Package> Keyboards(PackageStore store, MachineIdentity machine)
        {
            var list = new List<Package>();
            for (int score = Recognition.ScoreBoard; score >= 0; score--)
                foreach (Package p in store.OfType(PackageTypes.Device))
                    if (HardwareText.HasKeyboard(p) && Recognition.Score(p, machine) == score) list.Add(p);
            return list;
        }

        /// <summary>The heading over the list of lights: "found" only where there is one.</summary>
        public static string FoundTitle(int lights) { return lights > 0 ? L.T("Lighting hardware found") : L.T("No lighting hardware found"); }

        /// <summary>...and what stands there where there is none.</summary>
        public static List<string> NoneFound()
        {
            var lines = new List<string> { L.T("Say which keyboard you have and ask for support on GitHub: your laptop can be supported in a later version.") };
            if (OperatingSystem.IsLinux()) lines.Add(L.T("Lights that are there and not found may be the administrator's alone: rmfml udev"));
            return lines;
        }

        /// <summary>The controllers the app found, a line for each: what it lights, and whether it answers. fresh: one came after the start, its zones come with a restart.</summary>
        public static List<string> FoundLines(RgbAppContext app, out bool fresh)
        {
            var lines = new List<string>();
            foreach (PackageChoice ch in app.ControllersInZoneOrder())
            {
                var zones = new List<string>();
                foreach (ZoneInfo z in app.ZonesOfDevice(ch.Controller.Key)) zones.Add(ZoneText.Label(z));
                ILightingDevice device = app.DeviceOfKey(ch.Controller.Key);
                lines.Add((zones.Count > 0 ? HardwareText.Join(zones) : HardwareText.DriverName(ch))
                          + (device != null && RgbAppContext.StatusOf(device) != DeviceStatus.Connected ? " - " + Silence(device) : ""));
            }
            var late = new List<string>();
            foreach (FoundController f in app.NewControllers()) { string n = f.Driver.DisplayName(L.Code); if (!late.Contains(n)) late.Add(n); }
            fresh = late.Count > 0;
            if (fresh) lines.Add(HardwareText.Join(late) + " - " + L.T("after a restart"));
            return lines;
        }

        /// <summary>Why a controller says nothing: it needs more rights than the app has, or it is not ready.</summary>
        public static string Silence(ILightingDevice device) { return RgbAppContext.RightsOf(device).Length > 0 ? L.T("Needs administrator rights") : L.T("does not answer yet"); }

        /// <summary>The lights a package describes, in words: "Matrix bar and Lid logo".</summary>
        public static string LightsOf(Package p)
        {
            var names = new List<string>();
            foreach (object o in PackageJson.GetArray(p.Manifest, "zones"))
            {
                string error;
                ZoneInfo z = DevicePackages.Zone(p, PackageJson.GetString((Dictionary<string, object>)o, "id"), null, out error);
                if (z != null) names.Add(ZoneText.Label(z));
            }
            return HardwareText.Join(names);
        }

        /// <summary>The layouts to choose what is printed on the keys from; the last one is the system's own.</summary>
        public static List<string> Prints() { return new List<string>(KeyLayouts.Ids) { KeyLayouts.Windows }; }
        public static string PrintName(string id)
        {
            return id != KeyLayouts.Windows ? SettingsPage.LayoutName(id) : OperatingSystem.IsWindows() ? L.T("Windows' keyboard layout") : L.T("The desktop's keyboard layout");
        }

        /// <summary>
        /// The one that stands there first: at a first start the layout the system types in - a picture made from an
        /// American keyboard's was shown in American letters to everybody -, later the one set.
        /// </summary>
        public static string PrintFirst(RgbAppContext app, ZoneInfo keyboard)
        {
            string print = keyboard.Layout != null ? keyboard.Layout.Print : "", now = KeyLabels.Effective(app.Settings.KeyLegends);
            return !app.Settings.SetupDone ? KeyLayouts.OfSystem(KeyLabels.CurrentLayout()) ?? KeyLayouts.Windows : now != KeyLayouts.Print ? now : KeyLayouts.IsKnown(print) ? print : KeyLayouts.Windows;
        }

        /// <summary>Of these controllers one whose chosen package is not the one in use: it takes a restart. mapped: the package the user made in this setup. null: none.</summary>
        public static PackageChoice Waiting(RgbAppContext app, List<PackageChoice> asked, string mapped)
        {
            return asked.Find(delegate(PackageChoice ch)
            {
                string id;
                return ch != null && !app.IsUnused(ch.Controller.Key) && app.Settings.DeviceChoices.TryGetValue(ch.Controller.Key, out id) && (ch.Package == null || ch.Package.Id != id) && (mapped == id || ch.Candidates.Exists(p => p.Id == id));
            });
        }

        /// <summary>
        /// The next start goes on at the check of the lights; mapping: the controller the mapping tool is opened for. inWindow: the
        /// window does; else the terminal that asked (both did, and lit the lights against each other).
        /// </summary>
        public static void NoteRestart(RgbAppContext app, Package suggested, Package picked, string mapping, bool inWindow)
        {
            AppSettings s = app.Settings;
            s.WelcomeGoesOn = inWindow; s.WelcomeMapped = mapping;
            s.WelcomeSuggested = suggested != null ? suggested.Id : ""; s.WelcomePicked = picked != null ? picked.Id : "";
            app.Store.SaveSettings();
        }

        public static void ForgetRestart(RgbAppContext app)
        {
            AppSettings s = app.Settings;
            s.WelcomeGoesOn = false; s.WelcomeSuggested = s.WelcomePicked = s.WelcomeMapped = "";
            app.Store.SaveSettings();
        }

        /// <summary>The report after a setup: with the keyboards of it and what its check found. mapped: the package made in it, or null.</summary>
        public static string Report(RgbAppContext app, Package suggested, Package picked, IList<PartAnswer> answers, Package mapped)
        {
            return DeviceReport.Build(app.Machine, app.StartHids, app.Packages, app.ControllersInZoneOrder(), suggested, picked, answers, mapped);
        }

        /// <summary>...and without one: the keyboard is the one in use.</summary>
        public static string Report(RgbAppContext app)
        {
            PackageChoice keyboard = KeyboardOf(app.ControllersInZoneOrder());
            List<Package> all = keyboard != null ? keyboard.Candidates : Keyboards(app.Packages, app.Machine);
            return Report(app, Suggested(all, app.Machine), keyboard != null ? keyboard.Package : null, new List<PartAnswer>(), null);
        }

        /// <summary>The lights of this laptop the user does not use, a line for each controller or zone: "Matrix bar and Lid logo".</summary>
        public static List<string> Unused(RgbAppContext app)
        {
            var lines = new List<string>();
            foreach (PackageChoice ch in app.ControllersInZoneOrder())
            {
                if (ch.Controller == null) continue;
                Package p = ch.Package ?? (ch.Candidates.Count > 0 ? ch.Candidates[0] : null);
                if (app.IsUnused(ch.Controller.Key)) { lines.Add(p != null ? LightsOf(p) : HardwareText.DriverName(ch)); continue; }
                if (p == null) continue;
                foreach (object o in PackageJson.GetArray(p.Manifest, "zones"))
                {
                    string error, id = PackageJson.GetString((Dictionary<string, object>)o, "id");
                    ZoneInfo z = app.IsUnused(ch.Controller.Key, id) ? DevicePackages.Zone(p, id, null, out error) : null;
                    if (z != null) lines.Add(ZoneText.Label(z));
                }
            }
            return lines;
        }

        /// <summary>A controller of lights the user uses answers.</summary>
        public static bool HasLights(RgbAppContext app)
        {
            foreach (PackageChoice ch in app.ControllersInZoneOrder())
            {
                ILightingDevice d = ch.Controller != null ? app.DeviceOfKey(ch.Controller.Key) : null;
                if (d != null && RgbAppContext.StatusOf(d) == DeviceStatus.Connected && app.ZonesOfDevice(ch.Controller.Key).Exists(z => !app.IsUnused(ch.Controller.Key, z.Id))) return true;
            }
            return false;
        }

        /// <summary>What Place lights of a part, in words: the end of a strip it begins at, or a light by its name.</summary>
        public static string PlaceName(WelcomePart p)
        {
            return p.Zone.Type != ZoneType.Strip ? HardwareText.Lights(p.Zone, p.Place) : Upright(p.Zone) ? L.T("its upper end") : L.T("its left end");
        }
        /// <summary>The lights of a strip stand one below the other (a touch pad's).</summary>
        static bool Upright(ZoneInfo z) { float x = z.Leds[0].X; return z.Leds.Length > 1 && Array.TrueForAll(z.Leds, l => Math.Abs(l.X - x) < 0.01f); }

        /// <summary>The parts to light, one for each zone, in the order the pages have them.</summary>
        public static List<WelcomePart> Parts(RgbAppContext app)
        {
            var parts = new List<WelcomePart>();
            foreach (PackageChoice ch in app.ControllersInZoneOrder())
            {
                ILightingDevice device = ch.Controller != null ? app.DeviceOfKey(ch.Controller.Key) : null;
                if (device == null) continue;
                foreach (ZoneInfo z in app.ZonesOfDevice(ch.Controller.Key)) if (!app.IsUnused(ch.Controller.Key, z.Id)) parts.Add(PartOf(ch, z, (RgbAppContext.CapsOf(device) & LightCaps.Stream) == 0));
            }
            return parts;
        }

        static WelcomePart PartOf(PackageChoice ch, ZoneInfo z, bool inMemory)
        {
            var part = new WelcomePart { Choice = ch, Zone = z, InMemory = inMemory, All = new List<int>(), OwnColor = DevicePackages.FixedColor(z) };
            foreach (LedPoint l in z.Leds) if (!part.All.Contains(l.Id)) part.All.Add(l.Id);
            if (part.OwnColor != null) { part.Place = new List<int>(); return part; }
            if (inMemory || part.All.Count < 2) return part;
            part.Place = new List<int>();
            if (z.Type == ZoneType.Strip)
            {
                // the first tenth of a strip, from the left or (a touch pad's was lit as a whole) from above: one light of fifty is easy to miss
                Func<LedPoint, float> at = Upright(z) ? l => l.PY : l => l.X;
                double first = double.MaxValue, last = double.MinValue;
                foreach (LedPoint l in z.Leds) { first = Math.Min(first, at(l)); last = Math.Max(last, at(l)); }
                foreach (LedPoint l in z.Leds) if (at(l) <= first + (last - first) * 0.1) part.Place.Add(l.Id);
            }
            else part.Place.Add(PackageCheck.CheckLeds(ch.Package, new[] { z })[z.Id][0]);   // the first light the package itself names for its check
            return part;
        }

        /// <summary>The project learns something from this laptop: its controller has no driver or was never tried, the keyboard is not the one suggested (or there is none), its lights were mapped, something did not light up as it should, or there are lights that are not the ones the app has for them.</summary>
        public static bool WorthReporting(IList<PackageChoice> choices, Package suggested, Package picked, bool mapped, IList<PartAnswer> answers)
        {
            if (mapped || picked == null || suggested == null || picked.Id != suggested.Id) return true;
            foreach (PartAnswer a in answers) if (a.Whole == PartAnswer.No || a.Place == PartAnswer.No) return true;
            foreach (PackageChoice ch in choices)
                if (ch.Unused || ch.Controller != null && !Recognition.MatchesOf(ch.Controller.Driver).Exists(m => m.Tested && m.Matches(ch.Controller.Hid))) return true;
            return choices.Count == 0;
        }
    }
}
