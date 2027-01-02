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
using System.Threading;
using RgbManagerForMsiLaptops.Core;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.Packages.TemplateSignal
{
    /// <summary>
    /// TEMPLATE (docs/guides/signal-drivers.md): a signal driver - a source of readings that the effects (a temperature
    /// gauge) and the trigger conditions ("while the processor is at or above 80 degrees") use under their standard names
    /// (SignalNames) or, for what no standard name is for, under an id its package declares ("readings"). It reads the
    /// signals somebody wants on a thread of its own, once a second, and hands out the last reading without waiting:
    /// TryGet is called from the render thread, every frame. A signal nobody asked for in five seconds is not read any
    /// more. At the app's exit it stops its thread (IDisposable).
    ///
    /// Copy the folder to packages/&lt;your-driver-id&gt;/, rename the namespace, the class and the id - or let
    /// tools/new-driver.ps1 do all of it -, and fill in the TODO parts. As it is, ReadNow reads nothing: the template gives
    /// no reading until you write where yours come from. The build compiles this file against the engine every time, so
    /// the template always matches the engine.
    /// </summary>
    public sealed class TemplateSignalDriver : ISignalDriver, IDisposable
    {
        // TODO: your driver's id - the same string as "id" in package.json. Public and const: the app reads it before it
        // makes the driver, and does not make it at all when that package is missing (SignalDrivers)
        public const string PackageId = "template-signal-driver";

        // TODO: a reading of your own. Its id is a key of package.json's "readings", which says what it is (a number in a
        // unit, yes / no, or one of named values), what people call it and its range: the trigger conditions and the
        // Laptop reading effect offer it by that. No standard name missing? Take it out, here and there.
        const string VrmTemp = "vrmTemp";

        // TODO: the names your source can give: standard ones (SignalNames) and your package's readings - the bus asks you
        // for these, and only these
        static readonly string[] Provided = { SignalNames.CpuTemp, SignalNames.CpuFan, VrmTemp };

        const int SampleMs = 1000;      // how often a wanted signal is read
        const int WantedForMs = 5000;   // a signal nobody asked for in this long is not read any more

        readonly object _lock = new object();
        readonly Dictionary<string, double> _last = new Dictionary<string, double>(StringComparer.Ordinal);   // the last reading of each signal
        readonly Dictionary<string, long> _wanted = new Dictionary<string, long>(StringComparer.Ordinal);       // when each was last asked for (Ticks.Now)
        readonly HashSet<string> _tried = new HashSet<string>(StringComparer.Ordinal);                        // read at least once, with or without a reading
        readonly HashSet<string> _found = new HashSet<string>(StringComparer.Ordinal);                        // gave a reading at least once
        readonly Thread _thread;
        volatile bool _stop;
        string _error = "";

        /// <summary>
        /// The engine makes the driver by reflection, once, at the start: a public constructor taking the package store
        /// (to read data packages made for your driver, as the MSI EC driver reads its EC maps) or one without parameters.
        /// It must return at once and must not throw: start the slow work on your thread.
        /// </summary>
        public TemplateSignalDriver(PackageStore store)
        {
            _thread = new Thread(Sample);
            _thread.IsBackground = true;   // it never keeps the app from exiting
            _thread.Name = PackageId + " sampler";
            _thread.Start();
        }

        public string Id { get { return PackageId; } }

        /// <summary>What the driver does to the machine beyond reading: nothing (shown to the user, never blocked).</summary>
        public Disclosure Disclosure { get { return Disclosure.None; } }

        public string[] Signals { get { return Provided; } }

        /// <summary>
        /// A reading that changed at once and must be seen now (the Fn lock was toggled): its name, on any thread. Most
        /// readings need none - they follow within SampleMs, as the template's do: it raises none, and keeps no
        /// handler. TODO: a driver of a switch the user flips (a Fn lock, a mode key) declares the event as a field
        /// ("public event Action&lt;string&gt; SignalEvent;") and raises it when the switch's reading changes - the
        /// msi-ec driver does for the Fn lock (docs/guides/signal-drivers.md, section 3, shows how).
        /// </summary>
        public event Action<string> SignalEvent { add { } remove { } }

        /// <summary>
        /// Whether the signals can be read here. TODO: NeedsAdmin or Unavailable, with an English reason, when your source
        /// cannot be read - one sentence the app shows when the user clicks what is dimmed ("Reading the vendor's sensors
        /// needs administrator rights."): it is the only explanation the pages give. Keep it in a constant whose name ends
        /// in "Reason", and translate it in package.json's "reasons" (the guide's section 2): the app's language pack keeps
        /// no driver's sentence.
        /// </summary>
        public SignalAccess Access(out string reason)
        {
            reason = "";
            return SignalAccess.Available;
        }

        /// <summary>
        /// The signals this machine has, as far as the driver knows: one not tried yet counts (its first reading will tell),
        /// one that never gave a reading does not - the pages then hide what needs it. Cheap: no reading here. (null would
        /// say "could not look yet".) The second argument says whether the reading was checked on a machine of this kind:
        /// the template's are not - Settings > Developers > Hardware information says so -; set it once you have checked yours.
        /// The last one is null: the values of an enumerated signal (a performance mode, a choice of your own) are the ones
        /// package.json declares ("values", "readings"). A reading is in the unit of its standard name (SignalNames), or of
        /// package.json's "readings": there is no unit to give.
        /// </summary>
        public SignalInfo[] Probe()
        {
            lock (_lock)
            {
                var list = new List<SignalInfo>();
                foreach (string s in Provided)
                    if (!_tried.Contains(s) || _found.Contains(s)) list.Add(new SignalInfo(s, false, null));
                return list.ToArray();
            }
        }

        /// <summary>Somebody reads this signal (TryGet calls it): keep reading it.</summary>
        void Want(string signal)
        {
            if (Array.IndexOf(Provided, signal) < 0) return;
            lock (_lock) _wanted[signal] = Ticks.Now;
        }

        /// <summary>The last reading, without waiting (the render thread asks every frame); asking keeps the signal read.</summary>
        public bool TryGet(string signal, out double value)
        {
            Want(signal);
            lock (_lock) return _last.TryGetValue(signal, out value);
        }

        /// <summary>A line for Settings > Developers > Hardware information ("Reading sources") and the diagnostics.</summary>
        public string Diagnostics()
        {
            lock (_lock)
            {
                var parts = new List<string>();
                foreach (KeyValuePair<string, double> kv in _last) parts.Add(kv.Key + " " + kv.Value.ToString("0.#", CultureInfo.InvariantCulture));
                return PackageId + ": " + (parts.Count > 0 ? string.Join(", ", parts.ToArray()) : "no reading") + (_error.Length > 0 ? " (" + _error + ")" : "");
            }
        }

        /// <summary>The app's exit: the sampling thread ends after its current round.</summary>
        public void Dispose() { _stop = true; }

        /// <summary>The sampling thread: every SampleMs, each signal wanted in the last WantedForMs is read.</summary>
        void Sample()
        {
            while (!_stop)
            {
                long now = Ticks.Now;
                var due = new List<string>();
                lock (_lock) foreach (KeyValuePair<string, long> kv in _wanted) if (Ticks.Since(kv.Value, now) < WantedForMs) due.Add(kv.Key);
                foreach (string s in due)
                {
                    double v;
                    string why;
                    bool ok;
                    try { ok = ReadNow(s, out v, out why); }
                    catch (Exception ex) { ok = false; v = 0; why = ex.Message; }   // a failed read is no reading, never a crash
                    lock (_lock)
                    {
                        _tried.Add(s);
                        if (ok) { _last[s] = v; _found.Add(s); _error = ""; }
                        else { _last.Remove(s); _error = why ?? ""; }
                    }
                }
                Thread.Sleep(SampleMs);
            }
        }

        /// <summary>
        /// TODO: read one signal now from your source - READ ONLY: nothing here may change the machine. value is in the
        /// signal's unit (degrees Celsius, per cent, 1 / 0 for a yes / no signal, the index of an enumerated one's
        /// value). false = no reading (why says why, in English, for the diagnostics). It runs on the sampling thread: it
        /// may take a few milliseconds, never seconds.
        /// </summary>
        static bool ReadNow(string signal, out double value, out string why)
        {
            value = 0;
            why = "the template reads nothing";
            return false;
        }
    }
}
