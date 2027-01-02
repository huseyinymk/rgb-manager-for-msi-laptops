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

namespace RgbManagerForMsiLaptops.Core
{
    /// <summary>
    /// One of Windows' performance counters, for one instance or, with "*", for every one there is:
    /// "\GPU Engine(*)\Utilization Percentage". Through Windows' own PDH library, by the counter's English name on any
    /// Windows - the app had .NET Framework's PerformanceCounter classes, which modern .NET has only as a package of its
    /// own. A counter's value is the work between two readings: the first Read after the start, or after Restart, gives
    /// none. Throws Win32Exception where the counter is missing (they can be switched off, or be damaged). One thread.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public sealed class PdhCounter : IDisposable
    {
        const uint FormatDouble = 0x200, NoCap100 = 0x8000, MoreData = 0x800007D2, NoData = 0x800007D5;

        [StructLayout(LayoutKind.Sequential)]
        struct Value { public uint Status; public double Double; }

        [StructLayout(LayoutKind.Sequential)]
        struct Item { public IntPtr Name; public Value Value; }

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhOpenQueryW(string source, IntPtr user, out IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhAddEnglishCounterW(IntPtr query, string path, IntPtr user, out IntPtr counter);
        [DllImport("pdh.dll")] static extern uint PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhGetFormattedCounterArrayW(IntPtr counter, uint format, ref uint bytes, out uint count, IntPtr items);
        [DllImport("pdh.dll")] static extern uint PdhCloseQuery(IntPtr query);

        readonly string _path;
        IntPtr _query, _counter, _buffer;
        uint _bufferBytes;
        bool _primed;

        public PdhCounter(string path)
        {
            _path = path;
            Check(PdhOpenQueryW(null, IntPtr.Zero, out _query));
            uint e = PdhAddEnglishCounterW(_query, path, IntPtr.Zero, out _counter);
            if (e != 0) { Dispose(); Check(e); }
        }

        /// <summary>The next Read compares with nothing: what happened until then does not count.</summary>
        public void Restart() { _primed = false; }

        /// <summary>The value of every instance since the Read before, by its name, or null after the start and after Restart.</summary>
        public List<KeyValuePair<string, double>> Read()
        {
            uint e = PdhCollectQueryData(_query);
            // no instance there is (no program uses the GPU): nothing was done, which is a value
            if (e == NoData) { _primed = true; return new List<KeyValuePair<string, double>>(); }
            Check(e);
            if (!_primed) { _primed = true; return null; }
            var result = new List<KeyValuePair<string, double>>();
            while (true)
            {
                uint bytes = _bufferBytes, count;
                e = PdhGetFormattedCounterArrayW(_counter, FormatDouble | NoCap100, ref bytes, out count, _buffer);
                if (e == MoreData)
                {
                    if (_buffer != IntPtr.Zero) Marshal.FreeHGlobal(_buffer);
                    _bufferBytes = bytes + bytes / 4;   // (room for the programs that start meanwhile)
                    _buffer = Marshal.AllocHGlobal((int)_bufferBytes);
                    continue;
                }
                if (e == NoData) return result;
                Check(e);
                int size = Marshal.SizeOf<Item>();
                for (int i = 0; i < count; i++)
                {
                    Item item = Marshal.PtrToStructure<Item>(_buffer + i * size);
                    if (item.Value.Status > 1) continue;   // (0 valid, 1 new data; an instance that came or went between the two readings has no value)
                    result.Add(new KeyValuePair<string, double>(Marshal.PtrToStringUni(item.Name) ?? "", item.Value.Double));
                }
                return result;
            }
        }

        void Check(uint e) { if (e != 0) throw new Win32Exception(unchecked((int)e), _path + ": PDH error 0x" + e.ToString("X8", System.Globalization.CultureInfo.InvariantCulture)); }

        public void Dispose()
        {
            if (_query != IntPtr.Zero) PdhCloseQuery(_query);
            if (_buffer != IntPtr.Zero) Marshal.FreeHGlobal(_buffer);
            _query = IntPtr.Zero; _buffer = IntPtr.Zero; _bufferBytes = 0;
        }
    }
}
