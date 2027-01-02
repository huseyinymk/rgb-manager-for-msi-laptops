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

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// Keeps the laptop awake while its display is off, for the "Screen off" triggers (RgbAppContext.UpdateAwake holds
    /// the requests while the active profile has one and the power source allows it). On a Modern Standby machine a
    /// dark screen is the start of a standby session: the Desktop Activity Moderator freezes ordinary desktop
    /// apps a few seconds later and USB lighting controllers may be suspended (on the reference machine every zone
    /// goes dark). Two power requests change that: SYSTEM keeps the idle standby from deepening, EXECUTION keeps this
    /// process running with the screen dark. A sleep the user asks for (lid, button, Start menu) still happens. Set()
    /// is idempotent; Dispose() releases everything.
    /// </summary>
    sealed class PowerAwake : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct REASON_CONTEXT { public uint Version; public uint Flags; public IntPtr SimpleReasonString; }

        // The battery is read by the engine alone (SystemStats.ReadPower): this class read it a second
        // way for the app's charger events, battery conditions and Diagnostics (OnAcPower, Charging, BatteryPercent), and
        // the two readings disagreed where Windows does not know. It keeps the power requests only.

        const uint POWER_REQUEST_CONTEXT_VERSION = 0;
        const uint POWER_REQUEST_CONTEXT_SIMPLE_STRING = 1;
        const int PowerRequestSystemRequired = 1;
        const int PowerRequestExecutionRequired = 3;

        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr PowerCreateRequest(ref REASON_CONTEXT context);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool PowerSetRequest(IntPtr request, int type);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool PowerClearRequest(IntPtr request, int type);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool CloseHandle(IntPtr handle);

        readonly object _lock = new object();
        readonly Func<IntPtr, int, bool> _set, _clear;   // PowerSetRequest / PowerClearRequest (the self-test's stand-ins)
        IntPtr _request;
        IntPtr _reason;
        bool _active;
        string _lastError;

        public PowerAwake() : this(PowerSetRequest, PowerClearRequest) { }

        /// <summary>
        /// The self-test's: the requests set and cleared by the calls given - Windows refuses a request only when it
        /// will, and a refusal is what the test needs (the request object itself is Windows').
        /// </summary>
        PowerAwake(Func<IntPtr, int, bool> set, Func<IntPtr, int, bool> clear)
        {
            _set = set; _clear = clear;
        }

        /// <summary>true while both requests are held.</summary>
        public bool Active { get { lock (_lock) return _active; } }

        /// <summary>Why the last Set(true) was not fully honoured, or null.</summary>
        public string LastError { get { lock (_lock) return _lastError; } }

        /// <summary>Holds (true) or releases (false) the requests. Returns false when Windows refused one of them: then neither is held, and the next Set(true) asks again.</summary>
        public bool Set(bool on, string reason)
        {
            lock (_lock)
            {
                if (on == _active) return true;
                // a power request is Windows': on another system the laptop sleeps as its own settings say
                if (on && !OperatingSystem.IsWindows()) { _lastError = "only Windows is asked to stay awake"; return false; }
                if (!on)
                {
                    if (_request != IntPtr.Zero)
                    {
                        _clear(_request, PowerRequestExecutionRequired);
                        _clear(_request, PowerRequestSystemRequired);
                    }
                    _active = false;
                    return true;
                }
                _lastError = null;
                if (_request == IntPtr.Zero)
                {
                    _reason = Marshal.StringToHGlobalUni(string.IsNullOrEmpty(reason) ? "RGB lighting while the screen is off" : reason);
                    var ctx = new REASON_CONTEXT();
                    ctx.Version = POWER_REQUEST_CONTEXT_VERSION;
                    ctx.Flags = POWER_REQUEST_CONTEXT_SIMPLE_STRING;
                    ctx.SimpleReasonString = _reason;
                    IntPtr h = PowerCreateRequest(ref ctx);
                    if (h == IntPtr.Zero || h == new IntPtr(-1))
                    {
                        _lastError = "PowerCreateRequest failed (error " + Marshal.GetLastWin32Error() + ")";
                        Marshal.FreeHGlobal(_reason); _reason = IntPtr.Zero;   // the next try makes its own: a refusal repeated at every power change leaked one string each
                        return false;
                    }
                    _request = h;
                }
                bool system = _set(_request, PowerRequestSystemRequired);
                if (!system) _lastError = "system request refused (error " + Marshal.GetLastWin32Error() + ")";
                bool execution = _set(_request, PowerRequestExecutionRequired);
                if (!execution) _lastError = "execution request refused (error " + Marshal.GetLastWin32Error() + ")";
                // held only when both were granted: a refusal counted as held, so every later Set(true)
                // returned at once (on == _active) and the request was never asked for again while the log and the
                // diagnostics said "held". The one that was granted is let go again - Windows counts the requests, and
                // the next Set(true) asks for both afresh.
                _active = system && execution;
                if (!_active)
                {
                    if (system) _clear(_request, PowerRequestSystemRequired);
                    if (execution) _clear(_request, PowerRequestExecutionRequired);
                }
                return _active;
            }
        }

        public void Dispose()
        {
            lock (_lock)
            {
                try { Set(false, null); } catch { }
                if (_request != IntPtr.Zero) { try { CloseHandle(_request); } catch { } _request = IntPtr.Zero; }
                if (_reason != IntPtr.Zero) { Marshal.FreeHGlobal(_reason); _reason = IntPtr.Zero; }
            }
        }
    }
}
