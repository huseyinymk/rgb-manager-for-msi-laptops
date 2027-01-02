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
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// Windows tells its news to windows, so this is one: a top-level window that is never shown (a
    /// message-only one gets no broadcast), on a thread with a message loop of its own. Power, the lock screen, devices, the
    /// clock and the session's end come to it by themselves; the keys (RawInput), the program in front (ForegroundWatcher),
    /// the flashing taskbar buttons (the shell hook) and the hotkeys are registered while they are asked for. Everything
    /// registered belongs to this thread: other threads hand their work to it (Do).
    /// </summary>
    [SupportedOSPlatform("windows")]
    sealed class WindowsWatch : SystemWatch
    {
        delegate IntPtr WindowProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WNDCLASSEX
        {
            public int Size; public uint Style; public WindowProc Proc; public int ClassExtra, WindowExtra;
            public IntPtr Instance, Icon, Cursor, Background; public string Menu, ClassName; public IntPtr SmallIcon;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct MSG { public IntPtr Window; public uint Message; public IntPtr WParam, LParam; public uint Time; public int X, Y; }
        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        struct POWERBROADCAST_SETTING { public Guid PowerSetting; public int DataLength; public byte Data; }
        [StructLayout(LayoutKind.Sequential)]
        struct RAWINPUTDEVICE { public ushort UsagePage, Usage; public uint Flags; public IntPtr Target; }
        [StructLayout(LayoutKind.Sequential)]
        struct RAWINPUTHEADER { public uint Type, Size; public IntPtr Device, WParam; }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern ushort RegisterClassEx(ref WNDCLASSEX c);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool UnregisterClass(string name, IntPtr instance);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateWindowEx(uint exStyle, string className, string title, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr hwnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr DefWindowProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetMessage(out MSG m, IntPtr hwnd, uint first, uint last);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr DispatchMessage(ref MSG m);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] static extern void PostQuitMessage(int code);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr RegisterPowerSettingNotification(IntPtr hwnd, ref Guid setting, int flags);
        [DllImport("user32.dll")] static extern bool UnregisterPowerSettingNotification(IntPtr handle);
        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] devices, uint count, uint size);
        [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr input, uint command, byte[] data, ref uint size, uint headerSize);
        [DllImport("wtsapi32.dll", SetLastError = true)] static extern bool WTSRegisterSessionNotification(IntPtr hwnd, int flags);
        [DllImport("wtsapi32.dll")] static extern bool WTSUnRegisterSessionNotification(IntPtr hwnd);
        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterShellHookWindow(IntPtr hwnd);
        [DllImport("user32.dll", SetLastError = true)] static extern bool DeregisterShellHookWindow(IntPtr hwnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", SetLastError = true)] static extern bool ChangeWindowMessageFilterEx(IntPtr hwnd, uint msg, uint action, IntPtr info);

        const uint WM_DESTROY = 0x0002, WM_QUERYENDSESSION = 0x0011, WM_ENDSESSION = 0x0016, WM_TIMECHANGE = 0x001E, WM_INPUT = 0x00FF, WM_POWERBROADCAST = 0x0218, WM_DEVICECHANGE = 0x0219, WM_WTSSESSION_CHANGE = 0x02B1, WM_WORK = 0x8001, WM_LEAVE = 0x8002;
        const int PBT_APMSUSPEND = 0x0004, PBT_APMRESUMESUSPEND = 0x0007, PBT_APMPOWERSTATUSCHANGE = 0x000A, PBT_APMRESUMEAUTOMATIC = 0x0012, PBT_POWERSETTINGCHANGE = 0x8013;
        const int WTS_SESSION_LOCK = 0x7, WTS_SESSION_UNLOCK = 0x8;
        const uint RID_INPUT = 0x10000003, RIDEV_INPUTSINK = 0x00000100, RIDEV_REMOVE = 0x00000001, RIM_TYPEKEYBOARD = 1;
        const int RI_KEY_BREAK = 1, RI_KEY_E0 = 2, RI_KEY_E1 = 4;
        const int HSHELL_WINDOWDESTROYED = 2, HSHELL_WINDOWACTIVATED = 4, HSHELL_FLASH = 0x8006, HSHELL_RUDEAPPACTIVATED = 0x8004;
        const long ENDSESSION_CLOSEAPP = 0x1, ENDSESSION_CRITICAL = 0x40000000, ENDSESSION_LOGOFF = 0x80000000;

        // power settings (wdm.h): the display on, off or dimmed; the lid, 0 = closed - logged, so that a dark screen can be
        // told from a closed lid (a laptop may switch its lighting off with the lid whatever the app sends: the reference
        // machine does)
        static readonly Guid DisplayState = new Guid("6fe69556-704a-47a0-8f24-c28d936fda47"), LidState = new Guid("ba3e0f4d-b817-4094-a2d1-d56379e6a0f3");

        const string ClassName = "RgbManagerForMsiLaptops.SystemWatch";

        readonly WindowProc _proc;   // kept for Windows, which holds a pointer to it
        readonly Thread _thread;
        readonly ManualResetEventSlim _ready = new ManualResetEventSlim();
        readonly ForegroundWatcher _front;
        readonly byte[] _raw = new byte[512];
        readonly int _rawHeader = Marshal.SizeOf(typeof(RAWINPUTHEADER));
        IntPtr _hwnd, _displayNotify, _lidNotify;
        HotkeyManager _hotkeys;
        string _refusalsLogged = "";
        uint _shellMsg;
        bool _keysOn, _shellOn, _locks;
        Stopwatch _asked;   // started at the last WM_QUERYENDSESSION; null = none came

        public WindowsWatch(RgbAppContext app, bool quiet) : base(app, quiet)
        {
            _proc = OnMessage;
            _front = new ForegroundWatcher(exe => OnApp(delegate { ProgramInFrontIs(exe); }), Post);
            _thread = new Thread(Run) { IsBackground = true, Name = "SystemWatch" };
        }

        protected override void Begin()
        {
            _thread.Start();
            _ready.Wait();
        }

        void Run()
        {
            IntPtr module = GetModuleHandle(null);
            var c = new WNDCLASSEX { Size = Marshal.SizeOf<WNDCLASSEX>(), Proc = _proc, Instance = module, ClassName = ClassName };
            try
            {
                if (RegisterClassEx(ref c) == 0) throw new Win32Exception();
                // the title is what Windows names when a session's end waits for the app
                _hwnd = CreateWindowEx(0x80 /* WS_EX_TOOLWINDOW */, ClassName, Installer.AppName, 0, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, module, IntPtr.Zero);
                if (_hwnd == IntPtr.Zero) throw new Win32Exception();
                Guid display = DisplayState, lid = LidState;
                _displayNotify = RegisterPowerSettingNotification(_hwnd, ref display, 0);
                _lidNotify = RegisterPowerSettingNotification(_hwnd, ref lid, 0);
                _locks = WTSRegisterSessionNotification(_hwnd, 0);
                _hotkeys = new HotkeyManager(_hwnd);
            }
            catch (Exception ex) { App.Store.Log("System watch: " + ex.Message); }
            finally { _ready.Set(); }
            if (_hwnd != IntPtr.Zero)
            {
                MSG m;
                while (GetMessage(out m, IntPtr.Zero, 0, 0) > 0) DispatchMessage(ref m);
            }
            UnregisterClass(ClassName, module);
        }

        protected override void Wake() { if (_hwnd != IntPtr.Zero) PostMessage(_hwnd, WM_WORK, IntPtr.Zero, IntPtr.Zero); }

        /// <summary>Runs a on the watch's thread and waits for it. Not for one that has ended: a page that closes with the window asks too, and the exit hung.</summary>
        void Do(Action a)
        {
            if (Thread.CurrentThread == _thread) { a(); return; }
            if (_hwnd == IntPtr.Zero) return;   // (no window: nothing to register with)
            using (var done = new ManualResetEventSlim())
            {
                Post(delegate { try { a(); } finally { done.Set(); } });
                while (!done.Wait(100) && _thread.IsAlive) { }
            }
        }

        // ---- the messages

        IntPtr OnMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                if (_shellOn && msg == _shellMsg) { OnShellHook((int)((long)wParam & 0xFFFF), lParam); return IntPtr.Zero; }
                switch (msg)
                {
                    case WM_WORK: DoWork(); return IntPtr.Zero;
                    case WM_INPUT: if (_keysOn) OnKey(lParam); break;   // (DefWindowProc frees the event)
                    case HotkeyManager.WM_HOTKEY:
                        HotkeyManager.Action? a = _hotkeys.ActionOf((int)wParam);
                        if (a != null) Hotkey(a.Value);
                        return IntPtr.Zero;
                    case WM_DEVICECHANGE: DeviceChange(); break;
                    // a new time or time zone: the schedule, the time-of-day conditions and the clocks follow
                    case WM_TIMECHANGE: OnApp(App.OnClockChanged); break;
                    case WM_POWERBROADCAST: OnPower((int)wParam, lParam); break;
                    case WM_WTSSESSION_CHANGE:
                        if ((int)wParam == WTS_SESSION_LOCK || (int)wParam == WTS_SESSION_UNLOCK) SessionLocked((int)wParam == WTS_SESSION_LOCK);
                        break;
                    case WM_QUERYENDSESSION: OnQueryEnd((long)lParam); return new IntPtr(1);
                    case WM_ENDSESSION: OnEnd(wParam != IntPtr.Zero, (long)lParam); return IntPtr.Zero;
                    case WM_LEAVE: Leave(); return IntPtr.Zero;
                    case WM_DESTROY: PostQuitMessage(0); return IntPtr.Zero;
                }
            }
            catch (Exception ex) { App.Store.Log("System watch: " + ex.Message); }
            return DefWindowProc(hwnd, msg, wParam, lParam);
        }

        /// <summary>
        /// A sleep, a wake, the display and the lid are logged: the log is the only way to see afterwards what Windows told
        /// the app around a sleep or a dark screen (Modern Standby delivers these at the start of a standby session). A
        /// change of the power status is logged when the source changes (RgbAppContext.OnPowerStatusChanged).
        /// </summary>
        void OnPower(int what, IntPtr data)
        {
            switch (what)
            {
                case PBT_APMSUSPEND:
                    App.Store.Log("Power: suspend");
                    App.OnSuspending(DateTime.UtcNow);   // at once, on this thread: the programs may be frozen next
                    break;
                case PBT_APMRESUMEAUTOMATIC:
                case PBT_APMRESUMESUSPEND:
                    App.Store.Log(what == PBT_APMRESUMESUSPEND ? "Power: resume (user input)" : "Power: resume (automatic)");
                    OnApp(App.OnResumed);
                    break;
                case PBT_APMPOWERSTATUSCHANGE: OnApp(App.OnPowerStatusChanged); break;
                case PBT_POWERSETTINGCHANGE:
                    if (data == IntPtr.Zero) break;
                    var s = (POWERBROADCAST_SETTING)Marshal.PtrToStructure(data, typeof(POWERBROADCAST_SETTING));
                    if (s.PowerSetting == DisplayState)
                    {
                        App.Store.Log("Power: display " + (s.Data == 0 ? "off" : s.Data == 2 ? "dimmed" : "on"));
                        OnApp(delegate { App.OnDisplayState(s.Data != 0); });
                    }
                    else if (s.PowerSetting == LidState)
                    {
                        App.Store.Log("Power: lid " + (s.Data == 0 ? "closed" : "open"));
                        OnApp(delegate { App.OnLidState(s.Data == 0); });
                    }
                    break;
            }
        }

        // ---- the session's end

        /// <summary>
        /// Only a question: the end itself comes with WM_ENDSESSION, and an end another program vetoes comes as its FALSE. A
        /// program the Restart Manager closes (ENDSESSION_CLOSEAPP: an installer replaces a file it uses) sees no session
        /// end, so no shutdown triggers.
        /// </summary>
        void OnQueryEnd(long flags)
        {
            _asked = Stopwatch.StartNew();
            bool appOnly = ClosesAppOnly(flags);
            if (appOnly) App.Store.Log("Session: the Restart Manager asks to close the app (" + SessionFlags(flags) + ") - no shutdown triggers");
            OnAppNow(delegate { SessionAsks(!appOnly, SessionFlags(flags)); });
        }

        void OnEnd(bool ends, long flags)
        {
            string since = _asked != null ? _asked.ElapsedMilliseconds + " ms after the query" : "with no query before it";
            if (!ends)
            {
                // another program kept Windows from ending, or the user called it off: the lights the shutdown triggers
                // left dark give way to the normal ones again
                OnApp(delegate { App.CancelSessionEnd("WM_ENDSESSION with FALSE (" + SessionFlags(flags) + ") " + since); });
            }
            else if (ClosesAppOnly(flags))
            {
                // the app ends as with its Exit, and the devices keep playing
                App.Store.Log("Session: the Restart Manager closes the app (WM_ENDSESSION with TRUE, " + SessionFlags(flags) + ") " + since + " - the session goes on");
                OnApp(delegate { if (CloseAsked != null) CloseAsked(); });
            }
            else OnAppNow(delegate { SessionEnd("Windows ends the session (WM_ENDSESSION with TRUE, " + SessionFlags(flags) + ") " + since); });
        }

        static bool ClosesAppOnly(long flags) { return (flags & ENDSESSION_CLOSEAPP) != 0; }

        /// <summary>The message's flags for the log: their bits, and what the ones Windows documents mean (none of them: a shutdown or a restart).</summary>
        static string SessionFlags(long flags)
        {
            var names = new List<string>();
            if ((flags & ENDSESSION_CLOSEAPP) != 0) names.Add("the Restart Manager closes the app");
            if ((flags & ENDSESSION_CRITICAL) != 0) names.Add("forced");
            if ((flags & ENDSESSION_LOGOFF) != 0) names.Add("sign-out");
            return "flags 0x" + (flags & 0xFFFFFFFFL).ToString("X8", CultureInfo.InvariantCulture) + ": " + (names.Count > 0 ? string.Join(", ", names) : "shutdown or restart");
        }

        // ---- what is registered while it is asked for

        protected override void Listen(bool keys, bool program, bool attention)
        {
            Post(delegate
            {
                if (HasEnded) return;
                ListenToKeys(keys);
                if (program) _front.Start(); else _front.Stop();
                ListenToAttention(attention);
            });
        }

        protected override string ProgramInFront() { return ForegroundWatcher.ProgramInFront(); }

        /// <summary>The keyboard's raw input, wherever the keys go (RIDEV_INPUTSINK): registered exactly while something reacts to keys, so that typing costs nothing the rest of the time.</summary>
        void ListenToKeys(bool on)
        {
            if (!on) ClearModifiers();
            if (on == _keysOn) return;
            var d = new RAWINPUTDEVICE { UsagePage = 1, Usage = 6, Flags = on ? RIDEV_INPUTSINK : RIDEV_REMOVE, Target = on ? _hwnd : IntPtr.Zero };
            bool ok = RegisterRawInputDevices(new[] { d }, 1, (uint)Marshal.SizeOf<RAWINPUTDEVICE>());
            int error = Marshal.GetLastWin32Error();
            if (ok) _keysOn = on;
            App.Store.Log("Key input listener " + (on ? "registered" : "removed") + (ok ? "" : " - FAILED (error " + error + ")"));
        }

        void OnKey(IntPtr input)
        {
            uint size = (uint)_raw.Length;
            uint got = GetRawInputData(input, RID_INPUT, _raw, ref size, (uint)_rawHeader);
            if (got == uint.MaxValue || got < _rawHeader + 8 || BitConverter.ToUInt32(_raw, 0) != RIM_TYPEKEYBOARD) return;
            int make = BitConverter.ToUInt16(_raw, _rawHeader), flags = BitConverter.ToUInt16(_raw, _rawHeader + 2), vk = BitConverter.ToUInt16(_raw, _rawHeader + 6);
            if (!NoKeyOfItsOwn(vk, make, flags)) Key(ScanCodes.UsageOfKey(vk, make, (flags & RI_KEY_E0) != 0), (flags & RI_KEY_BREAK) == 0);
        }

        /// <summary>
        /// A raw event that is no key of its own: the fake Shift Windows sends around some keys
        /// (virtual key 0xFF), an overrun marker (scan code 0), and the E1 half of Pause - Pause sends E1 1D, then 45: the E1
        /// half used to count as the left Ctrl, the second half is Pause by its virtual key (ScanCodes.UsageOfKey).
        /// </summary>
        static bool NoKeyOfItsOwn(int vk, int make, int flags) { return vk == 0xFF || make == 0 || (flags & RI_KEY_E1) != 0; }

        /// <summary>
        /// "An app asks for attention": the shell tells a registered window when a taskbar button flashes
        /// (RegisterShellHookWindow only listens, the message the taskbar itself gets).
        /// </summary>
        void ListenToAttention(bool on)
        {
            if (on == _shellOn) return;
            if (on)
            {
                if (_shellMsg == 0) _shellMsg = RegisterWindowMessage("SHELLHOOK");
                if (_shellMsg == 0 || !RegisterShellHookWindow(_hwnd)) { App.Store.Log("Attention watch: the shell hook could not be registered (error " + Marshal.GetLastWin32Error() + ")"); return; }
                ChangeWindowMessageFilterEx(_hwnd, _shellMsg, 1, IntPtr.Zero);   // MSGFLT_ALLOW: in administrator mode the message comes too
            }
            else
            {
                DeregisterShellHookWindow(_hwnd);
                App.ClearAttention();
            }
            _shellOn = on;
            App.Store.Log("Attention watch: " + (on ? "on" : "off"));
        }

        /// <summary>
        /// HSHELL_FLASH comes with every blink of the button and HSHELL_REDRAW with the dark half of each, so a redraw does
        /// not mean the flashing is over: it is when the window is activated or destroyed (and the app drops one that came to
        /// the front, went away or waited for half an hour without a message).
        /// </summary>
        void OnShellHook(int code, IntPtr window)
        {
            if (code == HSHELL_FLASH)
            {
                if (App.IsAttentionWindow(window) || window == GetForegroundWindow()) return;   // known since its first blink; a last blink of a window in front already asks for nothing (measured: one more can follow the activation)
                uint pid;
                GetWindowThreadProcessId(window, out pid);
                if (pid == 0 || pid == Environment.ProcessId) return;   // this app's own windows are no news
                string exe = "";
                try { using (Process p = Process.GetProcessById((int)pid)) exe = p.ProcessName; } catch (Exception) { }   // (it ended meanwhile)
                App.NoteAttention(window, true, exe);
            }
            else if (code == HSHELL_WINDOWACTIVATED || code == HSHELL_RUDEAPPACTIVATED || code == HSHELL_WINDOWDESTROYED) App.NoteAttention(window, false, null);
        }

        // ---- hotkeys

        public override void ApplyHotkeys()
        {
            if (!Quiet) Do(delegate { _hotkeys.Apply(App.Settings); LogRefusals(); });
        }

        public override void HoldHotkeys(bool hold)
        {
            if (!Quiet) Do(delegate { if (hold) _hotkeys.Suspend(); else { _hotkeys.Resume(App.Settings); LogRefusals(); } });
        }

        public override string HotkeyNote { get { return _hotkeys != null ? _hotkeys.Note() : ""; } }

        /// <summary>What was refused, once: every box of the settings the focus leaves registers the hotkeys again.</summary>
        void LogRefusals()
        {
            string all = _hotkeys.Refusals();
            if (all == _refusalsLogged) return;
            _refusalsLogged = all;
            if (all.Length > 0) foreach (string line in all.Split('\n')) App.Store.Log(line);
        }

        // ---- the end

        public override void Dispose()
        {
            if (HasEnded) return;
            base.Dispose();
            if (_hwnd == IntPtr.Zero) return;
            PostMessage(_hwnd, WM_LEAVE, IntPtr.Zero, IntPtr.Zero);
            if (!Answering) _thread.Join(1000);   // (at a session's end it waits for the app, which is here)
        }

        void Leave()
        {
            ListenToKeys(false);
            if (_shellOn) { DeregisterShellHookWindow(_hwnd); _shellOn = false; }
            _front.Dispose();
            _hotkeys.Dispose();
            if (_displayNotify != IntPtr.Zero) UnregisterPowerSettingNotification(_displayNotify);
            if (_lidNotify != IntPtr.Zero) UnregisterPowerSettingNotification(_lidNotify);
            if (_locks) WTSUnRegisterSessionNotification(_hwnd);
            DestroyWindow(_hwnd);
        }
    }
}
