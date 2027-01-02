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
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;

namespace RgbManagerForMsiLaptops.Core
{
    /// <summary>
    /// HID devices on Linux, through the kernel's hidraw files: /sys says what they are - the ids, the
    /// USB interface, the report descriptor - to anyone, the device file itself carries the reports and needs the user's
    /// rights on it (the udev rule the package installs).
    /// </summary>
    [SupportedOSPlatform("linux")]
    sealed class LinuxHid : HidPort
    {
        const string Class = "/sys/class/hidraw";

        public override int BadLength { get { return Libc.EINVAL; } }
        public override int NotConnected { get { return Libc.ENODEV; } }
        public override int NotReady { get { return Libc.EIO; } }

        public override string TextOf(int error) { return Marshal.GetPInvokeErrorMessage(error); }

        // ------------------------------------------------------------------ what is there

        /// <summary>One path per top-level collection of every hidraw device, the marks Windows' paths have behind the file's name.</summary>
        public override List<string> Paths()
        {
            var result = new List<string>();
            try
            {
                var names = new List<string>();
                foreach (string d in Directory.GetDirectories(Class)) names.Add(Path.GetFileName(d));
                names.Sort(delegate(string a, string b) { return a.Length != b.Length ? a.Length - b.Length : string.CompareOrdinal(a, b); });   // hidraw2 before hidraw10
                foreach (string name in names)
                {
                    try
                    {
                        string marks = Marks(name);
                        if (marks == null) continue;
                        int collections = Math.Max(1, Descriptor(name).Count);
                        for (int c = 0; c < collections; c++)
                            result.Add("/dev/" + name + marks + (collections > 1 ? "&col" + (c + 1).ToString("x2", CultureInfo.InvariantCulture) : ""));
                    }
                    catch (Exception) { }   // a device that went while it was looked at
                }
            }
            catch (Exception) { }   // no hidraw on this kernel: nothing there
            return result;
        }

        /// <summary>"#vid_1234&amp;pid_5678&amp;mi_00" of a hidraw device - mi_… for a USB device of more than one interface, as in Windows' paths -, or null.</summary>
        static string Marks(string name)
        {
            string uevent = Libc.Text(Class + "/" + name + "/device/uevent");
            if (uevent == null) return null;
            foreach (string line in uevent.Split('\n'))
            {
                if (!line.StartsWith("HID_ID=", StringComparison.Ordinal)) continue;
                string[] ids = line.Substring(7).Trim().Split(':');   // bus : vendor : product, 4 and 8 hexadecimal digits
                if (ids.Length != 3) return null;
                int vid = Convert.ToInt32(ids[1], 16), pid = Convert.ToInt32(ids[2], 16);
                string marks = "#vid_" + vid.ToString("x4", CultureInfo.InvariantCulture) + "&pid_" + pid.ToString("x4", CultureInfo.InvariantCulture);
                string usb = UsbInterface(name);
                if (usb != null && Libc.Number(usb + "/../bNumInterfaces", 1) > 1)
                {
                    string number = Libc.Text(usb + "/bInterfaceNumber");   // two hexadecimal digits
                    if (!string.IsNullOrEmpty(number)) marks += "&mi_" + number.ToLowerInvariant();
                }
                return marks;
            }
            return null;
        }

        /// <summary>The /sys folder of the USB interface a hidraw device belongs to, or null (Bluetooth, I2C).</summary>
        static string UsbInterface(string name)
        {
            // /sys/class/hidraw/hidraw3 -> …/1-7/1-7:1.0/0003:1038:1122.0001/hidraw/hidraw3. Not by the "device" in it: that link
            // goes up ("../../../…"), and .NET takes the ".." off the path it was asked by, which is not where the folder is.
            FileSystemInfo target = new DirectoryInfo(Class + "/" + name).ResolveLinkTarget(true);
            string parent = target != null ? Path.GetFullPath(target.FullName + "/../../..") : null;
            return parent != null && File.Exists(parent + "/bInterfaceNumber") ? parent : null;
        }

