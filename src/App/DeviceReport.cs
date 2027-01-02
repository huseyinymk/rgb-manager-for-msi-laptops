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
using System.Globalization;
using System.Text;
using RgbManagerForMsiLaptops.Core;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>What the user saw when the welcome lit a part of the laptop: all of it, then one place of it - "yes", "no", or "skipped" (not asked).</summary>
    public sealed class PartAnswer
    {
        public string Zone = "", Whole = Skipped, Place = Skipped;
        public const string Yes = "yes", No = "no", Skipped = "skipped";
    }

    /// <summary>
    /// The device report: what the project needs to support a laptop, shown to its user, who can open a request on GitHub with it
    /// (WelcomePage, "rmfml report laptop"). The app itself sends nothing. It holds the laptop's model as its firmware names
    /// it, the ids of its controllers, the keyboard chosen, what lit up and the lights the user mapped - and nothing else: no path
    /// (a Windows device path can carry a serial number), no serial number, no user or computer name, no setting, and nothing the
    /// user typed (a package of their own and its zones go by what they are, not by the names they were given). Everybody can read
    /// a request: that is why. Pure; any thread.
    /// </summary>
    public static class DeviceReport
    {
        /// <summary>The report's own format, for whoever reads one.</summary>
        const int Format = 1;
        /// <summary>Where a request for a laptop is written: the project's form for it (.github/ISSUE_TEMPLATE/laptop-support.yml).</summary>
        public const string Form = Updates.SourcePage + "/issues/new?template=laptop-support.yml";
        /// <summary>The form (Link.Report) with the laptop's name in it already. The report is pasted there: an address takes only so much text.</summary>
        public static string FormFor(string form, string product)
        {
            string name = Uri.EscapeDataString(product ?? "");
            return form + (form.Contains('?') ? "&" : "?") + "title=" + Uri.EscapeDataString("[Laptop] ") + name + "&laptop=" + name;
        }
        /// <summary>A package the user made or imported: its own id is a text they typed.</summary>
        const string OwnPackage = "own-package";
        const int MaxControllers = 32, MaxZones = 8, MaxLights = 600, MaxText = 80;

        /// <summary>
        /// The report's text. suggested and picked: the keyboard packages of the page
        /// (null: none); mapped: the package the user made in the welcome with the LED mapping tool, or null.
        /// </summary>
        public static string Build(MachineIdentity machine, IList<HidInfo> hids, PackageStore packages, IList<PackageChoice> choices,
                                   Package suggested, Package picked, IList<PartAnswer> answers, Package mapped)
        {
            var r = new Dictionary<string, object>();
            r["format"] = Format;
            r["app"] = Installer.Version;
            r["os"] = !OperatingSystem.IsWindows() ? "Linux" : Environment.OSVersion.Version.Build >= 22000 ? "Windows 11" : "Windows 10";
            var m = new Dictionary<string, object>();
            m["manufacturer"] = Plain(machine.Manufacturer); m["product"] = Plain(machine.Product); m["board"] = Plain(machine.Board);
            m["family"] = Plain(machine.Family); m["sku"] = Plain(machine.Sku);
            r["machine"] = m;
            r["controllers"] = Controllers(hids, packages, choices);
            var kb = new Dictionary<string, object>();
            kb["suggested"] = IdOf(suggested); kb["picked"] = IdOf(picked);
            r["keyboard"] = kb;
            var verified = new List<object>();
            foreach (PartAnswer a in answers)
            {
                var v = new Dictionary<string, object>();
                v["zone"] = a.Zone; v["whole"] = a.Whole; v["place"] = a.Place;
                verified.Add(v);
            }
            r["verified"] = verified;
            r["mapping"] = Mapping(mapped);
            return PackageJson.Write(r);
        }

        /// <summary>
        /// The controllers: every interface a driver of the app takes, then every other one whose maker a driver knows or that is of a
        /// maker's own making (usage page 0xFF00 and up): the light the app does not know is one of them, also beside lights it
        /// knows. A headset may be another; the two look alike from here.
        /// </summary>
        static List<object> Controllers(IList<HidInfo> hids, PackageStore packages, IList<PackageChoice> choices)
        {
            var list = new List<object>();
            var unknown = new List<object>();
            List<FoundController> found = DeviceManager.FindControllers(hids, packages, null, null);
            var makers = new HashSet<int>();
            foreach (Package driver in packages.OfType(PackageTypes.LightDriver)) foreach (DriverMatch m in Recognition.MatchesOf(driver)) makers.Add(m.Vid);
            foreach (HidInfo h in hids)
            {
                if (h.Vid < 0 || h.Pid < 0) continue;
                List<FoundController> takers = found.FindAll(c => ReferenceEquals(c.Hid, h));
                if (takers.Count == 0 && !makers.Contains(h.Vid) && h.UsagePage < 0xFF00) continue;
                foreach (FoundController c in takers)
                {
                    Package chosen = null;
                    foreach (PackageChoice ch in choices) if (ch.Controller != null && ch.Controller.Key == c.Key) chosen = ch.Unused ? null : ch.Package;
                    list.Add(Interface(h, c.DriverId, chosen));
                }
                if (takers.Count == 0) unknown.Add(Interface(h, null, null));
            }
            list.AddRange(unknown);   // (after the ones a driver takes: those are never the ones left out)
            if (list.Count > MaxControllers) list.RemoveRange(MaxControllers, list.Count - MaxControllers);
            return list;
        }

        static Dictionary<string, object> Interface(HidInfo h, string driver, Package package)
        {
            var d = new Dictionary<string, object>();
            d["vid"] = Hex4(h.Vid); d["pid"] = Hex4(h.Pid);
            d["interface"] = h.Interface >= 0 ? (object)h.Interface : null;
            d["usagePage"] = Hex4(h.UsagePage); d["usage"] = Hex4(h.Usage);
            d["featureReport"] = Math.Max(0, h.FeatureLength); d["outputReport"] = Math.Max(0, h.OutputLength); d["inputReport"] = Math.Max(0, h.InputLength);
            d["release"] = Hex4(h.Version);
            d["driver"] = driver;
            d["package"] = IdOf(package);
            d["packageVersion"] = package != null ? package.Version : null;
            return d;
        }

        /// <summary>The lights of the zones the user mapped, in their order: each one's number in the controller and, on a keyboard, its key's USB code.</summary>
        static List<object> Mapping(Package mapped)
        {
            var zones = new List<object>();
            if (mapped == null) return zones;
            foreach (MapZone z in LedMap.FromPackage(mapped).Zones)
            {
                var lights = new List<object>();
                foreach (MapSlot s in z.Slots)
                {
                    if (!s.HasLed) continue;
                    var l = new Dictionary<string, object>();
                    l["led"] = s.Led;
                    l["key"] = z.Type == ZoneType.Keyboard && s.Usage > 0 ? s.Usage.ToString("X2", CultureInfo.InvariantCulture) : null;
                    lights.Add(l);
                }
                if (lights.Count == 0 || lights.Count > MaxLights || zones.Count == MaxZones) continue;
                var d = new Dictionary<string, object>();
                d["zone"] = ZoneName(mapped, z.Id, z.Type); d["type"] = TypeName(z.Type); d["lights"] = lights;
                zones.Add(d);
            }
            return zones;
        }

        /// <summary>A zone as the report names it: by its id ("keyboard", "keyboard-2"), and a zone of the user's own package that has no standard id by its kind.</summary>
        public static string ZoneName(Package package, string id, ZoneType type)
        {
            bool ours = package == null || package.Source == PackageSource.Embedded || Array.IndexOf(ZoneIds.Standard, ZoneIds.PackageZoneId(id)) >= 0;
            return ours ? id.Replace('#', '-') : TypeName(type);
        }

        static string TypeName(ZoneType type) { return type.ToString().ToLowerInvariant(); }

        static string IdOf(Package p) { return p == null ? null : p.Source == PackageSource.Embedded ? p.Id : OwnPackage; }

        static string Hex4(int v) { return Math.Max(0, v).ToString("X4", CultureInfo.InvariantCulture); }

        /// <summary>A name of the firmware's in plain characters, "*" for any other, and no longer than MaxText.</summary>
        static string Plain(string text)
        {
            var sb = new StringBuilder();
            foreach (char c in text ?? "")
                if (sb.Length < MaxText) sb.Append(char.IsAsciiLetterOrDigit(c) || " .,_+()/&'*#:-".Contains(c) ? c : '*');
            return sb.ToString();
        }
    }
}
