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
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.Versioning;
using System.Threading;
using RgbManagerForMsiLaptops.Core;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.Packages.MsiEcLinux
{
    /// <summary>
    /// The readings of an MSI laptop's embedded controller on Linux: the files of the msi-ec kernel driver
    /// (github.com/BeardOverflow/msi-ec), which a Linux computer has under /sys/devices/platform/msi-ec
    /// once that driver is installed and knows the laptop's firmware. Temperatures and fan speeds, Cooler Boost, the shift mode
    /// (the performance mode, by the kernel driver's words: eco, comfort, sport, turbo), the fan mode, Super Battery and the
    /// webcam's switch. READ ONLY: those files can be written as well, and this driver never does - as the Windows one
    /// (packages/msi-ec), which reads the same controller through MSI's WMI channel, it changes nothing of the machine.
    /// Every reading is a file read of a few bytes, once a second while somebody wants it.
    /// </summary>
    [SupportedOSPlatform("linux")]
    public sealed class MsiEcLinuxDriver : ISignalDriver, IDisposable
    {
        public const string PackageId = "msi-ec-linux";

        // the package's own readings (package.json, "readings")
        const string FanMode = "fanMode", SuperBattery = "superBattery", WebcamOn = "webcamOn";

        const string NotLoadedReason = "The msi-ec kernel driver is not loaded: it gives these readings once it is installed and knows this laptop (github.com/BeardOverflow/msi-ec).";

        /// <summary>Each signal's file under the kernel driver's folder.</summary>
        static readonly Dictionary<string, string> Files = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { SignalNames.CpuTemp, "cpu/realtime_temperature" },
            { SignalNames.GpuTemp, "gpu/realtime_temperature" },
            { SignalNames.CpuFan, "cpu/realtime_fan_speed" },
            { SignalNames.GpuFan, "gpu/realtime_fan_speed" },
            { SignalNames.CoolerBoost, "cooler_boost" },
            { SignalNames.Scenario, "shift_mode" },
            { FanMode, "fan_mode" },
            { SuperBattery, "super_battery" },
            { WebcamOn, "webcam" }
        };
        static readonly string[] Provided = new List<string>(Files.Keys).ToArray();

        /// <summary>The words the kernel driver writes for the shift modes and the fan modes, in the order of package.json's values (the names the app shows are there).</summary>
        static readonly string[] ShiftModes = { "eco", "comfort", "sport", "turbo" }, FanModes = { "auto", "silent", "basic", "advanced" };

        const int SampleMs = 1000, WantedForMs = 5000;

        readonly string _root;
        readonly object _lock = new object();
        readonly Dictionary<string, double> _last = new Dictionary<string, double>(StringComparer.Ordinal);
        readonly Dictionary<string, long> _wanted = new Dictionary<string, long>(StringComparer.Ordinal);
        readonly HashSet<string> _tried = new HashSet<string>(StringComparer.Ordinal), _found = new HashSet<string>(StringComparer.Ordinal);
        readonly Thread _thread;
        volatile bool _stop;

        public MsiEcLinuxDriver() : this("/sys/devices/platform/msi-ec") { }

        /// <summary>The kernel driver's files in another folder: the loop self-test's made-up ones.</summary>
        MsiEcLinuxDriver(string root)
        {
            _root = root;
            _thread = new Thread(Sample) { IsBackground = true, Name = PackageId + " sampler" };
            _thread.Start();
        }

        public string Id { get { return PackageId; } }
        public Disclosure Disclosure { get { return Disclosure.None; } }
        public string[] Signals { get { return Provided; } }
        public event Action<string> SignalEvent { add { } remove { } }

        public SignalAccess Access(out string reason)
        {
            if (Directory.Exists(_root)) { reason = ""; return SignalAccess.Available; }
            reason = NotLoadedReason;
            return SignalAccess.Unavailable;
        }

        public SignalInfo[] Probe()
        {
            lock (_lock)
            {
                var list = new List<SignalInfo>();
                foreach (string s in Provided) if (!_tried.Contains(s) || _found.Contains(s)) list.Add(new SignalInfo(s, false, null));
                return list.ToArray();
            }
        }

        public bool TryGet(string signal, out double value)
        {
            if (Array.IndexOf(Provided, signal) >= 0) lock (_lock) _wanted[signal] = Ticks.Now;
            lock (_lock) return _last.TryGetValue(signal, out value);
        }

        public string Diagnostics()
        {
            lock (_lock)
            {
                var parts = new List<string>();
                foreach (KeyValuePair<string, double> kv in _last) parts.Add(kv.Key + " " + kv.Value.ToString("0.#", CultureInfo.InvariantCulture));
                return PackageId + ": " + (Directory.Exists(_root) ? (parts.Count > 0 ? string.Join(", ", parts.ToArray()) : "no reading yet") : "the kernel driver is not loaded (" + _root + ")");
            }
        }

        public void Dispose() { _stop = true; }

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
                    bool ok;
                    try { ok = Read(s, out v); }
                    catch (Exception) { ok = false; v = 0; }   // a file that is not there or cannot be read: no reading, never a crash
                    lock (_lock)
                    {
                        _tried.Add(s);
                        if (ok) { _last[s] = v; _found.Add(s); } else _last.Remove(s);
                    }
                }
                Thread.Sleep(SampleMs);
            }
        }

        /// <summary>
        /// One signal from its file, in its unit: degrees Celsius; per cent of full speed (the kernel driver gives up to 150 on
        /// some laptops: full speed and more are 100); 1 / 0 for "on" / "off"; the index of a mode among its words. A word the
        /// kernel driver did not name ("unspecified", a firmware's own mode) is no reading. Read only.
        /// </summary>
        bool Read(string signal, out double value)
        {
            value = 0;
            string text = File.ReadAllText(Path.Combine(_root, Files[signal])).Trim();
            switch (signal)
            {
                case SignalNames.CoolerBoost: case SuperBattery: case WebcamOn:
                    if (text == "on") { value = 1; return true; }
                    if (text == "off") return true;
                    return false;
                case SignalNames.Scenario: return Index(ShiftModes, text, out value);
                case FanMode: return Index(FanModes, text, out value);
                default:
                    double v;
                    if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return false;
                    value = signal == SignalNames.CpuFan || signal == SignalNames.GpuFan ? Math.Max(0, Math.Min(100, v)) : v;
                    return true;
            }
        }

        static bool Index(string[] words, string text, out double value)
        {
            int i = Array.IndexOf(words, text);
            value = i;
            return i >= 0;
        }
    }
}
