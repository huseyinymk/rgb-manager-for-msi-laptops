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
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// One thread that waits on everything Linux tells through a file descriptor: the kernel's news of
    /// devices and of the charger (a netlink socket), a clock that was set and a computer that woke up (a timer that such a
    /// change cancels), the keyboards (EvdevKeys) and the desktop (X11Desktop). The display and the lid have no news of their
    /// own that a program may hear without a service in between: they are read once a second, and only while a trigger asks
    /// about the screen. The lock screen and a shutdown come over D-Bus (LinuxSession); a sign-out is the stop signal, which
    /// the one who runs the app takes (HeadlessApp, the window).
    /// Hotkeys are the desktop's here: its own settings give a key to a command ("rmfml toggle").
    /// </summary>
    [SupportedOSPlatform("linux")]
    sealed class LinuxWatch : SystemWatch
    {
        const int AF_NETLINK = 16, SOCK_RAW = 3, SOCK_CLOEXEC = 0x80000, SOCK_NONBLOCK = 0x800, NETLINK_KOBJECT_UEVENT = 15;

        readonly Thread _thread;
        readonly int _wake, _news, _clock;
        readonly byte[] _buffer = new byte[8192];
        readonly EvdevKeys _keys;
        X11Desktop _desktop;
        LinuxSession _session;
        double _asleep;
        bool _leave, _keysOn;
        bool? _displayOn, _lidClosed;

        public LinuxWatch(RgbAppContext app, bool quiet) : base(app, quiet)
        {
            _wake = Libc.eventfd(0, Libc.O_NONBLOCK | Libc.O_CLOEXEC);
            _news = OpenNews();
            _clock = Libc.ClockWatch();
            _asleep = Libc.SecondsAsleep();
            _keys = new EvdevKeys(Key, app.Store.Log);
            _thread = new Thread(Run) { IsBackground = true, Name = "SystemWatch" };
        }

        /// <summary>The kernel's own messages about devices (group 1), which every account may hear; -1 = refused.</summary>
        int OpenNews()
        {
            int fd = Libc.socket(AF_NETLINK, SOCK_RAW | SOCK_CLOEXEC | SOCK_NONBLOCK, NETLINK_KOBJECT_UEVENT);
            if (fd < 0) return -1;
            // sockaddr_nl: the family, two bytes of nothing, our number (0: the kernel gives one), the groups
            var address = new byte[12];
            address[0] = AF_NETLINK; address[8] = 1;
            if (Libc.bind(fd, address, 12) == 0) return fd;
            App.Store.Log("System watch: the kernel's device news are refused (error " + Marshal.GetLastPInvokeError() + ")");
            Libc.close(fd);
            return -1;
        }

        protected override void Begin()
        {
            _thread.Start();
            if (!Quiet) _ = ListenToSession();
        }

        // ---- the lock screen and the shutdown

        async Task ListenToSession()
        {
            try
            {
                LinuxSession s = await LinuxSession.Listen(locked => Post(delegate { SessionLocked(locked); }), () => Post(ShutsDown));
                Post(delegate { _session = s; });
            }
            catch (Exception ex) { App.Store.Log("Session: a locked screen and a shutdown are not heard here (" + ex.Message + ")"); }
        }

        /// <summary>The computer waits until this thread has ended: its last work lets the shutdown go on.</summary>
        void ShutsDown()
        {
            OnAppNow(delegate { SessionAsks(true, "PrepareForShutdown"); });
            OnAppNow(delegate { SessionEnd("the computer shuts down"); });
        }

        protected override void Wake() { Libc.write(_wake, BitConverter.GetBytes(1UL), 8); }

        void Run()
        {
            var fds = new List<Libc.PollFd>();
            while (!_leave)
            {
                fds.Clear();
                Wait(fds, _wake); Wait(fds, _news); Wait(fds, _clock);
                int keys = fds.Count;
                foreach (int fd in _keys.Files) Wait(fds, fd);
                int desktop = fds.Count;
                if (_desktop != null) Wait(fds, _desktop.File);
                Libc.PollFd[] all = fds.ToArray();
                // (what Xlib has read already is no longer in its socket)
                bool late = _desktop != null && _desktop.HasEvents;
                int n = Libc.poll(all, (nuint)all.Length, late ? 0 : NeedsScreen ? 1000 : -1);
                try
                {
                    if (n > 0)
                    {
                        if (all[0].Returned != 0) { Libc.read(_wake, _buffer, 8); DoWork(); if (_leave) break; }
                        foreach (Libc.PollFd f in all)
                        {
                            if (f.Returned == 0 || f.Fd == _wake) continue;
                            if (f.Fd == _news) ReadNews();
                            else if (f.Fd == _clock) ClockMoved();
                        }
                        // those still open: the work above may have closed them, and a closed one's number may be another file's
                        for (int i = keys; i < desktop; i++) if (all[i].Returned != 0 && _keys.Files.Contains(all[i].Fd)) _keys.Read(all[i].Fd);
                    }
                    if (_desktop != null) _desktop.Read();
                    if (NeedsScreen) LookAtScreen();
                }
                catch (Exception ex) { App.Store.Log("System watch: " + ex.Message); }
            }
            _keys.Dispose();
            if (_desktop != null) _desktop.Dispose();
            if (_session != null) _session.Dispose();
            foreach (int fd in new[] { _wake, _news, _clock }) if (fd >= 0) Libc.close(fd);
        }

        static void Wait(List<Libc.PollFd> fds, int fd) { if (fd >= 0) fds.Add(new Libc.PollFd { Fd = fd, Events = Libc.POLLIN }); }

        // ---- devices and the charger

        void ReadNews()
        {
            nint n;
            while ((n = Libc.read(_news, _buffer, (nuint)_buffer.Length)) > 0)
            {
                string kind = Field(_buffer, (int)n, "SUBSYSTEM");
                if (kind == "hidraw") DeviceChange();
                else if (kind == "power_supply") OnApp(App.OnPowerStatusChanged);
                else if (kind == "input" && _keysOn) _keys.Look();
            }
        }

        /// <summary>The value of one line of a kernel message ("add@/devices/...", then NAME=value, each ended by a zero), or null.</summary>
        static string Field(byte[] message, int length, string name)
        {
            foreach (string line in Encoding.UTF8.GetString(message, 0, length).Split((char)0))
                if (line.Length > name.Length && line[name.Length] == '=' && line.StartsWith(name, StringComparison.Ordinal)) return line.Substring(name.Length + 1);
            return null;
        }

        // ---- the clock and sleep

        /// <summary>
        /// The clock was set, or the computer woke up: the time it has slept since its start tells which. Nothing is heard
        /// before a sleep; when it began is counted back from its length.
        /// </summary>
        void ClockMoved()
        {
            Libc.read(_clock, _buffer, 8);   // (fails with ECANCELED, and that is the news)
            Libc.ArmClockWatch(_clock);
            double all = Libc.SecondsAsleep(), slept = all - _asleep;
            _asleep = all;
            if (slept < 1) { OnApp(App.OnClockChanged); return; }
            App.Store.Log("Power: awake again after " + slept.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " s");
            DateTime now = DateTime.UtcNow;
            App.OnSuspending(now.AddSeconds(-slept));   // the moment it began, not a wait
            OnApp(App.OnResumed);
        }

        // ---- the display and the lid

        bool NeedsScreen { get { return !Quiet && App.NeedsScreenWatch; } }

        void LookAtScreen()
        {
            bool on = DisplayIsOn(), closed = LidIsClosed();
            if (_lidClosed != closed)
            {
                if (_lidClosed != null) App.Store.Log("Power: lid " + (closed ? "closed" : "open"));
                _lidClosed = closed;
                OnApp(delegate { App.OnLidState(closed); });
            }
            if (_displayOn == on) return;
            if (_displayOn != null) App.Store.Log("Power: display " + (on ? "on" : "off"));
            _displayOn = on;
            OnApp(delegate { App.OnDisplayState(on); });
        }

        /// <summary>The built-in display's own state; a computer without one counts any display.</summary>
        static bool DisplayIsOn()
        {
            bool any = false, on = false;
            foreach (string d in Directory.Exists("/sys/class/drm") ? Directory.GetDirectories("/sys/class/drm", "card*-*") : new string[0])
            {
                if (Libc.Text(d + "/status") != "connected") continue;
                bool lit = Libc.Text(d + "/dpms") != "Off";
                string name = Path.GetFileName(d);
                if (name.Contains("-eDP-") || name.Contains("-LVDS-") || name.Contains("-DSI-")) return lit;
                any = true; on |= lit;
            }
            return on || !any;
        }

        static bool LidIsClosed()
        {
            foreach (string d in Directory.Exists("/proc/acpi/button/lid") ? Directory.GetDirectories("/proc/acpi/button/lid") : new string[0])
            {
                string s = Libc.Text(d + "/state");
                if (s != null) return s.EndsWith("closed", StringComparison.Ordinal);
            }
            return false;
        }

        // ---- what is listened to while it is asked for

        protected override void Listen(bool keys, bool program, bool attention)
        {
            Post(delegate
            {
                if (keys != _keysOn)
                {
                    _keysOn = keys;
                    if (keys) _keys.Look(); else { _keys.Close(); ClearModifiers(); }
                }
                if ((program || attention) && _desktop == null)
                {
                    try { _desktop = new X11Desktop(); }
                    catch (Exception ex) { if (!_noDesktop) App.Store.Log("Program in front: " + ex.Message); _noDesktop = true; }
                }
                if (_desktop == null) return;
                _desktop.Program = program ? (Action<string>)(exe => OnApp(delegate { ProgramInFrontIs(exe); })) : null;
                _desktop.Attention = attention ? (Action<IntPtr, bool, string>)App.NoteAttention : null;
                if (!attention) App.ClearAttention();
                _desktop.Look();
            });
        }
        bool _noDesktop;   // said once

        protected override string ProgramInFront()
        {
            try { using (var d = new X11Desktop()) return d.ProgramInFront(); }
            catch (Exception) { return null; }   // (no X display: Listen says so)
        }

        // ---- hotkeys

        public override void ApplyHotkeys() { }
        public override void HoldHotkeys(bool hold) { }
        public override string HotkeyNote { get { return ""; } }   // (the settings have no hotkeys here)

        public override void Dispose()
        {
            if (HasEnded) return;
            base.Dispose();
            if (!_thread.IsAlive) return;
            Post(delegate { _leave = true; });
            if (!Answering) _thread.Join(1000);   // (at a shutdown that thread waits for this one)
        }
    }
}
