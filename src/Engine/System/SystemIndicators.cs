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

using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// States a keyboard may show with little indicator LEDs of its own, as the system has them (SystemPort): the sound muted, the
    /// microphone muted, the touchpad switched off - and the discrete GPU's power state, which some laptops show with
    /// their power LED. The system signal source hands them out as the standard signals mute, micMute, touchpadOff
    /// and dgpuActive (SystemSignals); which key carries which LED is the keyboard package's ("indicator"), and the
    /// lock-key effect and the keyboard view read them through the bus. (A laptop's Fn lock lives in its embedded controller: a signal driver's fnLock, not this reader's.)
    /// PollAsync refreshes at most four times a second; every read is guarded, and a failure reads as "off". Any thread
    /// may ask: the refresh itself always runs on the thread pool (Windows' sound interfaces are used on its threads only - see Poll).
    /// Comments neutral: they described this generic reader by the reference keyboard's keys.
    /// </summary>
    public static class SystemIndicators
    {
        const int PollIntervalMs = 250;

        static readonly object _lock = new object();
        // the stamps start two intervals in the past: the first poll, and its first look at the sound devices, are due at once
        static long _lastPollTick = Ticks.Now - PollIntervalMs * 2;   // under _lock
        // ---- under _lock: what the getters hand out ----
        static bool _audioMuted, _micMuted, _touchpadOff;
        static bool _polled;   // the first refresh has ended: until then the states are not known

        /// <summary>Audio output muted (the standard signal mute).</summary>
        public static bool AudioMuted { get { lock (_lock) return _audioMuted; } }
        /// <summary>Default microphone muted (micMute): the console or the communications capture endpoint.</summary>
        public static bool MicMuted { get { lock (_lock) return _micMuted; } }
        /// <summary>The precision touchpad is switched off (touchpadOff).</summary>
        public static bool TouchpadOff { get { lock (_lock) return _touchpadOff; } }

        /// <summary>
        /// The first refresh has ended (PollAsync runs it on the thread pool): the states above and
        /// DiscreteGpuState are readings from then on. Before it they are only their starting values - "not muted", "no
        /// discrete GPU" -, which the windows source handed out as readings: the first ask of a muted machine read "not
        /// muted", and the first Probe left dgpuActive out for two seconds, as on a machine without the chip.
        /// </summary>
        public static bool Polled { get { lock (_lock) return _polled; } }

        static bool _test;   // (under _lock) a self-test's states are held (TestSet): no refresh reads the machine

        /// <summary>
        /// Self-tests: fixed states instead of the machine's - the sound and the microphone
        /// muted or not, the touchpad off or not, the discrete GPU's state (1 on, 0 off, -1 unknown) -, readings at once
        /// (Polled); while they are held no refresh asks Core Audio, the registry or the device list. held false: the
        /// machine's again, from the next refresh (due at once). The app never calls it.
        /// </summary>
        public static void TestSet(bool held, bool audioMuted, bool micMuted, bool touchpadOff, int gpuState)
        {
            lock (_lock)
            {
                _test = held;
                if (held) { _audioMuted = audioMuted; _micMuted = micMuted; _touchpadOff = touchpadOff; _gpuState = gpuState; _polled = true; }
                else _lastPollTick = Ticks.Now - PollIntervalMs * 2;
            }
        }

        const int GpuRefreshMs = 2000;
        static long _gpuTick = Ticks.Now - GpuRefreshMs * 2;   // the refresh's own
        static int _gpuState = -1;                                        // under _lock

        /// <summary>The discrete GPU's power state: 1 = on, 0 = off (the laptop runs on the integrated GPU), -1 = unknown / no discrete GPU found.</summary>
        public static int DiscreteGpuState { get { lock (_lock) return _gpuState; } }

        // CapsLockOn / NumLockOn / ScrollLockOn went: the keyboard view read the lock keys here, and
        // reads them through the bus now (the windows source's capsLock, numLock, scrollLock) like every other indicator

        /// <summary>
        /// Refreshes the states when the last poll is older than a quarter second. Runs on the thread pool only, from
        /// PollAsync's work item - whoever asked for the refresh (the render thread, the UI thread, the windows signal
        /// source) - so the Core Audio objects are made and called on MTA threads only: made
        /// on the UI thread, an STA, a later call from a pool thread holding the lock would be marshalled back to the UI
        /// thread - which may be waiting for that very lock (AudioMuted). Private: PollAsync is the way in -
        /// the keyboard view's own 300 ms poll of it went, it reads the bus. Its STA guard
        /// ("from an STA, hand the refresh to the pool") went with that: no STA thread can reach it any more.
        /// The reads run outside the lock, which only guards the states handed out: one refresh runs at a time
        /// (PollAsync), so the sound objects are the refresh's alone. A look at the default sound devices, once a
        /// second now, takes about a millisecond (measured: 0.75 ms, 5.8 ms the first time) - the render thread, which asks
        /// for the states every frame, no longer waits for it.
        /// </summary>
        static void Poll()
        {
            long now = Ticks.Now;
            lock (_lock)
            {
                if (_test || Ticks.Since(_lastPollTick, now) < PollIntervalMs) return;
                _lastPollTick = now;
            }
            bool audio, mic;
            SystemPort.Current.Mutes(out audio, out mic);
            bool touchpad = SystemPort.Current.TouchpadOff();
            int gpu = -2;   // -2: not read this time
            if (Ticks.Since(_gpuTick, now) >= GpuRefreshMs) { _gpuTick = now; gpu = SystemPort.Current.DiscreteGpu(); }
            lock (_lock)
            {
                if (_test) return;   // a self-test's states came while this refresh read: they stand
                _audioMuted = audio; _micMuted = mic; _touchpadOff = touchpad;
                if (gpu != -2) _gpuState = gpu;
                _polled = true;   // (the first refresh always reads the GPU's state too: its stamp starts two intervals back)
            }
        }

        static int _asyncBusy;

        /// <summary>
        /// Like Poll(), for a caller that must not wait - the render thread, the UI thread (SystemSignals): when a refresh is due
        /// it runs on the thread pool and the caller goes on with the states of the last one (at most a quarter
        /// second old). Core Audio and the device list can take milliseconds - too much for a frame.
        /// </summary>
        public static void PollAsync()
        {
            long now = Ticks.Now;
            lock (_lock) { if (_test || Ticks.Since(_lastPollTick, now) < PollIntervalMs) return; }
            if (System.Threading.Interlocked.CompareExchange(ref _asyncBusy, 1, 0) != 0) return;   // one refresh at a time
            try
            {
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    try { Poll(); } catch { }
                    finally { System.Threading.Interlocked.Exchange(ref _asyncBusy, 0); }
                });
            }
            catch { System.Threading.Interlocked.Exchange(ref _asyncBusy, 0); }
        }
    }
}
