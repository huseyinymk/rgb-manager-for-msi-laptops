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
using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// The operating system's own signal source, built into the engine: what it tells about the machine, under the standard
    /// names. It is the samplers the app already had - SystemStats (loads, battery), SystemLevels
    /// (volume, screen brightness), SystemIndicators (mute, microphone mute, touchpad, the discrete GPU's power) -
    /// presented through the bus, and what this class asks the system itself (SystemPort): the lock keys' toggle states
    /// (Caps, Num and Scroll Lock) and whether the microphone or the camera is in use.
    /// This said "nothing new is read". Loads, volume and brightness come as percentages.
    /// Any thread; every value is the samplers' last one (the microphone's and the camera's use at most a second old), a
    /// lock key's the state of the moment it is asked.
    /// </summary>
    public sealed class SystemSignals : ISignalDriver
    {
        static readonly string[] _signals =
        {
            SignalNames.CpuLoad, SignalNames.MemoryLoad, SignalNames.GpuLoad, SignalNames.DiskActivity, SignalNames.NetworkDown, SignalNames.NetworkUp,
            SignalNames.Battery, SignalNames.Charging, SignalNames.OnAc, SignalNames.Volume, SignalNames.ScreenBrightness,
            SignalNames.Mute, SignalNames.MicMute, SignalNames.TouchpadOff, SignalNames.CapsLock, SignalNames.NumLock, SignalNames.ScrollLock,
            SignalNames.MicInUse, SignalNames.CameraInUse, SignalNames.DgpuActive
        };

        const int MediaRefreshMs = 1000;

        readonly object _mediaLock = new object();
        long _micTick = Ticks.Now - MediaRefreshMs * 2, _camTick = Ticks.Now - MediaRefreshMs * 2;
        bool _mic, _cam;

        static readonly string SourceId = OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsLinux() ? "linux" : "system";
        public string Id { get { return SourceId; } }
        public Disclosure Disclosure { get { return Disclosure.None; } }
        public string[] Signals { get { return _signals; } }

        public SignalAccess Access(out string reason) { reason = ""; return SignalAccess.Available; }

        public event Action<string> SignalEvent { add { } remove { } }   // the system's states are polled; nothing is pushed

        public SignalInfo[] Probe()
        {
            var list = new System.Collections.Generic.List<SignalInfo>();
            foreach (string s in _signals)
            {
                double v;
                // a desktop has no battery, a machine without a discrete GPU no power state: only what reads here.
                // The GPU's state only once the indicators were read (SystemIndicators.Polled): the
                // first Probe came before that read - it runs on the thread pool - and left dgpuActive out as on a machine
                // without the chip, an answer the bus keeps for two seconds. Until then it is offered: it cannot be told yet
                if (s == SignalNames.Battery && !TryGet(s, out v)) continue;
                if (s == SignalNames.DgpuActive && !TryGet(s, out v) && SystemIndicators.Polled) continue;
                list.Add(new SignalInfo(s, true, null));
            }
            return list.ToArray();
        }

        // the samplers start and park by themselves when they are read: asking is reading
        public bool TryGet(string signal, out double value)
        {
            value = 0;
            switch (signal)
            {
                case SignalNames.CpuLoad: return Percent(SystemStats.CpuLoad, out value);
                case SignalNames.MemoryLoad: return Percent(SystemStats.MemoryLoad, out value);
                case SignalNames.GpuLoad: return Percent(SystemStats.GpuLoad, out value);
                case SignalNames.DiskActivity: return Percent(SystemStats.DiskActivity, out value);
                case SignalNames.NetworkDown: value = SystemStats.NetworkDown; return value >= 0;
                case SignalNames.NetworkUp: value = SystemStats.NetworkUp; return value >= 0;
                case SignalNames.Battery: { int b = SystemStats.BatteryPercent; value = b; return b >= 0; }
                case SignalNames.Charging: value = SystemStats.Charging ? 1 : 0; return true;
                case SignalNames.OnAc: value = SystemStats.OnAcPower ? 1 : 0; return true;
                case SignalNames.Volume: return Percent(SystemLevels.Volume, out value);
                case SignalNames.ScreenBrightness: return Percent(SystemLevels.ScreenBrightness, out value);
                // the indicators are readings once their first refresh has ended (Polled): before it
                // "not muted" was handed out as a reading of a machine that may be muted
                case SignalNames.Mute: SystemIndicators.PollAsync(); value = SystemIndicators.AudioMuted ? 1 : 0; return SystemIndicators.Polled;
                case SignalNames.MicMute: SystemIndicators.PollAsync(); value = SystemIndicators.MicMuted ? 1 : 0; return SystemIndicators.Polled;
                case SignalNames.TouchpadOff: SystemIndicators.PollAsync(); value = SystemIndicators.TouchpadOff ? 1 : 0; return SystemIndicators.Polled;
                case SignalNames.DgpuActive: { SystemIndicators.PollAsync(); int g = SystemIndicators.DiscreteGpuState; value = g; return g >= 0; }   // -1 before the first refresh too
                case SignalNames.CapsLock: return KeyToggled(LockKey.Caps, out value);
                case SignalNames.NumLock: return KeyToggled(LockKey.Num, out value);
                case SignalNames.ScrollLock: return KeyToggled(LockKey.Scroll, out value);
                case SignalNames.MicInUse: value = InUse(ref _micTick, ref _mic, SystemPort.Current.MicrophoneInUse) ? 1 : 0; return true;
                case SignalNames.CameraInUse: value = InUse(ref _camTick, ref _cam, SystemPort.Current.CameraInUse) ? 1 : 0; return true;
                default: return false;
            }
        }

        static bool Percent(double fraction, out double value)
        {
            value = fraction * 100.0;
            return fraction >= 0;
        }

        static bool KeyToggled(LockKey key, out double value)
        {
            bool on = false;
            bool read;
            try { read = SystemPort.Current.LockKey(key, out on); }
            catch { read = false; }
            value = on ? 1 : 0;
            return read;
        }

        /// <summary>
        /// Whether a program uses the microphone, or the camera: asked of the system at most once a second. Each by itself:
        /// one question asked for both, and a condition of the microphone went through every open file of every program on Linux.
        /// </summary>
        bool InUse(ref long tick, ref bool last, Func<bool> ask)
        {
            long now = Ticks.Now;
            lock (_mediaLock)
            {
                if (Ticks.Since(tick, now) < MediaRefreshMs) return last;
                tick = now;
            }
            bool on = false;
            try { on = ask(); } catch { }
            lock (_mediaLock) last = on;
            return on;
        }

        /// <summary>
        /// The readings Settings › Developers › Diagnostics shows nowhere else - the processor and
        /// memory loads, the mute, microphone mute and touchpad switches, the discrete GPU, the lock keys -, as this source
        /// hands them out: "windows: CPU 12%, memory 40%, mute off, microphone mute off, touchpad on, discrete GPU on, Caps
        /// Lock off, Num Lock on, Scroll Lock off" ("unknown" for one it has no reading of). Its "Meters:" and "Levels:"
        /// lines show the GPU, network, disk, microphone and camera use, the volume, the screen and the battery. It returned
        /// null, its note saying the page showed these samplers on lines of their own - it never showed these: a report of
        /// "the mute key's LED stays dark" did not say what Windows was read as. Reading is asking: the samplers run while
        /// the page is open, as for every source.
        /// </summary>
        public string Diagnostics()
        {
            var sb = new System.Text.StringBuilder(SourceId + ":");
            sb.Append(" CPU ").Append(PercentText(SignalNames.CpuLoad)).Append(", memory ").Append(PercentText(SignalNames.MemoryLoad));
            sb.Append(", mute ").Append(SwitchText(SignalNames.Mute, "on", "off")).Append(", microphone mute ").Append(SwitchText(SignalNames.MicMute, "on", "off"));
            sb.Append(", touchpad ").Append(SwitchText(SignalNames.TouchpadOff, "off", "on")).Append(", discrete GPU ").Append(SwitchText(SignalNames.DgpuActive, "on", "off"));
            sb.Append(", Caps Lock ").Append(SwitchText(SignalNames.CapsLock, "on", "off")).Append(", Num Lock ").Append(SwitchText(SignalNames.NumLock, "on", "off"));
            sb.Append(", Scroll Lock ").Append(SwitchText(SignalNames.ScrollLock, "on", "off"));
            return sb.ToString();
        }

        string PercentText(string signal)
        {
            double v;
            return TryGet(signal, out v) ? Math.Round(v).ToString(System.Globalization.CultureInfo.InvariantCulture) + "%" : "unknown";
        }

        /// <summary>A yes / no reading in words: whenOn for 1, whenOff for 0, "unknown" without a reading.</summary>
        string SwitchText(string signal, string whenOn, string whenOff)
        {
            double v;
            return TryGet(signal, out v) ? (v >= 0.5 ? whenOn : whenOff) : "unknown";
        }
    }
}
