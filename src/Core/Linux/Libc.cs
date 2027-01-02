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
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;

namespace RgbManagerForMsiLaptops.Core
{
    /// <summary>The few calls of Linux' C library the app makes, and the small files of /sys and /proc read whole.</summary>
    static class Libc
    {
        public const int O_RDONLY = 0, O_RDWR = 2, O_NONBLOCK = 0x800, O_CLOEXEC = 0x80000;
        public const short POLLIN = 1, POLLERR = 8, POLLHUP = 16, POLLNVAL = 32;
        public const int EINTR = 4, EIO = 5, EAGAIN = 11, ENODEV = 19, EINVAL = 22;

        [StructLayout(LayoutKind.Sequential)]
        public struct PollFd { public int Fd; public short Events, Returned; }

        [DllImport("libc", SetLastError = true)] public static extern int open(string path, int flags);
        [DllImport("libc", SetLastError = true)] public static extern int close(int fd);
        [DllImport("libc")] public static extern uint getuid();
        [DllImport("libc", SetLastError = true)] public static extern nint read(int fd, byte[] buffer, nuint count);
        [DllImport("libc", SetLastError = true)] public static extern nint write(int fd, byte[] buffer, nuint count);
        [DllImport("libc", SetLastError = true)] public static extern int ioctl(int fd, nuint request, byte[] data);
        [DllImport("libc", SetLastError = true)] public static extern int poll([In, Out] PollFd[] fds, nuint count, int timeoutMs);
        [DllImport("libc", SetLastError = true)] public static extern int eventfd(uint start, int flags);
        [DllImport("libc", SetLastError = true)] public static extern int socket(int family, int type, int protocol);
        [DllImport("libc", SetLastError = true)] public static extern int bind(int fd, byte[] address, uint length);
        [DllImport("libc", SetLastError = true)] static extern int timerfd_create(int clock, int flags);
        [DllImport("libc", SetLastError = true)] static extern int timerfd_settime(int fd, int flags, ref ITIMERSPEC value, IntPtr old);
        [DllImport("libc", SetLastError = true)] static extern int clock_gettime(int clock, out TIMESPEC now);

        [StructLayout(LayoutKind.Sequential)]
        struct TIMESPEC { public nint Seconds, Nanoseconds; }
        [StructLayout(LayoutKind.Sequential)]
        struct ITIMERSPEC { public TIMESPEC Interval, Value; }
        [DllImport("libc")] static extern int nanosleep(ref TIMESPEC wanted, IntPtr left);

        const int CLOCK_REALTIME = 0, CLOCK_MONOTONIC = 1, CLOCK_BOOTTIME = 7, TFD_TIMER_ABSTIME = 1, TFD_TIMER_CANCEL_ON_SET = 2;

        /// <summary>
        /// A descriptor that becomes readable when the system's time is set and when the computer wakes up from a sleep; a
        /// read of it then fails with ECANCELED, and it is armed again by ArmClockWatch. -1 = not to be had.
        /// </summary>
        public static int ClockWatch()
        {
            int fd = timerfd_create(CLOCK_REALTIME, O_NONBLOCK | O_CLOEXEC);
            if (fd >= 0) ArmClockWatch(fd);
            return fd;
        }

        public static void ArmClockWatch(int fd)
        {
            var never = new ITIMERSPEC { Value = new TIMESPEC { Seconds = int.MaxValue } };   // (January 2038: as far as every system's number goes)
            timerfd_settime(fd, TFD_TIMER_ABSTIME | TFD_TIMER_CANCEL_ON_SET, ref never, IntPtr.Zero);
        }

        /// <summary>How long the computer has slept since it was started, in seconds: one of the two clocks stands still meanwhile.</summary>
        public static double SecondsAsleep()
        {
            TIMESPEC boot, awake;
            if (clock_gettime(CLOCK_BOOTTIME, out boot) != 0 || clock_gettime(CLOCK_MONOTONIC, out awake) != 0) return 0;
            return boot.Seconds - awake.Seconds + (boot.Nanoseconds - awake.Nanoseconds) / 1e9;
        }

        /// <summary>A sleep shorter than a millisecond (nothing for zero or less).</summary>
        public static void SleepMicroseconds(int us)
        {
            if (us <= 0) return;
            var t = new TIMESPEC { Seconds = us / 1000000, Nanoseconds = us % 1000000 * 1000 };
            nanosleep(ref t, IntPtr.Zero);
        }

        /// <summary>The number of an ioctl that hands size bytes both ways: _IOC(_IOC_READ | _IOC_WRITE, type, number, size).</summary>
        public static nuint ReadWrite(char type, int number, int size) { return (nuint)(3u << 30 | (uint)size << 16 | (uint)type << 8 | (uint)number); }

        /// <summary>A small file's text without the white space around it, or null when it cannot be read.</summary>
        public static string Text(string file)
        {
            try { return File.ReadAllText(file).Trim(); }
            catch (Exception) { return null; }
        }

        /// <summary>
        /// A file's bytes up to where it ends. File.ReadAllBytes goes by the file's size, and a binary file of /sys says 4096
        /// whatever is in it: that read fails with "end of file".
        /// </summary>
        public static byte[] Bytes(string file)
        {
            using (FileStream f = File.OpenRead(file))
            using (var all = new MemoryStream()) { f.CopyTo(all); return all.ToArray(); }
        }

        /// <summary>A small file's whole number, or the fallback.</summary>
        public static long Number(string file, long fallback)
        {
            long v;
            return long.TryParse(Text(file), NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : fallback;
        }
    }
}
