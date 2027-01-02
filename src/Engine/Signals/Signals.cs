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
using System.Text;
using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.Engine
{
    // The contract between the engine and the signal drivers (docs/guides/signal-drivers.md). A signal is one reading of
    // the machine under a standard name - the processor's temperature, the Fn lock, the battery - that effects and
    // trigger conditions read without knowing where it comes from: through the bus (SignalBus.TryGet and its helpers),
    // never from a sampler of their own (the Windows readings were read past it). The "windows"
    // source is built into the engine (SystemSignals); a laptop family's own sources (e.g. the MSI embedded
    // controller) are driver packages. Two readings go past the bus on purpose, each said
    // where it is read: the trigger conditions on the power supply - the battery's charge, charging, on the mains or on
    // the battery - read Windows' power state themselves (SystemStats.ReadPower, the app's _batteryPercent / _onAc /
    // _charging), so that the change a power broadcast announces is seen at once; whether they are offered still follows
    // the bus's sources (TriggerKinds.Signals: battery, onAc, charging). And the level meter takes the mute switch of the
    // very output whose volume it shows (SystemLevels.Muted, LevelMeterEffect). This header said every reading came
    // through the bus.

    /// <summary>Whether a driver's signals can be read on this machine right now.</summary>
    public enum SignalAccess { Available, NeedsAdmin, Unavailable }

    /// <summary>
    /// One signal a driver has on this machine (Probe). Its unit went from the contract: nothing
    /// read it - a reading is in the unit of its standard name (SignalNames) -, so a driver wrote a UnitOf for nothing.
    /// </summary>
    public sealed class SignalInfo
    {
        public string Name;        // standard name: "cpuTemp"
        /// <summary>
        /// The reading was checked on a machine of this kind (an EC map's "verified"). Settings › Developers › Hardware
        /// information names a signal that was not under "not verified:" (until then nothing read it, and an
        /// unverified map read exactly like a verified one).
        /// </summary>
        public bool Verified;
        // an enumerated signal's value ids (the reading is an index into them), else null - the ones its driver declares
        // (ISignalValues; at first the engine's own list for every driver)
        public string[] Values;

        public SignalInfo(string name, bool verified, string[] values)
        {
            Name = name; Verified = verified; Values = values;
        }
    }

    /// <summary>
    /// A source of signals. Called from any thread: TryGet from the render thread every frame (it must be cheap
    /// and must not block - a driver samples in the background and hands out its last reading), the rest rarely.
    /// Members must not throw; the bus guards every call anyway.
    /// </summary>
    public interface ISignalDriver
    {
        /// <summary>The driver's id, as its package.json has it (e.g. "msi-ec").</summary>
        string Id { get; }
        /// <summary>What the driver does to the machine beyond reading (shown to the user, never blocked).</summary>
        Disclosure Disclosure { get; }
        /// <summary>The standard names this driver can provide on some machine (what the bus routes to it).</summary>
        string[] Signals { get; }
        /// <summary>
        /// Whether its signals can be read here; NeedsAdmin / Unavailable with an English reason - one sentence the pages
        /// show when the user asks why something is dimmed, in their language where the driver's own package translates it
        /// ("reasons" in its package.json; SignalDrivers.AccessOf, the one call of Access, hands it out so).
        /// It is the only reason they show: the effects and conditions no longer bring sentences of their own about where a
        /// reading comes from (they said "the laptop's embedded controller" whatever the driver).
        /// </summary>
        SignalAccess Access(out string reason);
        /// <summary>The signals this machine has (read-only, cheap: what the driver has found out by now); null while it could not look yet.</summary>
        SignalInfo[] Probe();
        /// <summary>
        /// The last reading; false when there is none (not available, not read yet, not this driver's). Asking is wanting:
        /// the driver samples what is asked for (a signal nobody asked for in about 5 s need not be read). A
        /// Want(signal) beside it went: the engine never called it, the drivers counted TryGet as wanting already.
        /// </summary>
        bool TryGet(string signal, out double value);
        /// <summary>A signal changed at once (the Fn lock was toggled): its name. Raised on any thread. The app looks again at once - it evaluates the triggers and renders (SignalBus.SignalEvent).</summary>
        event Action<string> SignalEvent;
        /// <summary>Technical state for Settings › Developers › Diagnostics and Settings › Developers › Hardware information ("Reading sources"), through SignalBus.Diagnostics; null or "" for none.</summary>
        string Diagnostics();
    }

    /// <summary>
    /// An optional part of a signal driver: options the app keeps for it in its settings (AppSettings .DriverOptions
    /// under the driver's id) - values someone set for it by hand, which only the driver understands; the app never
    /// reads them itself, never writes one on its own, and nothing here hands one back. Handed over once, right after
    /// the driver is loaded and before its first reading (an empty dictionary when there are none). A light driver
    /// finds its own in its host (DriverHost.OptionsOf). At first the app handed the MSI EC driver its learned Fn lock
    /// register by name.
    /// </summary>
    public interface IDriverOptions
    {
        void SetOptions(IDictionary<string, object> options);
    }

    /// <summary>
    /// An optional part of a signal driver: what it has to say once it is loaded - a package it could not
    /// read, say - as short English lines the app writes to the log ("Signal drivers: &lt;id&gt;: &lt;line&gt;"). Empty when all
    /// is well. The app reads them after it handed the driver its options (IDriverOptions), so a line may be about one.
    /// </summary>
    public interface IStartNotes
    {
        IList<string> StartNotes { get; }
    }

    /// <summary>
    /// One value of an enumerated signal - a performance mode: the id that readings and saved trigger
    /// conditions use ("extreme"), and its name for people, in English and in the languages its driver's package
    /// translates it into. The driver declares them (ISignalValues; its package.json's "values"), in the order of its
    /// readings; the engine knows no value of its own. At first the engine held MSI Center's four scenario names
    /// (EcScenario) for every driver, so another maker's performance modes could not be offered.
    /// </summary>
    public sealed class SignalValue
    {
        /// <summary>What a reading means and what a saved condition stores: "extreme". Never changes once a package has shipped it.</summary>
        public readonly string Id;
        /// <summary>The name in English: "Extreme Performance".</summary>
        public readonly string Name;
        /// <summary>
        /// The color that stands for the value where a key shows it, "#rrggbb" - its package's
        /// "color" -, or null: the lock-key effect's performance-mode key starts with it (the user's color wins). The
        /// driver's, like the names: the engine knows no performance mode of its own.
        /// </summary>
        public readonly string Color;
        readonly Dictionary<string, string> _names;   // translations by language code ("tr")
        readonly string[] _aliases;                   // other names people use for it (the EC dump tool reads a dump's label with them)

        public SignalValue(string id, string name, IDictionary<string, string> names, IList<string> aliases) : this(id, name, names, aliases, null) { }

        /// <param name="color">"#rrggbb", or null (anything else is taken as none)</param>
        public SignalValue(string id, string name, IDictionary<string, string> names, IList<string> aliases, string color)
        {
            Id = id ?? "";
            Name = string.IsNullOrEmpty(name) ? Id : name;
            _names = names != null ? new Dictionary<string, string>(names, StringComparer.Ordinal) : new Dictionary<string, string>(StringComparer.Ordinal);
            _aliases = aliases != null ? new List<string>(aliases).ToArray() : new string[0];
            Color = color != null && color.StartsWith("#", StringComparison.Ordinal) && EffectParams.ParseHex(color) != null ? color.ToLowerInvariant() : null;
        }

        /// <summary>The name in a language ("tr"): its package's translation, else the app's language pack's (Package.Translator), else the English name.</summary>
        public string NameIn(string language)
        {
            string n = null;
            if (language != null) _names.TryGetValue(language, out n);
            return Package.Translated(n, language, Name) ?? Name;
        }

        /// <summary>
        /// Whether a person's word means this value - a dump's label in the EC dump tool ("Extreme Performance",
        /// "extreme", "Sessiz"): its id, its English name, its name in any language its package gives, or one of its
        /// "aliases"; case and spaces do not count (TypedText.Fold: "SESSİZ" is "Sessiz" too). (until then
        /// the engine matched MSI Center's names and two synonyms of its own, "extremeperformance" and "turbo", and the
        /// tool added the app's translations.)
        /// </summary>
        public bool IsCalled(string text)
        {
            string k = Key(text);
            if (k.Length == 0) return false;
            if (k == Key(Id) || k == Key(Name)) return true;
            foreach (string n in _names.Values) if (k == Key(n)) return true;
            if (k == Key(NameIn(SignalDrivers.Language))) return true;   // as the pages show it: a name may be the language pack's
            foreach (string a in _aliases) if (k == Key(a)) return true;
            return false;
        }

        static string Key(string text) { return TypedText.Fold(text).Replace(" ", "").Trim(); }

        /// <summary>
        /// The values a signal driver's package declares for one of its enumerated signals, in their order (a reading is
        /// the index of its value), or null when it declares none:
        ///   "values": { "scenario": [ { "id": "extreme", "name": "Extreme Performance", "names": { "tr": "…" }, "aliases": ["Turbo"], "color": "#ff1e1e" }, … ] }
        /// The package rules (PackageValidator) have checked the entries; one without an id is left out here anyway.
        /// </summary>
        public static SignalValue[] FromPackage(Package package, string signal)
        {
            if (package == null || string.IsNullOrEmpty(signal)) return null;
            Dictionary<string, object> all = PackageJson.GetObject(package.Manifest, "values");
            return FromList(all != null ? PackageJson.GetArray(all, signal) : null);
        }

        /// <summary>The values of a list of them, as a package writes it - a standard signal's ("values") or a choice of its own (a reading's "values"); null for none.</summary>
        internal static SignalValue[] FromList(List<object> list)
        {
            if (list == null) return null;
            var values = new List<SignalValue>();
            foreach (object o in list)
            {
                var d = o as Dictionary<string, object>;
                string id = d != null ? PackageJson.GetString(d, "id") : null;
                if (string.IsNullOrEmpty(id)) continue;
                var names = new Dictionary<string, string>(StringComparer.Ordinal);
                Dictionary<string, object> nd = PackageJson.GetObject(d, "names");
                if (nd != null) foreach (KeyValuePair<string, object> kv in nd) { string n = kv.Value as string; if (!string.IsNullOrEmpty(n)) names[kv.Key] = n; }
                var aliases = new List<string>();
                List<object> al = PackageJson.GetArray(d, "aliases");
                if (al != null) foreach (object a in al) { string s = a as string; if (!string.IsNullOrEmpty(s)) aliases.Add(s); }
                values.Add(new SignalValue(id, PackageJson.GetString(d, "name"), names, aliases, PackageJson.GetString(d, "color")));
            }
            return values.Count > 0 ? values.ToArray() : null;
        }

        /// <summary>The value as a package writes it.</summary>
        internal Dictionary<string, object> ToManifest()
        {
            var d = new Dictionary<string, object>();
            d["id"] = Id; d["name"] = Name;
            if (_names.Count > 0) { var n = new Dictionary<string, object>(); foreach (KeyValuePair<string, string> kv in _names) n[kv.Key] = kv.Value; d["names"] = n; }
            if (_aliases.Length > 0) d["aliases"] = new List<object>(_aliases);
            if (Color != null) d["color"] = Color;
            return d;
        }

        /// <summary>The ids of values, in their order; null for none.</summary>
        public static string[] Ids(SignalValue[] values)
        {
            if (values == null) return null;
            var ids = new string[values.Length];
            for (int i = 0; i < values.Length; i++) ids[i] = values[i].Id;
            return ids;
        }

        /// <summary>The value with this id, or null.</summary>
        public static SignalValue Find(SignalValue[] values, string id)
        {
            if (values == null || id == null) return null;
            foreach (SignalValue v in values) if (v.Id == id) return v;
            return null;
        }
    }

    /// <summary>
    /// How the engine compares words people type: case aside, and the Turkish capital İ and small ı
    /// as i. ToLowerInvariant leaves İ as it is and makes I an i, so a dump named "SESSİZ" did not meet the value "Sessiz",
    /// and "Fn KİLİDİ AÇIK" and "fn kilidi açık" were two states. The one rule for the EC tools (a value's name,
    /// SignalValue.IsCalled; a dump's label, MemoryCompare.StateKey), the program conditions and the app's rules
    /// (TriggerKinds.BareProcess) and the effect list's filter (DevicePage).
    /// This named the EC tools alone; the class stays here, beside the values it began with.
    /// </summary>
    public static class TypedText
    {
        /// <summary>The text in small letters, İ and ı as i ("" for null).</summary>
        public static string Fold(string text) { return (text ?? "").Replace('İ', 'i').Replace('ı', 'i').ToLowerInvariant(); }
    }

    /// <summary>
    /// An optional part of a signal driver that gives an enumerated signal (the performance mode): the
    /// values it gives it, in the order of its readings - a reading is the index of its value. They are known without
    /// looking at the machine, also while Probe is null and without the rights to read, so that a trigger condition can
    /// offer them and a saved one can show its value; Probe's SignalInfo.Values has the same ids for the signals this
    /// machine has. A driver keeps them in its package.json ("values") and reads them with SignalValue.FromPackage.
    /// A driver whose values are its package's as they stand there needs none of this: SignalBus.ValuesOf reads
    /// the package itself. It is for one whose values depend on more than its package.
    /// </summary>
    public interface ISignalValues
    {
        /// <summary>The values of one of its enumerated signals, null for any other signal.</summary>
        SignalValue[] ValuesOf(string signal);
    }

    /// <summary>
    /// The standard signal names (docs/guides/signal-drivers.md, section 1). A reading that is none of them comes
    /// with the package that gives it (Readings).
    /// </summary>
    public static class SignalNames
    {
        // The meanings below are the standard's, the same for every driver; how one source behaves - the
        // MSI embedded controller's GPU temperature reading 0 while the chip sleeps, its performance scenarios - is its
        // driver's to say (packages/msi-ec). Until then these lines described the reference laptop.
        // the machine's own sensors and switches (a laptop family's driver reads them: e.g. msi-ec on MSI laptops)
        public const string CpuTemp = "cpuTemp";          // °C of the processor
        public const string GpuTemp = "gpuTemp";          // °C of the graphics chip
        public const string CpuFan = "cpuFan";            // % of full speed
        public const string GpuFan = "gpuFan";            // %
        public const string CoolerBoost = "coolerBoost";  // 1 = the fan boost is on: the fans at full speed (MSI calls it Cooler Boost)
        public const string Scenario = "scenario";        // the performance mode: the index of its value among the ones its driver declares (ISignalValues)
        public const string FnLock = "fnLock";            // 1 = the Fn lock is on

        // Windows (built in: SystemSignals)
        public const string CpuLoad = "cpuLoad";                  // %
        public const string MemoryLoad = "memoryLoad";            // %
        public const string GpuLoad = "gpuLoad";                  // %
        public const string DiskActivity = "diskActivity";        // % busy
        public const string NetworkDown = "networkDown";          // bytes a second
        public const string NetworkUp = "networkUp";              // bytes a second
        public const string Battery = "battery";                  // %
        public const string Charging = "charging";                // 1 / 0
        public const string OnAc = "onAc";                        // 1 = plugged in
        public const string Volume = "volume";                    // %
        public const string ScreenBrightness = "screenBrightness";// %
        public const string Mute = "mute";                        // 1 = audio muted
        public const string MicMute = "micMute";                  // 1 = microphone muted
        public const string TouchpadOff = "touchpadOff";          // 1 = the touchpad is switched off
        public const string CapsLock = "capsLock";                // 1 = on
        public const string NumLock = "numLock";
        public const string ScrollLock = "scrollLock";
        public const string MicInUse = "micInUse";                // 1 = a program records
        public const string CameraInUse = "cameraInUse";          // 1 = a program uses the camera
        public const string DgpuActive = "dgpuActive";            // 1 = the discrete graphics chip is powered

        static readonly string[] _all =
        {
            CpuTemp, GpuTemp, CpuFan, GpuFan, CoolerBoost, Scenario, FnLock,
            CpuLoad, MemoryLoad, GpuLoad, DiskActivity, NetworkDown, NetworkUp, Battery, Charging, OnAc, Volume, ScreenBrightness,
            Mute, MicMute, TouchpadOff, CapsLock, NumLock, ScrollLock, MicInUse, CameraInUse, DgpuActive
        };

        /// <summary>One of the names above: a reading of a package's own has another.</summary>
        public static bool IsStandard(string signal) { return Array.IndexOf(_all, signal) >= 0; }

        /// <summary>
        /// The standard yes / no signals (1 = on, 0 = off). The EC dump tool finds such a signal as the one
        /// bit that follows a switch; until then it knew only two of them, Cooler Boost and the Fn lock of MSI's EC.
        /// </summary>
        public static bool IsYesNo(string signal)
        {
            switch (signal)
            {
                case CoolerBoost: case FnLock: case Charging: case OnAc: case Mute: case MicMute: case TouchpadOff:
                case CapsLock: case NumLock: case ScrollLock: case MicInUse: case CameraInUse: case DgpuActive:
                    return true;
                default: return false;
            }
        }

        /// <summary>
        /// The standard enumerated signals: a reading is the index of one of the values its driver
        /// declares (ISignalValues, a package's "values"). Today the performance mode (scenario) alone - the only signal the
        /// engine reads as a value id (TriggerKinds.ChoiceSignal, SignalBus.GetChoice). The values are the driver's, but
        /// which signals have values is the standard's: the package rules refuse "values" for any other signal
        /// (PackageValidator, which repeats this list), and the EC dump tool maps no other signal as named values - a
        /// driver declaring values for the fan boost (coolerBoost) would otherwise have turned its bit into named byte
        /// values. The engine said so with SignalNames.ValuesOf until the values moved to the drivers.
        /// </summary>
        public static bool IsEnumerated(string signal) { return signal == Scenario; }
    }

    /// <summary>
    /// The signals of every driver under their standard names. Drivers are registered at start-up - the built-in
    /// "windows" source first, then the drivers of the signal driver packages (SignalDrivers.Load); a reading goes to
    /// the first registered driver that provides the signal and has a value. Any thread.
    /// </summary>
    public static class SignalBus
    {
        static readonly object _lock = new object();
        static ISignalDriver[] _drivers = new ISignalDriver[0];   // replaced as a whole: readers take the array without a lock

        /// <summary>Raised when a driver says a signal changed at once (its name). Any thread.</summary>
        public static event Action<string> SignalEvent;

        /// <summary>The registered drivers, in the order they are asked.</summary>
        public static ISignalDriver[] Drivers { get { return _drivers; } }

        /// <summary>
        /// Adds a driver (first = ask it before the others: a test's fixed readings). A driver already there is not added
        /// twice. Its event is subscribed under the bus's lock, with the list: a Register and an
        /// Unregister of one driver on two threads left a driver off the bus whose events still reached it (the += came
        /// after the other thread's -=). A driver's event add / remove must therefore not wait for anything (a field-like
        /// event's does not).
        /// </summary>
        public static void Register(ISignalDriver driver, bool first)
        {
            if (driver == null) return;
            lock (_lock)
            {
                if (Array.IndexOf(_drivers, driver) >= 0) return;
                var list = new List<ISignalDriver>(_drivers);
                if (first) list.Insert(0, driver); else list.Add(driver);
                _drivers = list.ToArray();
                try { driver.SignalEvent += OnDriverEvent; } catch { }
            }
        }

        public static void Register(ISignalDriver driver) { Register(driver, false); }

        /// <summary>
        /// Takes a driver off the bus: its event is no longer heard (unsubscribed under the bus's lock, as Register
        /// subscribes it), and its kept Probe answer goes - the cache held every driver ever asked.
        /// </summary>
        public static void Unregister(ISignalDriver driver)
        {
            if (driver == null) return;
            lock (_lock)
            {
                var list = new List<ISignalDriver>(_drivers);
                if (!list.Remove(driver)) return;
                _drivers = list.ToArray();
                try { driver.SignalEvent -= OnDriverEvent; } catch { }
            }
            lock (_probes) _probes.Remove(driver);
        }

        static void OnDriverEvent(string signal)
        {
            Action<string> h = SignalEvent;
            if (h != null) { try { h(signal); } catch { } }
        }

        static bool Provides(ISignalDriver d, string signal)
        {
            try
            {
                string[] s = d.Signals;
                return s != null && Array.IndexOf(s, signal) >= 0;
            }
            catch { return false; }
        }

        /// <summary>
        /// The engine's own Windows source: it answers its signals where no registered driver provides them - a self-test,
        /// a tool that registers no source. The app registers a Windows source first (AppContext), so there every signal
        /// is answered by the registered drivers, in their order.
        /// </summary>
        static readonly SystemSignals _windows = new SystemSignals();

        /// <summary>
        /// The newest reading of a signal (asking for it keeps it sampled); false when no driver has one. The registered
        /// drivers that provide it are asked in order, and the first with a reading answers; where none provides it, the
        /// engine's Windows source answers its own (_windows). Public: the effects and the trigger
        /// conditions read every standard signal here - the loads, the battery, the volume, the screen's brightness, the
        /// network and the disk were read from Windows' samplers past the bus, so a driver that gave one (a battery Windows
        /// does not see) was offered by the pages and never read.
        /// </summary>
        public static bool TryGet(string signal, out double value)
        {
            bool provided = false;
            foreach (ISignalDriver d in _drivers)
            {
                if (!Provides(d, signal)) continue;
                provided = true;
                try { if (d.TryGet(signal, out value)) return true; } catch { }
            }
            if (!provided && Provides(_windows, signal))
            {
                try { if (_windows.TryGet(signal, out value)) return true; } catch { }
            }
            value = 0;
            return false;
        }

        /// <summary>
        /// A percentage signal (cpuLoad, memoryLoad, gpuLoad, diskActivity, volume, screenBrightness,
        /// battery) as the fraction 0..1 the gauges draw with; -1 when no driver has a reading.
        /// </summary>
        public static double GetFraction(string signal)
        {
            double v;
            if (!TryGet(signal, out v) || double.IsNaN(v) || v < 0) return -1;
            return Math.Min(1.0, v / 100.0);
        }

        /// <summary>A reading as a whole number, or fallback.</summary>
        public static int GetInt(string signal, int fallback)
        {
            double v;
            return TryGet(signal, out v) ? (int)Math.Round(v) : fallback;
        }

        /// <summary>A yes / no signal: true when it reads 1 (false when it cannot be read).</summary>
        public static bool IsOn(string signal)
        {
            double v;
            return TryGet(signal, out v) && v >= 0.5;
        }

        /// <summary>
        /// An enumerated signal's value id ("extreme"), or "" when it cannot be read: the reading of the driver its values
        /// come from (ChoiceDriver), as the index into those values (until then into the engine's list).
        /// </summary>
        public static string GetChoice(string signal)
        {
            SignalValue[] values;
            ISignalDriver d = ChoiceDriver(signal, out values);
            if (d == null) return "";
            double v;
            try { if (!d.TryGet(signal, out v)) return ""; } catch { return ""; }
            int i = (int)Math.Round(v);
            return i >= 0 && i < values.Length ? values[i].Id : "";
        }

        /// <summary>
        /// The values of an enumerated signal (the performance mode), as the driver they come from has them
        /// (ChoiceDriver); null when none does (no such driver here: nothing to offer). What a trigger condition offers
        /// and what its saved value means come from here.
        /// </summary>
        public static SignalValue[] ValuesOf(string signal)
        {
            SignalValue[] values;
            ChoiceDriver(signal, out values);
            return values;
        }

        /// <summary>
        /// The one driver an enumerated signal's values and reading come from: the first registered
        /// driver that gives the signal and has values for it (declared, or named in its Probe) - with or without a
        /// reading. ValuesOf took that driver and GetChoice the first with a reading: with two drivers of the scenario,
        /// the first with values but no reading (without its rights), the trigger editor offered its ids while the
        /// conditions compared the other one's, and a saved condition never held. null (and no values) for none.
        /// </summary>
        static ISignalDriver ChoiceDriver(string signal, out SignalValue[] values)
        {
            foreach (ISignalDriver d in _drivers)
            {
                if (!Provides(d, signal)) continue;
                SignalValue[] v = ValuesOf(d, signal);
                if (v != null && v.Length > 0) { values = v; return d; }
            }
            values = null;
            return null;
        }

        /// <summary>
        /// One driver's values of an enumerated signal: the ones it declares (ISignalValues) or, without that,
        /// the ones its package does - known without looking at the machine -, else the ids its Probe names
        /// (SignalInfo.Values; their names are then the ids); null for none.
        /// </summary>
        public static SignalValue[] ValuesOf(ISignalDriver d, string signal)
        {
            if (d == null || string.IsNullOrEmpty(signal)) return null;
            var declared = d as ISignalValues;
            if (declared != null)
            {
                SignalValue[] v = null;
                try { v = declared.ValuesOf(signal); } catch { }
                if (v != null && v.Length > 0) return v;
            }
            SignalValue[] packages = Readings.ValuesOf(SignalDrivers.SafeId(d), signal);
            if (packages != null) return packages;
            SignalInfo[] here = ProbeOf(d);
            if (here == null) return null;
            foreach (SignalInfo info in here)
            {
                if (info == null || info.Name != signal || info.Values == null || info.Values.Length == 0) continue;
                var plain = new SignalValue[info.Values.Length];
                for (int i = 0; i < plain.Length; i++) plain[i] = new SignalValue(info.Values[i], null, null, null);
                return plain;
            }
            return null;
        }

        const int ProbeCacheMs = 2000;
        static readonly Dictionary<ISignalDriver, KeyValuePair<long, SignalInfo[]>> _probes = new Dictionary<ISignalDriver, KeyValuePair<long, SignalInfo[]>>();

        /// <summary>A driver's Probe(), kept for two seconds (a page asks for every row it builds); null = it could not look yet.</summary>
        public static SignalInfo[] ProbeOf(ISignalDriver d)
        {
            if (d == null) return null;
            long now = Ticks.Now;
            lock (_probes)
            {
                KeyValuePair<long, SignalInfo[]> hit;
                if (_probes.TryGetValue(d, out hit) && Ticks.Since(hit.Key, now) < ProbeCacheMs) return hit.Value;   // Ticks.Since: a probe 25 days old is old, not "a moment ago"
            }
            SignalInfo[] info;
            try { info = d.Probe(); } catch { info = null; }
            lock (_probes) _probes[d] = new KeyValuePair<long, SignalInfo[]>(now, info);
            return info;
        }

        /// <summary>Every driver's diagnostics, one block each.</summary>
        public static string Diagnostics()
        {
            var blocks = new List<string>();
            foreach (ISignalDriver d in _drivers)
            {
                string block = Describe(d);
                if (block.Length > 0) blocks.Add(block);
            }
            return string.Join("\n", blocks.ToArray());
        }

        /// <summary>
        /// What a driver says of itself, whether it only reads the machine, and which of its readings it has not
        /// checked on a machine of this kind. A Disclosure that throws is not known: "only reads" would be
        /// a promise the app cannot make.
        /// </summary>
        static string Describe(ISignalDriver d)
        {
            string text;
            // the id guarded too: a driver whose Diagnostics and Id both threw made the bus throw
            try { text = d.Diagnostics(); } catch (Exception ex) { text = SignalDrivers.SafeId(d) + ": " + ex.Message; }
            if (string.IsNullOrEmpty(text)) return "";
            string does;
            try { does = d.Disclosure == Disclosure.None ? "only reads" : "also writes to the machine"; } catch { does = "does not say whether it writes to the machine"; }
            SignalInfo[] here = ProbeOf(d);
            SignalInfo[] guessed = here == null ? new SignalInfo[0] : Array.FindAll(here, s => s != null && !s.Verified);
            return text.TrimEnd() + "\n  " + does + (guessed.Length > 0 ? "\n  not verified: " + string.Join(", ", Array.ConvertAll(guessed, s => s.Name)) : "");
        }

        /// <summary>App exit: every driver that holds something (a WMI watcher, a thread) lets go of it.</summary>
        public static void Shutdown()
        {
            foreach (ISignalDriver d in _drivers)
            {
                var disposable = d as IDisposable;
                if (disposable != null) { try { disposable.Dispose(); } catch { } }
            }
        }
    }
}
