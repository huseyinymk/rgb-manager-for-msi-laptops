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
    /// <summary>What a reading is: a number in a unit, yes or no, or one of a few named values.</summary>
    public enum ReadingKind { Number, YesNo, Choice }

    /// <summary>
    /// A reading a package brings: a signal beside the standard ones (SignalNames), under an id of its own, with
    /// what the app needs to offer it - its name and translations, what it is (a number with its unit and range, yes / no, a
    /// choice of named values):
    ///   "readings": {
    ///     "vrmTemp":  { "kind": "number", "name": "Voltage regulator temperature", "names": { "tr": "…" }, "unit": "°C", "min": 30, "max": 110 },
    ///     "usbPower": { "kind": "yesNo", "name": "USB charging while off" },
    ///     "gpuMode":  { "kind": "choice", "name": "Graphics mode", "values": [ { "id": "hybrid", "name": "Hybrid" }, … ] }
    ///   }
    /// A signal driver's package declares the ones its code gives, an EC map (data alone) the ones it finds in the embedded
    /// controller of its firmware family. The trigger conditions (TriggerKinds.ReadingOf), the Laptop reading effect, the key
    /// indicators and the pages take them from here: until then every reading was one of the engine's 27 names, and a laptop
    /// with another sensor or switch needed a change of the engine. Immutable once read.
    /// </summary>
    public sealed class Reading
    {
        /// <summary>"vrmTemp": what profiles and packages keep. Never changes once a package has shipped it.</summary>
        public readonly string Id;
        public readonly ReadingKind Kind;
        /// <summary>The name in English, as a sentence starts: "Voltage regulator temperature".</summary>
        readonly string Name;
        readonly Dictionary<string, string> _names;   // translations by language code ("tr")

        /// <summary>A number's unit ("°C", "rpm"), "" for none.</summary>
        public readonly string Unit = "";
        /// <summary>A number's range - the scale of the gauge and the marks a condition offers.</summary>
        public readonly double Min, Max;
        /// <summary>The step of a condition's mark; its decimals are the mark's too.</summary>
        public readonly double Step = 1;
        /// <summary>How far past its mark a reading comes back before a condition lets go, so that it does not flicker around the mark.</summary>
        public readonly double Margin;
        /// <summary>A choice's values, in the order of its readings (a reading is the index of its value); null for the others.</summary>
        public readonly SignalValue[] Values;

        Reading(string id, ReadingKind kind, string name, Dictionary<string, string> names) { Id = id; Kind = kind; Name = name; _names = names; }

        Reading(string id, string name, Dictionary<string, string> names, string unit, double min, double max, double step, double margin) : this(id, ReadingKind.Number, name, names)
        {
            Unit = unit; Min = min; Max = max; Step = step; Margin = margin;
        }

        Reading(string id, string name, Dictionary<string, string> names, SignalValue[] values) : this(id, ReadingKind.Choice, name, names) { Values = values; }

        /// <summary>The name in a language ("tr"): the package's translation, else the app's language pack's (Package.Translator), else the English name.</summary>
        public string NameIn(string language)
        {
            string n = null;
            if (language != null) _names.TryGetValue(language, out n);
            return Package.Translated(n, language, Name) ?? Name;
        }

        /// <summary>The decimals of its step: 0 for 1, 1 for 0.5 - at most 3.</summary>
        public int Decimals
        {
            get
            {
                int d = 0;
                for (double s = Step; d < 3 && Math.Abs(s - Math.Round(s)) > 1e-9; s *= 10) d++;
                return d;
            }
        }

        /// <summary>A mark within the range, on the step's decimals.</summary>
        public double Clamp(double v) { return Math.Round(Math.Max(Min, Math.Min(Max, v)), Decimals); }

        /// <summary>One entry of a package's "readings" (the rules have checked it), or null for one without a kind the app knows.</summary>
        static Reading FromJson(string id, Dictionary<string, object> d)
        {
            if (d == null || !PackageValidator.IsReadingId(id)) return null;
            string name = PackageJson.GetString(d, "name") ?? id;
            var names = new Dictionary<string, string>(StringComparer.Ordinal);
            Dictionary<string, object> nd = PackageJson.GetObject(d, "names");
            if (nd != null) foreach (KeyValuePair<string, object> kv in nd) { string n = kv.Value as string; if (!string.IsNullOrEmpty(n)) names[kv.Key] = n; }
            switch (PackageJson.GetString(d, "kind"))
            {
                case "yesNo": return new Reading(id, ReadingKind.YesNo, name, names);
                case "choice":
                    SignalValue[] values = SignalValue.FromList(PackageJson.GetArray(d, "values"));
                    return values != null ? new Reading(id, name, names, values) : null;
                case "number":
                    double min = Num(d, "min", 0), max = Num(d, "max", 100);
                    if (max <= min) return null;
                    // a step of its own, else a whole one - a range of less than ten needs a finer one
                    double step = Num(d, "step", max - min < 10 ? 0.1 : 1);
                    if (step <= 0) step = 1;
                    // a twenty-fifth of the range: 3 °C of a temperature's 30..110, 4 % of a percentage
                    double margin = Num(d, "margin", Math.Round((max - min) / 25 / step) * step);
                    return new Reading(id, name, names, PackageJson.GetString(d, "unit") ?? "", min, max, step, Math.Max(0, margin));
                default: return null;
            }
        }

        static double Num(Dictionary<string, object> d, string key, double fallback)
        {
            double v;
            return PackageJson.TryNumber(PackageJson.Get(d, key), out v) ? v : fallback;
        }

        /// <summary>
        /// A reading made in the app (the EC dump tool's "A reading of its own"): named in English, its id made from the name;
        /// values = a choice's names. taken = ids it may not have besides the standard signals'.
        /// </summary>
        public static Reading Make(ReadingKind kind, string name, string unit, double min, double max, IList<string> values, ICollection<string> taken)
        {
            string id = SuggestId(name, "reading", taken);
            var names = new Dictionary<string, string>(StringComparer.Ordinal);
            name = (name ?? "").Trim();
            if (kind == ReadingKind.YesNo) return new Reading(id, kind, name, names);
            if (kind == ReadingKind.Number)
            {
                double step = max - min < 10 ? 0.1 : 1;
                return new Reading(id, name, names, (unit ?? "").Trim(), min, max, step, Math.Round((max - min) / 25 / step) * step);
            }
            var list = new List<SignalValue>();
            var ids = new List<string>();
            if (values != null)
                foreach (string v in values)
                {
                    if (string.IsNullOrWhiteSpace(v)) continue;
                    string vid = SuggestId(v, "value", ids);
                    ids.Add(vid);
                    list.Add(new SignalValue(vid, v.Trim(), null, null));
                }
            return new Reading(id, name, names, list.ToArray());
        }

        /// <summary>An id from a name: "Voltage regulator temperature" gives "voltageRegulatorTemperature" - fallback where no letter is left, a number after one that is taken or a standard signal's.</summary>
        static string SuggestId(string name, string fallback, ICollection<string> taken)
        {
            var sb = new System.Text.StringBuilder();
            foreach (string word in LedMap.IdPart(name).Split('-'))
                if (word.Length > 0) sb.Append(sb.Length == 0 ? word : char.ToUpperInvariant(word[0]) + word.Substring(1));
            string id = sb.ToString();
            if (id.Length == 0 || !char.IsLetter(id[0])) id = fallback + id;
            if (id.Length > 36) id = id.Substring(0, 36);   // (40 is the rules' length: room for a number)
            string free = id;
            for (int n = 2; SignalNames.IsStandard(free) || (taken != null && taken.Contains(free)); n++) free = id + n;
            return free;
        }

        /// <summary>The entry of a package's "readings" it is written as.</summary>
        public Dictionary<string, object> ToManifest()
        {
            var d = new Dictionary<string, object>();
            d["kind"] = Kind == ReadingKind.Number ? "number" : Kind == ReadingKind.YesNo ? "yesNo" : "choice";
            d["name"] = Name;
            if (_names.Count > 0) { var n = new Dictionary<string, object>(); foreach (KeyValuePair<string, string> kv in _names) n[kv.Key] = kv.Value; d["names"] = n; }
            if (Kind == ReadingKind.Number)
            {
                if (Unit.Length > 0) d["unit"] = Unit;
                d["min"] = Min; d["max"] = Max; d["step"] = Step; d["margin"] = Margin;
            }
            if (Values != null)
            {
                var list = new List<object>();
                foreach (SignalValue v in Values) list.Add(v.ToManifest());
                d["values"] = list;
            }
            return d;
        }

        /// <summary>The readings one package declares, in its order (none: empty).</summary>
        public static List<Reading> Of(Package p)
        {
            var list = new List<Reading>();
            Dictionary<string, object> all = p != null ? PackageJson.GetObject(p.Manifest, "readings") : null;
            if (all != null)
                foreach (KeyValuePair<string, object> kv in all)
                {
                    Reading r = FromJson(kv.Key, kv.Value as Dictionary<string, object>);
                    if (r != null) list.Add(r);
                }
            return list;
        }

        /// <summary>
        /// One reading two packages declare - the EC maps of two firmware families, whose laptops have the same sensor: the
        /// first one's names, and what both can read - the wider range, the values of both (the first one's in their order,
        /// then the other's own). The rules hold the two to one kind and one unit (PackageValidator), so a profile's condition
        /// means the same on both laptops.
        /// </summary>
        Reading With(Reading other)
        {
            if (other == null || other.Kind != Kind) return this;
            if (Kind == ReadingKind.Number) return new Reading(Id, Name, _names, Unit, Math.Min(Min, other.Min), Math.Max(Max, other.Max), Math.Min(Step, other.Step), Margin);
            if (Kind != ReadingKind.Choice) return this;
            var values = new List<SignalValue>(Values);
            foreach (SignalValue v in other.Values) if (SignalValue.Find(Values, v.Id) == null) values.Add(v);
            return new Reading(Id, Name, _names, values.ToArray());
        }

        /// <summary>Adds the readings of a package to a list, one per id (With for one that is there already).</summary>
        internal static void Merge(List<Reading> into, List<Reading> more)
        {
            foreach (Reading r in more)
            {
                int i = into.FindIndex(x => x.Id == r.Id);
                if (i < 0) into.Add(r); else into[i] = into[i].With(r);
            }
        }
    }

    /// <summary>
    /// The readings the packages in use bring (Reading), by id. The app hands over its package store at its
    /// start (Use); until then - a tool, a self-test - they are the built-in packages'. Any thread.
    /// </summary>
    public static class Readings
    {
        static volatile Reading[] _all;
        static volatile Dictionary<string, Dictionary<string, SignalValue[]>> _values;   // by driver, the values its package declares for each signal (ValuesOf)

        /// <summary>The packages in use are these: their readings are the ones the app knows from now on.</summary>
        public static void Use(PackageStore store)
        {
            var list = new List<Reading>();
            var values = new Dictionary<string, Dictionary<string, SignalValue[]>>(StringComparer.Ordinal);
            if (store != null)
            {
                // only what a driver of this system reads: the Linux package's readings are no conditions on Windows
                foreach (Package p in store.All) if (SignalDrivers.RunsHere(p.Type == PackageTypes.SignalDriver ? p.Id : p.RequiresDriver)) Reading.Merge(list, Reading.Of(p));
                foreach (Package p in store.OfType(PackageTypes.SignalDriver))
                {
                    if (!SignalDrivers.RunsHere(p.Id)) continue;
                    var its = new Dictionary<string, SignalValue[]>(StringComparer.Ordinal);
                    Dictionary<string, object> standard = PackageJson.GetObject(p.Manifest, "values");
                    if (standard != null) foreach (string signal in standard.Keys) its[signal] = SignalValue.FromPackage(p, signal);
                    foreach (Reading r in OfDriver(store, p.Id)) if (r.Values != null) its[r.Id] = r.Values;
                    values[p.Id] = its;
                }
            }
            _values = values;
            _all = list.ToArray();
        }

        /// <summary>
        /// The values a signal driver's package declares for one of its enumerated signals - the standard one's ("values"), a
        /// choice of its own ("readings") -, in the order of the driver's readings; null for none. So a driver says them once,
        /// in its package.json, and needs no code for them (SignalBus.ValuesOf asks here when it has none).
        /// </summary>
        internal static SignalValue[] ValuesOf(string driverId, string signal)
        {
            if (_all == null) Use(PackageStore.BuiltIn);
            Dictionary<string, SignalValue[]> its;
            SignalValue[] v;
            return _values.TryGetValue(driverId, out its) && its.TryGetValue(signal, out v) ? v : null;
        }

        /// <summary>Every reading the packages bring - of every laptop they are for: whether one can be read here is its driver's answer (Capabilities.OfSignal).</summary>
        public static Reading[] All
        {
            get
            {
                if (_all == null) Use(PackageStore.BuiltIn);
                return _all;
            }
        }

        /// <summary>The reading with this id, or null (a standard signal, a reading of a package that is not here).</summary>
        public static Reading Find(string id)
        {
            if (id != null) foreach (Reading r in All) if (r.Id == id) return r;
            return null;
        }

        /// <summary>
        /// The readings a signal driver gives on some machine: its own package's, then those of the data packages that name it
        /// in their "requires" (msi-ec: the EC maps'), one per id. A driver adds their ids to its Signals.
        /// </summary>
        public static Reading[] OfDriver(PackageStore store, string driverId)
        {
            var list = new List<Reading>();
            if (store != null && !string.IsNullOrEmpty(driverId))
            {
                Reading.Merge(list, Reading.Of(store.Find(driverId)));
                foreach (Package p in store.All) if (p.Id != driverId && p.RequiresDriver == driverId) Reading.Merge(list, Reading.Of(p));
            }
            return list.ToArray();
        }

        /// <summary>A yes / no signal: a standard one, or a reading of that kind.</summary>
        public static bool IsYesNo(string signal)
        {
            if (SignalNames.IsYesNo(signal)) return true;
            Reading r = Find(signal);
            return r != null && r.Kind == ReadingKind.YesNo;
        }

        /// <summary>A signal whose reading is one of named values: the performance mode, or a reading of that kind.</summary>
        public static bool IsChoice(string signal)
        {
            if (SignalNames.IsEnumerated(signal)) return true;
            Reading r = Find(signal);
            return r != null && r.Kind == ReadingKind.Choice;
        }
    }
}
