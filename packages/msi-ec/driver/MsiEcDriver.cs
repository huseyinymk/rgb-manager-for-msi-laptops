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
using System.Text;
using System.Threading;
using RgbManagerForMsiLaptops.Core;
using RgbManagerForMsiLaptops.Engine;
using RgbManagerForMsiLaptops.Packages.MsiAcpi;

namespace RgbManagerForMsiLaptops.Packages.MsiEc
{
    /// <summary>Where the msi-ec driver reads the controller: MSI's ACPI-WMI channel in the app, a table of bytes in the self-test.</summary>
    public interface IEcReader
    {
        /// <summary>Get_EC's firmware string ("15M1IMS2.112 (flag 0x..)"), or null when it cannot be read.</summary>
        string Firmware();
        /// <summary>One byte of EC RAM, -1 when it cannot be read.</summary>
        int ReadByte(int address);
        /// <summary>Why the last call failed ("" while everything works).</summary>
        string LastError { get; }
        /// <summary>MSI's hotkey notifications (the MSIEvt code); a reader without them never raises it.</summary>
        event Action<uint> Event;
    }

    /// <summary>The app's reader: MsiWmi's Get_EC and Get_Data (package msi-acpi).</summary>
    public sealed class WmiEcReader : IEcReader
    {
        public string Firmware() { return MsiWmi.EcInfo(); }
        public int ReadByte(int address) { return MsiWmi.ReadEc(address); }
        public string LastError { get { return MsiWmi.LastError; } }
        public event Action<uint> Event { add { MsiWmi.Event += value; } remove { MsiWmi.Event -= value; } }
    }

    /// <summary>
    /// The msi-ec signal driver (docs/guides/signal-drivers.md): temperatures, fan speeds, Cooler Boost, the performance scenario and the Fn
    /// lock of MSI laptops, READ from the embedded controller through MSI's own ACPI-WMI channel - never written
    /// (this driver only reads; another driver may do otherwise and says so in its Disclosure).
    /// Where each value lives comes from the EC map packages (ecmap-15m1 for the Raider GE68 HX): a map names the
    /// firmware family it was checked on, and on any other firmware its addresses are not read at all - an address
    /// that means a temperature on one EC may mean something else on another.
    ///
    /// Sampling (the old EcSensors and SystemIndicators' Fn lock, unchanged): a background thread reads the firmware
    /// once, then the sensor bytes once a second while somebody asks for any of them, and the Fn lock byte 150 ms
    /// after MSI's "Fn lock toggled" event and every 30 s while somebody asks for it; five seconds without a request
    /// and the thread parks. About 8 ms per byte. Windows opens the channel to administrators only: without the
    /// rights every signal reads "no value" and Access says NeedsAdmin, with the sentence the app shows (AdminReason) -
    /// once a look was refused for the rights. The first Access starts the first look and waits
    /// for it, FirstLookWaitMs at most; until its answer Access is Available and Probe null ("could not look yet"); a
    /// machine without MSI's channel is Unavailable after it - and a look that failed for another
    /// reason is made again at the next Access, without waiting. Any thread.
    ///
    /// What is MSI's lives here, not in the engine: the performance scenarios MSI Center offers are this
    /// driver's values of the "scenario" signal (its package.json's "values", with their names and translations; an EC
    /// map names the bytes that mean each of them), and the reason the pages give for a dimmed reading is this driver's.
    /// The EC's GPU temperature byte reads 0 while the graphics chip is switched off to save power (a "valid" range from
    /// 0 keeps it a reading: the chip is cool then) - how this source behaves, not what the gpuTemp signal means.
    /// </summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]   // MSI's WMI channel; on Linux the kernel driver's files: msi-ec-linux
    public sealed class MsiEcDriver : ISignalDriver, IReadableMemory, IFirmwareFamily, IDriverOptions, IStartNotes, ISignalValues, IDisposable
    {
        static readonly string[] _standard = { SignalNames.CpuTemp, SignalNames.GpuTemp, SignalNames.CpuFan, SignalNames.GpuFan, SignalNames.CoolerBoost, SignalNames.Scenario, SignalNames.FnLock };
        // the standard signals, then the readings the EC maps bring (their "readings"), each with the moment it
        // was last asked for: a laptop's own sensors are read while something shows them, one byte or two each
        readonly string[] _signals;
        readonly Dictionary<string, long[]> _ownAsked = new Dictionary<string, long[]>(StringComparer.Ordinal);
        const int IdleAfterMs = 5000, SampleMs = 1000, FnRefreshMs = 30000, FnEventSettleMs = 150;
        /// <summary>
        /// How long Access waits in all for its first look: about seven times the refused look
        /// on the reference machine without administrator rights (MsiWmi.Open's calls - root\WMI, the MSI_ACPI instances -
        /// made from a PowerShell probe: "Access denied" after 33-34 ms, three runs; a look with the rights,
        /// which also asks Get_EC, was not timed), and short enough for the pages' thread when WMI hangs.
        /// </summary>
        const int FirstLookWaitMs = 250;

