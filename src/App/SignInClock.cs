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
using System.Runtime.InteropServices;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// How long ago the user signed in to this session, and whether that makes the app's start part of the
    /// machine's own start-up. What the app does differently then: its start-up animation waits longer for calm streams
    /// (RgbAppContext.PollStartup), and a run of MSI's LEDKeeper in the start-up gets a streamed device's
    /// memory written under its stream (RgbAppContext.AfterLedKeeper). (Once it also wrote the lighting controllers' memory
    /// again 10 s and 45 s after they connected; that was taken out - SteelSeriesDevice's constructor says why.) The
    /// clock is Windows' own record of the session - its logon time against its current time (measured on the reference
    /// machine: the logon time is the second explorer and sihost of the session started, 26 s after the boot) -, not the
    /// system's uptime:
    /// with Fast Startup (on by default) a power-on after "Shut down" resumes the hibernated system - the uptime counts
    /// from the last full boot, days - and the user signs in afresh; a sign-out and sign-in restarts the programs of the
    /// session the same way. At first this lived in OtherLightingSoftware and counted only while a program of the
    /// packages' lists was running - on the reference machine MSI's (whose LEDKeeper the app can follow:
    /// LedKeeperWatch); the machine's start-up counts whatever runs beside it.
    /// </summary>
    static class SignInClock
    {
        [DllImport("wtsapi32.dll", SetLastError = true)] static extern bool WTSQuerySessionInformationW(IntPtr server, int sessionId, int infoClass, out IntPtr buffer, out int bytes);
        [DllImport("wtsapi32.dll")] static extern void WTSFreeMemory(IntPtr memory);
        const int WTS_CURRENT_SESSION = -1, WTSSessionInfo = 24;

        /// <summary>WTSINFOW: what Windows keeps about a session; the logon time and the current time are read (FILETIME ticks, UTC).</summary>
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WtsInfo
        {
            public int State, SessionId, IncomingBytes, OutgoingBytes, IncomingFrames, OutgoingFrames, IncomingCompressedBytes, OutgoingCompressedBytes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string WinStationName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 17)] public string Domain;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 21)] public string UserName;
            public long ConnectTime, DisconnectTime, LastInputTime, LogonTime, CurrentTime;
        }

        /// <summary>
        /// A start this soon after the sign-in counts as the machine's start-up (seconds). Chosen for the start-ups measured
        /// on the reference machine, with room to spare: the restless first seconds (frames that did not show at one boot,
        /// first memory writes that did not show at two others) came within a minute, and
        /// the three runs of MSI's LEDKeeper at a sign-in within 75 s (2, 18 and 65 s after it).
        /// </summary>
        public const double StartUpSeconds = 180;

        /// <summary>Windows' record of this session (WTSINFOW), or false when Windows does not give it. Read only; a few milliseconds.</summary>
        static bool TryReadSession(out WtsInfo info)
        {
            info = default(WtsInfo);
            IntPtr buffer = IntPtr.Zero;
            try
            {
                int bytes;
                if (!WTSQuerySessionInformationW(IntPtr.Zero, WTS_CURRENT_SESSION, WTSSessionInfo, out buffer, out bytes) || buffer == IntPtr.Zero || bytes < Marshal.SizeOf(typeof(WtsInfo))) return false;
                info = (WtsInfo)Marshal.PtrToStructure(buffer, typeof(WtsInfo));
                return true;
            }
            catch { return false; }
            finally { if (buffer != IntPtr.Zero) { try { WTSFreeMemory(buffer); } catch { } } }
        }

        /// <summary>Seconds since the user signed in to this session, or -1 when Windows does not say. Read only; a few milliseconds.</summary>
        static double SecondsAgo()
        {
            WtsInfo info;
            if (!TryReadSession(out info) || info.LogonTime <= 0 || info.CurrentTime < info.LogonTime) return -1;
            return (info.CurrentTime - info.LogonTime) / 1e7;
        }

        /// <summary>
        /// When the user signed in to this session (UTC): Windows' own record of it, the session's logon time
        /// - or MinValue when Windows does not say. For a moment that has passed (RgbAppContext.AfterLedKeeper: where a run
        /// of LEDKeeper began), which StartingUp's "now" cannot judge; a moment Windows recorded, not one worked out from the
        /// wall clock now (the self-test's rule of monotonic waits). Read only; a few milliseconds.
        /// </summary>
        public static DateTime SignedInUtc()
        {
            WtsInfo info;
            if (!TryReadSession(out info) || info.LogonTime <= 0) return DateTime.MinValue;
            try { return DateTime.FromFileTimeUtc(info.LogonTime); }
            catch (ArgumentOutOfRangeException) { return DateTime.MinValue; }
        }

        /// <summary>true while the machine starts up: the user signed in less than StartUpSeconds ago (why: "the user signed in 3 s ago").</summary>
        public static bool StartingUp(out string why)
        {
            return StartingUp(SecondsAgo(), out why);
        }

        /// <summary>StartingUp with the sign-in's age given (seconds; below 0: not known, no start-up) - the self-test's way in.</summary>
        static bool StartingUp(double signedInSeconds, out string why)
        {
            why = null;
            if (!(signedInSeconds >= 0 && signedInSeconds < StartUpSeconds)) return false;
            why = "the user signed in " + signedInSeconds.ToString("0", CultureInfo.InvariantCulture) + " s ago";
            return true;
        }
    }
}
