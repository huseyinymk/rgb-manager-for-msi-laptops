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
using System.Runtime.Versioning;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>The Windows terminal the command was typed in: a program with windows has none of its own and takes its starter's.</summary>
    [SupportedOSPlatform("windows")]
    sealed class WindowsConsole : IDisposable
    {
        [DllImport("kernel32.dll")] static extern bool AttachConsole(int pid);
        [DllImport("kernel32.dll")] static extern bool FreeConsole();
        [DllImport("kernel32.dll")] static extern uint GetConsoleOutputCP();
        [DllImport("kernel32.dll")] static extern bool SetConsoleOutputCP(uint page);

        readonly bool _attached;
        readonly uint _page;
        WindowsConsole()
        {
            _attached = AttachConsole(-1);   // ATTACH_PARENT_PROCESS; false: it has one already, or its output goes to a file
            _page = GetConsoleOutputCP();
            if (_page != 0) SetConsoleOutputCP(65001);   // the letters of every language; the terminal's own again afterwards
        }
        public static WindowsConsole Of() { return new WindowsConsole(); }
        public void Dispose()
        {
            Console.Out.Flush(); Console.Error.Flush();
            if (_page != 0) SetConsoleOutputCP(_page);
            if (_attached) FreeConsole();
        }

        [DllImport("kernel32.dll")] static extern IntPtr GetStdHandle(int which);
        [DllImport("kernel32.dll")] static extern bool GetConsoleMode(IntPtr console, out uint mode);
        [DllImport("kernel32.dll")] static extern bool SetConsoleMode(IntPtr console, uint mode);

        [DllImport("kernel32.dll")] static extern bool SetHandleInformation(IntPtr handle, int mask, int flags);

        /// <summary>
        /// The input and output of this command stay its own: a program started from here got them too, and the app in the
        /// background held the output open - "rmfml start | more" waited until the app was closed.
        /// </summary>
        public static void KeepOutput() { foreach (int std in new[] { -10, -11, -12 }) SetHandleInformation(GetStdHandle(std), 1, 0); }   // HANDLE_FLAG_INHERIT

        /// <summary>The terminal's colors: its signs are read by a console that was asked to (the old one too, since Windows 10). true when it shows them from now on.</summary>
        public static bool TakeColors()
        {
            const int StdOutput = -11;
            const uint VirtualTerminalProcessing = 4;
            IntPtr console = GetStdHandle(StdOutput);
            uint mode;
            return GetConsoleMode(console, out mode) && ((mode & VirtualTerminalProcessing) != 0 || SetConsoleMode(console, mode | VirtualTerminalProcessing));
        }
    }
}
