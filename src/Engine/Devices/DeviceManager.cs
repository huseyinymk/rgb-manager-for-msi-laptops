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
using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>What recognition made of the machine: the zones for the render loop and what they came from.</summary>
    public sealed class ZoneSetup
    {
        /// <summary>The zones, the standard ones first in their fixed order (keyboard, bar, logo), the others as found.</summary>
        public readonly List<LightingZone> Zones = new List<LightingZone>();
        /// <summary>The device package chosen (or not) for every controller, found or expected.</summary>
        public readonly List<PackageChoice> Choices = new List<PackageChoice>();
        /// <summary>The controllers found in this scan (the ones expected but missing are not here).</summary>
        public readonly List<FoundController> Present = new List<FoundController>();
        /// <summary>Plain sentences for the log: a controller expected, a package missing, a driver refusing.</summary>
        public readonly List<string> Notes = new List<string>();
    }

    /// <summary>
    /// Builds the machine's zones: the controllers the light drivers' match lists find among the HID interfaces
    /// (Recognition) and the ones the drivers that look for their own report (IControllerFinder), plus the
    /// ones seen on this machine before that are not there yet (a controller can enumerate seconds after the app
    /// starts - e.g. the reference machine's bar + logo controller at boot); for each, the device package recognition
    /// chooses and the device its driver opens; every zone of that package becomes a zone of the app, driven by that
    /// device. The drivers are the ILightingDriver types compiled into the exe, found by reflection - there is no list
    /// to add a driver to. Nothing here sends anything to a device.
    /// </summary>
    public static class DeviceManager
    {
        static Dictionary<string, ILightingDriver> _drivers;
        static List<string> _driverNotes;   // what FindDrivers left out, and why (DriverNotes)
        static readonly object _lock = new object();

        /// <summary>The light driver compiled into the exe with this id, or null.</summary>
        public static ILightingDriver Driver(string id)
        {
            lock (_lock)
            {
                EnsureDrivers();
                ILightingDriver d;
                return id != null && _drivers.TryGetValue(id, out d) ? d : null;
            }
        }

        /// <summary>The ids of the light drivers in the exe.</summary>
        public static List<string> DriverIds()
        {
            lock (_lock)
            {
                EnsureDrivers();
                var ids = new List<string>(_drivers.Keys);
                ids.Sort(StringComparer.Ordinal);
                return ids;
            }
        }

        /// <summary>
        /// The light driver classes of the exe that are not drivers of the app, one sentence each:
        /// one without a public constructor without parameters, one whose constructor or Id threw, one without an id, and
        /// the second of two with one id. Empty when every class is a driver. Recognition's notes name them where a
        /// controller's driver is missing (MissingDriverWhy: Build, FindControllers) - they said "no driver code" for a class
        /// that is in the exe, without a word about it.
        /// </summary>
        static List<string> DriverNotes()
        {
            lock (_lock)
            {
                EnsureDrivers();
                return new List<string>(_driverNotes);
            }
        }

        // under _lock
        static void EnsureDrivers()
        {
            if (_drivers != null) return;
            var notes = new List<string>();
            _drivers = FindDrivers(notes);
            _driverNotes = notes;
        }

        /// <summary>
        /// Every ILightingDriver class of the exe, made once, by its Id. notes gets a sentence for each class that is not
        /// one: they were left out without a word - SignalDrivers.Load, which finds the signal
        /// drivers the same way, said why all along.
        /// </summary>
        static Dictionary<string, ILightingDriver> FindDrivers(List<string> notes)
        {
            var map = new Dictionary<string, ILightingDriver>(StringComparer.Ordinal);
            var classOf = new Dictionary<string, string>(StringComparer.Ordinal);   // id -> the class that has it
            Type[] types;
            try { types = typeof(ILightingDriver).Assembly.GetTypes(); }
            catch (System.Reflection.ReflectionTypeLoadException ex) { types = ex.Types; }
            foreach (Type t in types)
            {
                if (t == null || t.IsAbstract || t.IsInterface || !typeof(ILightingDriver).IsAssignableFrom(t)) continue;
                if (t.GetConstructor(Type.EmptyTypes) == null) { notes.Add(t.Name + ": a light driver needs a public constructor without parameters - left out"); continue; }
                ILightingDriver d;
                string id;
                try
                {
                    d = (ILightingDriver)Activator.CreateInstance(t);
                    id = d.Id;
                }
                catch (Exception ex)
                {
                    Exception inner = ex is System.Reflection.TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
                    notes.Add(t.Name + " could not be made: " + inner.Message + " - left out");
                    continue;
                }
                if (string.IsNullOrEmpty(id)) { notes.Add(t.Name + ": its Id is empty - left out"); continue; }
                string first;
                if (classOf.TryGetValue(id, out first)) { notes.Add(t.Name + ": " + first + " has the id \"" + id + "\" already - left out"); continue; }
                classOf[id] = t.Name;
                map[id] = d;
            }
            return map;
        }

        /// <summary>Why no driver code was found for a driver id: the classes FindDrivers left out, when there are any (a "; "-joined tail), else "".</summary>
        static string MissingDriverWhy()
        {
            List<string> notes = DriverNotes();
            return notes.Count > 0 ? " (classes of the exe left out: " + string.Join("; ", notes.ToArray()) + ")" : "";
        }

        /// <summary>
        /// The zones of this machine. hids = the HID interfaces (HidInfo.Scan); expected = the device keys to have
        /// even when they are not found now (the ones seen on this machine before); choices = the user's package per
        /// device key (may be null).
        /// </summary>
        public static ZoneSetup Build(IList<HidInfo> hids, MachineIdentity machine, ICollection<string> expected, IDictionary<string, string> choices, PackageStore store, DriverHost host)
        {
            return Build(hids, null, machine, expected, choices, store, host);
        }

        static string NameOf(FoundController c) { return c != null && c.Hid != null ? Package.ControllerName(c.Hid.Vid, c.Hid.Pid) : ""; }

        /// <summary>A zone of a package is on this laptop: a light only some of the package's laptops have ("products") is one on those alone.</summary>
        public static bool IsHere(Dictionary<string, object> zone, MachineIdentity machine, FoundController c)
        {
            return PackageJson.GetArray(zone, "products") == null || Recognition.Names(zone, machine != null ? machine.Product : "", NameOf(c));
        }

        /// <summary>
        /// Build, with controllers the caller pictures as found (madeUp, may be null): a screenshot machine's controllers of
        /// drivers without a match list (MadeUp). They count as found, like a made-up interface a match list takes.
        /// </summary>
        public static ZoneSetup Build(IList<HidInfo> hids, IList<FoundController> madeUp, MachineIdentity machine, ICollection<string> expected, IDictionary<string, string> choices, PackageStore store, DriverHost host, ICollection<string> unused = null)
        {
            var setup = new ZoneSetup();
            var controllers = new List<FoundController>();
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (FoundController c in FindControllers(hids, store, host, setup.Notes))
            {
                controllers.Add(c); setup.Present.Add(c); keys.Add(c.Key);
            }
            if (madeUp != null)
                foreach (FoundController c in madeUp)
                    if (c != null && keys.Add(c.Key)) { controllers.Add(c); setup.Present.Add(c); }
            if (expected != null)
                foreach (string key in expected)
                {
                    if (key == null || keys.Contains(key)) continue;
                    string why;
                    FoundController c = FromKey(key, store, out why);
                    // why it cannot be had, of the reasons FromKey knows: every one said "no light
                    // driver package has that id" until then - a key the settings hold in another form too
                    if (c == null) { setup.Notes.Add(key + ": expected, but " + why); continue; }
                    controllers.Add(c); keys.Add(key);
                    setup.Notes.Add(key + ": not there yet - expected (it has been seen on this machine)");
                }

            // once more, with the ones that are only expected: an RGB keyboard whose controller comes up late is still the laptop's
            StandBack(controllers, store, setup.Notes);
            setup.Present.RemoveAll(c => !controllers.Contains(c));

            var used = new HashSet<string>(StringComparer.Ordinal);
            var zones = new List<LightingZone>();
            foreach (FoundController c in controllers)
            {
                PackageChoice ch = Recognition.Choose(c, machine, choices, store);
                setup.Choices.Add(ch);
                if (unused != null && unused.Contains(c.Key)) { ch.Unused = true; setup.Notes.Add(c.Key + ": the user does not use its lights"); continue; }
                if (ch.Package == null) { setup.Notes.Add(ch.Describe()); continue; }
                ILightingDriver d = Driver(c.DriverId);
                if (d == null) { setup.Notes.Add(c.Key + ": no driver code for " + c.DriverId + MissingDriverWhy()); continue; }
                c.Options = PackageJson.GetObject(ch.Package.Manifest, "driverOptions");
                ILightingDevice dev;
                try { dev = d.Open(c, host); } catch (Exception ex) { setup.Notes.Add(c.Key + ": " + c.DriverId + " could not open it: " + ex.Message); continue; }
                // null is the contract's own way to refuse ("cannot drive it"), and it went unsaid: the
                // Recognition line showed the choice with an empty "zones:" and no reason
                if (dev == null) { setup.Notes.Add(c.Key + ": " + c.DriverId + " cannot drive it (its Open gave no device)"); continue; }
                Remember(dev, c.Key);
                int before = zones.Count; bool left = false;
                var zoneErrors = new List<string>();
                List<object> pz = PackageJson.GetArray(ch.Package.Manifest, "zones");
                ProgramLimits limits = null;   // (a driver's member that throws costs its zones their programs, not the machine its zones)
                if (pz != null)
                {
                    try { limits = dev.Limits; } catch (Exception ex) { setup.Notes.Add(c.Key + ": " + c.DriverId + " gave no program limits: " + ex.Message); }
                    foreach (object o in pz)
                    {
                        var zd = o as Dictionary<string, object>;
                        string zid = zd != null ? PackageJson.GetString(zd, "id") : null;
                        if (zid == null) continue;
                        if (!IsHere(zd, machine, c)) continue;
                        if (unused != null && unused.Contains(c.Key + "/" + zid)) { left = true; setup.Notes.Add(c.Key + ": the user does not use its " + zid); continue; }
                        string err;
                        ZoneInfo z = DevicePackages.Zone(ch.Package, zid, limits, out err);
                        if (z == null) { setup.Notes.Add(ch.Package.Id + ": " + err); zoneErrors.Add(err); continue; }
                        // two devices giving the same zone id (a second keyboard): the second is "keyboard#2"
                        string id = z.Id;
                        for (int n = 2; used.Contains(id); n++) id = z.Id + "#" + n.ToString(CultureInfo.InvariantCulture);
                        z.On(machine != null ? machine.Product : "", NameOf(c));
                        if (id != z.Id) z = z.Renamed(id);
                        used.Add(id);
                        zones.Add(new LightingZone(z, dev));
                    }
                }
                if (zones.Count > before) continue;
                // its driver opened it, and its package gave it no zone: nothing keeps that device,
                // so it is let go of here - the app disposes only the devices of its zones at its exit - and the card says
                // what it is (PackageChoice.ZoneProblem), not that the driver could not open it
                ch.Unused = left && zoneErrors.Count == 0;   // (every one of its zones is one the user does not use)
                if (!ch.Unused) ch.ZoneProblem = zoneErrors.Count > 0 ? string.Join("; ", zoneErrors.ToArray()) : ch.Package.Id + " has no zones";
                if (!ch.Unused) setup.Notes.Add(c.Key + ": " + c.DriverId + " opened it, but no zone could be made of " + ch.Package.Id + " - " + ch.ZoneProblem);
                var disposable = dev as IDisposable;
                if (disposable != null) { try { disposable.Dispose(); } catch (Exception ex) { setup.Notes.Add(c.Key + ": " + c.DriverId + "'s device could not be disposed: " + ex.Message); } }
            }
            // the standard zones first, in their fixed order - the profiles, the pages and the start page walk them so
            foreach (string sid in ZoneIds.Standard)
                foreach (LightingZone lz in zones) if (lz.Zone.Id == sid) setup.Zones.Add(lz);
            foreach (LightingZone lz in zones) if (Array.IndexOf(ZoneIds.Standard, lz.Zone.Id) < 0) setup.Zones.Add(lz);
            return setup;
        }

        /// <summary>
        /// The lighting controllers on this machine now - every place that asks (the start, a device change, the hardware
        /// information, the installer) asks here: the HID interfaces a light driver's match list takes and its Matches
        /// keeps after a closer, read-only look; then the controllers the drivers that find their own report
        /// (IControllerFinder) - not asked with host null or host.NoHardware. A finder's controller whose key is taken
        /// already is left out. notes (may be null) gets a plain line for an interface a driver left, a driver without its
        /// code, a finder that failed and a second controller with the same ids as one found (Recognition.FindControllers).
        /// Nothing is sent to any device.
        /// </summary>
        public static List<FoundController> FindControllers(IList<HidInfo> hids, PackageStore store, DriverHost host, List<string> notes)
        {
            var list = new List<FoundController>();
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (FoundController c in Recognition.FindControllers(hids, store, notes))
            {
                ILightingDriver d = Driver(c.DriverId);
                if (d == null) { Note(notes, c.Key + ": the driver's package is there, its code is not in this exe" + MissingDriverWhy()); continue; }
                bool mine;
                // a Matches that throws leaves the interface, and the note says why
                try { mine = d.Matches(c.Hid); } catch (Exception ex) { Note(notes, c.Key + ": " + c.DriverId + "'s closer look failed, the interface is left (" + c.Hid + "): " + ex.Message); continue; }
                if (!mine) { Note(notes, c.Key + ": " + c.DriverId + " looked closer and left it (" + c.Hid + ")"); continue; }
                list.Add(c); keys.Add(c.Key);
            }
            if (store == null || host == null || host.NoHardware) return list;
            foreach (Package p in store.OfType(PackageTypes.LightDriver))
            {
                var finder = Driver(p.Id) as IControllerFinder;
                if (finder == null) continue;
                IList<HidInfo> found;
                try { found = finder.FindControllers(host); }
                catch (Exception ex) { Note(notes, p.Id + ": looking for its controllers failed: " + ex.Message); continue; }
                if (found == null) continue;
                var reported = new HashSet<string>(StringComparer.Ordinal);   // the keys this finder gave in this call
                foreach (HidInfo h in found)
                {
                    if (h == null) continue;
                    var c = new FoundController();
                    c.Driver = p; c.Hid = h;
                    // ids a driver left unset (-1) are 0 in the key, as the key of a controller without USB ids has them
                    c.Key = DeviceKeys.Make(p.Id, Math.Max(0, Math.Min(0xFFFF, h.Vid)), Math.Max(0, Math.Min(0xFFFF, h.Pid)), Math.Max(0, h.Interface));
                    bool again = !reported.Add(c.Key);
                    if (keys.Add(c.Key)) list.Add(c);
                    // which it is: the finder gave the key twice, or its match list found the controller
                    // already - the note said "reported it twice" for both (a driver that has a match list and finds
                    // controllers breaks the guide's rule, and is told so)
                    else if (again) Note(notes, c.Key + ": " + p.Id + " reported it twice - each of its controllers needs a number of its own");
                    else Note(notes, c.Key + ": " + p.Id + " reported a controller its match list found already - a driver either names its interfaces (\"match\") or finds its controllers, not both");
                }
            }
            StandBack(list, store, notes);
            return list;
        }

        /// <summary>
        /// Leaves out the controllers of a driver that is not for a laptop where another one lights the same thing (its
        /// package's "notBeside": the type of a zone): boards whose keyboard light the embedded controller drives are sold with an
        /// RGB keyboard too, which has a controller of its own - the driver cannot see that, the packages can.
        /// </summary>
        static void StandBack(List<FoundController> list, PackageStore store, List<string> notes)
        {
            foreach (FoundController c in list.ToArray())
            {
                string type = c.Driver != null ? PackageJson.GetString(c.Driver.Manifest, "notBeside") : null;
                FoundController other = type == null ? null : list.Find(o => o.DriverId != c.DriverId && Lights(o, type, store));
                if (other == null) continue;
                list.Remove(c);
                Note(notes, c.Key + ": left out, " + other.Key + " lights the " + type);
            }
        }

        static bool Lights(FoundController c, string zoneType, PackageStore store)
        {
            foreach (Package p in store.OfType(PackageTypes.Device))
                if (Recognition.Fits(p, c))
                    foreach (object z in PackageJson.GetArray(p.Manifest, "zones") ?? new List<object>())
                        if (PackageJson.GetString(z as Dictionary<string, object>, "type") == zoneType) return true;
            return false;
        }

        static void Note(List<string> notes, string line) { if (notes != null) notes.Add(line); }

        // the key recognition gave each device a driver opened for it (Build), by the device object
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ILightingDevice, string> _keys = new System.Runtime.CompilerServices.ConditionalWeakTable<ILightingDevice, string>();

        static void Remember(ILightingDevice dev, string key)
        {
            lock (_keys) { _keys.Remove(dev); _keys.Add(dev, key ?? ""); }
        }

        /// <summary>
        /// The device key of a device: the one recognition gave the controller its driver opened it for (Build), else the
        /// device's own Key - "" when that throws or is null. The app and the render loop went by the
        /// device's own Key: a driver whose Key threw (or gave another key) cost its controller the card's pictures and
        /// Check button, the pictures by LED id (SetDeviceFrame) and the start's "found" - its zones were driven all the
        /// same. Any thread.
        /// </summary>
        public static string KeyOf(ILightingDevice dev)
        {
            if (dev == null) return "";
            string key;
            lock (_keys) { if (_keys.TryGetValue(dev, out key)) return key; }
            try { return dev.Key ?? ""; } catch { return ""; }
        }

        /// <summary>
        /// A controller known only by its device key (e.g. the reference machine's bar + logo controller:
        /// "steelseries-alc@1038:1151:0"): its driver and ids, no path, no capabilities.
        /// </summary>
        public static FoundController FromKey(string key, PackageStore store)
        {
            string why;
            return FromKey(key, store, out why);
        }

        /// <summary>
        /// FromKey, and why it gave none (why: an English clause, "" when it gave one): the key is not a device key, no package
        /// has its driver's id, or that package is no light driver. Build's note said "no light
        /// driver package has that id" for every one of them.
        /// </summary>
        static FoundController FromKey(string key, PackageStore store, out string why)
        {
            why = "";
            if (string.IsNullOrEmpty(key) || store == null) { why = "it is no device key"; return null; }
            int at = key.IndexOf('@');
            string[] ids = at > 0 ? key.Substring(at + 1).Split(':') : null;
            int vid, pid, mi;
            if (ids == null || ids.Length != 3 || !int.TryParse(ids[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out vid) || !int.TryParse(ids[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out pid)
                || !int.TryParse(ids[2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out mi))
            {
                why = "it is no device key (driver@vid:pid:number, in hexadecimal)";
                return null;
            }
            string driverId = key.Substring(0, at);
            Package driver = store.Find(driverId);
            if (driver == null) { why = "no package has the id \"" + driverId + "\""; return null; }
            if (driver.Type != PackageTypes.LightDriver) { why = "\"" + driverId + "\" is " + PackageValidator.WithArticle(driver.Type) + ", not a light driver"; return null; }
            var h = new HidInfo();
            h.Vid = vid; h.Pid = pid; h.Interface = mi;
            var c = new FoundController();
            c.Driver = driver; c.Hid = h; c.Key = key;
            return c;
        }

        /// <summary>
        /// The controller of a driver without a match list as a screenshot machine pictures it (--ui-machine
        /// driver:&lt;id&gt;, simulator): number 0 of the driver, with the made-up locator "made-up:&lt;id&gt;" - found, as a
        /// driver with a list gets a made-up interface (HidOf). Until then such a controller was only expected there (no
        /// locator), and a device that is present once its controller is found - the template's rule - never was: its
        /// zones stayed hidden in the pictures. null for no driver.
        /// </summary>
        public static FoundController MadeUp(Package driver)
        {
            if (driver == null) return null;
            var h = new HidInfo();
            h.Path = "made-up:" + driver.Id;
            h.Vid = 0; h.Pid = 0; h.Interface = 0;
            var c = new FoundController();
            c.Driver = driver; c.Hid = h; c.Key = DeviceKeys.Make(driver.Id, 0, 0, 0);
            return c;
        }

        /// <summary>
        /// A made-up interface as a driver's first match entry describes it (the UI shots' machine, tests). A
        /// report length the entry does not name is a long one: a driver that looks whether its commands fit (Matches) takes
        /// the interface. Until then it was -1, and such a driver's pages could not be pictured.
        /// </summary>
        public static HidInfo HidOf(Package driver)
        {
            List<DriverMatch> ms = Recognition.MatchesOf(driver);
            if (ms.Count == 0) return null;
            DriverMatch m = ms[0];
            var h = new HidInfo();
            h.Path = "made-up:" + driver.Id;
            h.Vid = m.Vid; h.Pid = m.Pid; h.Interface = Math.Max(0, m.Interface);
            const int anyLength = 1024;
            h.FeatureLength = m.FeatureReport >= 0 ? m.FeatureReport : anyLength; h.OutputLength = m.OutputReport >= 0 ? m.OutputReport : anyLength; h.CapsKnown = true;
            return h;
        }
    }
}
