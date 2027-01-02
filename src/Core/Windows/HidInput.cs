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
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace RgbManagerForMsiLaptops.Core
{
    /// <summary>
    /// The input reports of one HID interface, read as the device sends them: HidDevice.Listen's part. It has a
    /// handle of its own, opened for reading and for overlapped calls - a read that waits for the next report would hold
    /// back every write on HidDevice's own handle -, and no thread: Windows calls back when a report is there.
    /// </summary>
    [SupportedOSPlatform("windows")]
    sealed class HidInput : IDisposable
    {
        readonly FileStream _stream;
        readonly byte[] _buffer;
        readonly Action<byte[]> _report;
        readonly Action _ended;
        volatile bool _closed;

        HidInput(FileStream stream, int length, Action<byte[]> report, Action ended)
        {
            _stream = stream;
            _buffer = new byte[length];
            _report = report;
            _ended = ended;
        }

        /// <summary>Starts to listen on an interface's path; null when it cannot be opened or read (error: the Win32 code, 0 without one).</summary>
        public static HidInput Open(string path, int length, Action<byte[]> report, Action ended, out int error)
        {
            SafeFileHandle handle = WindowsHid.OpenToListen(path, out error);
            if (handle == null) return null;
            FileStream stream = null;
            try
            {
                stream = new FileStream(handle, FileAccess.Read, 1, true);   // a buffer of 1: every read goes to the device, as long as a report
                var input = new HidInput(stream, length, report, ended);
                input.Next();
                return input;
            }
            catch (Exception)
            {
                if (stream != null) stream.Dispose(); else handle.Dispose();
                return null;
            }
        }

        /// <summary>No report is told after this, and the end is not either.</summary>
        public void Dispose()
        {
            _closed = true;
            try { _stream.Dispose(); } catch (Exception) { }   // the waiting read ends with an error (Came)
        }

        void Next() { _stream.BeginRead(_buffer, 0, _buffer.Length, Came, null); }

        // a thread of Windows' pool: a report is there, or the read ended - the device is gone, or Dispose
        void Came(IAsyncResult read)
        {
            try
            {
                int n = _stream.EndRead(read);
                if (_closed) return;
                if (n == 0) throw new EndOfStreamException();   // the end too: the next read would come back at once, and the next, with nothing
                if (n == _buffer.Length)
                {
                    try { _report(_buffer); } catch (Exception) { }   // a listener that failed on one report gets the next
                }
                Next();
            }
            catch (Exception)
            {
                if (_closed) return;
                Dispose();
                try { _ended(); } catch (Exception) { }
            }
        }
    }
}
