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
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using System.Threading;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// Tells the app which program's window is in the foreground, for the per-app profile rules and the "Program in
    /// front" triggers (RgbAppContext.OnForegroundApp). Uses a WinEvent hook for EVENT_SYSTEM_FOREGROUND (out of
    /// context: Windows posts the event to the message loop of the thread that asked), so nothing is polled; the exe name is read with
    /// QueryFullProcessImageName, which works for elevated processes too. Installed while the app rules are on - with
    /// no rule yet as well, so that "Rule for the current app" knows the program the user came from - or while a
    /// trigger of the active profile asks which program is in front (SystemWatch.Follow). The thread of WindowsWatch only.
    /// An app from the Microsoft Store is told by its own program, not by the frame of
    /// ApplicationFrameHost.exe it shows in (ExeNameOf). A frame in
    /// front without its app yet is not told at once: its app's program is looked for for two seconds and told alone - or,
    /// not found by then, the frame's (LookAtFrame).
    /// </summary>
    [SupportedOSPlatform("windows")]
    sealed class ForegroundWatcher : IDisposable
    {
        delegate void WinEventDelegate(IntPtr hook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint threadId, uint time);
        delegate bool WindowEnumProc(IntPtr hwnd, IntPtr lParam);   // (EnumChildWindows, EnumWindows)

        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr hmod, WinEventDelegate proc, uint idProcess, uint idThread, uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent, WindowEnumProc proc, IntPtr lParam);
        [DllImport("user32.dll")] static extern bool EnumWindows(WindowEnumProc proc, IntPtr lParam);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextLength(IntPtr hwnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, StringBuilder name, int max);
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder name, ref int size);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);

        const uint EVENT_SYSTEM_FOREGROUND = 0x0003, WINEVENT_OUTOFCONTEXT = 0, PROCESS_QUERY_LIMITED_INFORMATION = 0x1000, GW_OWNER = 4;

        // the frame a Microsoft Store app shows in, and the window of the app's own process inside it
        const string FrameHostExe = "ApplicationFrameHost.exe", HostedWindowClass = "Windows.UI.Core.CoreWindow";
        // a frame in front whose app is not in it yet (an app starting): looked at again, a quarter of a second apart, for
        // two seconds while the frame stays in front - the foreground event came with the frame, and no other comes then.
        // Nothing is told meanwhile: the app's program when it is found, else the frame's
        const int FrameLookMs = 250, FrameLooks = 8;

        readonly WinEventDelegate _proc;   // kept alive for the unmanaged hook
        IntPtr _hook;
        string _last;
        readonly Action<string> _told;            // the exe file name (e.g. "chrome.exe") of the window that came to the front
        readonly Timer _frameTimer;               // the looks at a frame without its app (LookAtFrame)
        IntPtr _frame;                            // ...the frame looked at, IntPtr.Zero = none
        int _frameLooks;

        /// <summary>told: hears the program that came to the front; onThread: hands work to the thread this lives on.</summary>
        public ForegroundWatcher(Action<string> told, Action<Action> onThread)
        {
            _told = told;
            _proc = OnEvent;
            _frameTimer = new Timer(delegate { onThread(LookAtFrame); });
        }

        /// <summary>The program in front now, or null - also while a Store app's frame has no app in it yet. Any thread.</summary>
        public static string ProgramInFront()
        {
            string exe = ExeNameOf(GetForegroundWindow());
            return string.Equals(exe, FrameHostExe, StringComparison.OrdinalIgnoreCase) ? null : exe;
        }

        /// <summary>Installs the hook (idempotent) and reports the current foreground window at once - a Store app's frame without its app once its program is known (Report).</summary>
        public void Start()
        {
            if (_hook != IntPtr.Zero) return;
            try { _hook = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _proc, 0, 0, WINEVENT_OUTOFCONTEXT); }
            catch { _hook = IntPtr.Zero; }
            try { Report(GetForegroundWindow()); } catch { }
        }

        public void Stop()
        {
            StopFrameLooks();
            _last = null;   // what is in front at the next Start is news again: the app has forgotten it (ForgetProgramInFront)
            if (_hook == IntPtr.Zero) return;
            try { UnhookWinEvent(_hook); } catch { }
            _hook = IntPtr.Zero;
        }

        void OnEvent(IntPtr hook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint threadId, uint time)
        {
            try { Report(hwnd); } catch { }
        }

        void Report(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            string exe = ExeNameOf(hwnd);
            if (string.IsNullOrEmpty(exe)) return;
            // a Store app's frame in front without its app in it yet is looked at again
            // (LookAtFrame); and it is not told meanwhile: the app's own
            // program is told alone, once it is found - or the frame's, after two seconds of looks without it. The frame was
            // told at once and the app after it: from a program with a rule to a Store app with a rule of its own the profile
            // switched twice, the user's own profile for a moment between the two
            if (string.Equals(exe, FrameHostExe, StringComparison.OrdinalIgnoreCase)) { LookAtFrameSoon(hwnd); return; }
            StopFrameLooks();
            Tell(exe);
        }

        /// <summary>The program in front told - once: the same program again is no news.</summary>
        void Tell(string exe)
        {
            if (string.Equals(exe, _last, StringComparison.OrdinalIgnoreCase)) return;
            _last = exe;
            _told(exe);
        }

        /// <summary>The looks at a frame of ApplicationFrameHost.exe begin, once for a frame.</summary>
        void LookAtFrameSoon(IntPtr frame)
        {
            if (frame == _frame) return;
            _frame = frame;
            _frameLooks = 0;
            _frameTimer.Change(FrameLookMs, FrameLookMs);
        }

        void StopFrameLooks()
        {
            _frameTimer.Change(Timeout.Infinite, Timeout.Infinite);
            _frame = IntPtr.Zero;
        }

        /// <summary>
        /// One look at the frame in front: its app's program told once the app is in it; the
        /// looks end with that, with another window in front, or after FrameLooks of them.
        /// The frame itself is told only at that end, after FrameLooks looks without its app (two
        /// seconds); another window in front ends them untold - its own foreground event tells that window's program.
        /// </summary>
        void LookAtFrame()
        {
            try
            {
                IntPtr frame = _frame;
                if (frame == IntPtr.Zero) return;   // (a look that was on its way when the looks ended)
                if (GetForegroundWindow() != frame) { StopFrameLooks(); return; }
                string exe = ExeNameOf(frame);
                bool found = !string.IsNullOrEmpty(exe) && !string.Equals(exe, FrameHostExe, StringComparison.OrdinalIgnoreCase);
                if (!found && ++_frameLooks < FrameLooks) return;   // not in it yet: the next look
                StopFrameLooks();
                Tell(found ? exe : FrameHostExe);   // its app's own program - or, the looks over without it, the frame's
            }
            catch { StopFrameLooks(); }
        }

        /// <summary>
        /// The exe file name of the program a window is of, as the user sees it, or null. An
        /// app from the Microsoft Store (Calculator, Settings, the Store's own) shows in a frame of ApplicationFrameHost.exe,
        /// and the app's own process owns a window inside that frame - its Windows.UI.Core.CoreWindow -: that process's exe
        /// is told. The owner of the window in front alone was, ApplicationFrameHost.exe for every such app: a per-app rule
        /// could not tell them apart ("Rule for the current app" offered ApplicationFrameHost.exe, a rule for all of them)
        /// and "Program in front: Calculator.exe" never held. A frame without its app in it (an app still starting) is
        /// ApplicationFrameHost.exe, and is looked at again (Report).
        /// </summary>
        static string ExeNameOf(IntPtr hwnd)
        {
            uint pid;
            GetWindowThreadProcessId(hwnd, out pid);
            string exe = ExeOfProcess(pid);
            if (exe == null || !string.Equals(exe, FrameHostExe, StringComparison.OrdinalIgnoreCase)) return exe;
            uint hosted = HostedProcess(hwnd, pid);
            string own = hosted != 0 ? ExeOfProcess(hosted) : null;
            return string.IsNullOrEmpty(own) ? exe : own;
        }

        /// <summary>The process of the Windows.UI.Core.CoreWindow inside a Store app's frame - another than the frame's own -, or 0.</summary>
        static uint HostedProcess(IntPtr frame, uint framePid)
        {
            uint found = 0;
            var name = new StringBuilder(64);
            WindowEnumProc look = delegate(IntPtr child, IntPtr unused)
            {
                uint pid;
                GetWindowThreadProcessId(child, out pid);
                if (pid == 0 || pid == framePid) return true;   // the frame's own parts
                name.Length = 0;
                if (GetClassName(child, name, name.Capacity) > 0 && name.ToString() == HostedWindowClass) { found = pid; return false; }
                return true;
            };
            try { EnumChildWindows(frame, look, IntPtr.Zero); }
            catch { return 0; }
            GC.KeepAlive(look);   // (the callback lives until the enumeration is over)
            return found;
        }

        /// <summary>
        /// The exe file names of the programs that have a visible, titled
        /// top-level window of their own (owned by no other window), each named as the program in front is named
        /// (ExeNameOf): a Microsoft Store app by its own program, not by the frame of ApplicationFrameHost.exe it shows in.
        /// The rule dialog's list of running programs (SettingsPage) - it asked the processes for their main windows, and a
        /// Store app's process has none (its window is the frame's child): the list offered ApplicationFrameHost.exe for
        /// every Store app, a name a rule holds for only with the apps the watcher cannot tell.
        /// </summary>
        internal static HashSet<string> ProgramsWithWindows()
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            WindowEnumProc look = delegate(IntPtr hwnd, IntPtr unused)
            {
                try
                {
                    if (!IsWindowVisible(hwnd) || GetWindow(hwnd, GW_OWNER) != IntPtr.Zero || GetWindowTextLength(hwnd) == 0) return true;
                    string exe = ExeNameOf(hwnd);
                    if (!string.IsNullOrEmpty(exe)) set.Add(exe);
                }
                catch { }   // (a window gone meanwhile: the next one)
                return true;
            };
            try { EnumWindows(look, IntPtr.Zero); }
            catch { }
            GC.KeepAlive(look);   // (the callback lives until the enumeration is over)
            return set;
        }

        /// <summary>The exe file name of a process, or null.</summary>
        static string ExeOfProcess(uint pid)
        {
            if (pid == 0) return null;
            IntPtr h = IntPtr.Zero;
            try
            {
                h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
                if (h == IntPtr.Zero) return null;
                var sb = new StringBuilder(1024);
                int size = sb.Capacity;
                if (!QueryFullProcessImageName(h, 0, sb, ref size)) return null;
                string path = sb.ToString(0, size);
                int slash = path.LastIndexOf('\\');
                return slash >= 0 ? path.Substring(slash + 1) : path;
            }
            catch { return null; }
            finally { if (h != IntPtr.Zero) CloseHandle(h); }
        }

        public void Dispose()
        {
            Stop();
            _frameTimer.Dispose();
        }
    }
}