        static List<HidDescriptor> Descriptor(string name)
        {
            try { return HidDescriptor.Read(Libc.Bytes(Class + "/" + name + "/device/report_descriptor")); }
            catch (Exception) { return new List<HidDescriptor>(); }
        }

        /// <summary>The device file of a path ("/dev/hidraw3"), and its name ("hidraw3").</summary>
        static string FileOf(string path, out string name)
        {
            int at = path.IndexOf('#');
            string file = at < 0 ? path : path.Substring(0, at);
            name = Path.GetFileName(file);
            return file;
        }

        /// <summary>The collection of a path: the "&amp;colNN" of its marks, else the first; null when the descriptor has none.</summary>
        static HidDescriptor CollectionOf(string path)
        {
            string name;
            FileOf(path, out name);
            List<HidDescriptor> all = Descriptor(name);
            int at = path.IndexOf("&col", StringComparison.Ordinal), n = 1;
            if (at >= 0) int.TryParse(path.AsSpan(at + 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out n);
            return n >= 1 && n <= all.Count ? all[n - 1] : null;
        }

        public override HidInfo Look(string path)
        {
            HidInfo h = HidInfo.Parse(path);
            try
            {
                string name;
                FileOf(path, out name);
                string usb = UsbInterface(name), release = usb != null ? Libc.Text(usb + "/../bcdDevice") : null;
                int version;
                if (release != null && int.TryParse(release, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out version)) h.SetIds(h.Vid, h.Pid, version);
                HidDescriptor c = CollectionOf(path);
                if (c != null) h.SetCaps(c.UsagePage, c.Usage, c.InputLength, c.OutputLength, c.FeatureLength);
            }
            catch (Exception) { }
            return h;
        }

        /// <summary>"active / active": the USB interface and the USB device above it, as the kernel's power management has them.</summary>
        public override string PowerStates(string path)
        {
            try
            {
                string name;
                FileOf(path, out name);
                string usb = UsbInterface(name);
                if (usb == null) return "?";
                return (Libc.Text(usb + "/power/runtime_status") ?? "?") + " / " + (Libc.Text(usb + "/../power/runtime_status") ?? "?");
            }
            catch (Exception) { return "?"; }
        }

        // ------------------------------------------------------------------ the reports

        /// <summary>
        /// The device file of a path, opened: a number below 0 for none. The kernel gives the number of a device that went to
        /// the next one that comes, so the file is the path's only while the ids behind it are: two controllers that came back
        /// from a sleep in another order would get each other's reports. An open file keeps its number, so it is looked at then.
        /// </summary>
        static int OpenFile(string path, int how, out int error)
        {
            string name;
            int fd = Libc.open(FileOf(path, out name), how | Libc.O_CLOEXEC), at = path.IndexOf('#'), end = path.IndexOf("&col", StringComparison.Ordinal);
            error = fd < 0 ? Marshal.GetLastPInvokeError() : 0;
            if (fd < 0 || at < 0 || Marks(name) == path.Substring(at, (end < 0 ? path.Length : end) - at)) return fd;
            Libc.close(fd);
            error = Libc.ENODEV;
            return -1;
        }

        public override HidHandle Open(string path, out int error)
        {
            int fd = OpenFile(path, Libc.O_RDWR, out error);
            return fd < 0 ? null : new Handle(fd, CollectionOf(path));
        }

        sealed class Handle : HidHandle
        {
            readonly HidDescriptor _collection;   // null: unknown
            int _fd;
            bool _noOutputCall;                   // the kernel is older than 5.11 and has no HIDIOCSOUTPUT

            public Handle(int fd, HidDescriptor collection) { _fd = fd; _collection = collection; }

            public override bool Lengths(out int output, out int feature)
            {
                output = _collection != null ? _collection.OutputLength : -1;
                feature = _collection != null ? _collection.FeatureLength : -1;
                return _collection != null;
            }

            static int Result(nint r)
            {
                if (r >= 0) return 0;
                int e = Marshal.GetLastPInvokeError();
                return e != 0 ? e : Current.NotReady;
            }

            int Call(int number, byte[] report)
            {
                while (true)
                {
                    int e = Result(Libc.ioctl(_fd, Libc.ReadWrite('H', number, report.Length), report));
                    if (e != Libc.EINTR) return e;   // (a signal came in between: the runtime's own)
                }
            }

            public override int SetFeature(byte[] report) { return Call(0x06, report); }   // HIDIOCSFEATURE
            public override int GetFeature(byte[] report) { return Call(0x07, report); }   // HIDIOCGFEATURE

            /// <summary>
            /// An output report over the control pipe, as Windows' HidD_SetOutputReport sends it (HIDIOCSOUTPUT); on a kernel
            /// without that call as a plain write, which takes the interrupt pipe where the device has one.
            /// </summary>
            public override int SetOutput(byte[] report)
            {
                if (!_noOutputCall)
                {
                    int e = Call(0x0B, report);
                    if (e != Libc.EINVAL) return e;   // (EINVAL: no such call. A report of a wrong length is refused above, by HidDevice)
                    _noOutputCall = true;
                }
                return Result(Libc.write(_fd, report, (nuint)report.Length));
            }

            public override void Close()
            {
                int fd = Interlocked.Exchange(ref _fd, -1);
                if (fd >= 0) Libc.close(fd);
            }
        }

        public override IDisposable Listen(string path, int length, Action<byte[]> report, Action ended, out int error)
        {
            int fd = OpenFile(path, Libc.O_RDONLY | Libc.O_NONBLOCK, out error);
            if (fd < 0) return null;
            HidDescriptor c = CollectionOf(path);
            return new Input(fd, c != null && c.Numbered, length, report, ended);
        }

        /// <summary>
        /// The input reports of one device file, read by a thread of their own. The kernel gives a report without an id as
        /// the device sent it; on Windows a 0 stands before it, and so it does here: the drivers' offsets count from it.
        /// </summary>
        sealed class Input : IDisposable
        {
            const int WaitMs = 250;   // how soon a Dispose is noticed
            readonly int _fd, _skip;
            readonly byte[] _buffer, _read;
            readonly Action<byte[]> _report;
            readonly Action _ended;
            volatile bool _over;

            public Input(int fd, bool numbered, int length, Action<byte[]> report, Action ended)
            {
                _fd = fd; _skip = numbered ? 0 : 1; _report = report; _ended = ended;
                _buffer = new byte[length];
                _read = new byte[length + 1];   // one more than a whole report: a longer one is not taken for it
                var t = new Thread(Run);
                t.IsBackground = true; t.Name = "HID input";
                t.Start();
            }

            void Run()
            {
                bool gone = false;
                var p = new[] { new Libc.PollFd { Fd = _fd, Events = Libc.POLLIN } };
                while (!_over)
                {
                    int r = Libc.poll(p, 1, WaitMs);
                    if (r < 0 && Marshal.GetLastPInvokeError() != Libc.EINTR) { gone = true; break; }
                    if (r <= 0) continue;
                    if ((p[0].Returned & (Libc.POLLERR | Libc.POLLHUP | Libc.POLLNVAL)) != 0) { gone = true; break; }
                    nint n = Libc.read(_fd, _read, (nuint)_read.Length);
                    if (n < 0)
                    {
                        int e = Marshal.GetLastPInvokeError();
                        if (e == Libc.EAGAIN || e == Libc.EINTR) continue;
                        gone = true; break;
                    }
                    if (n == 0) { gone = true; break; }
                    if (_over || n != _buffer.Length - _skip) continue;   // another report of the device's
                    _buffer[0] = 0;
                    Array.Copy(_read, 0, _buffer, _skip, (int)n);
                    try { _report(_buffer); } catch (Exception) { }   // a listener that failed on one report gets the next
                }
                Libc.close(_fd);
                if (gone && !_over) { try { _ended(); } catch (Exception) { } }
            }

            /// <summary>No report is told after this, and the end is not either.</summary>
            public void Dispose() { _over = true; }
        }
    }
}
