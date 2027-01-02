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
using System.Threading;
using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// Two levels a user turns with the keyboard's own keys (LevelMeterEffect), as the operating system gives them
    /// (SystemPort): the volume of the default sound output and the brightness of the built-in display. Both are only READ. A sampler thread lives while somebody asks (every getter stamps the request;
    /// five seconds without one and the thread ends, and the next getter starts another
    /// this said it parks): the volume is read 25 times a second (one in-process call); the brightness arrives
    /// with the system's own change event and is read once at the start and every ten seconds as a backstop - five times a
    /// second where the system tells nothing by itself.
    /// -1 = unknown (no sound device, an external monitor only). Values are volatile fields: any thread.
    /// </summary>
    public static class SystemLevels
    {
        const int IdleAfterMs = 5000, SampleMs = 40, VolumeRetryMs = 3000, BrightnessEveryMs = 10000, BrightnessLookMs = 200, WatcherRetryMs = 10000;

        static readonly object _lock = new object();
        static Thread _thread;
        static long _request = Ticks.Now - IdleAfterMs * 2;         // (Volatile: any thread asks, the reader looks)
        static long _brightRequest = Ticks.Now - IdleAfterMs * 2;
        static volatile float _volume = -1f, _brightness = -1f;
        static volatile bool _muted, _test;
        // what went wrong last, one text per reading, each cleared by that reading's next success:
        // the one error text was never cleared, so one COM error while the sound device changed, or one WMI refusal at
        // the start, stood on Settings › Developers › Diagnostics for the whole session while both readings worked
        static volatile string _volumeError = "", _brightnessError = "", _eventsError = "";

        /// <summary>The master volume of the default sound output, 0..1; -1 = unknown.</summary>
        public static double Volume { get { Touch(false); return _volume; } }
        /// <summary>The default sound output is muted.</summary>
        public static bool Muted { get { Touch(false); return _muted; } }
        /// <summary>The brightness of the built-in display, 0..1; -1 = unknown (no such display, or Windows does not say).</summary>
        public static double ScreenBrightness { get { Touch(true); return _brightness; } }

        /// <summary>
        /// ScreenBrightness to the whole percent (-1 = unknown): what the lighting follows - the main
        /// brightness that follows the screen (AppSettings.MasterFollowsScreen), a zone's "Follow the screen brightness"
        /// (DeviceDesign.FollowScreen). Windows reports the brightness in whole percent; the rounding keeps a float's
        /// 0.39 from reading as 0.38999998 beside a main brightness of 0.39. (the screen at 39, the
        /// lights at 39) It was 5 % steps, so that adaptive brightness moving the screen in small steps would not write a
        /// zone's controller memory at every step - which it does not anyway: a zone that plays from its memory is written
        /// once its state has been still for the device's settle time (0.4 s on the reference keyboard, 0.8 s on its bar),
        /// so a ramp is one write at its end.
        /// </summary>
        public static double ScreenBrightnessRounded
        {
            get { double b = ScreenBrightness; return b < 0 ? -1 : Math.Round(b * 100) / 100; }
        }

        /// <summary>For Settings › Developers › Diagnostics' "Levels:" line: what was read last, and what failed since the last reading that worked.</summary>
        public static string Describe()
        {
            double v = Volume, b = ScreenBrightness;
            var errors = new System.Collections.Generic.List<string>();
            foreach (string e in new[] { _volumeError, _brightnessError, _eventsError }) if (e.Length > 0) errors.Add(e);
            return "volume " + (v < 0 ? "unknown" : Math.Round(v * 100) + "%" + (Muted ? " (muted)" : "")) + ", screen brightness " + (b < 0 ? "unknown" : Math.Round(b * 100) + "%")
                 + (errors.Count > 0 ? " - " + string.Join("; ", errors.ToArray()) : "");
        }

        /// <summary>
        /// Self-tests: fixed readings instead of the machine's (volume below -1.5 = back
        /// to the real ones); while they are held no getter starts the sampler, and a running one reads nothing. The
        /// app never calls it, the --ui-shots copy included (this said "the UI tour").
        /// </summary>
        public static void TestSet(double volume, bool muted, double brightness)
        {
            if (volume < -1.5) { _test = false; return; }
            _test = true; _volume = (float)volume; _muted = muted; _brightness = (float)brightness;
        }

        static void Touch(bool brightness)
        {
            long now = Ticks.Now;
            Volatile.Write(ref _request, now);
            if (brightness) Volatile.Write(ref _brightRequest, now);
            if (_thread != null || _test) return;
            lock (_lock)
            {
                if (_thread != null) return;
                var t = new Thread(Run);
                t.IsBackground = true; t.Name = "SystemLevels"; t.Priority = ThreadPriority.BelowNormal;
                try { t.SetApartmentState(ApartmentState.MTA); } catch { }
                _thread = t;
                t.Start();
            }
        }

        static void Run()
        {
            OutputVolume vol = null;
            IDisposable watch = null;
            bool told = true;   // the system tells a change of the brightness by itself (until it says that it does not)
            long volumeTick = Ticks.Now - VolumeRetryMs * 2, brightTick = Ticks.Now - BrightnessEveryMs * 2, watchTick = Ticks.Now - WatcherRetryMs * 2;
            try
            {
                while (true)
                {
                    long now = Ticks.Now;
                    // Ticks.Since: a plain subtraction reads a stamp older than 24.9 days (a sleep that
                    // long inside one pause) as "a moment ago" - the sampler would run on for nobody
                    if (Ticks.Since(Volatile.Read(ref _request), now) > IdleAfterMs) break;
                    if (!_test)
                    {
                        // ---- the volume ----
                        if (vol == null && Ticks.Since(volumeTick, now) >= VolumeRetryMs)
                        {
                            volumeTick = now;
                            try { vol = SystemPort.Current.Volume(); }
                            catch (Exception ex) { _volumeError = "volume: " + ex.Message; }
                        }
                        if (vol == null) { if (!_test) _volume = -1f; }
                        else
                        {
                            float level = -1f; bool mute = false; string error;
                            try { vol.Read(out level, out mute, out error); }
                            catch (Exception ex) { error = ex.Message; Close(ref vol); }
                            // (the volume last: whoever finds it known reads the mute state that came with it)
                            if (!_test) { if (level >= 0) _muted = mute; _volume = level; }   // (a self-test's readings came while this one was asked: they stand)
                            // each reading's error is cleared by its next success
                            _volumeError = error.Length == 0 ? "" : "volume: " + error;
                        }
                        // ---- the brightness: only while it is asked for ----
                        bool wanted = Ticks.Since(Volatile.Read(ref _brightRequest), now) <= IdleAfterMs;   // (the brightness asked for once, weeks ago, while the volume is read on)
                        if (wanted && told && watch == null && Ticks.Since(watchTick, now) >= WatcherRetryMs) { watchTick = now; watch = StartWatch(out told); }   // a system that refuses is not asked 25 times a second
                        if (!wanted) Close(ref watch);
                        if (wanted && Ticks.Since(brightTick, now) >= (told ? BrightnessEveryMs : BrightnessLookMs)) { brightTick = now; ReadBrightness(); }
                    }
                    Thread.Sleep(SampleMs);
                }
            }
            catch (Exception ex) { _volumeError = "levels: " + ex.Message; }   // the sampler's own failure: the next sampler's first reading clears it
            finally
            {
                Close(ref vol);
                Close(ref watch);
                lock (_lock) _thread = null;
            }
        }

        static void Close<T>(ref T held) where T : class, IDisposable
        {
            T old = held;
            held = null;
            if (old != null) { try { old.Dispose(); } catch { } }
        }

        /// <summary>The system's own notice of every change; told: false where it has none, and the brightness is looked at instead.</summary>
        static IDisposable StartWatch(out bool told)
        {
            told = true;
            try
            {
                IDisposable w = SystemPort.Current.WatchScreenBrightness(delegate(float b) { if (!_test) _brightness = b; });
                told = w != null;
                _eventsError = "";
                return w;
            }
            catch (Exception ex) { _eventsError = "brightness events: " + ex.Message; return null; }
        }

        static void ReadBrightness()
        {
            try
            {
                float found = SystemPort.Current.ScreenBrightness();
                if (!_test) _brightness = found;
                _brightnessError = "";
            }
            catch (Exception ex) { _brightnessError = "brightness: " + ex.Message; if (!_test) _brightness = -1f; }
        }
    }
}