        /// <summary>
        /// Why nothing reads without administrator rights - the sentence the pages show for a dimmed effect,
        /// option or condition and the EC dump tool before it offers administrator mode. Until then each of them said it in
        /// a sentence of its own. "opens MSI's channel to the controller" - it read "gives MSI's
        /// channel to it to administrators". Its translations are this package's own ("reasons" in package.json,
        /// the sentence word for word as the key), no longer the app's language pack: a change here changes that key too.
        /// </summary>
        public const string AdminReason = "Reading the embedded controller needs administrator rights: Windows opens MSI's channel to the controller to administrators only.";

        readonly IEcReader _reader;
        readonly List<EcMap> _maps;
        readonly List<string> _mapErrors = new List<string>();
        // the values of the enumerated signals, as this driver's package declares them (the scenario's four)
        readonly Dictionary<string, SignalValue[]> _declared = new Dictionary<string, SignalValue[]>(StringComparer.Ordinal);
        readonly object _lock = new object();
        readonly AutoResetEvent _wake = new AutoResetEvent(false);
        Thread _thread;
        // _parked: true only while the thread waits to be woken - it started out true and stayed
        // so until the thread's first rest, so every Want (every reader, every frame) woke the sampler for a pass
        volatile bool _stop, _parked;
        long _sensorsAsked = long.MinValue, _fnAsked = long.MinValue;   // (Volatile: any thread asks, the reader looks)

        // the sampler's results, replaced as a whole (readers take them without a lock)
        volatile Dictionary<string, double> _values = new Dictionary<string, double>();
        volatile string _firmware;                 // null until Get_EC answered
        volatile string _error = "";               // why nothing reads, "" while it does
        volatile bool _tried;                      // the controller was asked at least once (set once the answer is noted)
        volatile string _rawText = "";             // the raw bytes of the last sensor pass (Diagnostics)
        int _looking;                              // 1 while the first look Access started runs (Interlocked)
        long _lookTick;                            // when that look started (Ticks.Now; Volatile): Access waits FirstLookWaitMs from it at most
        readonly ManualResetEvent _looked = new ManualResetEvent(false);   // set once the controller was asked (with _tried)

        // the Fn lock: the map's, or the one the settings learned (ConfigureFnLock) - under _lock
        EcSignal _fnOverride;
        bool _fnPending = true, _fnEventsOn;
        long _fnEventTick = Ticks.Now - FnEventSettleMs * 2, _fnReadTick = Ticks.Now - FnRefreshMs * 2;
        long _sensorTick = Ticks.Now - SampleMs * 2;
        string _fnStatus = "register unknown";

        public event Action<string> SignalEvent;

        /// <summary>The app's driver: MSI's WMI channel and the EC maps of a package store (the built-in ones and the user's).</summary>
        public MsiEcDriver(PackageStore store) : this(new WmiEcReader(), null, store) { }

        /// <param name="reader">Where the controller is read.</param>
        /// <param name="maps">The EC maps; null = the ones built into the exe.</param>
        public MsiEcDriver(IEcReader reader, List<EcMap> maps) : this(reader, maps, null) { }

        MsiEcDriver(IEcReader reader, List<EcMap> maps, PackageStore store)
        {
            if (reader == null) throw new ArgumentNullException("reader");
            _reader = reader;
            _maps = maps ?? EcMap.FromStore(store ?? PackageStore.BuiltIn, _mapErrors);
            // the scenario's values from this driver's own package - the app's store, or the one built into the exe (the
            // self-test's driver); a package without them leaves the scenario without a reading, never with a wrong one
            Package own = (store ?? PackageStore.BuiltIn).Find(PackageId);
            SignalValue[] scenario = SignalValue.FromPackage(own, SignalNames.Scenario);
            if (scenario != null) _declared[SignalNames.Scenario] = scenario;
            else _valuesNote = "the package declares no values for " + SignalNames.Scenario + ": it reads no scenario";
            var signals = new List<string>(_standard);
            foreach (Reading r in Readings.OfDriver(store ?? PackageStore.BuiltIn, PackageId))
            {
                signals.Add(r.Id);
                _ownAsked[r.Id] = new[] { Ticks.Now - IdleAfterMs * 2 };
                if (r.Values != null) _declared[r.Id] = r.Values;
            }
            _signals = signals.ToArray();
        }

        readonly string _valuesNote;   // why the scenario reads nothing (no "values" in the package), null while all is well

        /// <summary>The package's id, read by SignalDrivers before it makes the driver (not made without the package).</summary>
        public const string PackageId = "msi-ec";
        public string Id { get { return PackageId; } }
        public Disclosure Disclosure { get { return Disclosure.None; } }   // reads only
        public string[] Signals { get { return _signals; } }

