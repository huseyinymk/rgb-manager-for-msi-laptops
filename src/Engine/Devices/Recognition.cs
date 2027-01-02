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

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>One entry of a light driver's "match" list (its package.json): the HID interface it can drive.</summary>
    public sealed class DriverMatch
    {
        public int Vid = -1, Pid = -1;
        public int Interface = -1;        // -1 = any
        public int FeatureReport = -1;    // required feature report length (with the report id byte), -1 = any
        public int OutputReport = -1;     // required output report length, -1 = any
        public bool Tested;               // somebody lit it with this app ("tested"): the welcome asks no report of one that works

        /// <summary>true when the interface is this one: ids, then - when the entry names them - the report lengths, which must be known.</summary>
        public bool Matches(HidInfo h)
        {
            if (h == null || h.Vid != Vid || h.Pid != Pid) return false;
            // a device with a single interface has no "mi_NN" in its path (HidInfo.Interface -1): it is interface 0, as
            // its device key says (DeviceKeys.Make gets Math.Max(0, …) too)
            if (Interface >= 0 && Math.Max(0, h.Interface) != Interface) return false;
            if (FeatureReport >= 0 || OutputReport >= 0)
            {
                // a driver that asks for report lengths is only matched when Windows told them (a device with the right
                // ids but other reports is a different device: a report it did not know once
                // silenced the reference machine's bar + logo controller)
                if (!h.CapsKnown) return false;
                if (FeatureReport >= 0 && h.FeatureLength != FeatureReport) return false;
                if (OutputReport >= 0 && h.OutputLength != OutputReport) return false;
            }
            return true;
        }

        /// <summary>"1234:5678 mi_00, feature 525, output 65" (the Developers tab's hardware information).</summary>
        public override string ToString()
        {
            var sb = new System.Text.StringBuilder();
            sb.Append(Vid.ToString("X4", System.Globalization.CultureInfo.InvariantCulture)).Append(':').Append(Pid.ToString("X4", System.Globalization.CultureInfo.InvariantCulture));
            sb.Append(Interface >= 0 ? " mi_" + Interface.ToString("00", System.Globalization.CultureInfo.InvariantCulture) : " any interface");
            if (FeatureReport >= 0) sb.Append(", feature ").Append(FeatureReport);
            if (OutputReport >= 0) sb.Append(", output ").Append(OutputReport);
            return sb.ToString();
        }
    }

    /// <summary>A lighting controller found on this machine: the light driver that can drive it and its HID interface.</summary>
    public sealed class FoundController
    {
        public Package Driver;
        public HidInfo Hid;
        /// <summary>DeviceKeys.Make(driver, vid, pid, interface): what the settings remember it by (never the path).</summary>
        public string Key = "";
        public string DriverId { get { return Driver != null ? Driver.Id : ""; } }

        /// <summary>
        /// What the device package chosen for it tells its driver ("driverOptions"): values only that driver
        /// understands, of this part and not of every controller of its kind. null without a package, and where it has none.
        /// Set before the driver's Open; a driver reads one with Option.
        /// </summary>
        public Dictionary<string, object> Options;

        /// <summary>An option of this controller: the one the settings keep for its driver (DriverHost.OptionsOf), else the device package's; null for none.</summary>
        public object Option(DriverHost host, string name)
        {
            object v;
            if (host != null && host.OptionsOf(DriverId).TryGetValue(name, out v) && v != null) return v;
            return PackageJson.Get(Options, name);
        }
    }

    /// <summary>Why a device package was chosen for a controller.</summary>
    public enum ChoiceReason
    {
        None = 0,         // no device package fits the controller's driver
        Remembered = 1,   // the user chose it on this machine before (AppSettings.DeviceChoices)
        Board = 2,        // it names this machine's board code (MS-1A2B)
        Product = 3,      // it names this machine's product (Prima 16*)
        Family = 4,       // it names this machine's family (PR)
        Generic = 5,      // nothing names the machine: the driver's one general package (a generic layout, or a part tied to no laptop), or the one for this very controller
        Several = 6       // more than one package names the machine equally well: the user picks (the gallery)
    }

    /// <summary>The device package recognition suggests for a controller, and the others that would fit.</summary>
    public sealed class PackageChoice
    {
        public FoundController Controller;
        public Package Package;           // null = none chosen (Several: the best candidates are first in Candidates)
        public ChoiceReason Reason;
        public int Score;
        /// <summary>Every device package for the controller (Recognition.Fits), best score first (the gallery).</summary>
        public List<Package> Candidates = new List<Package>();
        /// <summary>
        /// Why the device its driver opened got no zone of the package (DeviceManager.Build: the
        /// package's zone errors, in English), or null - it got its zones, or it was not opened. The Hardware card says so
        /// (HardwareText.Status): it said "Its driver could not open it", which the driver had.
        /// </summary>
        public string ZoneProblem;
        /// <summary>The user does not use its lights (AppSettings.UnusedLights): its driver does not open it, and it has no zones.</summary>
        public bool Unused;

        public string Describe()
        {
            string c = Controller != null ? Controller.DriverId + " " + Where(Controller) : "?";
            switch (Reason)
            {
                case ChoiceReason.Remembered: return c + " → " + Package.Id + " (chosen before)";
                case ChoiceReason.Board: return c + " → " + Package.Id + " (names the board)";
                case ChoiceReason.Product: return c + " → " + Package.Id + " (names the product)";
                case ChoiceReason.Family: return c + " → " + Package.Id + " (names the family)";
                case ChoiceReason.Generic: return c + " → " + Package.Id + " (generic: nothing names this machine)";
                case ChoiceReason.Several:
                    return Score > 0 ? c + " → one of the packages that name this machine equally (" + Candidates.Count + " fit the driver)"
                                     : c + " → none names this machine: " + Candidates.Count + " package(s) to pick from";
                default: return c + " → no device package";
            }
        }

        /// <summary>
        /// A controller as a line names it: its HID interface ("1234:5678 mi_00, …"), or - for one its driver finds itself
        /// (no match list: IControllerFinder, a simulated one) - the driver's own locator, which USB ids would misname
        /// ("0000:0000 mi_00" at first).
        /// </summary>
        static string Where(FoundController c)
        {
            if (c.Hid == null) return "";
            if (Recognition.MatchesOf(c.Driver).Count == 0) return string.IsNullOrEmpty(c.Hid.Path) ? "(not found yet)" : c.Hid.Path;
            return c.Hid.ToString();
        }
    }

    /// <summary>
    /// Recognition, the pure part: which light drivers the HID interfaces of this machine
    /// match (each driver package's "match" list, read-only facts only), and which device package fits each
    /// controller - the one chosen before, else the best of: the board code named (3), the product name matched
    /// (2, "*" as a wildcard), the family named (1); a tie is the user's to pick; nothing named, the driver's generic
    /// package. Nothing here talks to a device.
    /// </summary>
    public static class Recognition
    {
        /// <summary>A light driver package's match list ("vid" / "pid" as hex text, "interface", "featureReport", "outputReport", "tested").</summary>
        public static List<DriverMatch> MatchesOf(Package driver)
        {
            var list = new List<DriverMatch>();
            List<object> ms = driver != null ? PackageJson.GetArray(driver.Manifest, "match") : null;
            if (ms == null) return list;
            foreach (object o in ms)
            {
                var d = o as Dictionary<string, object>;
                if (d == null) continue;
                var m = new DriverMatch();
                m.Vid = Hex(PackageJson.Get(d, "vid"));
                m.Pid = Hex(PackageJson.Get(d, "pid"));
                int v;
                if (PackageJson.TryInt(PackageJson.Get(d, "interface"), out v)) m.Interface = v;
                if (PackageJson.TryInt(PackageJson.Get(d, "featureReport"), out v)) m.FeatureReport = v;
                if (PackageJson.TryInt(PackageJson.Get(d, "outputReport"), out v)) m.OutputReport = v;
                m.Tested = PackageJson.Get(d, "tested") is true;
                if (m.Vid >= 0 && m.Pid >= 0) list.Add(m);
            }
            return list;
        }

        /// <summary>
        /// A USB id as the package rules take it - four hexadecimal digits ("1a2b", as USB ids are written) -, -1 for
        /// anything else. It read "0x" in front, spaces around and a JSON number too (as a decimal:
        /// "1038" and 1038 were two devices): forms the rules refuse (PackageValidator: four digits), so a driver package
        /// that reaches here never has them.
        /// </summary>
        static int Hex(object o)
        {
            string s = o as string;
            int v;
            return s != null && s.Length == 4 && int.TryParse(s, System.Globalization.NumberStyles.AllowHexSpecifier, System.Globalization.CultureInfo.InvariantCulture, out v) ? v : -1;
        }

        /// <summary>
        /// The controllers among the HID interfaces: every light driver package against every interface; one
        /// controller per driver and device key (a device with several matching collections is one controller).
        /// </summary>
        public static List<FoundController> FindControllers(IList<HidInfo> hids, PackageStore store) { return FindControllers(hids, store, null); }

        /// <summary>
        /// FindControllers, with notes (may be null) getting a line for a second controller that has the same ids as one
        /// found already: the app cannot tell two identical controllers apart yet - they would share one device key - so
        /// only the first is driven. The second was left out without a word until now; another collection
        /// of the same device (the same key too) is no second controller and is not noted.
        /// </summary>
        public static List<FoundController> FindControllers(IList<HidInfo> hids, PackageStore store, List<string> notes)
        {
            var found = new List<FoundController>();
            if (hids == null || store == null) return found;
            var keys = new Dictionary<string, FoundController>(StringComparer.Ordinal);
            var noted = new HashSet<string>(StringComparer.Ordinal);
            foreach (Package driver in store.OfType(PackageTypes.LightDriver))
            {
                List<DriverMatch> ms = MatchesOf(driver);
                foreach (HidInfo h in hids)
                {
                    bool hit = false;
                    foreach (DriverMatch m in ms) if (m.Matches(h)) { hit = true; break; }
                    if (!hit) continue;
                    string key = DeviceKeys.Make(driver.Id, h.Vid, h.Pid, Math.Max(0, h.Interface));
                    FoundController first;
                    if (keys.TryGetValue(key, out first))
                    {
                        string a = first.Hid != null ? DeviceInstance(first.Hid.Path) : null, b = DeviceInstance(h.Path);
                        if (notes != null && a != null && b != null && a != b && noted.Add(key))
                            notes.Add(key + ": a second controller with the same ids (" + h + ") - only the first is driven: two identical controllers are not told apart yet");
                        continue;
                    }
                    var c = new FoundController();
                    c.Driver = driver; c.Hid = h; c.Key = key;
                    keys[key] = c;
                    found.Add(c);
                }
            }
            return found;
        }

        /// <summary>
        /// The physical device a HID path belongs to, as Windows names its instance:
        /// "\\?\hid#vid_1234&amp;pid_5678&amp;mi_00&amp;col01#8&amp;1b1ab6b0&amp;0&amp;0000#{…}" gives "8&amp;1b1ab6b0" - the
        /// collections of one device differ only after it (…&amp;0000, …&amp;0001), a second device of the same kind differs
        /// in it. null when the path is not of that form (a made-up or driver-found controller).
        /// </summary>
        static string DeviceInstance(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            string[] parts = path.Split('#');
            if (parts.Length < 3) return null;
            string[] f = parts[2].Split('&');
            return f.Length >= 2 ? (f[0] + "&" + f[1]).ToLowerInvariant() : null;
        }

        /// <summary>The scores of Score, the best first - the order the candidates are listed in.</summary>
        public const int ScoreBoard = 3;
        const int ScoreProduct = 2, ScoreFamily = 1;

        /// <summary>How well a device package names this machine: board 3, product 2, family 1, else 0.</summary>
        public static int Score(Package device, MachineIdentity machine)
        {
            if (device == null || machine == null) return 0;
            if (AnyEquals(PackageJson.GetArray(device.Manifest, "boards"), machine.Board)) return ScoreBoard;
            if (AnyWildcard(PackageJson.GetArray(device.Manifest, "products"), machine.Product)) return ScoreProduct;
            if (AnyEquals(PackageJson.GetArray(device.Manifest, "families"), machine.Family)) return ScoreFamily;
            return 0;
        }

        static bool AnyEquals(List<object> list, string value)
        {
            if (list == null || string.IsNullOrEmpty(value)) return false;
            foreach (object o in list) { string s = o as string; if (s != null && string.Equals(s.Trim(), value.Trim(), StringComparison.OrdinalIgnoreCase)) return true; }
            return false;
        }

        static bool AnyWildcard(List<object> list, string value)
        {
            if (list == null || string.IsNullOrEmpty(value)) return false;
            foreach (object o in list) if (ProductMatches(o as string, value)) return true;
            return false;
        }

        /// <summary>
        /// An entry of a package that is for some of its laptops names this one: every list it has - "products",
        /// "controllers" - has it. false for an entry without either.
        /// </summary>
        public static bool Names(Dictionary<string, object> entry, string product, string controller)
        {
            List<object> products = PackageJson.GetArray(entry, "products"), controllers = PackageJson.GetArray(entry, "controllers");
            return (products != null || controllers != null) && (products == null || AnyWildcard(products, product)) && (controllers == null || AnyEquals(controllers, controller));
        }

        /// <summary>
        /// A product pattern of a package names the product: "Prima 16*" (* = any text, ? = one character), letter
        /// case aside - in any language (the regular expression it was compared by ignored
        /// case by the Turkish rules, where "I" is not "i", so "PRIMA*" missed "Prima 16 HX" on a Turkish
        /// Windows; and a pattern of many stars backtracked for minutes, at every start). Linear-time glob, no regex.
        /// Also the LED mapping tool's test whether a product is named already.
        /// </summary>
        public static bool ProductMatches(string pattern, string product)
        {
            if (string.IsNullOrEmpty(pattern) || string.IsNullOrEmpty(product)) return false;
            string p = pattern.Trim(), s = product.Trim();
            if (p.Length == 0) return false;
            int pi = 0, si = 0, star = -1, mark = 0;
            while (si < s.Length)
            {
                if (pi < p.Length && p[pi] == '*') { star = pi++; mark = si; }
                else if (pi < p.Length && (p[pi] == '?' || char.ToUpperInvariant(p[pi]) == char.ToUpperInvariant(s[si]))) { pi++; si++; }
                else if (star >= 0) { pi = star + 1; si = ++mark; }   // the last star takes one more character
                else return false;
            }
            while (pi < p.Length && p[pi] == '*') pi++;
            return pi == p.Length;
        }

        /// <summary>The device package is for this controller: its driver's, and the controller itself where it names some ("controllers").</summary>
        public static bool Fits(Package device, FoundController c)
        {
            return string.Equals(device.RequiresDriver, c.DriverId, StringComparison.Ordinal) && (c.Hid == null || device.IsForController(c.Hid.Vid, c.Hid.Pid));
        }

        /// <summary>The device package for a controller (see the class); choices = AppSettings.DeviceChoices (device key → package id), may be null.</summary>
        public static PackageChoice Choose(FoundController c, MachineIdentity machine, IDictionary<string, string> choices, PackageStore store)
        {
            var r = new PackageChoice();
            r.Controller = c;
            if (c == null || store == null) return r;
            // every device package for this controller, best score first (a stable order: the store's)
            var scored = new List<KeyValuePair<Package, int>>();
            foreach (Package p in store.OfType(PackageTypes.Device))
            {
                if (p.IsDesign) continue;   // a design only has no LED ids: nothing to light with it yet
                if (Fits(p, c)) scored.Add(new KeyValuePair<Package, int>(p, Score(p, machine)));
            }
            var ordered = new List<KeyValuePair<Package, int>>();
            for (int s = ScoreBoard; s >= 0; s--) foreach (KeyValuePair<Package, int> kv in scored) if (kv.Value == s) ordered.Add(kv);
            foreach (KeyValuePair<Package, int> kv in ordered) r.Candidates.Add(kv.Key);
            if (ordered.Count == 0) return r;
            // the user's choice on this machine stands while its package is there and still fits the driver
            string id;
            if (choices != null && choices.TryGetValue(c.Key, out id) && id != null)
                foreach (KeyValuePair<Package, int> kv in ordered)
                    if (kv.Key.Id == id) { r.Package = kv.Key; r.Score = kv.Value; r.Reason = ChoiceReason.Remembered; return r; }
            int best = ordered[0].Value;
            if (best > 0)
            {
                int ties = 0;
                foreach (KeyValuePair<Package, int> kv in ordered) if (kv.Value == best) ties++;
                if (ties > 1) { r.Reason = ChoiceReason.Several; r.Score = best; return r; }
                r.Package = ordered[0].Key; r.Score = best;
                r.Reason = best == ScoreBoard ? ChoiceReason.Board : (best == ScoreProduct ? ChoiceReason.Product : ChoiceReason.Family);
                return r;
            }
            // one package that names this very controller: its lights are the same in any laptop it is in - a bar of
            // 52 lights and a logo on 1038:1151 -, whichever laptops the package names beside it. Before the
            // driver's general package: a controller that is the keyboard's, the bar's and the logo's in one got the general
            // keyboard, and its bar and logo nothing
            Package generic = null; int generics = 0;
            foreach (KeyValuePair<Package, int> kv in ordered) if (kv.Key.NamesControllers && generics++ == 0) generic = kv.Key;
            // the driver's general package - when there is exactly one: with two (a user's next to a built-in
            // one) the first in the store's order won without a word; now the user picks, as between two packages that
            // name the machine equally well
            if (generics != 1)
            {
                generic = null; generics = 0;
                foreach (KeyValuePair<Package, int> kv in ordered)
                    if (kv.Key.IsGeneric) { if (generics++ == 0) generic = kv.Key; }   // Package.IsGeneric: the one reading of "generic"
            }
            if (generics == 1) { r.Package = generic; r.Reason = ChoiceReason.Generic; return r; }
            r.Reason = ChoiceReason.Several;   // packages that name other machines, or several general ones: the user picks (or makes one)
            return r;
        }
    }
}
