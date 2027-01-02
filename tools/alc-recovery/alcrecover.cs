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
using System.Threading;
using Microsoft.Win32.SafeHandles;

// alcrecover <path> out 66 → the recovery: output 0x0C with the level 0x66 (40%) and VALID records - the 65-byte output
//                            report [00][0C][00][66][00] + 15 records (id,FF,FF,FF), for ids 0-14, 15-29, 30-44, 45-52,
//                            then a 0x09 commit. Named alcsweep until then, from the days it
//                            swept that byte; it sweeps nothing (README.md).
//
// "out" sends only the level 0x66, the one that brought the bar back (README.md). The byte is the
// controller's own brightness (taken for a mode at first), and a commit keeps it in the flash: 0x00 or 0x01 left
// the bar dark for good - the tool took any byte, so one wrong argument did it again. Every other level is refused before
// the device is opened. (A "feat" branch - a repeat of the deep scan's feature-frame sweep of byte 3 - is
// gone: the protocol is known, and the app's own rules never send such a sweep.)
//
// The path must be the bar + logo controller's interface (AlcPath): the tool opened any path it
// was given, so the keyboard controller's - or any HID device's - got this output 0x0C too, a command whose effect is
// known on the bar + logo controller alone. The level is checked with TryParse: one that is no hex byte
// ended in an exception with a stack trace; and what is sent is the constant Level, not the argument parsed again.
static class Program
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFile(string p, uint a, uint s, IntPtr sa, uint d, uint f, IntPtr t);
    [DllImport("hid.dll", SetLastError = true)] static extern bool HidD_SetOutputReport(SafeFileHandle h, byte[] b, int n);

    /// <summary>The bar + logo controller's interface, as its HID device path has it (the app's SsProtocol.AlcMatch).</summary>
    const string AlcPath = "vid_1038&pid_1151&mi_00";

    /// <summary>The brightness that brought the bar back, 40%: the only one this tool sends (README.md).</summary>
    const byte Level = 0x66;

    static int Main(string[] a)
    {
        const string usage = "alcrecover <path of the bar + logo controller, vid_1038&pid_1151&mi_00> out 66";
        byte asked;
        if (a.Length < 3 || a[1] != "out" || !Hex(a[2], out asked)) { Console.WriteLine(usage); return 2; }
        if (asked != Level) { Console.WriteLine("refused: only the level 0x66 is sent (0x00 / 0x01 leave the bar dark, also after a power cycle - README.md)"); return 2; }
        if (a[0].ToLowerInvariant().IndexOf(AlcPath, StringComparison.Ordinal) < 0) { Console.WriteLine("refused: the path is not the bar + logo controller's interface (" + AlcPath + ") - README.md says how to find it"); Console.WriteLine(usage); return 2; }
        var h = CreateFile(a[0], 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
        if (h.IsInvalid) { Console.WriteLine("open failed " + Marshal.GetLastWin32Error()); return 1; }
        int[] starts = { 0, 15, 30, 45 };
        foreach (int start in starts)
        {
            int count = Math.Min(15, 53 - start);
            var buf = new byte[65];
            buf[1] = 0x0C; buf[2] = 0x00; buf[3] = Level; buf[4] = 0x00;
            for (int i = 0; i < count; i++) { int o = 5 + i * 4; buf[o] = (byte)(start + i); buf[o + 1] = 0xFF; buf[o + 2] = 0xFF; buf[o + 3] = 0xFF; }
            bool ok = HidD_SetOutputReport(h, buf, buf.Length);
            Console.WriteLine("  output 0x0C level 0x" + Level.ToString("X2") + " ids " + start + ".." + (start + count - 1) + ": " + (ok ? "sent" : "FAILED " + Marshal.GetLastWin32Error()));
            Thread.Sleep(250);
        }
        var commit = new byte[65]; commit[1] = 0x09;
        Console.WriteLine("  commit 0x09: " + (HidD_SetOutputReport(h, commit, commit.Length) ? "sent" : "FAILED"));
        h.Close();
        return 0;
    }

    /// <summary>A byte in hexadecimal ("66", "0x66"), or false - never an exception.</summary>
    static bool Hex(string s, out byte b)
    {
        if (s != null && s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) s = s.Substring(2);   // Convert.ToByte(s, 16) took the prefix
        return byte.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out b);
    }
}