        /// <summary>
        /// The EC maps the driver knows - made with a package store (SignalDrivers: the app's, with the built-in
        /// packages and the user's): its map packages; made with a reader and no list: the map packages built into the
        /// exe; made with a list (a test): that list - and why any map package could not be read.
        /// </summary>
        public IList<EcMap> Maps { get { return _maps.AsReadOnly(); } }
        public IList<string> MapErrors { get { return _mapErrors.AsReadOnly(); } }

        /// <summary>IStartNotes: the EC map packages it could not read, and settings' options it did not take, for the app's log.</summary>
        public IList<string> StartNotes
        {
            get
            {
                var notes = new List<string>();
                foreach (string err in _mapErrors) notes.Add("EC map: " + err);
                if (_valuesNote != null) notes.Add(_valuesNote);
                string options = _optionsNote;
                if (options != null) notes.Add(options);
                return notes;
            }
        }

        /// <summary>
        /// IDriverOptions: the options the app keeps for this driver - "fnLockAddress" (0..255), "fnLockBit" (0..7),
        /// "fnLockOn" (0 / 1): the Fn lock register of this machine, used in place of an EC map's (ConfigureFnLock). No
        /// address, an address or a bit out of range: the maps decide (a value out of range is said in StartNotes and
        /// Diagnostics).
        /// </summary>
        public void SetOptions(IDictionary<string, object> options)
        {
            int address = OptionInt(options, "fnLockAddress", -1);
            ConfigureFnLock(address, OptionInt(options, "fnLockBit", 0), OptionInt(options, "fnLockOn", 1));
        }

        // why the settings' Fn lock register was not taken (an address or a bit out of range), null when it was or none was given
        volatile string _optionsNote;

        static int OptionInt(IDictionary<string, object> options, string name, int fallback)
        {
            object v;
            if (options == null || !options.TryGetValue(name, out v) || v == null) return fallback;
            try { return (int)Math.Round(Convert.ToDouble(v, System.Globalization.CultureInfo.InvariantCulture)); }
            catch { return fallback; }
        }

        /// <summary>
        /// The Fn lock bit given in the settings: used on any firmware in place of an EC map's; address -1 = none (the
        /// maps decide). An address past 255 or a bit outside 0..7 is not taken either - the maps decide, and
        /// StartNotes / Diagnostics say why. The bit was masked (bit &amp; 7): a hand-edited -1 read bit 7, a 9 bit 1,
        /// and the Fn lock indicator showed another bit's state without a word.
        /// </summary>
        public void ConfigureFnLock(int address, int bit, int onValue)
        {
            lock (_lock)
            {
                if (address < 0 || address > 255 || bit < 0 || bit > 7)
                {
                    _fnOverride = null;
                    _optionsNote = address < 0 ? null : "the settings' Fn lock register (fnLockAddress " + address + ", fnLockBit " + bit + ") is not taken: the address is 0..255 and the bit 0..7 - the EC maps decide";
                }
                else
                {
                    var s = new EcSignal();
                    s.Name = SignalNames.FnLock; s.Address = address; s.Bit = bit; s.On = onValue != 0 ? 1 : 0;
                    s.Event = MsiWmi.EventFnLock; s.Verified = true;
                    // the guard the built-in maps give the Fn lock ("valid":
                    // [0, 254]): a 0xFF - what a sleeping controller may answer - is no reading, not the Fn lock on. This
                    // register is read on every firmware before the maps, so without it a setting
                    // took that guard away. A register on at 0 takes no range: there 0xFF reads "off", and 0x00 is a
                    // reading like any other
                    if (s.On == 1) { s.Min = 0; s.Max = 254; }
                    _fnOverride = s;
                    _optionsNote = null;
                }
                _fnPending = true; _fnEventTick = Ticks.Now - FnEventSettleMs * 2;
                _fnStatus = _fnOverride == null ? "register unknown" : Describe(_fnOverride) + " (from the settings)";
            }
            SetValue(SignalNames.FnLock, double.NaN);
        }

        // ------------------------------------------------------------------ ISignalDriver

