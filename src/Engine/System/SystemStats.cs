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
using System.Net.NetworkInformation;
using System.Threading;
using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// CPU load, memory load and battery state for the indicator effects, as the operating system gives them (SystemPort).
    /// Sampled by one background thread that runs ONLY while something reads the values (every getter stamps a request;
    /// twelve seconds without a request and the thread parks on its event, costing nothing - IdleAfterMs); the battery
    /// every two seconds (ten until then). Values are plain volatile fields: readable from any thread without a lock.
    ///
    /// three more meters, each sampled only while ITS getter is asked (their first reading costs more than
    /// the others together): the GPU load - a sleeping discrete GPU stays asleep -, the network traffic from the adapters'
    /// byte counters, and the disk activity. A machine without those counters reads -1: "unavailable".
    ///
    /// The two of them that may be slow - the GPU load and the disk activity - are read on a thread of their own (RunCounters): a counter's first reading in a process costs seconds (measured:
    /// Windows' "GPU Engine" category 4.8 s on a cold system, 0.5 s warm; the disk counter's set-up 0.6 s), and on the
    /// sampler's one thread that wait held the CPU load, the memory, the battery and the network at
    /// their old values for as long.
    /// </summary>
    public static class SystemStats
    {
        // no reader for this long → the sampler parks. 12 s, past the trigger clock's 5 s read of the
        // CPU load (AppContext: "CPU load above"): with 5 s the sampler could park between two of its reads, and a read
        // after a park has no CPU load yet (it needs two samples) - the condition would have read "unknown" every time
        const int IdleAfterMs = 12000;
        // a costly meter (GPU, network, disk) not asked for this long is no longer sampled (Asked): they cost more than the rest
        const int MeterIdleMs = 5000;
        const int SampleMs = 1000;
        const int FastSampleMs = 500;        // while the network or the disk is watched (each on its thread's pace): an activity light that answers once a second looks dead
        const int BatteryEveryMs = 2000;     // (was 10 s) the battery gauge's charging light should start soon after the charger goes in; one kernel call

        static readonly object _lock = new object();
        static readonly AutoResetEvent _wake = new AutoResetEvent(false);
        static Thread _thread;
        static long _lastRequest = long.MinValue;   // Ticks.Now of the last getter (any thread), read by the sampler thread (Volatile)
        // true only while the thread waits to be woken: it started out true and stayed so until
        // the thread's first rest, so every getter - the render loop's sixty a second - woke it: the CPU load was measured
        // over the few milliseconds between two frames (87 changes in 3 s where there should be three), and the GPU
        // Engine counters of every process were read at the frame rate
        static bool _parked;
        // the performance counters' thread (RunCounters): its event, its rest (under _lock,
        // as _parked) and whether it is awake
        static readonly AutoResetEvent _countersWake = new AutoResetEvent(false);
        static Thread _countersThread;
        static bool _countersParked;
        static volatile bool _countersSampling;

        static volatile float _cpu = -1f, _mem;
        static volatile int _battery = -1;        // 0..100, -1 = unknown / no battery
        static volatile bool _onAc = true, _charging, _sampling;
        static ulong _prevIdle, _prevAll;
        static bool _havePrev;

        /// <summary>
        /// CPU load 0..1 (all cores), updated once a second while requested; -1 = not known yet - before the sampler's
        /// second sample, and again after a pause (a load is the difference of two samples). It
        /// handed out the load from before a pause - minutes or hours old - for the second after a wake-up, and 0 at the
        /// very start.
        /// </summary>
        public static double CpuLoad { get { Touch(); return _cpu; } }
        /// <summary>Physical memory in use 0..1.</summary>
        public static double MemoryLoad { get { Touch(); return _mem; } }
        /// <summary>Battery charge 0..100, or -1 without a battery.</summary>
        public static int BatteryPercent { get { Touch(); return _battery; } }
        public static bool OnAcPower { get { Touch(); return _onAc; } }
        public static bool Charging { get { Touch(); return _charging; } }
        /// <summary>true while one of the sampler's threads is awake - its own or the performance counters' (diagnostics).</summary>
        public static bool IsSampling { get { return _sampling || _countersSampling; } }

        // When each of the three costly meters was last asked for: milliseconds of a 64-bit clock. They were
        // Environment.TickCount stamps that began at int.MinValue - and "TickCount - int.MinValue" wraps NEGATIVE for
        // the first 24.9 days of an uptime: smaller than IdleAfterMs, "asked a moment ago". So every reader
        // of ANY value (a battery gauge, a CPU condition) made the sampler read the GPU Engine counters, every
        // network adapter and the disk counter twice a second, for nobody (found by reading; the
        // arithmetic was checked on this machine). A 32-bit stamp that stays unrefreshed while the sampler runs for
        // others would wrap the same way after 24.9 days, so these are 64-bit.
        const long NeverAsked = -1000000;
        static long _gpuAsked = NeverAsked, _netAsked = NeverAsked, _diskAsked = NeverAsked;   // Volatile.Read / Write

        static long Clock() { return System.Diagnostics.Stopwatch.GetTimestamp() / Math.Max(1, System.Diagnostics.Stopwatch.Frequency / 1000); }

        /// <summary>Which of the three costly meters the sampler reads right now: 1 = GPU, 2 = network, 4 = disk (diagnostics, self-test).</summary>
        public static int MetersAsked { get { return (Asked(ref _gpuAsked) ? 1 : 0) | (Asked(ref _netAsked) ? 2 : 0) | (Asked(ref _diskAsked) ? 4 : 0); } }
        static volatile float _gpu = -1f, _disk = -1f;
        static double _netDown, _netUp;   // bytes per second (written by the sampler, read through Volatile)
        static volatile bool _netOk;

        /// <summary>GPU load 0..1 (the busiest engine of any adapter), -1 = unavailable.</summary>
        public static double GpuLoad { get { Volatile.Write(ref _gpuAsked, Clock()); Touch(); TouchCounters(); return _gpu; } }
        /// <summary>Bytes per second received over the network adapters that are up (Counted); -1 = unavailable.</summary>
        public static double NetworkDown { get { Volatile.Write(ref _netAsked, Clock()); Touch(); return _netOk ? Volatile.Read(ref _netDown) : -1; } }
        /// <summary>Bytes per second sent; -1 = unavailable.</summary>
        public static double NetworkUp { get { Volatile.Write(ref _netAsked, Clock()); Touch(); return _netOk ? Volatile.Read(ref _netUp) : -1; } }
        /// <summary>Share of the time the physical disks were busy, 0..1; -1 = unavailable.</summary>
        public static double DiskActivity { get { Volatile.Write(ref _diskAsked, Clock()); Touch(); TouchCounters(); return _disk; } }

        /// <summary>
        /// Self-tests: fixed readings for the three meters - the GPU load, the network's
        /// speeds, the disk's activity - (gpu &lt; 0 = back to the real ones). The app never calls it, the --ui-shots
        /// copy included (this said "the hardware-free UI copy").
        /// </summary>
        public static void TestSet(double gpu, double netDown, double netUp, double disk)
        {
            _testMeters = gpu >= 0;
            if (!_testMeters) return;
            _gpu = (float)gpu; _disk = (float)disk; Volatile.Write(ref _netDown, netDown); Volatile.Write(ref _netUp, netUp); _netOk = true;
        }
        static volatile bool _testMeters;

        static bool Asked(ref long stamp) { return Clock() - Volatile.Read(ref stamp) < MeterIdleMs; }

        static void Touch()
        {
            Volatile.Write(ref _lastRequest, Ticks.Now);
            lock (_lock)
            {
                if (_thread == null)
                {
                    // the first reader gets real numbers at once (memory and battery are one cheap call each; the
                    // CPU load needs two samples and reads -1, not known, until the thread's second pass - this said 0,
                    // the value before that change)
                    try { SampleMemory(); SampleBattery(); } catch { }
                    _thread = new Thread(Run);
                    _thread.IsBackground = true;
                    _thread.Name = "SystemStats";
                    _thread.Priority = ThreadPriority.BelowNormal;
                    _thread.Start();
                    return;
                }
                if (_parked) _wake.Set();
            }
        }

        /// <summary>
        /// A performance counter meter was asked (GpuLoad, DiskActivity): the counters' thread
        /// starts at the first ask and is woken from its rest at the next ones, as Touch does the sampler's.
        /// </summary>
        static void TouchCounters()
        {
            lock (_lock)
            {
                if (_countersThread == null)
                {
                    _countersThread = new Thread(RunCounters);
                    _countersThread.IsBackground = true;
                    _countersThread.Name = "SystemStats counters";
                    _countersThread.Priority = ThreadPriority.BelowNormal;
                    _countersThread.Start();
                    return;
                }
                if (_countersParked) _countersWake.Set();
            }
        }

        /// <summary>
        /// Tests only: while it is set and not signalled, the counters' thread waits here
        /// before each pass - as long as a counter read of seconds would, without reading a counter.
        /// </summary>
        public static ManualResetEvent TestCounterGate;

        static bool Requested()
        {
            // Ticks.Since: after a sleep of more than 24.9 days in the middle of a pass, a plain
            // subtraction read the last request as "a moment ago" and kept the sampler running for nobody
            return RgbManagerForMsiLaptops.Core.Ticks.Since(Volatile.Read(ref _lastRequest)) < IdleAfterMs;
        }

        static void Run()
        {
            int sinceBattery = BatteryEveryMs;   // sample the battery on the first pass
            while (true)
            {
                try
                {
                    if (!Requested())
                    {
                        // every meter that works on the difference of two readings starts over after the pause: its
                        // first value would otherwise be the average over all the time the sampler slept.
                        // And what they hand out is "not known" until then (Forget): it stayed the reading from before
                        // the pause, which the first pass after it could not replace. The GPU's
                        // and the disk's counters start over on their own thread, which rests as well (RunCounters: it reads
                        // only while the sampler is asked); what they hand out is forgotten here too, so that nothing from
                        // before the pause is read whichever thread rests first. The flag goes last: once it says "not
                        // sampling", nothing old is left
                        lock (_lock) { _parked = true; _havePrev = false; _netHave = false; Forget(true, true, true, true); _sampling = false; }
                        _wake.WaitOne();
                        lock (_lock) _parked = false;
                        sinceBattery = BatteryEveryMs;
                        continue;
                    }
                    _sampling = true;
                    SampleCpu();
                    SampleMemory();
                    bool fast = Asked(ref _netAsked);   // (the disk's fast pace is its own thread's)
                    sinceBattery += fast ? FastSampleMs : SampleMs;
                    if (sinceBattery >= BatteryEveryMs) { sinceBattery = 0; SampleBattery(); }
                    if (!_testMeters)
                    {
                        // a meter no longer asked for starts over when it comes back (as above) - and reads "not known"
                        // until its first new value (Forget), not the one from when it was last asked
                        if (Asked(ref _netAsked)) SampleNetwork(); else { _netHave = false; Forget(false, false, true, false); }
                    }
                    _wake.WaitOne(fast ? FastSampleMs : SampleMs);
                    continue;
                }
                catch { }
                _wake.WaitOne(SampleMs);
            }
        }

        /// <summary>
        /// The performance counters' thread: the GPU load and the disk activity, each read
        /// while its getter is asked (MeterIdleMs) and the sampler is (Requested), at the disk's fast pace while the disk
        /// is watched; it rests on its event when neither is asked, and while a test fixes their readings (TestSet). It
        /// owns their counters and the state of their last readings: a counter read that takes seconds - a first one, a
        /// counter service that hangs - holds this thread alone, never the CPU load, the memory, the battery or the network.
        /// </summary>
        static void RunCounters()
        {
            while (true)
            {
                try
                {
                    ManualResetEvent gate = TestCounterGate;
                    if (gate != null) gate.WaitOne();
                    bool requested = Requested(), gpu = requested && Asked(ref _gpuAsked), disk = requested && Asked(ref _diskAsked);
                    if (_testMeters || (!gpu && !disk))
                    {
                        // nothing to read (or a test's fixed readings): both meters start over when they are asked again, and
                        // read "not known" until then (Forget); the flag goes last, as the sampler's does
                        lock (_lock) { _countersParked = true; Restart(_gpuMeter); Restart(_diskMeter); Forget(false, true, false, true); _countersSampling = false; }
                        _countersWake.WaitOne();
                        lock (_lock) _countersParked = false;
                        continue;
                    }
                    _countersSampling = true;
                    // a meter no longer asked for starts over when it comes back - and reads "not known" until its first new
                    // value (Forget), not the one from when it was last asked
                    if (gpu) SampleGpu(); else { Restart(_gpuMeter); Forget(false, true, false, false); }
                    if (disk) SampleDisk(); else { Restart(_diskMeter); Forget(false, false, false, true); }
                    _countersWake.WaitOne(disk ? FastSampleMs : SampleMs);
                    continue;
                }
                catch { }
                _countersWake.WaitOne(SampleMs);
            }
        }

        /// <summary>A meter's next reading starts over: what happened while nobody looked does not count.</summary>
        static void Restart(LoadMeter m) { if (m != null) m.Restart(); }

        /// <summary>
        /// Readings that are no longer current become "not known" (-1; the network: unavailable) -
        /// every one after a pause of the sampler, a costly meter's while it is not asked for. The fixed meters of a test
        /// (TestSet) stay as they are.
        /// </summary>
        static void Forget(bool cpu, bool gpu, bool net, bool disk)
        {
            if (cpu) _cpu = -1f;
            if (_testMeters) return;
            if (gpu) _gpu = -1f;
            if (net) _netOk = false;
            if (disk) _disk = -1f;
        }

        static void SampleCpu()
        {
            ulong idle, all;
            if (!SystemPort.Current.CpuTimes(out idle, out all)) return;
            if (_havePrev && all > _prevAll) _cpu = LoadOf(idle, all, _prevIdle, _prevAll);
            _prevIdle = idle; _prevAll = all; _havePrev = true;
        }

        /// <summary>
        /// The load between two readings. The idle time may be less than before: Linux' "iowait" part of it can go down
        /// (proc_stat(5)). The difference wrapped to a huge number, and a processor at its limit read 0 % for a second.
        /// </summary>
        static float LoadOf(ulong idle, ulong all, ulong idleBefore, ulong allBefore)
        {
            double rested = idle > idleBefore ? idle - idleBefore : 0;
            return (float)Math.Max(0.0, 1.0 - rested / (all - allBefore));
        }

        // ---- the GPU's load and the disks' activity: meters of the system's, made when they are first asked for ----
        static LoadMeter _gpuMeter, _diskMeter;
        static bool _gpuFailed, _diskFailed;
        static long _gpuFailedAt, _diskFailedAt;
        // a meter whose counters failed once is tried again a minute later - the counters
        // can be missing for a while (the performance counter service restarting, a graphics driver being updated),
        // and one failure used to leave the meter "unavailable" until the app was restarted
        const int CounterRetryMs = 60000;

        static void SampleGpu() { _gpu = Sample(ref _gpuMeter, SystemPort.Current.GpuMeter, ref _gpuFailed, ref _gpuFailedAt, _gpu); }
        static void SampleDisk() { _disk = Sample(ref _diskMeter, SystemPort.Current.DiskMeter, ref _diskFailed, ref _diskFailedAt, _disk); }

        /// <summary>A meter's next value: the one before while there is no new one, -1 while the meter fails.</summary>
        static float Sample(ref LoadMeter meter, Func<LoadMeter> make, ref bool failed, ref long failedAt, float before)
        {
            if (failed && Ticks.Since(failedAt) >= CounterRetryMs) failed = false;
            if (failed) return -1f;
            try
            {
                if (meter == null) meter = make();
                double v = meter.Read();
                return double.IsNaN(v) ? before : (float)Math.Max(0.0, Math.Min(1.0, v));   // (a load needs two readings)
            }
            catch
            {
                failed = true; failedAt = Ticks.Now;
                if (meter != null) { try { meter.Dispose(); } catch { } }
                meter = null;
                return -1f;
            }
        }

        // ---- network: the byte counters of the adapters that are up ----
        // counted adapter by adapter: the sums of two readings were compared, so an adapter
        // that came up in between (Wi-Fi connecting) added every byte it had moved since the boot to ONE reading - the
        // meter jumped to its top for a moment - and one adapter whose counters could not be read left the meter
        // "unavailable" for all
        static Dictionary<string, long[]> _netPrev = new Dictionary<string, long[]>();   // adapter id -> { received, sent } of the last reading
        static long _netPrevTick;
        static bool _netHave;

        /// <summary>
        /// The adapters whose bytes make the speed: the devices that are up, or without one the software adapters. Bytes
        /// through a VPN or a virtual switch go through the device under it too, and Windows lists each adapter's filters with
        /// the adapter's own counters: every byte of a cable was counted four times (measured).
        /// </summary>
        static List<NetworkInterface> Counted(NetworkInterface[] listed, Func<NetworkInterface, int> kindOf)
        {
            var counted = new List<NetworkInterface>();
            int best = 1;
            foreach (NetworkInterface ni in listed)
            {
                try
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback || ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    int kind = kindOf(ni);
                    if (kind < best) continue;
                    if (kind > best) { best = kind; counted.Clear(); }
                    counted.Add(ni);
                }
                catch { }   // this adapter says nothing now: the others still count
            }
            return counted;
        }

        static void SampleNetwork()
        {
            try
            {
                long drx = 0, dtx = 0;
                var now = new Dictionary<string, long[]>();
                foreach (NetworkInterface ni in Counted(NetworkInterface.GetAllNetworkInterfaces(), SystemPort.Current.AdapterKind))
                {
                    try
                    {
                        IPv4InterfaceStatistics st = ni.GetIPv4Statistics();
                        long rx = st.BytesReceived, tx = st.BytesSent;
                        string id = ni.Id ?? "";
                        now[id] = new[] { rx, tx };
                        long[] old;
                        if (_netHave && _netPrev.TryGetValue(id, out old)) { drx += Math.Max(0, rx - old[0]); dtx += Math.Max(0, tx - old[1]); }
                    }
                    catch { }   // this adapter says nothing now: the others still count
                }
                long tick = Ticks.Now;
                if (_netHave)
                {
                    double dt = (tick - _netPrevTick) / 1000.0;
                    if (dt > 0.05)
                    {
                        Volatile.Write(ref _netDown, drx / dt);
                        Volatile.Write(ref _netUp, dtx / dt);
                        _netOk = true;
                    }
                }
                _netPrev = now; _netPrevTick = tick; _netHave = true;
            }
            catch { _netOk = false; _netHave = false; }
        }

        static void SampleMemory()
        {
            float m = SystemPort.Current.MemoryLoad();
            if (m >= 0) _mem = m;
        }

        static void SampleBattery()
        {
            bool onAc, charging; int percent;
            if (!ReadPower(out onAc, out percent, out charging)) return;   // a refused call keeps the last reading
            _onAc = onAc; _battery = percent; _charging = charging;
        }

        /// <summary>
        /// The power state right now - one call to the system, no sampler, any thread: the
        /// one reader of the battery. The sampler above keeps its values from it (the battery gauge, the signals); the
        /// app's charger events and battery conditions and Settings › Developers › Diagnostics ask it directly, as they must see the
        /// change a power broadcast announces at once. Until then the app read the battery a second way (PowerAwake),
        /// and the two disagreed where Windows does not know: an unknown mains state was "plugged in" to the triggers
        /// and "on battery" to the onAc signal, and a percentage beside the "no battery" flag was the triggers' charge.
        /// onAc: true on the mains - also when the system cannot tell, the rule the triggers had: an
        /// unknown state never fires "unplugged". percent: 0..100, -1 without a battery or unknown.
        /// charging: the battery is actually being charged (not merely plugged in: a full battery, or one at its charge
        /// limit, is not). false when the system did not answer: then on the mains, -1 and not charging.
        /// </summary>
        public static bool ReadPower(out bool onAc, out int percent, out bool charging)
        {
            try { return SystemPort.Current.Power(out onAc, out percent, out charging); }
            catch { onAc = true; percent = -1; charging = false; return false; }
        }
    }
}
