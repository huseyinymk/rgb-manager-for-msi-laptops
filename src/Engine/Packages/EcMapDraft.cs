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

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>How an EC map entry reads its byte.</summary>
    public enum EcEntryKind
    {
        /// <summary>The byte is the value: a temperature, a fan speed.</summary>
        Number,
        /// <summary>One bit says yes or no: a standard yes / no signal (SignalNames.IsYesNo) - the fan boost, the Fn lock.</summary>
        Bit,
        /// <summary>Byte values that mean the values its driver declares: the performance mode (scenario).</summary>
        Values
    }

    /// <summary>
    /// One signal of an EC map being made (an entry of an ecMap package's "signals", docs/guides/ec-maps.md): where it lives and how its
    /// byte reads. "Verified" when the tool saw its byte follow the change - it differs between the
    /// two dumps compared -; an entry made from a byte that did not change is not (the tool makes one for a number or
    /// the scenario, which may still live there), and says so: in the map it writes and in its list.
    /// </summary>
    public sealed class EcMapEntry
    {
        /// <summary>A standard signal name: "coolerBoost".</summary>
        public string Signal = "";
        public int Address = -1;
        /// <summary>A yes / no signal: its bit (0..7) and the bit's value when it is on; -1 = not a bit.</summary>
        public int Bit = -1;
        public int On = 1;
        /// <summary>A number's unit ("°C", "%"), "" for none.</summary>
        public string Unit = "";
        /// <summary>An enumerated signal: byte value → name, in the order they were seen.</summary>
        public readonly List<KeyValuePair<int, string>> Values = new List<KeyValuePair<int, string>>();
        /// <summary>The byte was seen to follow the change (Suggest sets it): the map's "verified".</summary>
        public bool Verified = true;

        /// <summary>Made by Suggest and Clone only.</summary>
        EcMapEntry() { }

        /// <summary>
        /// How a signal reads: a standard enumerated signal whose driver declares values (values: SignalBus.ValuesOf of
        /// the map's driver) names values, a standard yes / no signal is a bit, the rest are numbers. The rule
        /// is the standard vocabulary's and the driver's: until then it knew MSI's EC - Cooler Boost and the Fn lock as its
        /// two bits, the scenario's values as the engine's own. own = the reading of the map's own it is (what the
        /// package says it is), null for a standard signal.
        /// </summary>
        public static EcEntryKind KindOf(string signal, SignalValue[] values, Reading own = null)
        {
            if (own != null) return own.Kind == ReadingKind.Choice ? EcEntryKind.Values : own.Kind == ReadingKind.YesNo ? EcEntryKind.Bit : EcEntryKind.Number;
            // only an enumerated signal (SignalNames.IsEnumerated) takes the declared values: values a
            // driver's code hands out for another signal - the fan boost (coolerBoost) - must not turn its one bit into named bytes
            if (SignalNames.IsEnumerated(signal) && values != null && values.Length > 0) return EcEntryKind.Values;
            if (SignalNames.IsYesNo(signal)) return EcEntryKind.Bit;
            return EcEntryKind.Number;
        }

        /// <summary>The unit a number signal is written in: °C for the temperatures, % for the fans.</summary>
        public static string UnitOf(string signal)
        {
            if (signal == SignalNames.CpuTemp || signal == SignalNames.GpuTemp) return "°C";
            if (signal == SignalNames.CpuFan || signal == SignalNames.GpuFan) return "%";
            return "";
        }

        /// <summary>
        /// The entry a change suggests for a signal, or null with why: a sentence the EC dump tool shows through the language
        /// pack (it was English text, and the tool wrote the same sentences a second time to show them
        /// translated - the copy shown was the one no check read). A yes / no signal needs exactly one
        /// changed bit, and "on" is the bit in the dump after the change (the tool compares the state without the thing
        /// with the state with it). An enumerated signal's values - the ones its driver declares (values) - come from
        /// the dumps named after them ("extreme", "Balanced", "Super Battery", a translation: SignalValue.IsCalled):
        /// each such dump gives its byte at the address. own = the reading of the map's own it is (KindOf), whose values are its.
        /// </summary>
        public static EcMapEntry Suggest(string signal, MemoryChange change, IList<MemoryDump> dumps, SignalValue[] values, out Sentence why, Reading own = null)
        {
            if (own != null) values = own.Values;
            why = null;
            if (string.IsNullOrEmpty(signal) || change == null) { why = new Sentence("Choose a changed byte and a signal."); return null; }
            var e = new EcMapEntry();
            e.Signal = signal;
            e.Address = change.Address;
            e.Verified = change.Before != change.After;   // seen to follow the change, or chosen where nothing changed
            switch (KindOf(signal, values, own))
            {
                case EcEntryKind.Bit:
                    {
                        int bit = change.SingleBit;
                        if (bit < 0)
                        {
                            why = new Sentence("More than one bit of {0} changed ({1} → {2}): a yes / no signal is one bit.", Hex(change.Address), MemoryDump.Hex2(change.Before), MemoryDump.Hex2(change.After));
                            return null;
                        }
                        e.Bit = bit;
                        e.On = (change.After >> bit) & 1;
                        break;
                    }
                case EcEntryKind.Values:
                    {
                        if (dumps != null)
                            foreach (MemoryDump d in dumps)
                            {
                                string name = ValueName(values, d.Label);
                                int b = d.At(change.Address);
                                if (name == null || b < 0) continue;
                                bool known = false;
                                foreach (KeyValuePair<int, string> kv in e.Values) if (kv.Key == b) known = true;
                                if (!known) e.Values.Add(new KeyValuePair<int, string>(b, name));
                            }
                        if (e.Values.Count == 0)
                        {
                            var names = new List<string>();
                            foreach (SignalValue v in values) names.Add(v.Name);
                            // (the values by their English names: the tool fills the place with the names the driver's package gives in the language in use)
                            why = new Sentence("Name the dumps after the values ({0}): each one gives its value.", string.Join(", ", names.ToArray()));
                            return null;
                        }
                        break;
                    }
                default:
                    e.Unit = UnitOf(signal);
                    break;
            }
            return e;
        }

        /// <summary>
        /// The value id a dump's label means ("Extreme Performance", "extreme" or "Ekstrem Performans" → extreme), or null:
        /// the words are the driver's (SignalValue.IsCalled - its package's names, translations and aliases).
        /// </summary>
        static string ValueName(SignalValue[] values, string label)
        {
            string k = MemoryCompare.StateKey(label);
            if (k.Length == 0 || values == null) return null;
            foreach (SignalValue v in values) if (v.IsCalled(k)) return v.Id;
            return null;
        }

        /// <summary>The entry as the package writes it under "signals".</summary>
        public Dictionary<string, object> ToManifest()
        {
            var d = new Dictionary<string, object>();
            d["address"] = Hex(Address);
            if (Bit >= 0) { d["bit"] = Bit; d["on"] = On; }
            if (Unit.Length > 0) d["unit"] = Unit;
            if (Values.Count > 0)
            {
                var list = new List<object>();
                foreach (KeyValuePair<int, string> kv in Values)
                {
                    var v = new Dictionary<string, object>();
                    v["value"] = Hex(kv.Key); v["name"] = kv.Value;
                    list.Add(v);
                }
                d["values"] = list;
            }
            d["verified"] = Verified;
            return d;
        }

        /// <summary>One line for the tool's list: "coolerBoost: 0x98 bit 7 (on = 1)".</summary>
        public string Describe()
        {
            var sb = new StringBuilder();
            sb.Append(Signal).Append(": ").Append(Hex(Address));
            if (Bit >= 0) sb.Append(" bit ").Append(Bit).Append(" (on = ").Append(On).Append(')');
            else if (Values.Count > 0)
            {
                var parts = new List<string>();
                foreach (KeyValuePair<int, string> kv in Values) parts.Add(Hex(kv.Key) + " " + kv.Value);
                sb.Append(" (").Append(string.Join(", ", parts.ToArray())).Append(')');
            }
            else if (Unit.Length > 0) sb.Append(" (").Append(Unit).Append(')');
            return sb.ToString();
        }

        /// <summary>An address as the maps write it: "0x98".</summary>
        public static string Hex(int address) { return "0x" + Math.Max(0, address).ToString("X2", CultureInfo.InvariantCulture); }

        public EcMapEntry Clone()
        {
            var e = new EcMapEntry();
            e.Signal = Signal; e.Address = Address; e.Bit = Bit; e.On = On; e.Unit = Unit; e.Verified = Verified;
            e.Values.AddRange(Values);
            return e;
        }
    }

    /// <summary>
    /// An EC map being made by the EC dump tool: the firmware family it was read on and the signals found,
    /// as an ecMap package (docs/guides/ec-maps.md) for the signal driver whose memory was read - to install here, or to save as a file
    /// and send. The rules are the package validator's; Problems adds what the tool asks before that.
    /// </summary>
    public sealed class EcMapDraft
    {
        public string PackageId = "", Name = "", Version = "1.0.0", Description = "";   // (no author: the tool asks for none, the field was never set)
        /// <summary>The signal driver that reads the memory ("msi-ec") and the version it needs.</summary>
        public string DriverId = "", DriverMinVersion = "1.0.0";
        /// <summary>
        /// The texts the firmware string starts with on the machines the map fits ("1A2BIMS"). The EC dump tool offers the
        /// family the memory's driver reads in the string it was read on (IFirmwareFamily: the engine
        /// guessed it with MSI's rule for every driver).
        /// </summary>
        public readonly List<string> Firmware = new List<string>();
        /// <summary>One entry a signal, in the order they were added.</summary>
        public readonly List<EcMapEntry> Entries = new List<EcMapEntry>();
        /// <summary>The readings made for this map in the tool: the package declares the ones that have an entry.</summary>
        public readonly List<Reading> Own = new List<Reading>();

        /// <summary>The reading a signal's name is beside the standard ones: one made here, else one a package in use brings; null for a standard signal.</summary>
        public Reading OwnOf(string signal) { return Own.Find(r => r.Id == signal) ?? Readings.Find(signal); }

        /// <summary>An id for the map of a firmware family: "ecmap-1a2bims" (at most the rules' length, as LedMap.SuggestId).</summary>
        public static string SuggestId(string prefix)
        {
            string part = LedMap.IdPart(prefix);
            string id = "ecmap-" + (part.Length > 0 ? part : "new");
            return id.Length > PackageValidator.MaxIdLength ? id.Substring(0, PackageValidator.MaxIdLength).TrimEnd('-') : id;
        }

        /// <summary>A name for the map: "EC map 1A2BIMS (Prima 16 HX 1ABC)".</summary>
        public static string SuggestName(string prefix, string product)
        {
            string n = "EC map " + (string.IsNullOrEmpty(prefix) ? "(new)" : prefix);
            if (!string.IsNullOrEmpty(product)) n += " (" + product.Trim() + ")";
            return n;
        }

        public EcMapEntry Find(string signal)
        {
            foreach (EcMapEntry e in Entries) if (e.Signal == signal) return e;
            return null;
        }

        /// <summary>Adds an entry, or replaces the one of its signal (a signal lives in one place).</summary>
        public void Set(EcMapEntry entry)
        {
            if (entry == null) return;
            for (int i = 0; i < Entries.Count; i++)
                if (Entries[i].Signal == entry.Signal) { Entries[i] = entry; return; }
            Entries.Add(entry);
        }

        /// <summary>
        /// What must be filled before the map can be saved, empty = nothing: sentences the EC dump tool shows through the
        /// language pack. They were English strings the tool matched one by one with its own copies to
        /// translate them: a sentence changed or added here stayed English on the tool, and no check saw it (the language
        /// check reads a text in a call of the pack or in a "new Sentence").
        /// </summary>
        public List<Sentence> Problems()
        {
            var errors = new List<Sentence>();
            // the package rules' own test of an id (it was LedMap's copy of it).
            // an id too long is told its length, as the LED mapping tool's is (LedMap.Problems): the map id is typed
            // freely, and one of 61 characters was told it had letters it may not have
            // an id that is a name Windows keeps for a device is told so (the LED mapping tool's too)
            if (!PackageValidator.IsPackageId(PackageId))
                errors.Add(PackageId != null && PackageId.Length > PackageValidator.MaxIdLength
                           ? new Sentence("The map id is at most {0} characters long.", PackageValidator.MaxIdLength)
                           : PackageValidator.IsDeviceId(PackageId)
                           ? new Sentence("The map id is a name Windows keeps for a device: choose another one.")
                           : new Sentence("Give the map an id of small letters, digits and dashes (\"ecmap-1a2bims\")."));
            if (Name.Trim().Length == 0) errors.Add(new Sentence("Give the map a name."));
            if (DriverId.Length == 0) errors.Add(new Sentence("The map needs the id of the driver that reads the memory."));
            bool fw = false;
            foreach (string f in Firmware) if (!string.IsNullOrEmpty(f) && f.Trim().Length > 0) fw = true;
            if (!fw) errors.Add(new Sentence("Name the firmware the map fits: the text its version starts with (\"1A2BIMS\")."));
            if (Entries.Count == 0) errors.Add(new Sentence("Add at least one signal: choose a changed byte and the signal it is."));
            return errors;
        }

        /// <summary>package.json of the map (type ecMap): id, name, version, the driver it needs, the firmware and the signals.</summary>
        Dictionary<string, object> ToManifest()
        {
            var m = new Dictionary<string, object>();
            m["id"] = PackageId;
            m["type"] = PackageTypes.EcMap;
            m["name"] = Name.Trim();
            m["version"] = Version.Length > 0 ? Version : "1.0.0";
            if (DriverId.Length > 0) m["requires"] = Package.RequiresManifest(DriverId, DriverMinVersion);   // one writer of the block, as the LED mapping tool's
            var fw = new List<object>();
            foreach (string f in Firmware) if (!string.IsNullOrEmpty(f) && f.Trim().Length > 0) fw.Add(f.Trim());
            m["firmware"] = fw;
            if (Description.Trim().Length > 0) m["description"] = Description.Trim();
            // every reading beside the standard ones is declared in the map that places it - one that another
            // laptop's map brings as well, so that the map stands alone
            var readings = new Dictionary<string, object>();
            foreach (EcMapEntry e in Entries) { Reading own = OwnOf(e.Signal); if (own != null) readings[e.Signal] = own.ToManifest(); }
            if (readings.Count > 0) m["readings"] = readings;
            var signals = new Dictionary<string, object>();
            foreach (EcMapEntry e in Entries) signals[e.Signal] = e.ToManifest();
            m["signals"] = signals;
            return m;
        }

        /// <summary>package.json as text.</summary>
        public string ToJson() { return PackageJson.Write(ToManifest()); }

        /// <summary>The package's one file.</summary>
        public Dictionary<string, byte[]> Files()
        {
            var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            files["package.json"] = new UTF8Encoding(false).GetBytes(ToJson());
            return files;
        }

        /// <summary>The map as a package (a user's), its one file in memory - for the validator and an export.</summary>
        public Package ToPackage()
        {
            Dictionary<string, byte[]> files = Files();
            string json = new UTF8Encoding(false).GetString(files["package.json"]);
            // the reader gives package.json's own bytes, as LedMap.ToPackage does (an export writes them as they are)
            return Package.FromJson(json, PackageSource.User, "EC dump tool", delegate(string name)
            {
                byte[] b;
                return name != null && files.TryGetValue(name, out b) ? b : null;
            });
        }

        /// <summary>The package rules (PackageValidator) on the map among the packages in use (the driver must be there): the validator's sentences about it, empty = none.</summary>
        public List<string> Validate(PackageStore store)
        {
            Package p;
            try { p = ToPackage(); }
            catch (Exception ex) { return new List<string> { "The package could not be made: " + ex.Message }; }
            return PackageValidator.ValidateAmong(p, store != null ? store.All : null);   // one copy of "the rules among the packages in use"
        }
    }
}