        public SignalAccess Access(out string reason)
        {
            // before the first look nothing is known: the look starts now, on a thread of the pool,
            // and Access waits for it - at most FirstLookWaitMs in all, however often it is asked meanwhile (it is asked on
            // the pages' thread, which must not hang on WMI). Only a look that takes longer leaves the answer Available with
            // Probe null - "could not look yet", which the pages offer until the first reading tells. Until then it answered
            // NeedsAdmin on every machine without the rights: on a laptop without MSI's channel too, whose options then
            // offered administrator mode and went once the app had restarted with it. Without the wait a
            // page built before the look's answer offered the options as usable, and nothing built it again when the
            // answer came: the look is what tells the pages, so it is waited for
            if (!_tried && StartLook())
            {
                int left = FirstLookWaitMs - Ticks.Since(Volatile.Read(ref _lookTick));
                if (left > 0) { try { _looked.WaitOne(left); } catch { } }
            }
            if (!_tried) { reason = ""; return SignalAccess.Available; }
            string err = _error;
            if (!string.IsNullOrEmpty(err))
            {
                bool admin = NeedsRights(err);
                // a look that failed for another reason than the rights - WMI or MSI's provider not
                // ready yet at a start ("Provider load failure"), a controller that did not answer - is tried again, on a
                // thread of the pool and without waiting (MsiWmi asks the channel again once a minute at most): the answer
                // here stays as it is until that look comes back. Until then the first look was the only one Access made,
                // and where no layer read the controller (nothing asked for a reading) the EC's options and conditions
                // stayed hidden for the session
                if (!admin && _firmware == null) StartLook();
                // the rights: the sentence the pages show (WMI's own words stay in Diagnostics); anything else
                // as the channel said it (no MSI channel on this machine, a controller that does not answer)
                reason = admin ? AdminReason : err;
                return admin ? SignalAccess.NeedsAdmin : SignalAccess.Unavailable;
            }
            // the channel answers: Unavailable only where no map knows a single signal of this
            // firmware. A firmware whose maps know the Fn lock alone (ecmap-15m2), or the settings' own Fn lock register,
            // was Unavailable as soon as no sensor was known - and the pages hid the Fn lock with it
            string fw = _firmware;
            if (!KnowsAny(fw)) { reason = "no EC map knows EC firmware " + fw; return SignalAccess.Unavailable; }
            reason = "";
            return SignalAccess.Available;
        }

