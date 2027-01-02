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
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace RgbManagerForMsiLaptops.Core
{
    /// <summary>HID devices on Windows: SetupDi lists them, hid.dll carries the reports. (the calls HidDevice and HidInfo made themselves.)</summary>
    [SupportedOSPlatform("windows")]
    sealed class WindowsHid : HidPort
    {
        [StructLayout(LayoutKind.Sequential)]
        struct SP_DEVICE_INTERFACE_DATA
        {
            public int cbSize;
            public Guid InterfaceClassGuid;
            public int Flags;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct HIDD_ATTRIBUTES
        {
            public int Size;
            public ushort VendorID;
            public ushort ProductID;
            public ushort VersionNumber;
        }

        [DllImport("hid.dll")]
        static extern void HidD_GetHidGuid(out Guid gid);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr SetupDiGetClassDevs(ref Guid gid, IntPtr en, IntPtr hp, int flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        static extern bool SetupDiEnumDeviceInterfaces(IntPtr h, IntPtr di, ref Guid gid, int idx, ref SP_DEVICE_INTERFACE_DATA data);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr h, ref SP_DEVICE_INTERFACE_DATA data, IntPtr detail, int size, out int req, IntPtr devInfo);

        [DllImport("setupapi.dll", SetLastError = true)]
        static extern bool SetupDiDestroyDeviceInfoList(IntPtr h);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFile(string fn, uint acc, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);

        // HidD_* return BOOLEAN (one byte) - marshal explicitly as U1.
        [DllImport("hid.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        static extern bool HidD_SetFeature(SafeFileHandle h, byte[] data, int len);

        [DllImport("hid.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        static extern bool HidD_GetFeature(SafeFileHandle h, byte[] data, int len);

        [DllImport("hid.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        static extern bool HidD_SetOutputReport(SafeFileHandle h, byte[] data, int len);

        [DllImport("hid.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        static extern bool HidD_GetAttributes(SafeFileHandle h, ref HIDD_ATTRIBUTES attributes);

        [DllImport("hid.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr preparsed);

        [DllImport("hid.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        static extern bool HidD_FreePreparsedData(IntPtr preparsed);

        // HIDP_CAPS is 32 USHORTs: Usage, UsagePage, the three report lengths, 17 reserved, 10 counts
        [DllImport("hid.dll")]
        static extern int HidP_GetCaps(IntPtr preparsed, [Out] ushort[] caps);

        const int HIDP_STATUS_SUCCESS = 0x00110000;
        const int DIGCF_PRESENT = 0x02;
        const int DIGCF_DEVICEINTERFACE = 0x10;
        const uint GENERIC_READ = 0x80000000u;
        const uint GENERIC_WRITE = 0x40000000u;
        const uint FILE_SHARE_READ = 0x1;
        const uint FILE_SHARE_WRITE = 0x2;
        const uint OPEN_EXISTING = 3;
        const uint FILE_FLAG_OVERLAPPED = 0x40000000u;

        public override int BadLength { get { return 87; } }          // ERROR_INVALID_PARAMETER
        public override int NotReady { get { return 21; } }           // ERROR_NOT_READY
        public override int NotConnected { get { return 1167; } }     // ERROR_DEVICE_NOT_CONNECTED

        public override string TextOf(int error) { return new Win32Exception(error).Message; }

        public override string PowerStates(string path) { return DevicePower.Describe(path); }

        /// <summary>SetupDi's list of the HID class.</summary>
        public override List<string> Paths()
        {
            var result = new List<string>();
            try
            {
                Guid gid;
                HidD_GetHidGuid(out gid);
                IntPtr info = SetupDiGetClassDevs(ref gid, IntPtr.Zero, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
                if (info == IntPtr.Zero || info == (IntPtr)(-1)) return result;
                try
                {
                    var did = new SP_DEVICE_INTERFACE_DATA();
                    did.cbSize = Marshal.SizeOf(typeof(SP_DEVICE_INTERFACE_DATA));
                    for (int idx = 0; SetupDiEnumDeviceInterfaces(info, IntPtr.Zero, ref gid, idx, ref did); idx++)
                    {
                        int req;
                        SetupDiGetDeviceInterfaceDetail(info, ref did, IntPtr.Zero, 0, out req, IntPtr.Zero);
                        if (req <= 0) continue;
                        IntPtr detail = Marshal.AllocHGlobal(req);
                        try
                        {
                            // SP_DEVICE_INTERFACE_DETAIL_DATA.cbSize: 8 on x64, 6 on x86; the path string starts at offset 4.
                            Marshal.WriteInt32(detail, IntPtr.Size == 8 ? 8 : 6);
                            int dummy;
                            if (SetupDiGetDeviceInterfaceDetail(info, ref did, detail, req, out dummy, IntPtr.Zero))
                            {
                                string p = Marshal.PtrToStringUni(new IntPtr(detail.ToInt64() + 4));
                                if (!string.IsNullOrEmpty(p)) result.Add(p);
                            }
                        }
                        finally { Marshal.FreeHGlobal(detail); }
                    }
                }
                finally { SetupDiDestroyDeviceInfoList(info); }
            }
            catch
            {
                // enumeration must never crash the app; an empty / partial list means "not present"
            }
            return result;
        }

        /// <summary>
        /// The ids from the path, then - when the interface can be opened with no access rights at all, the open hidapi and
        /// Device Manager use to list devices - the attributes and capabilities the HID class driver keeps from the device's
        /// descriptors. Nothing is sent to the device.
        /// </summary>
        public override HidInfo Look(string path)
        {
            HidInfo h = HidInfo.Parse(path);
            try
            {
                using (SafeFileHandle f = CreateFile(path, 0, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero))
                {
                    if (f == null || f.IsInvalid) return h;
                    var a = new HIDD_ATTRIBUTES();
                    a.Size = Marshal.SizeOf(typeof(HIDD_ATTRIBUTES));
                    if (HidD_GetAttributes(f, ref a)) h.SetIds(a.VendorID, a.ProductID, a.VersionNumber);
                    ushort[] caps = ReadCaps(f);
                    if (caps != null) h.SetCaps(caps[1], caps[0], caps[2], caps[3], caps[4]);
                }
            }
            catch { }
            return h;
        }

        /// <summary>
        /// The HIDP_CAPS of an open interface - 32 USHORTs: the usage, the usage page, the input, output and feature report
        /// lengths (USHORTs 2, 3, 4), then reserved words and counts -, or null when Windows does not give them.
        /// </summary>
        static ushort[] ReadCaps(SafeFileHandle f)
        {
            IntPtr pp;
            if (!HidD_GetPreparsedData(f, out pp)) return null;
            try
            {
                var caps = new ushort[32];
                return HidP_GetCaps(pp, caps) == HIDP_STATUS_SUCCESS ? caps : null;
            }
            finally { HidD_FreePreparsedData(pp); }
        }

        public override HidHandle Open(string path, out int error)
        {
            SafeFileHandle f = CreateFile(path, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
            error = f.IsInvalid ? Marshal.GetLastWin32Error() : 0;
            if (!f.IsInvalid) return new Handle(f);
            f.Dispose();
            return null;
        }

        public override IDisposable Listen(string path, int length, Action<byte[]> report, Action ended, out int error)
        {
            return HidInput.Open(path, length, report, ended, out error);
        }

        /// <summary>Opens a path for reading input reports as they come, without a thread that waits (HidInput); null with the Win32 code when it cannot be opened.</summary>
        internal static SafeFileHandle OpenToListen(string path, out int error)
        {
            SafeFileHandle h = CreateFile(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, FILE_FLAG_OVERLAPPED, IntPtr.Zero);
            error = h.IsInvalid ? Marshal.GetLastWin32Error() : 0;
            if (!h.IsInvalid) return h;
            h.Dispose();
            return null;
        }

        sealed class Handle : HidHandle
        {
            readonly SafeFileHandle _file;
            public Handle(SafeFileHandle file) { _file = file; }

            public override bool Lengths(out int output, out int feature)
            {
                ushort[] caps = ReadCaps(_file);
                output = caps != null ? caps[3] : -1;
                feature = caps != null ? caps[4] : -1;
                return caps != null;
            }

            // (a failure without a code of its own must not read as none: NotReady)
            static int Result(bool ok)
            {
                if (ok) return 0;
                int e = Marshal.GetLastWin32Error();
                return e != 0 ? e : Current.NotReady;
            }

            public override int SetFeature(byte[] report) { return Result(HidD_SetFeature(_file, report, report.Length)); }
            public override int GetFeature(byte[] report) { return Result(HidD_GetFeature(_file, report, report.Length)); }
            public override int SetOutput(byte[] report) { return Result(HidD_SetOutputReport(_file, report, report.Length)); }
            public override void Close() { _file.Close(); }
        }
    }
}
