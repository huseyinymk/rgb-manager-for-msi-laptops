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
using System.Net.NetworkInformation;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// What the engine asks of the operating system: the loads, the power, the volume, the screen's
    /// brightness and picture, the sound that plays, the switches a keyboard shows with little lights. WindowsSystem and
    /// LinuxSystem answer; the samplers above (SystemStats, SystemLevels, SystemIndicators, AudioCapture, ScreenSampler) keep
    /// the pace, the smoothing and the last values, and are the same on both. Every answer is a reading: nothing is changed.
    /// Any thread, unless a member says otherwise.
    /// </summary>
    abstract class SystemPort
    {
        public static readonly SystemPort Current = OperatingSystem.IsWindows() ? new WindowsSystem() : OperatingSystem.IsLinux() ? new LinuxSystem() : (SystemPort)new NoSystem();

        /// <summary>The processors' time since the start: idle, and idle and busy together, in any unit; false when unread.</summary>
        public abstract bool CpuTimes(out ulong idle, out ulong all);

        /// <summary>The share of the memory in use, 0..1; -1 = unread.</summary>
        public abstract float MemoryLoad();

        /// <summary>
        /// The power now: onAc (also when the system cannot tell), percent 0..100 or -1 without a battery or unknown, charging
        /// - the battery is being charged, not merely plugged in. false when the system did not answer.
        /// </summary>
        public abstract bool Power(out bool onAc, out int percent, out bool charging);

        /// <summary>The load of the graphics processor; throws where the system has no such reading.</summary>
        public abstract LoadMeter GpuMeter();

        /// <summary>The share of the time the disks are busy; throws where the system has no such reading.</summary>
        public abstract LoadMeter DiskMeter();

        /// <summary>The volume of the default sound output. The caller disposes it; one thread.</summary>
        public abstract OutputVolume Volume();

        /// <summary>The brightness of the built-in display, 0..1; -1 = there is none, or the system does not say. Throws when the question failed.</summary>
        public abstract float ScreenBrightness();

        /// <summary>
        /// Tells the brightness whenever it changes, until what is returned is disposed; null where the system tells nothing
        /// by itself (ScreenBrightness is asked then). Throws where it refuses.
        /// </summary>
        public abstract IDisposable WatchScreenBrightness(Action<float> changed);

        /// <summary>A network adapter is a Wi-Fi one.</summary>
        public virtual bool IsWireless(NetworkInterface adapter) { return adapter.NetworkInterfaceType == NetworkInterfaceType.Wireless80211; }

        /// <summary>
        /// What an adapter of the system's list is: 2 = a device, 1 = software (a VPN, a virtual switch; also when the
        /// system does not say), 0 = a layer laid over another adapter, which has that one's counters.
        /// </summary>
        public virtual int AdapterKind(NetworkInterface adapter) { return 1; }

        /// <summary>The default sound output and the default microphones are muted (no such device: false). One thread at a time.</summary>
        public abstract void Mutes(out bool output, out bool microphone);

        /// <summary>The touchpad is switched off.</summary>
        public abstract bool TouchpadOff();

        /// <summary>The discrete graphics processor: 1 = on, 0 = asleep, -1 = none or unread. Asking never wakes it.</summary>
        public abstract int DiscreteGpu();

        /// <summary>How long nobody has touched a key, the mouse or the touchpad; 0 where the system does not say.</summary>
        public abstract double SecondsSinceInput();

        /// <summary>A lock key is on; false when unread.</summary>
        public abstract bool LockKey(LockKey key, out bool on);

        /// <summary>A program uses the microphone, the camera, right now. This one is not counted: an effect that listens to the microphone must not set off the trigger for a call.</summary>
        public abstract bool MicrophoneInUse();
        public abstract bool CameraInUse();

        /// <summary>
        /// Plays the sound the laptop plays - or the one its default microphone hears - into the sink, on the calling thread,
        /// until the sink wants no more or the stream ends: null when it ended because another output (microphone) is the
        /// default now - the next call follows it -, else why.
        /// </summary>
        public abstract string Listen(ISoundSink sink, bool microphone);

        /// <summary>The desktop of the primary screen, shrunk; throws where the system does not show it. The caller disposes it; one thread.</summary>
        public abstract ScreenPicture Screen(int width, int height);
    }

    enum LockKey { Caps, Num, Scroll }

    /// <summary>A load that is the work between two readings.</summary>
    abstract class LoadMeter : IDisposable
    {
        /// <summary>The load since the Read before, 0..1; NaN after the start and after Restart, and when there is none yet. Throws when the reading failed.</summary>
        public abstract double Read();

        /// <summary>The next Read compares with nothing: what happened until then does not count.</summary>
        public abstract void Restart();
        public abstract void Dispose();
    }

    abstract class OutputVolume : IDisposable
    {
        /// <summary>The volume 0..1 and the mute switch; level -1 = unknown. error: "" when the system has no sound output or all is well, else what failed.</summary>
        public abstract void Read(out float level, out bool muted, out string error);
        public abstract void Dispose();
    }

    /// <summary>Where the sound goes (AudioCapture).</summary>
    interface ISoundSink
    {
        /// <summary>Somebody still wants the sound.</summary>
        bool Wanted { get; }

        /// <summary>The stream runs at this rate from now on.</summary>
        void Begin(int rate);

        /// <summary>The next samples, interleaved, -1..1; more than one array may come before a Tick.</summary>
        void Samples(float[] interleaved, int frames, int channels);
        void Silence(int frames);

        /// <summary>About ten milliseconds have passed.</summary>
        void Tick();
    }

    abstract class ScreenPicture : IDisposable
    {
        /// <summary>The desktop now, width x height pixels of 0x__RRGGBB, rows from the top; false when there is none at the moment.</summary>
        public abstract bool Take(int[] pixels);
        public abstract void Dispose();
    }

    /// <summary>A system the engine knows nothing of: every reading is unknown.</summary>
    sealed class NoSystem : SystemPort
    {
        public override bool CpuTimes(out ulong idle, out ulong all) { idle = all = 0; return false; }
        public override float MemoryLoad() { return -1; }
        public override bool Power(out bool onAc, out int percent, out bool charging) { onAc = true; percent = -1; charging = false; return false; }
        public override LoadMeter GpuMeter() { throw new PlatformNotSupportedException(); }
        public override LoadMeter DiskMeter() { throw new PlatformNotSupportedException(); }
        public override OutputVolume Volume() { throw new PlatformNotSupportedException(); }
        public override float ScreenBrightness() { return -1; }
        public override IDisposable WatchScreenBrightness(Action<float> changed) { return null; }
        public override void Mutes(out bool output, out bool microphone) { output = microphone = false; }
        public override bool TouchpadOff() { return false; }
        public override int DiscreteGpu() { return -1; }
        public override double SecondsSinceInput() { return 0; }
        public override bool LockKey(LockKey key, out bool on) { on = false; return false; }
        public override bool MicrophoneInUse() { return false; }
        public override bool CameraInUse() { return false; }
        public override string Listen(ISoundSink sink, bool microphone) { return "no sound capture on this system"; }
        public override ScreenPicture Screen(int width, int height) { throw new PlatformNotSupportedException(); }
    }
}
