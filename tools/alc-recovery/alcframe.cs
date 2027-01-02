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
using Microsoft.Win32.SafeHandles;

// alcframe <path> <count> <r> <g> <b>  → build the volatile frame that lit the bar during a deep scan:
//   525-byte FEATURE report, buf[1]=0x0C, buf[3]=count, then <count> records of (index, R, G, B) at buf[5+i*4].
//   index 0 = logo, 1..52 = bar LEDs. Sends HidD_SetFeature, and nothing else.
// This is exactly the report type that lit the bar during that deep scan (its feature-frame sweep, README.md). The frame
// is all it sends: nothing is read back.
//
// It sent a bare 0x09 commit after the frame. The driver's notes (SsProtocol) say a commit
// writes the controller's flash and a frame stays on the LEDs until the next commit re-renders the stored table: the
// commit wore the flash for nothing and replaced the frame it had just sent. The recovery (README.md) commits before
// the frame - alcrecover's last report. The path must be the bar + logo controller's interface (AlcPath):
// any path was opened. The colors are checked with TryParse before the device is opened: one that is no
// hex byte ended in an exception with a stack trace.
static class Program
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFile(string p, uint a, uint s, IntPtr sa, uint d, uint f, IntPtr t);
    [DllImport("hid.dll", SetLastError = true)] static extern bool HidD_SetFeature(SafeFileHandle h, byte[] b, int n);

    /// <summary>The bar + logo controller's interface, as its HID device path has it (the app's SsProtocol.AlcMatch).</summary>
    const string AlcPath = "vid_1038&pid_1151&mi_00";

    static int Main(string[] a)
    {
        // the arguments are checked before the device is opened: a count the 525-byte report
        // cannot carry (1..130 records) or a missing color ended in an exception half way through building the frame
        const string usage = "alcframe <path of the bar + logo controller, vid_1038&pid_1151&mi_00> <count 1..130> <r> <g> <b> (hex)";
        int count;
        byte r, g, b;
        if (a.Length < 5 || !int.TryParse(a[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out count) || count < 1 || count > 130
            || !Hex(a[2], out r) || !Hex(a[3], out g) || !Hex(a[4], out b)) { Console.WriteLine(usage); return 2; }
        string path = a[0];
        if (path.ToLowerInvariant().IndexOf(AlcPath, StringComparison.Ordinal) < 0) { Console.WriteLine("refused: the path is not the bar + logo controller's interface (" + AlcPath + ") - README.md says how to find it"); Console.WriteLine(usage); return 2; }
        var h = CreateFile(path, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
        if (h.IsInvalid) { Console.WriteLine("open failed " + Marshal.GetLastWin32Error()); return 1; }
        var buf = new byte[525];
        buf[0] = 0; buf[1] = 0x0C; buf[2] = 0; buf[3] = (byte)count; buf[4] = 0;
        for (int i = 0; i < count; i++) { int o = 5 + i * 4; buf[o] = (byte)i; buf[o + 1] = r; buf[o + 2] = g; buf[o + 3] = b; }
        bool ok = HidD_SetFeature(h, buf, buf.Length);
        Console.WriteLine("feature 0x0C count " + count + " color " + r.ToString("X2") + g.ToString("X2") + b.ToString("X2") + ": " + (ok ? "sent" : "FAILED " + Marshal.GetLastWin32Error()));
        h.Close();
        return 0;
    }

    /// <summary>A byte in hexadecimal ("FF", "0xFF"), or false - never an exception.</summary>
    static bool Hex(string s, out byte b)
    {
        if (s != null && s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) s = s.Substring(2);   // Convert.ToByte(s, 16) took the prefix
        return byte.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out b);
    }
}