        /// <summary>
        /// A look refused for the rights: the reader's text names them - MsiWmi marks every failure WMI gives as "access
        /// denied" with "(administrator rights needed)", in English whatever Windows' language (its own words are the
        /// display language's: "Erişim engellendi" on a Turkish Windows) - or says "denied". The
        /// mark was Open's alone until then: a refusal at a method call (MsiWmi.Call) read as "unavailable" on a Turkish
        /// Windows, the options hidden instead of dimmed with the offer of administrator mode.
        /// </summary>
        static bool NeedsRights(string error)
        {
            return error.IndexOf("administrator", StringComparison.OrdinalIgnoreCase) >= 0 || error.IndexOf("denied", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>Whether any signal of this driver lives at a known place on this firmware (a map's, or the settings' Fn lock register).</summary>
        bool KnowsAny(string firmware)
        {
            foreach (string name in _signals) if (SignalFor(name, firmware) != null) return true;
            return false;
        }

        /// <summary>
        /// Access's first look, once, on a thread of the pool: the controller's firmware, which also
        /// tells whether the channel answers and whether the rights are there (ReadFirmware). Never in the self-test's
        /// manual mode: its test samples by hand. true while a look runs that Access may wait for (started now or before;
        /// its start in _lookTick), false when none does (manual mode, disposed, the pool refused it).
        /// </summary>
        bool StartLook()
        {
            if (TestManual || _stop) return false;
            if (Interlocked.CompareExchange(ref _looking, 1, 0) != 0) return true;
            Volatile.Write(ref _lookTick, Ticks.Now);
            try { ThreadPool.QueueUserWorkItem(delegate { try { ReadFirmware(); } finally { Interlocked.Exchange(ref _looking, 0); } }); return true; }
            catch { Interlocked.Exchange(ref _looking, 0); return false; }
        }

        /// <summary>
        /// The controller's firmware - asked when it has not answered yet - and the answer noted:
        /// the firmware, or why the channel cannot be read (the rights: MsiWmi says "administrator rights needed"). The
        /// sampler's first step, Access's first look and the EC dump tool's MemoryFirmware all look through it, so a
        /// refusal the tool met tells Access too. null while there is no firmware.
        /// </summary>
        string ReadFirmware()
        {
            string fw = _firmware;
            if (fw != null) return fw;
            string err = null;
            try { fw = _reader.Firmware(); }   // MsiWmi retries a failed channel at most once a minute
            catch (Exception ex) { fw = null; err = ex.Message; }
            if (fw == null)
            {
                if (err == null) { try { err = _reader.LastError; } catch { err = null; } }
                _error = string.IsNullOrEmpty(err) ? "the embedded controller cannot be read" : err;
            }
            else { _firmware = fw; _error = ""; }
            _tried = true;   // after the answer: Access never sees "tried" without it
            try { _looked.Set(); } catch { }   // an Access waiting for the first look answers now
            return fw;
        }

        /// <summary>
        /// ISignalValues: the values of the scenario - MSI Center's Extreme Performance, Balanced, Silent and
        /// Super Battery -, as the package declares them; a reading is the index of its value. null for other signals.
        /// </summary>
        public SignalValue[] ValuesOf(string signal)
        {
            SignalValue[] v;
            return signal != null && _declared.TryGetValue(signal, out v) ? v : null;
        }

        string[] ValueIds(string signal) { return SignalValue.Ids(ValuesOf(signal)); }

        /// <summary>The signals of the EC maps that match this firmware (the settings' Fn lock register too); null until Get_EC answered.</summary>
        public SignalInfo[] Probe()
        {
            var list = new List<SignalInfo>();
            string fw = _firmware;
            bool fnOverride;
            lock (_lock) fnOverride = _fnOverride != null;
            if (fw == null && !fnOverride) return null;
            foreach (string name in _signals)
            {
                EcSignal s = SignalFor(name, fw);
                if (s != null) list.Add(new SignalInfo(name, s.Verified, ValueIds(name)));
            }
            return list.ToArray();
        }

        // somebody reads this signal (TryGet): keep sampling it - the Fn lock and the sensors have a clock each
        void Want(string signal)
        {
            if (Array.IndexOf(_signals, signal) < 0) return;
            if (signal == SignalNames.FnLock) Volatile.Write(ref _fnAsked, Ticks.Now); else Volatile.Write(ref _sensorsAsked, Ticks.Now);
            long[] own;
            if (_ownAsked.TryGetValue(signal, out own)) Volatile.Write(ref own[0], Ticks.Now);
            EnsureRunning();
        }

        /// <summary>Whether a pass reads this signal: the standard ones always, a map's own reading while it is asked for.</summary>
        bool Wanted(string signal)
        {
            long[] own;
            return !_ownAsked.TryGetValue(signal, out own) || Ticks.Since(Volatile.Read(ref own[0])) < IdleAfterMs;
        }

        /// <summary>The last reading (asking keeps the signal sampled). Lock-free.</summary>
        public bool TryGet(string signal, out double value)
        {
            Want(signal);
            Dictionary<string, double> v = _values;
            if (v.TryGetValue(signal, out value) && !double.IsNaN(value)) return true;
            value = 0;
            return false;
        }

        public string Diagnostics()
        {
            // looking is asking, as with the old EcSensors: the sensors are sampled while Settings › Developers ›
            // Diagnostics is in view (its text is made again once a second)
            Want(SignalNames.CpuTemp);
            foreach (string own in _ownAsked.Keys) Want(own);
            var sb = new StringBuilder();
            Dictionary<string, double> v = _values;
            string fw = _firmware, err = _error;
            if (!string.IsNullOrEmpty(err) || fw == null)
                sb.Append("EC sensors: unavailable - ").Append(string.IsNullOrEmpty(err) ? "not read yet" : err);
            else
            {
                sb.Append("EC sensors (").Append(fw).Append(MapNames(fw)).Append("):");
                bool any = false;
                foreach (string name in _signals)
                {
                    if (name == SignalNames.FnLock) continue;
                    EcSignal s = SignalFor(name, fw);
                    if (s == null) continue;
                    double x;
                    string text = v.TryGetValue(name, out x) && !double.IsNaN(x) ? ValueText(s, x, ValueIds(name)) : "-";
                    sb.Append(any ? ", " : " ").Append(name).Append(' ').Append(text);
                    any = true;
                }
                // said as what it is: no map of this firmware places a sensor (its Fn lock may still read)
                if (!any) sb.Append(" none - no EC map gives sensor addresses for this firmware");
                string raw = _rawText;
                if (raw.Length > 0) sb.Append(" [").Append(raw).Append(']');
            }
            string fnStatus;
            bool fnEvents;
            lock (_lock) { fnStatus = _fnStatus; fnEvents = _fnEventsOn; }
            double fn;
            sb.Append("\nFn lock: ").Append(v.TryGetValue(SignalNames.FnLock, out fn) && !double.IsNaN(fn) ? (fn >= 0.5 ? "on" : "off") : "unknown").Append(" [").Append(fnStatus).Append(']');
            // whether MSI's "Fn lock toggled" events are heard: without them the Fn lock follows its
            // key every 30 s only, and nothing said so
            if (fnEvents && _reader is WmiEcReader) sb.Append(" [MSI_Event: ").Append(MsiWmi.EventsState).Append(']');
            string options = _optionsNote;
            if (options != null) sb.Append("\nSettings: ").Append(options);
            if (_mapErrors.Count > 0) sb.Append("\nEC map errors: ").Append(string.Join("; ", _mapErrors.ToArray()));
            return sb.ToString();
        }

        static string ValueText(EcSignal s, double x, string[] names)
        {
            if (s.Bit >= 0) return x >= 0.5 ? "on" : "off";
            if (names != null) { int i = (int)x; return i >= 0 && i < names.Length ? names[i] : "?"; }
            return x.ToString("0.###", CultureInfo.InvariantCulture) + (s.Unit.Length > 0 ? " " + s.Unit : "");
        }

        string MapNames(string fw)
        {
            var ids = new List<string>();
            foreach (EcMap m in _maps) if (m.Matches(fw)) ids.Add(m.Id);
            return ids.Count > 0 ? ", map " + string.Join(" + ", ids.ToArray()) : ", no EC map for this firmware";
        }

        static string Describe(EcSignal s)
        {
            return "register 0x" + s.Address.ToString("X2") + (s.Bit >= 0 ? " bit " + s.Bit + " on=" + s.On : "");
        }

        // ------------------------------------------------------------------ IReadableMemory (the EC dump tool)

        // The whole EC RAM for the dump tool of the Developers tab: the same reader as the sampler (MsiWmi serialises
        // the calls, so a dump and the sampler's passes interleave safely), Get_Data only - nothing is written.

        public string MemoryName { get { return "EC RAM"; } }
        public int MemorySize { get { return 256; } }

        /// <summary>
        /// The firmware the sampler read, or Get_EC now when it has not yet - through ReadFirmware,
        /// so that the tool's look counts as the driver's: refused for the rights, Access says NeedsAdmin and the tool
        /// offers administrator mode.
        /// </summary>
        public string MemoryFirmware() { return ReadFirmware(); }

        /// <summary>
        /// (IFirmwareFamily: MSI's rule, which the engine applied to every firmware string until then)
        /// The family of an MSI EC's firmware string: the text before its version - "15M1IMS2.112 (flag 0x01)" gives
        /// "15M1IMS" (up to the first '.', space or '(', the digits at its end dropped); a string of digits only is kept
        /// whole. "" for none.
        /// </summary>
        public string FirmwareFamily(string firmware)
        {
            string s = (firmware ?? "").Trim();
            int end = 0;
            while (end < s.Length && s[end] != '.' && s[end] != ' ' && s[end] != '(') end++;
            s = s.Substring(0, end);
            int cut = s.Length;
            while (cut > 0 && char.IsDigit(s[cut - 1])) cut--;
            return cut > 0 ? s.Substring(0, cut) : s;
        }

        public int ReadMemory(int address)
        {
            if (address < 0 || address > 255) return -1;
            try { return _reader.ReadByte(address); } catch { return -1; }
        }

        public string MemoryError { get { try { return _reader.LastError ?? ""; } catch { return ""; } } }

        // ------------------------------------------------------------------ sampling

        /// <summary>
        /// The map entry of a signal for this firmware (the Fn lock: the settings' register first): of the maps that match
        /// the firmware and know the signal, the one that names the firmware most closely - its longest "firmware" prefix
        /// (EcMap.MatchLength) -, and of two that name it as closely, the user's before a built-in one, else the first in the
        /// store's order. It was the first map that matched, built-in ones first: a user's map for the
        /// family ("ecmap-15m1ims", the EC dump tool's suggestion) could not correct an address of the built-in "ecmap-15m1".
        /// </summary>
        EcSignal SignalFor(string name, string firmware)
        {
            EcMap map;
            return SignalFor(name, firmware, out map);
        }

        /// <summary>The same, and the map it comes from (null for the settings' Fn lock register, or none).</summary>
        EcSignal SignalFor(string name, string firmware, out EcMap map)
        {
            map = null;
            if (name == SignalNames.FnLock) { lock (_lock) if (_fnOverride != null) return _fnOverride; }
            if (firmware == null) return null;
            EcSignal best = null;
            int bestLength = 0;
            foreach (EcMap m in _maps)
            {
                int length = m.MatchLength(firmware);
                if (length == 0) continue;
                EcSignal s = m.Find(name);
                if (s == null) continue;
                if (best == null || length > bestLength || (length == bestLength && m.FromUser && !map.FromUser)) { best = s; bestLength = length; map = m; }
            }
            return best;
        }

        /// <summary>
        /// Test harness only: no background sampler - the readings change only through TestSampleNow. A self-test that
        /// changes the fake controller's bytes and then samples by hand otherwise races the driver's own thread, which
        /// can read the bytes of a moment before and write them over the new reading (it failed that way once).
        /// </summary>
        public bool TestManual;

        void EnsureRunning()
        {
            lock (_lock)
            {
                if (_stop || TestManual) return;
                if (_thread == null)
                {
                    _thread = new Thread(Run);
                    _thread.IsBackground = true;
                    _thread.Name = "MsiEc";
                    _thread.Priority = ThreadPriority.BelowNormal;
                    _thread.Start();
                    return;
                }
            }
            if (_parked) { try { _wake.Set(); } catch { } }
        }

        void Run()
        {
            while (!_stop)
            {
                int waitMs = SampleMs;
                try
                {
                    long now = Ticks.Now;
                    bool sensors = Ticks.Since(Volatile.Read(ref _sensorsAsked), now) < IdleAfterMs, fn = Ticks.Since(Volatile.Read(ref _fnAsked), now) < IdleAfterMs;
                    if (!sensors && !fn)
                    {
                        _parked = true;
                        _wake.WaitOne();
                        _parked = false;
                        continue;
                    }
                    waitMs = Pass(now, sensors, fn);
                }
                catch (Exception ex) { _error = ex.Message; }
                if (_stop) break;
                _wake.WaitOne(Math.Max(10, waitMs));
            }
        }

        /// <summary>Test harness only: one sampling pass now, on the caller's thread (both kinds of signals as if asked).</summary>
        public void TestSampleNow()
        {
            lock (_lock) { _sensorTick = Ticks.Now - SampleMs * 2; _fnReadTick = Ticks.Now - FnRefreshMs * 2; _fnPending = true; _fnEventTick = Ticks.Now - FnEventSettleMs * 2; }
            Pass(Ticks.Now, true, true);
        }

        /// <summary>One pass of the sampler: what is due now. Returns the milliseconds until the next thing is due.</summary>
        int Pass(long now, bool sensors, bool fn)
        {
            string fw = ReadFirmware();
            if (fw == null) UpdateValues(null, true);
            int next = SampleMs;
            if (sensors)
            {
                int since = Ticks.Since(_sensorTick, now);
                if (since >= SampleMs - 20)
                {
                    _sensorTick = now;
                    if (fw != null) ReadSensors(fw);
                }
                else next = SampleMs - since;
            }
            if (fn) next = Math.Min(next, ReadFnLockIfDue(now, fw));
            return next;
        }

        /// <summary>
        /// Reads every sensor signal the maps know for this firmware. A byte that cannot be read leaves its signal
        /// without a value; when none can be read the channel is gone and Access says why. A
        /// firmware whose maps give no sensor address is no error: its Fn lock may still read (Access, Diagnostics).
        /// </summary>
        void ReadSensors(string fw)
        {
            var bytes = new Dictionary<int, int>();
            var got = new Dictionary<string, double>();
            int known = 0, read = 0;
            var raw = new StringBuilder();
            foreach (string name in _signals)
            {
                if (name == SignalNames.FnLock) continue;
                EcSignal s = SignalFor(name, fw);
                if (s == null || !Wanted(name)) continue;
                known++;
                int b = Byte(bytes, s.Address), second = s.Second >= 0 ? Byte(bytes, s.Second) : -1;
                if (b < 0) continue;
                read++;
                if (s.Values != null)
                {
                    // the raw bytes of an enumerated signal: to check the map against MSI Center by switching the scenario
                    raw.Append(raw.Length > 0 ? ", " : "").Append("0x").Append(s.Address.ToString("X2")).Append('=').Append(b.ToString("X2"));
                    if (s.With >= 0) raw.Append(" 0x").Append(s.With.ToString("X2")).Append('=').Append(second >= 0 ? second.ToString("X2") : "--");
                }
                double reading;
                if (s.Read(b, second, ValueIds(name), out reading)) got[name] = reading;
            }
            // Cooler Boost runs the fans at full speed, past their curve - and the fan bytes
            // the maps name are that curve's step (ecmap-15m1: 0x71 / 0x89, "a value of that table"), which the boost leaves
            // as it was: the user's fans went over 6000 rpm with it and the Fan speed effect stood still.
            // While the map's coolerBoost reads on, a fan it knows reads its full speed - its "max", 100 % - as the standard
            // signal says the boost is (SignalNames.CoolerBoost: the fans at full speed).
            double boost;
            if (got.TryGetValue(SignalNames.CoolerBoost, out boost) && boost >= 0.5)
                foreach (string fan in new[] { SignalNames.CpuFan, SignalNames.GpuFan })
                {
                    EcSignal s = SignalFor(fan, fw);
                    if (s != null && got.ContainsKey(fan)) got[fan] = s.Cap != double.MaxValue ? s.Cap : 100;
                }
            if (known > 0 && read == 0)
            {
                string err = _reader.LastError;
                _error = string.IsNullOrEmpty(err) ? "the embedded controller cannot be read" : err;
            }
            else _error = "";
            _rawText = raw.ToString();
            UpdateValues(got, true);
        }

        readonly object _valuesLock = new object();

        /// <summary>Replaces the sensor readings (sensors = true) with got, or sets one reading; the Fn lock's stays unless named.</summary>
        void UpdateValues(Dictionary<string, double> got, bool sensors)
        {
            lock (_valuesLock)
            {
                var v = new Dictionary<string, double>(_values);
                if (sensors) foreach (string name in _signals) if (name != SignalNames.FnLock) v.Remove(name);
                if (got != null) foreach (KeyValuePair<string, double> kv in got) { if (double.IsNaN(kv.Value)) v.Remove(kv.Key); else v[kv.Key] = kv.Value; }
                _values = v;
            }
        }

        int Byte(Dictionary<int, int> cache, int address)
        {
            int b;
            if (cache.TryGetValue(address, out b)) return b;
            b = _reader.ReadByte(address);
            cache[address] = b;
            return b;
        }

        /// <summary>The Fn lock byte when it is due (150 ms after MSI's event, else every 30 s); returns the milliseconds until it is due next.</summary>
        int ReadFnLockIfDue(long now, string fw)
        {
            EcMap map;
            EcSignal s = SignalFor(SignalNames.FnLock, fw, out map);
            if (s == null)
            {
                lock (_lock) if (_fnOverride == null) _fnStatus = fw == null ? "register unknown (" + (_error.Length > 0 ? _error : "not read yet") + ")" : "register unknown for EC " + fw + " (not a known firmware family)";
                return FnRefreshMs;
            }
            bool due;
            int wait;
            lock (_lock)
            {
                // the map it comes from: "built-in" it said for a user's imported map as well
                if (_fnOverride == null) _fnStatus = Describe(s) + " (EC map " + (map != null ? map.Id : "?") + " for EC " + (fw ?? "?").Substring(0, Math.Min(12, (fw ?? "?").Length)) + ")";
                if (_fnPending)
                {
                    int since = Ticks.Since(_fnEventTick, now);
                    due = since >= FnEventSettleMs;
                    wait = due ? FnRefreshMs : FnEventSettleMs - since;
                }
                else
                {
                    int since = Ticks.Since(_fnReadTick, now);
                    due = since >= FnRefreshMs;
                    wait = due ? FnRefreshMs : FnRefreshMs - since;
                }
                if (due) { _fnPending = false; _fnReadTick = now; }
            }
            EnsureFnEvents(s);
            if (!due) return wait;
            int b = _reader.ReadByte(s.Address);
            double reading;
            bool ok = s.Read(b, -1, null, out reading);   // a yes / no signal: no values
            double before;
            Dictionary<string, double> v = _values;
            bool had = v.TryGetValue(SignalNames.FnLock, out before) && !double.IsNaN(before);
            SetValue(SignalNames.FnLock, ok ? reading : double.NaN);
            if (ok && (!had || before != reading))
            {
                Action<string> h = SignalEvent;
                if (h != null) { try { h(SignalNames.FnLock); } catch { } }
            }
            return FnRefreshMs;
        }

        void SetValue(string name, double value)
        {
            var one = new Dictionary<string, double>();
            one[name] = value;
            UpdateValues(one, false);
        }

        /// <summary>
        /// Once the Fn lock's register is known: MSI's hotkey events tell when it toggled (the watcher runs as long as the
        /// app). A watcher that could not start, or stopped (a restart of WMI), is started again by
        /// the channel itself, at most once a minute at a read of the controller (MsiWmi.Event) - the Fn lock is still read
        /// every 30 s meanwhile -, and Diagnostics' Fn lock line says whether it runs. Not after Dispose: the app's exit.
        /// </summary>
        void EnsureFnEvents(EcSignal s)
        {
            if (s.Event == 0 || _stop) return;
            lock (_lock)
            {
                if (_fnEventsOn) return;
                _fnEventsOn = true;
            }
            try { _reader.Event += OnEcEvent; } catch { }   // outside _lock: the watcher starts under the reader's own lock
        }

        void OnEcEvent(uint code)
        {
            EcSignal s = SignalFor(SignalNames.FnLock, _firmware);
            if (s == null || code != s.Event) return;
            lock (_lock) { _fnEventTick = Ticks.Now; _fnPending = true; }
            try { _wake.Set(); } catch { }
        }

        /// <summary>How long Dispose waits for the sampler's thread to end (a pass in a WMI call ends with it).</summary>
        const int StopJoinMs = 500;

        /// <summary>
        /// App exit: the thread ends, the WMI watcher stops and the channel is let go. It waits for
        /// the sampler's thread (StopJoinMs at most) before it lets go of the channel, and MsiWmi opens nothing after its
        /// Shutdown: a pass that ran on reopened the channel - and could start a new MSI_Event watcher - after the app had
        /// let go of it, and nothing closed them again. The thread's two wait handles are disposed once it has ended.
        /// </summary>
        public void Dispose()
        {
            _stop = true;
            try { _wake.Set(); } catch { }
            try { if (_fnEventsOn) _reader.Event -= OnEcEvent; } catch { }
            Thread t;
            lock (_lock) t = _thread;
            bool ended = true;
            if (t != null && t != Thread.CurrentThread) { try { ended = t.Join(StopJoinMs); } catch { ended = false; } }
            if (_reader is WmiEcReader) { try { MsiWmi.Shutdown(); } catch { } }
            // a thread that did not end in time still waits on _wake: its handles stay (the process ends right after)
            if (ended)
            {
                try { _wake.Close(); } catch { }
                try { _looked.Close(); } catch { }
            }
        }
    }
}
