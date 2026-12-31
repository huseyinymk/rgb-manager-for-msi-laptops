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
using System.Collections;
using System.Collections.Generic;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.Packages.MsiEc
{
    /// <summary>
    /// One signal of an EC map: where its byte lives in EC RAM and how the byte reads.
    ///   address  the byte (0..255)
    ///   bit      a yes / no signal: that bit (0..7) compared with "on" (default 1) gives 1 / 0
    ///   valid    [min, max]: a byte outside means "no reading" (a sleeping controller answers 0 or 0xFF)
    ///   max      the reading is capped there (a fan speed in per cent)
    ///   high     a number of two bytes: the address of its upper one (the number is high * 256 + address)
    ///   factor   the number times this (a byte in tenths of a volt: 0.1); with "inverse" this divided by the number (a fan's
    ///            turns a minute from the time one turn takes; 0 is no reading then)
    ///   offset   added last (a byte that counts from 40 °C: 40)
    ///   values   an enumerated signal: the first entry whose "value" (and, when it has one, "with" - compared with
    ///            the byte at the signal's "with" address) matches names one of the value ids the driver declares
    ///            (its package's "values"); the reading is that id's index among them - no match, or a name the
    ///            driver does not declare, = no reading (until then the entry gave a name of the
    ///            engine's own scenario list); the byte's entry needs the "with" byte, which could not be read: no
    ///            reading either
    ///   event    fnLock only: the MSI_Event code that says the Fn lock toggled (read again 150 ms later). The driver
    ///            listens for the Fn lock's alone, and the package rules refuse it on another signal
    /// (this said "the signal changed", as if every signal's were heard)
    ///   verified the value was checked on a machine of this firmware
    /// </summary>
    public sealed class EcSignal
    {
        public string Name;
        public int Address = -1;
        public int Bit = -1;
        public int On = 1;
        public int Min = int.MinValue, Max = int.MaxValue;   // valid range
        public double Cap = double.MaxValue;                 // "max"
        public int With = -1;                                // the second byte of an enumerated signal
        public int High = -1;                                // the upper byte of a number of two
        public double Factor = 1, Offset;
        public bool Inverse;                                 // Factor divided by the number, in place of times it
        public List<EcValue> Values;                         // null = a number
        public uint Event;                                   // 0 = none
        public bool Verified;
        public string Unit = "";

        /// <summary>The address of the second byte the reading needs - an enumerated signal's With, a number's High -, -1 for none.</summary>
        public int Second { get { return With >= 0 ? With : High; } }

        /// <summary>
        /// The reading from the byte(s), or false when there is none. second = the byte at Second (-1 when it has none, or
        /// when it could not be read); names = the value ids the driver declares for an enumerated signal (its package's
        /// "values"), whose index is the reading - until then the engine's list of MSI Center's scenarios.
        /// </summary>
        public bool Read(int value, int second, string[] names, out double reading)
        {
            reading = 0;
            if (value < 0) return false;
            if (High >= 0)
            {
                if (second < 0) return false;   // half a number is none
                value += second << 8;
            }
            // "valid" guards every kind of signal, as the guide says: it was checked for numbers
            // only, so a yes / no signal read a sleeping controller's 0xFF as "on" whatever its map said
            if (value < Min || value > Max) return false;
            if (Bit >= 0) { reading = ((value >> Bit) & 1) == On ? 1 : 0; return true; }
            if (Values != null)
            {
                foreach (EcValue v in Values)
                {
                    if (v.Value != value) continue;
                    if (v.With >= 0)
                    {
                        // an entry that needs the second byte, which could not be read: whether it
                        // is the one cannot be told - no reading. It was passed over and the next entry without a second
                        // byte taken: ecmap-15m1's 0xC1 read "balanced" while it was "silent" (0xC1 with 0x1D) for the
                        // length of a pass that lost the byte at 0xD4
                        if (second < 0) return false;
                        if (v.With != second) continue;
                    }
                    int i = names != null ? Array.IndexOf(names, v.Name) : -1;
                    if (i < 0) return false;
                    reading = i;
                    return true;
                }
                return false;
            }
            if (Inverse && value == 0) return false;   // (a standing fan's turn takes forever: the map's "valid" may say so too)
            reading = Math.Min((Inverse ? Factor / value : value * Factor) + Offset, Cap);
            return true;
        }
    }

    /// <summary>One entry of an enumerated signal: a byte value (and a second byte) that means Name.</summary>
    public sealed class EcValue
    {
        public int Value;
        public int With = -1;
        public string Name;
    }

    /// <summary>
    /// An EC map package (type ecMap, requires msi-ec): the firmware it was checked on (prefixes of Get_EC's version
    /// string) and the signals it knows there. The package store hands them over: the maps built into the exe and
    /// the ones the user imported (data only, validated like every package).
    /// </summary>
    public sealed class EcMap
    {
        public string Id;
        string[] Firmware = new string[0];
        readonly List<EcSignal> Signals = new List<EcSignal>();

        /// <summary>Made by Parse only.</summary>
        EcMap() { }

        public bool Matches(string firmware) { return MatchLength(firmware) > 0; }

        /// <summary>
        /// How closely the map names this firmware: the length of its longest "firmware" prefix the
        /// firmware string starts with (letter case aside), 0 when none does. The driver reads a signal from the map that
        /// names the firmware most closely (MsiEcDriver.SignalFor).
        /// </summary>
        public int MatchLength(string firmware)
        {
            if (string.IsNullOrEmpty(firmware)) return 0;
            int best = 0;
            foreach (string f in Firmware)
                if (!string.IsNullOrEmpty(f) && f.Length > best && firmware.StartsWith(f, StringComparison.OrdinalIgnoreCase)) best = f.Length;
            return best;
        }

        /// <summary>
        /// The map is a package of the user's (imported, or written by the EC dump tool), not one
        /// built into the exe: where it names a firmware as closely as a built-in map, its addresses count (FromStore sets it).
        /// </summary>
        public bool FromUser { get; private set; }

        public EcSignal Find(string signal)
        {
            foreach (EcSignal s in Signals) if (s.Name == signal) return s;
            return null;
        }

        /// <summary>
        /// The EC maps of a package store (built-in and the user's), in the store's order: the built-in ones first, each
        /// group by id. Which map a signal is read from when several know it is the driver's rule (MsiEcDriver.SignalFor:
        /// the one that names the firmware most closely, then the user's). Bad ones are left out (errors lists why).
        /// This said "in the order of their ids", and the first map that knew a signal was read: a
        /// user's map for the family (the EC dump tool suggests "ecmap-15m1ims") could not correct an address of the
        /// built-in "ecmap-15m1".
        /// </summary>
        public static List<EcMap> FromStore(PackageStore store, List<string> errors)
        {
            var maps = new List<EcMap>();
            if (store == null) return maps;
            foreach (Package p in store.OfType(PackageTypes.EcMap))
            {
                if (p.RequiresDriver != "msi-ec") continue;
                string why;
                EcMap m = Parse(p.Manifest, out why);
                if (m != null) { m.FromUser = p.Source == PackageSource.User; maps.Add(m); }
                else if (why != null && errors != null) errors.Add(p.Id + ": " + why);
            }
            return maps;
        }

        /// <summary>An EC map from a package.json's text (tests).</summary>
        public static EcMap Parse(string json, out string why)
        {
            Dictionary<string, object> root;
            try { root = PackageJson.ParseObject(json); }
            catch (PackageJsonException ex) { why = "not JSON: " + ex.Message; return null; }
            return Parse(root, out why);
        }

        /// <summary>An EC map from a package.json; null with why = null when the package is not an EC map for msi-ec, with a reason when it is a broken one.</summary>
        static EcMap Parse(Dictionary<string, object> root, out string why)
        {
            why = null;
            if (root == null) { why = "not a JSON object"; return null; }
            if (Str(root, "type") != "ecMap") return null;
            var req = PackageJson.Get(root, "requires") as Dictionary<string, object>;
            if (req == null || Str(req, "driver") != "msi-ec") return null;
            var m = new EcMap();
            m.Id = Str(root, "id");   // its "name" was kept as well and never read: the logs name a map by its id
            var fw = PackageJson.Get(root, "firmware") as IList;
            if (fw == null || fw.Count == 0) { why = "no firmware"; return null; }
            var list = new List<string>();
            foreach (object o in fw) if (o is string) list.Add((string)o);
            m.Firmware = list.ToArray();
            var signals = PackageJson.Get(root, "signals") as Dictionary<string, object>;
            if (signals == null) { why = "no signals"; return null; }
            foreach (KeyValuePair<string, object> kv in signals)
            {
                var d = kv.Value as Dictionary<string, object>;
                if (d == null) { why = kv.Key + ": not an object"; return null; }
                var s = new EcSignal();
                s.Name = kv.Key;
                s.Address = Int(PackageJson.Get(d, "address"), -1);
                if (s.Address < 0 || s.Address > 255) { why = kv.Key + ": no address 0..255"; return null; }
                s.Bit = Int(PackageJson.Get(d, "bit"), -1);
                if (s.Bit > 7) { why = kv.Key + ": bit above 7"; return null; }
                s.On = Int(PackageJson.Get(d, "on"), 1) != 0 ? 1 : 0;
                var valid = PackageJson.Get(d, "valid") as IList;
                if (valid != null && valid.Count == 2) { s.Min = Int(valid[0], int.MinValue); s.Max = Int(valid[1], int.MaxValue); }
                double number;
                if (PackageJson.TryNumber(PackageJson.Get(d, "max"), out number)) s.Cap = number;
                s.With = Int(PackageJson.Get(d, "with"), -1);
                s.High = Int(PackageJson.Get(d, "high"), -1);
                if (PackageJson.TryNumber(PackageJson.Get(d, "factor"), out number)) s.Factor = number;
                if (PackageJson.TryNumber(PackageJson.Get(d, "offset"), out number)) s.Offset = number;
                s.Inverse = PackageJson.Get(d, "inverse") is bool && (bool)PackageJson.Get(d, "inverse");
                // a code past 32 bits was cut to 0xFFFFFFFF by the cast; the package rules refuse
                // it too (PackageValidator.ValidateEcMap)
                long ev = Long(PackageJson.Get(d, "event"), 0);
                if (ev < 0 || ev > uint.MaxValue) { why = kv.Key + ": \"event\" is an MSI_Event code of 32 bits"; return null; }
                s.Event = (uint)ev;
                s.Verified = PackageJson.Get(d, "verified") is bool && (bool)PackageJson.Get(d, "verified");
                s.Unit = Str(d, "unit");
                var values = PackageJson.Get(d, "values") as IList;
                if (values != null)
                {
                    s.Values = new List<EcValue>();
                    foreach (object o in values)
                    {
                        var vd = o as Dictionary<string, object>;
                        if (vd == null) continue;
                        var v = new EcValue();
                        v.Value = Int(PackageJson.Get(vd, "value"), -1); v.With = Int(PackageJson.Get(vd, "with"), -1); v.Name = Str(vd, "name");
                        if (v.Value >= 0 && !string.IsNullOrEmpty(v.Name)) s.Values.Add(v);
                    }
                }
                m.Signals.Add(s);
            }
            return m;
        }

        // The package's fields through the engine's reader (PackageJson.Get / GetString / TryNumber):
        // this file repeated them, "0x.." parsing included, with branches for ints, longs and decimals that a manifest never
        // holds (PackageJson gives doubles). What stays here is the map's own defaults.
        static string Str(Dictionary<string, object> d, string key) { return PackageJson.GetString(d, key) ?? ""; }

        /// <summary>A number or a "0x.." string (PackageJson.TryNumber), cut to a whole number; fallback when it is neither.</summary>
        static long Long(object o, long fallback)
        {
            double d;
            return PackageJson.TryNumber(o, out d) ? (long)d : fallback;
        }

        static int Int(object o, int fallback)
        {
            long v = Long(o, fallback);
            return v < int.MinValue || v > int.MaxValue ? fallback : (int)v;
        }
    }
}
