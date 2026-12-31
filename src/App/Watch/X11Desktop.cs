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
using System.Collections.Generic;
using System.IO;
using System.Runtime.Versioning;
using System.Text;
using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// Which program is in front and which one asks for attention, as a desktop on an X display tells
    /// it (the freedesktop rules every window manager keeps: _NET_ACTIVE_WINDOW, _NET_WM_STATE_DEMANDS_ATTENTION). On Wayland
    /// the desktop tells it of the programs that run through XWayland alone - most games do -; another one in front is told
    /// as a program without a name, so that a rule's profile goes when its game does. Run in Ubuntu under WSL alone, on a
    /// Linux laptop not yet.
    /// </summary>
    [SupportedOSPlatform("linux")]
    sealed class X11Desktop : IDisposable
    {
        /// <summary>A program in front that the desktop does not name. No rule can be for it: a file's name has no slash.</summary>
        const string Unnamed = "/";

        /// <summary>The program that came to the front, and a window that began or stopped to ask for attention; null = nobody asks.</summary>
        public Action<string> Program;
        public Action<IntPtr, bool, string> Attention;

        readonly IntPtr _d;
        readonly nint _root, _active, _clients, _pid, _state, _wants;
        readonly byte[] _event = new byte[X11.EventSize];
        readonly HashSet<nint> _known = new HashSet<nint>(), _asking = new HashSet<nint>();
        string _last;

        public X11Desktop()
        {
            _d = X11.Open();
            _root = X11.XRootWindow(_d, X11.XDefaultScreen(_d));
            _active = X11.XInternAtom(_d, "_NET_ACTIVE_WINDOW", 0);
            _clients = X11.XInternAtom(_d, "_NET_CLIENT_LIST", 0);
            _pid = X11.XInternAtom(_d, "_NET_WM_PID", 0);
            _state = X11.XInternAtom(_d, "_NET_WM_STATE", 0);
            _wants = X11.XInternAtom(_d, "_NET_WM_STATE_DEMANDS_ATTENTION", 0);
            X11.XSelectInput(_d, _root, X11.PropertyChangeMask);
        }

        public int File { get { return X11.XConnectionNumber(_d); } }
        public bool HasEvents { get { return X11.XPending(_d) > 0; } }

        /// <summary>Takes what has come since the last time.</summary>
        public void Read()
        {
            while (X11.XPending(_d) > 0)
            {
                X11.XNextEvent(_d, _event);
                if (BitConverter.ToInt32(_event, 0) != X11.PropertyNotify) continue;
                nint window = (nint)BitConverter.ToInt64(_event, 32), property = (nint)BitConverter.ToInt64(_event, 40);
                if (window == _root && property == _active) TellProgram();
                else if (window == _root && property == _clients) LookAtWindows();
                else if (property == _state) LookAtState(window);
            }
        }

        /// <summary>Looks at everything once: somebody asks from now on.</summary>
        public void Look()
        {
            if (Program == null) _last = null; else TellProgram();
            if (Attention == null) { _known.Clear(); _asking.Clear(); }   // what they do while nobody asks is not heard: they are new to the next one who does
            LookAtWindows();
        }

        void TellProgram()
        {
            if (Program == null) return;
            string p = ProgramInFront();
            if (p == _last) return;
            _last = p;
            Program(p);
        }

        public string ProgramInFront()
        {
            nint[] w = X11.Numbers(_d, _root, _active);
            return w.Length > 0 && w[0] != 0 ? NameOf(w[0]) ?? Unnamed : Unnamed;
        }

        string NameOf(nint window)
        {
            nint[] pid = X11.Numbers(_d, window, _pid);
            return pid.Length > 0 ? NameOfProcess((int)pid[0]) : null;
        }

        /// <summary>
        /// The file name of a process' program - of one that runs under Wine or Proton the Windows program's ("game.exe"), which
        /// its command line names: the process itself is Wine's loader for every one of them.
        /// </summary>
        static string NameOfProcess(int pid)
        {
            string name;
            try { name = Path.GetFileName(new FileInfo("/proc/" + pid + "/exe").LinkTarget); }
            catch (Exception) { return null; }   // (it ended, or is another account's)
            if (string.IsNullOrEmpty(name) || !name.StartsWith("wine", StringComparison.Ordinal)) return name;
            try
            {
                foreach (string part in Encoding.UTF8.GetString(System.IO.File.ReadAllBytes("/proc/" + pid + "/cmdline")).Split((char)0))
                    if (part.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return part.Substring(part.LastIndexOfAny(new[] { '/', (char)92 }) + 1);
            }
            catch (Exception) { }
            return name;
        }

        void LookAtWindows()
        {
            if (Attention == null) return;
            var now = new HashSet<nint>(X11.Numbers(_d, _root, _clients));
            _known.IntersectWith(now);
            foreach (nint gone in new List<nint>(_asking)) if (!now.Contains(gone)) { _asking.Remove(gone); Attention(gone, false, null); }
            foreach (nint w in now)
                if (_known.Add(w)) { X11.XSelectInput(_d, w, X11.PropertyChangeMask); LookAtState(w); }
        }

        void LookAtState(nint window)
        {
            if (Attention == null) return;
            bool asks = Array.IndexOf(X11.Numbers(_d, window, _state), _wants) >= 0;
            if (asks ? !_asking.Add(window) : !_asking.Remove(window)) return;
            Attention(window, asks, asks ? NameOf(window) ?? "" : null);
        }

        public void Dispose() { X11.XCloseDisplay(_d); }
    }
}
