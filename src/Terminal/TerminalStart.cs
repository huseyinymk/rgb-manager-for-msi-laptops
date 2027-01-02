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
using System.IO;
using System.Runtime.InteropServices;

/// <summary>
/// "rmfml" in a Windows terminal. The app is a program with windows: a terminal does not wait for such a one, and
/// cmd and PowerShell hand it no output to write to ("rmfml status > file" stayed empty; measured). This one
/// is a program of the terminal's. It starts the app in the folder above with the words as they were typed and with the
/// terminal's input and output, waits for it and ends with its exit code; everything else is the app's (ConsoleProgram).
/// </summary>
static class TerminalStart
{
    const string App = "rgb-manager-for-msi-laptops.exe", Switch = "--terminal";   // Installer.ExeName, ConsoleProgram.Switch

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct StartupInfo
    {
        public int Size; public string Reserved, Desktop, Title; public int X, Y, Width, Height, Columns, Rows, Fill, Flags; public short Show, Reserved2Size;
        public IntPtr Reserved2, Input, Output, Error;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct ProcessInfo { public IntPtr Process, Thread; public int ProcessId, ThreadId; }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool CreateProcess(string exe, string line, IntPtr processRights, IntPtr threadRights, bool inherit, int flags, IntPtr environment, string folder, ref StartupInfo start, out ProcessInfo made);
    [DllImport("kernel32.dll")] static extern IntPtr GetStdHandle(int which);
    [DllImport("kernel32.dll")] static extern bool SetHandleInformation(IntPtr handle, int mask, int flags);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr handle, uint ms);
    [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr process, out int code);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetCommandLine();

    static int Main()
    {
        string exe = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", App));
        if (!File.Exists(exe)) { Console.Error.WriteLine("The app is not there: " + exe); return 1; }
        Console.CancelKeyPress += delegate(object s, ConsoleCancelEventArgs e) { e.Cancel = true; };   // Ctrl+C is the app's: it hears it too, and says goodbye to the lights first
        var start = new StartupInfo { Flags = 0x100, Input = Std(-10), Output = Std(-11), Error = Std(-12) };   // STARTF_USESTDHANDLES
        start.Size = Marshal.SizeOf(typeof(StartupInfo));
        ProcessInfo app;
        if (!CreateProcess(exe, "\"" + exe + "\" " + Switch + " " + Words(), IntPtr.Zero, IntPtr.Zero, true, 0, IntPtr.Zero, null, ref start, out app))
        {
            Console.Error.WriteLine("The app could not be started: " + new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()).Message);
            return 1;
        }
        WaitForSingleObject(app.Process, 0xFFFFFFFF);
        int code;
        return GetExitCodeProcess(app.Process, out code) ? code : 1;
    }

    static IntPtr Std(int which)
    {
        IntPtr h = GetStdHandle(which);
        SetHandleInformation(h, 1, 1);   // HANDLE_FLAG_INHERIT
        return h;
    }

    /// <summary>What was typed after this program's name, quotation marks and all: taken apart and put together again it might not be the same.</summary>
    static string Words()
    {
        string line = Marshal.PtrToStringUni(GetCommandLine());
        int i = 0;
        if (line.StartsWith("\"", StringComparison.Ordinal)) i = Math.Max(1, line.IndexOf('"', 1) + 1);
        else while (i < line.Length && line[i] != ' ' && line[i] != '\t') i++;
        return line.Substring(i).TrimStart(' ', '\t');
    }
}
