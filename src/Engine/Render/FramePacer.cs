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
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;
using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// A wait between two frames - the render loop's, and the window's motion ticker's (the app's Motion) -: a
    /// high-resolution waitable timer (Windows 10 1803+), whose 16.7 ms really is 16.7 ms whatever the system timer
    /// resolution is. A plain WaitOne(16) only keeps its time while timeBeginPeriod(1) is honoured, and Windows 11 does
    /// not guarantee that for a process whose windows are hidden - the app in the tray: measured here,
    /// WaitOne(16) took 28.5 ms on average at the default resolution (a "60 fps" loop at 35 fps, in an uneven 15.6 /
    /// 31.2 ms rhythm) and 17.1 ms with this timer, with or without timeBeginPeriod. The wait also ends when the event
    /// it is given is set (the render loop's wake event: a configuration change). Falls back to the event's own timed
    /// wait where the timer does not exist. On Linux an event's timed wait keeps its time to a fraction of a millisecond,
    /// in whole ones: what is left of the last is slept away. Each user has a pacer of its own, used by one
    /// thread at a time.
    /// </summary>
    public sealed class FramePacer : IDisposable
    {
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern IntPtr CreateWaitableTimerExW(IntPtr attributes, string name, uint flags, uint access);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetWaitableTimer(IntPtr timer, ref long dueTime, int period, IntPtr routine, IntPtr arg, bool resume);
        [DllImport("kernel32.dll")]
        static extern bool CancelWaitableTimer(IntPtr timer);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern uint WaitForMultipleObjects(uint count, IntPtr[] handles, bool waitAll, uint milliseconds);
        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr handle);

        const uint CREATE_WAITABLE_TIMER_HIGH_RESOLUTION = 0x00000002, TIMER_ALL_ACCESS = 0x1F0003, WAIT_OBJECT_0 = 0, WAIT_FAILED = 0xFFFFFFFF;

        IntPtr _timer;
        readonly IntPtr[] _handles = new IntPtr[2];

        public FramePacer()
        {
            if (!OperatingSystem.IsWindows()) return;
            try { _timer = CreateWaitableTimerExW(IntPtr.Zero, null, CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, TIMER_ALL_ACCESS); }
            catch { _timer = IntPtr.Zero; }
        }

        /// <summary>true when the waits keep their time (Windows' high-resolution timer exists, or this is Linux); else they are as coarse as the system timer.</summary>
        public bool HighResolution { get { return _timer != IntPtr.Zero || OperatingSystem.IsLinux(); } }

        /// <summary>Waits the given seconds, or until wake (may be null) is set - true then (the event is consumed). Zero or less returns at once.</summary>
        public bool Wait(double seconds, AutoResetEvent wake)
        {
            if (seconds <= 0) return false;
            if (_timer == IntPtr.Zero) return CoarseWait(seconds, wake);
            long due = -(long)(seconds * 10000000.0);   // relative time in 100 ns units
            if (due > -1) due = -1;
            SafeWaitHandle sh = wake != null ? wake.SafeWaitHandle : null;
            bool added = false;
            try
            {
                if (sh != null) sh.DangerousAddRef(ref added);
                if (!SetWaitableTimer(_timer, ref due, 0, IntPtr.Zero, IntPtr.Zero, false)) return CoarseWait(seconds, wake);
                uint timeout = (uint)(seconds * 1000.0) + 100;
                if (sh == null)
                {
                    _handles[0] = _timer;
                    // a wait that fails returns at once: without the fallback the loop would spin through its whole frame time
                    if (WaitForMultipleObjects(1, _handles, false, timeout) == WAIT_FAILED) return CoarseWait(seconds, wake);
                    return false;
                }
                _handles[0] = sh.DangerousGetHandle();
                _handles[1] = _timer;
                uint r = WaitForMultipleObjects(2, _handles, false, timeout);
                if (r == WAIT_OBJECT_0) { CancelWaitableTimer(_timer); return true; }   // the auto-reset event: consumed by the wait
                if (r == WAIT_FAILED) { CancelWaitableTimer(_timer); return CoarseWait(seconds, wake); }
                return false;
            }
            catch { return CoarseWait(seconds, wake); }
            finally { if (added) sh.DangerousRelease(); }
        }

        static bool CoarseWait(double seconds, AutoResetEvent wake)
        {
            int ms = (int)(seconds * 1000.0);
            if (OperatingSystem.IsLinux())
            {
                if (ms > 0) { if (wake == null) Thread.Sleep(ms); else if (wake.WaitOne(ms)) return true; }
                Libc.SleepMicroseconds((int)((seconds - ms / 1000.0) * 1000000.0));
                return false;
            }
            if (ms < 1) { Thread.Sleep(0); return false; }
            if (wake != null) return wake.WaitOne(ms);
            Thread.Sleep(ms);
            return false;
        }

        public void Dispose()
        {
            IntPtr t = _timer;
            _timer = IntPtr.Zero;
            if (t != IntPtr.Zero) { try { CloseHandle(t); } catch { } }
        }
    }
}
