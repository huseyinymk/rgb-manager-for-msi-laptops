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
using System.Text;
using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.Packages.MsiAcpi
{
    /// <summary>
    /// MSI's ACPI-WMI channel to the embedded controller (root\WMI, class MSI_ACPI). Get_Data reads one byte of EC RAM: package byte 0 = the address; the reply's byte 0
    /// is the success flag (0 = failed), byte 1 the value.
    /// Get_EC returns a flag byte and the EC firmware version ("15M1IMS2.112" on the GE68 HX 14VIG). MSI_Event carries the EC's hotkey notifications: MSIEvt 0x22000B with every Fn
    /// combination, 0x22005C after Fn+Esc (the Fn lock toggled), 0x220019 after Fn+F5 (the microphone mute
    /// toggled) — recorded here. One thing is written, by one method, SetKeyboardLight: the level of a
    /// one-color keyboard backlight, in one byte. No other address
    /// and no other Set_* method is in this class's vocabulary. The WMI class is only accessible with administrator rights (the
    /// instance enumeration is denied otherwise); every failure lands in LastError, reads as "unavailable" and is
    /// retried at most once a minute (the MSI_Event watcher too: RewatchIfDue) - an access refusal
    /// marked as one (FailureText). MSI's ACPI method behind the calls is not thread-safe on the firmware side:
    /// our own calls are serialised here. Any thread.
    /// </summary>
    public static class MsiWmi
    {
        // MSI_Event's code for "the Fn lock toggled": the event of the Fn lock register the settings learned
        // (MsiEcDriver.ConfigureFnLock). A map's Fn lock names its own ("event"); the driver acts on the code the Fn lock
        // signal in use names, and on no other (the codes of the other events are in the summary above)
        public const uint EventFnLock = 0x22005C;
        const int RetryMs = 60000;
        /// <summary>The byte of a one-color keyboard backlight: its low two bits are the level, 0 (off) to 3; bit 7 stays as it is.</summary>
        const int KeyboardLightAt = 0xD3;
        const int KeyboardLightLevels = 3;
        const string RightsMark = "(administrator rights needed)";

        static readonly object _lock = new object();
        static Wmi _wmi;                                                   // the open channel, null = closed
        static string _path;                                               // MSI_ACPI's instance
        static bool _failed;
        static long _failTick = Ticks.Now - RetryMs * 2;
        static volatile string _lastError = "";
        static object _watcher;                                            // the running watcher of MSI_Event (_start's), null = none (under _lock)
        // how a watcher is started: WMI's MSI_Event (StartWmiWatcher) - the loop self-test puts a
        // stand-in here, by reflection, that fails or runs and that it stops as WMI may, and so tries RewatchIfDue
        // without WMI; it had no test
        static Func<object> _start = StartWmiWatcher;
        static Action<uint> _handlers;
        static long _watchFailTick = Ticks.Now - RetryMs * 2;   // when the watcher last failed to start or stopped (under _lock)
        static volatile string _watchError = "";                          // why it does not run ("" while it does, or before it was asked for)
        // the app let go of the channel (Shutdown): nothing is opened again in this process - a
        // sampler's pass that ran on reopened it, and could start a watcher, after the app's exit had closed them
        static volatile bool _shutDown;

        /// <summary>Last failure text (empty while everything works).</summary>
        public static string LastError { get { return _lastError; } }
        /// <summary>The last failure was a refusal: Windows opens the channel to administrators only.</summary>
        public static bool NeedsRights { get { return _lastError.Contains(RightsMark); } }

        // ---- the MSI_ACPI instance (under _lock) ----

        static bool Open()
        {
            if (_wmi != null) return true;
            if (_shutDown) return false;
            if (_failed && Ticks.Since(_failTick) < RetryMs) return false;
            try
            {
                _wmi = new Wmi(@"root\WMI");
                _path = null;
                foreach (WmiObject o in _wmi.Query("SELECT * FROM MSI_ACPI")) using (o) { if (_path == null) _path = o.Path; }
                if (_path == null) { Fail("MSI_ACPI: no instance (MSI's ACPI-WMI driver is not present)"); return false; }
                _failed = false; _lastError = "";
                return true;
            }
            catch (Exception ex) { Fail(FailureText("MSI_ACPI", ex)); return false; }
        }

        /// <summary>
        /// A failure's text for LastError: what failed, WMI's own words (in Windows' display language), and "(administrator
        /// rights needed)" when it was an access refusal - the English mark the msi-ec driver reads to say NeedsAdmin,
        /// whatever the language of WMI's words. The one text of every WMI failure here: the method
        /// calls (Call) gave WMI's words alone, so a refusal there read "Erişim engellendi" on a Turkish Windows and the
        /// driver took it for a missing channel.
        /// </summary>
        static string FailureText(string what, Exception ex)
        {
            return what + ": " + ex.Message + (IsAccessDenied(ex) ? " " + RightsMark : "");
        }

        static bool IsAccessDenied(Exception ex)
        {
            var we = ex as WmiException;
            if (we != null && we.IsAccessDenied) return true;
            if (ex is UnauthorizedAccessException) return true;
            return ex.Message != null && ex.Message.IndexOf("denied", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static void Fail(string why)
        {
            _lastError = why; _failed = true; _failTick = Ticks.Now;
            Close();
        }

        static void Close()
        {
            if (_wmi != null) { try { _wmi.Dispose(); } catch { } _wmi = null; }
            _path = null;
        }

        /// <summary>
        /// Invokes a Get_* method (never anything else) with a 32-byte package whose byte 0 is arg0 (arg0 &lt; 0: no
        /// input, for Get_EC) and returns the reply package's bytes, or null. Under _lock.
        /// </summary>
        static byte[] Call(string method, int arg0)
        {
            if (!method.StartsWith("Get", StringComparison.Ordinal)) throw new InvalidOperationException("MsiWmi only reads: " + method);
            return Send(method, arg0 >= 0 ? new[] { (byte)arg0 } : null);
        }

        /// <summary>
        /// Under _lock: any method of MSI_ACPI with the first bytes of its package (null: no input). Call, SetKeyboardLight and
        /// MajorVersion alone use it. A failure closes the channel for a minute, for everybody; optional: a method some laptops may
        /// not have - only a refusal for the rights closes it then.
        /// </summary>
        static byte[] Send(string method, byte[] first, bool optional = false)
        {
            if (!Open()) return null;
            try
            {
                using (WmiObject inp = _wmi.InputOf("MSI_ACPI", method))
                {
                    if (inp != null && first != null && inp.Has("Data"))
                        using (WmiObject pkg = _wmi.NewObject("Package_32"))
                        {
                            byte[] b = new byte[32]; first.CopyTo(b, 0);
                            pkg["Bytes"] = b;
                            inp["Data"] = pkg;
                        }
                    using (WmiObject outp = _wmi.Call(_path, method, inp))
                    // the reply's embedded package is a COM object of its own: let go of it here, as of
                    // the others (it was left to the finalizer - one for every byte read)
                    using (var emb = outp != null ? outp["Data"] as WmiObject : null)
                    {
                        byte[] r = emb != null ? emb["Bytes"] as byte[] : null;
                        if (r == null) { _lastError = method + ": no data in the reply"; return null; }
                        return r;
                    }
                }
            }
            catch (Exception ex)
            {
                if (optional && !IsAccessDenied(ex)) _lastError = FailureText(method, ex); else Fail(FailureText(method, ex));
                return null;
            }
        }

        /// <summary>One byte of EC RAM (address 0..255) through Get_Data, or -1 when it cannot be read.</summary>
        public static int ReadEc(int address)
        {
            if (address < 0 || address > 255) return -1;
            lock (_lock) { RewatchIfDue(); return ReadOne(address); }
        }

        // under _lock
        static int ReadOne(int address)
        {
            byte[] r = Call("Get_Data", address);
            if (r == null || r.Length < 2) return -1;
            if (r[0] == 0) { _lastError = "Get_Data(0x" + address.ToString("X2") + ") failed"; return -1; }
            return r[1];
        }

        /// <summary>
        /// The major version of the channel (Get_WMI: reply byte 1), -1 when the channel is not open. The keyboard's
        /// light can be set through it from 2 on. 0: an open channel does not say it - it
        /// closed for a minute then, over and over, and the msi-ec driver's readings came and went.
        /// </summary>
        public static int MajorVersion()
        {
            lock (_lock)
            {
                byte[] r = Send("Get_WMI", null, true);
                return _wmi == null ? -1 : r == null || r.Length < 2 || r[0] == 0 ? 0 : r[1];
            }
        }

        /// <summary>The level of a one-color keyboard backlight, 0 (off) to 3; -1 when it cannot be read.</summary>
        public static int KeyboardLight()
        {
            int b = ReadEc(KeyboardLightAt);
            return b < 0 ? -1 : b & 3;
        }

        /// <summary>
        /// Sets that level: the one byte this class writes - its other bits read first and
        /// bit 7 kept. false: it could not be read or written. Whether the laptop has such a keyboard is the caller's to know
        /// (the driver msi-keyboard-light goes by the firmware's family).
        /// </summary>
        public static bool SetKeyboardLight(int level)
        {
            if (level < 0 || level > KeyboardLightLevels) return false;
            lock (_lock)
            {
                int now = ReadOne(KeyboardLightAt);
                if (now < 0) return false;
                byte[] r = Send("Set_Data", new[] { (byte)KeyboardLightAt, (byte)(now & 0x80 | level) });
                if (r == null || r.Length < 1) return false;
                if (r[0] == 0) { _lastError = "Set_Data(0x" + KeyboardLightAt.ToString("X2") + ") failed"; return false; }
                return true;
            }
        }

        /// <summary>The EC firmware version from Get_EC ("15M1IMS2.112 …" with the interface flag byte), or null.</summary>
        public static string EcInfo()
        {
            lock (_lock)
            {
                RewatchIfDue();
                byte[] r = Call("Get_EC", -1);
                if (r == null || r.Length < 3 || r[0] == 0) return null;
                var sb = new StringBuilder();
                for (int i = 2; i < r.Length && r[i] != 0; i++) sb.Append(r[i] >= 32 && r[i] < 127 ? (char)r[i] : '.');
                return sb.ToString().Trim() + " (flag 0x" + r[1].ToString("X2") + ")";
            }
        }

        // ---- MSI_Event ----

        /// <summary>MSI's hotkey notifications (the MSIEvt code), raised on a WMI thread. The watcher runs while anyone listens.</summary>
        public static event Action<uint> Event
        {
            add { lock (_lock) { _handlers += value; if (_watcher == null) StartWatcher(); } }
            remove
            {
                object stop = null;
                lock (_lock) { _handlers -= value; if (_handlers == null) { stop = _watcher; _watcher = null; } }
                StopWatcher(stop);   // outside the lock (see StopWatcher)
            }
        }

        /// <summary>Under _lock: the watcher for whoever listens (_start). One that fails is tried again by RewatchIfDue.</summary>
        static void StartWatcher()
        {
            if (_shutDown) return;
            try
            {
                _watcher = _start();
                _watchError = "";
            }
            catch (Exception ex)
            {
                _lastError = FailureText("MSI_Event", ex);
                _watchError = _lastError;
                _watchFailTick = Ticks.Now;
                _watcher = null;
            }
        }

        /// <summary>
        /// Under _lock: WMI's watcher of MSI_Event, started, with its events and its stop wired (OnEvent, Stopped). The
        /// failure of one that does not start goes on to StartWatcher.
        /// </summary>
        static object StartWmiWatcher()
        {
            var w = new WmiWatch(@"root\WMI", "SELECT * FROM MSI_Event", OnEvent, delegate(WmiWatch watch, string why) { Stopped(watch, why); });
            w.Start();
            return w;
        }

        /// <summary>
        /// Under _lock, at every read of the controller: while someone listens and the watcher does not
        /// run - it could not start, or it stopped (Stopped: a restart of WMI ends it) - it is started again, at most once
        /// a minute (RetryMs). Until then a watcher that failed once was never tried again: the Fn lock followed its key
        /// with the driver's 30 s look only, for the rest of the session, and nothing said so (EventsState says it now).
        /// </summary>
        static void RewatchIfDue()
        {
            if (_handlers == null || _watcher != null || _shutDown) return;
            if (Ticks.Since(_watchFailTick) < RetryMs) return;
            StartWatcher();
        }

        /// <summary>
        /// A watcher stopped by itself, with WMI's reason: forgotten when it is the running one, which RewatchIfDue then
        /// starts again - true; false for one taken out of _watcher before (Shutdown, the last listener). On the watcher's
        /// own thread. The loop self-test's stand-in stops here without WMI.
        /// </summary>
        static bool Stopped(object watcher, string status)
        {
            lock (_lock)
            {
                if (watcher == null || !ReferenceEquals(watcher, _watcher)) return false;
                _watcher = null;
                _watchError = "the watcher stopped (" + status + ")";
                _watchFailTick = Ticks.Now;
                return true;
            }
        }

        /// <summary>
        /// Whether MSI's events are heard, for the driver's Diagnostics: "watching", or why not
        /// (what failed, retried once a minute at most), or "nobody listens".
        /// </summary>
        public static string EventsState
        {
            get
            {
                lock (_lock)
                {
                    if (_watcher != null) return "watching";
                    if (_handlers == null) return "nobody listens";
                    return "not watching - " + (_watchError.Length > 0 ? _watchError : "not started yet") + "; tried again within a minute";
                }
            }
        }

        /// <summary>
        /// Stops a watcher the caller has already taken out of _watcher. Never under _lock: a watcher's
        /// Stop could wait for an event that was being delivered, whose handler waits for _lock - ours does not wait
        /// (WmiWatch), and the rule costs nothing.
        /// </summary>
        static void StopWatcher(object w)
        {
            var d = w as IDisposable;
            if (d != null) { try { d.Dispose(); } catch { } }
        }

        static void OnEvent(WmiObject ev)
        {
            uint code;
            try
            {
                object v = ev["MSIEvt"];
                if (v == null) return;
                code = unchecked((uint)Convert.ToInt64(v));   // (WMI hands a uint32 over as a signed number)
            }
            catch { return; }
            Action<uint> h;
            lock (_lock) h = _handlers;
            if (h != null) { try { h(code); } catch { } }   // outside the lock: a handler may read the EC (which locks)
        }

        /// <summary>
        /// App exit: stops the watcher and drops the instance - for good: nothing is opened again in
        /// this process (Open, StartWatcher), so a reading that comes later reads nothing.
        /// </summary>
        public static void Shutdown()
        {
            object stop;
            lock (_lock) { _shutDown = true; stop = _watcher; _watcher = null; _handlers = null; Close(); }
            StopWatcher(stop);   // outside the lock (see StopWatcher)
        }
    }
}
