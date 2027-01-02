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
using System.Threading;
using Microsoft.Win32.SafeHandles;

// hidq <device path> caps                → report sizes only (no packet is sent)
// hidq <device path> out <hex bytes...>  → one output report (byte 0 = report id 0), then reads one input report (2 s)
// hidq <device path> feat <hex bytes...> → one feature report (byte 0 = report id 0), then HidD_GetFeature of the same length
//
// The app's rule holds here too - the SteelSeries hub's safety net, there since an output
// report nobody here knew (0x0C, the controller's own brightness) left the bar dark, kept so in the controller's
// flash: an output report leaves only as the documented commit (09) or save (0D 00 02), with nothing else in it; a
// feature report only with the table, program or frame command (0E / 0B / 0C). Anything else is refused.
static class Program
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr sa, uint disp, uint flags, IntPtr t);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool WriteFile(SafeFileHandle h, byte[] buf, int n, out int written, IntPtr ov);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool ReadFile(SafeFileHandle h, byte[] buf, int n, out int read, IntPtr ov);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool CancelIoEx(SafeFileHandle h, IntPtr ov);
    [DllImport("hid.dll", SetLastError = true)] static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr pp);
    [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr pp);
    [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr pp, out HIDP_CAPS caps);
    [DllImport("hid.dll", SetLastError = true)] static extern bool HidD_SetFeature(SafeFileHandle h, byte[] buf, int n);
    [DllImport("hid.dll", SetLastError = true)] static extern bool HidD_GetFeature(SafeFileHandle h, byte[] buf, int n);

    [StructLayout(LayoutKind.Sequential)]
    struct HIDP_CAPS
    {
        public ushort Usage, UsagePage, InputReportByteLength, OutputReportByteLength, FeatureReportByteLength;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] public ushort[] Reserved;
        public ushort NumberLinkCollectionNodes, NumberInputButtonCaps, NumberInputValueCaps, NumberInputDataIndices, NumberOutputButtonCaps, NumberOutputValueCaps, NumberOutputDataIndices, NumberFeatureButtonCaps, NumberFeatureValueCaps, NumberFeatureDataIndices;
    }

    /// <summary>
    /// The interfaces a report may go to: the keyboard controller's and the bar + logo controller's,
    /// as their HID device paths have them (the app's SsProtocol.KeyboardMatch / AlcMatch). The commands this probe lets
    /// through are documented for these two alone; it sent them to any path it was given. "caps" sends nothing and reads
    /// any device.
    /// </summary>
    static readonly string[] Controllers = { "vid_1038&pid_1122&mi_00", "vid_1038&pid_1151&mi_00" };

    static int Main(string[] a)
    {
        const string usage = "hidq <device path> caps | out <hex bytes...> | feat <hex bytes...> (out / feat: the keyboard or the bar + logo controller only, vid_1038&pid_1122&mi_00 / vid_1038&pid_1151&mi_00)";
        if (a.Length < 2 || (a[1] != "caps" && a[1] != "out" && a[1] != "feat")) { Console.WriteLine(usage); return 2; }
        string path = a[0], mode = a[1];
        // the bytes are read before the device is opened: one that was no hex byte ended in an
        // exception with a stack trace, with the device open
        var bytes = new System.Collections.Generic.List<byte>();
        for (int i = 2; i < a.Length; i++)
        {
            byte v;
            if (!Hex(a[i], out v)) { Console.WriteLine("not a hex byte: " + a[i]); Console.WriteLine(usage); return 2; }
            bytes.Add(v);
        }
        if (mode != "caps" && !IsController(path)) { Console.WriteLine("refused: a report goes only to the keyboard or the bar + logo controller (" + string.Join(" / ", Controllers) + ") - see the note at the top"); return 2; }
        SafeFileHandle h = CreateFile(path, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
        if (h.IsInvalid) { Console.WriteLine("open failed, error " + Marshal.GetLastWin32Error()); return 1; }
        HIDP_CAPS caps = new HIDP_CAPS();
        IntPtr pp;
        if (HidD_GetPreparsedData(h, out pp))
        {
            HidP_GetCaps(pp, out caps);
            HidD_FreePreparsedData(pp);
            Console.WriteLine("caps: usage page 0x" + caps.UsagePage.ToString("X4") + " usage 0x" + caps.Usage.ToString("X4") + " | input " + caps.InputReportByteLength + " output " + caps.OutputReportByteLength + " feature " + caps.FeatureReportByteLength + " bytes | in/out/feat value caps " + caps.NumberInputValueCaps + "/" + caps.NumberOutputValueCaps + "/" + caps.NumberFeatureValueCaps);
        }
        else Console.WriteLine("caps unavailable, error " + Marshal.GetLastWin32Error());
        if (mode == "caps") { h.Close(); return 0; }

        int len = mode == "out" ? Math.Max(1, (int)caps.OutputReportByteLength) : Math.Max(1, (int)caps.FeatureReportByteLength);
        byte[] buf = new byte[len];
        for (int i = 0; i < bytes.Count && i + 1 < len; i++) buf[i + 1] = bytes[i];
        Console.WriteLine(mode + " report " + len + " bytes: " + BitConverter.ToString(buf, 0, Math.Min(len, 12)) + " ...");
        if (!Allowed(mode == "out", buf))
        {
            Console.WriteLine("refused: an output report is only 09 (commit) or 0D 00 02 (save) with nothing else in it, a feature report only 0E / 0B / 0C - see the note at the top");
            h.Close();
            return 2;
        }
        if (mode == "out")
        {
            int w;
            bool ok = WriteFile(h, buf, buf.Length, out w, IntPtr.Zero);
            Console.WriteLine("write " + (ok ? "ok, " + w + " bytes" : "FAILED, error " + Marshal.GetLastWin32Error()));
            byte[] rb = new byte[Math.Max(1, (int)caps.InputReportByteLength)];
            int r = 0; bool rok = false;
            var t = new Thread(delegate () { rok = ReadFile(h, rb, rb.Length, out r, IntPtr.Zero); });
            t.Start();
            if (!t.Join(2000)) { CancelIoEx(h, IntPtr.Zero); t.Join(1000); Console.WriteLine("read: no input report within 2 s"); }
            else Console.WriteLine("read " + (rok ? r + " bytes: " + BitConverter.ToString(rb, 0, Math.Min(r, 24)) : "FAILED, error " + Marshal.GetLastWin32Error()));
        }
        else
        {
            bool ok = HidD_SetFeature(h, buf, buf.Length);
            Console.WriteLine("set feature " + (ok ? "ok" : "FAILED, error " + Marshal.GetLastWin32Error()));
            byte[] rb = new byte[len]; rb[0] = 0;
            bool gok = HidD_GetFeature(h, rb, rb.Length);
            Console.WriteLine("get feature " + (gok ? "ok: " + BitConverter.ToString(rb, 0, Math.Min(len, 24)) : "FAILED, error " + Marshal.GetLastWin32Error()));
        }
        h.Close();
        return 0;
    }

    /// <summary>The report may leave (see the note at the top): the commit or the save for an output report, byte for byte; a documented command for a feature report.</summary>
    static bool Allowed(bool output, byte[] buf)
    {
        if (buf.Length < 2) return false;
        byte cmd = buf[1];
        if (!output && cmd == 0x0B)
        {
            // a program packet with no transition in it - or a run length of zero - takes the
            // backlight down until another tool writes the controller again: the hub refuses one (SteelSeriesHub.SendRaw,
            // the same offsets), and this probe must not be the way around it. 1..16 transitions (DeviceProgram.MaxSteps).
            if (buf.Length < 1 + 0x9A) return false;
            int steps = buf[1 + 0x96], total = buf[1 + 0x98] | (buf[1 + 0x99] << 8);
            return steps >= 1 && steps <= 16 && total >= 1;
        }
        if (!output) return cmd == 0x0E || cmd == 0x0C;
        for (int i = 2; i < buf.Length; i++)
        {
            byte want = cmd == 0x0D && i == 3 ? (byte)0x02 : (byte)0x00;   // 0D 00 02 = the save; 09 = the commit, nothing after it
            if (buf[i] != want) return false;
        }
        return buf[0] == 0 && (cmd == 0x09 || cmd == 0x0D);
    }

    /// <summary>The path is one of the two controllers' interfaces (Controllers).</summary>
    static bool IsController(string path)
    {
        string p = path.ToLowerInvariant();
        foreach (string c in Controllers) if (p.IndexOf(c, StringComparison.Ordinal) >= 0) return true;
        return false;
    }

    /// <summary>A byte in hexadecimal ("0C", "0x0C"), or false - never an exception.</summary>
    static bool Hex(string s, out byte b)
    {
        if (s != null && s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) s = s.Substring(2);   // Convert.ToByte(s, 16) took the prefix
        return byte.TryParse(s, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out b);
    }
}
