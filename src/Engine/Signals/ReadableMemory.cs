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
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// A signal driver whose readings live in a small memory it can read byte by byte - e.g. the MSI embedded
    /// controller's 256 bytes of RAM (msi-ec). The EC dump tool (Settings › Developers) reads the whole memory before
    /// and after the user changes one thing on the laptop (the fan boost on, the Fn lock toggled…) and shows which byte
    /// followed: that is how the EC map of a new firmware is found (the EC dump tool, docs/guides/ec-maps.md).
    /// READ-ONLY by contract: nothing a driver does behind these members may write to the machine. Any thread; one byte
    /// may take about 10 ms, so the tool reads on a worker.
    /// </summary>
    public interface IReadableMemory
    {
        /// <summary>What the memory is called, in English (e.g. "EC RAM").</summary>
        string MemoryName { get; }
        /// <summary>How many bytes it has (addresses 0 .. MemorySize - 1; e.g. 256).</summary>
        int MemorySize { get; }
        /// <summary>The firmware the memory's layout depends on ("1A2BIMS1.101 (flag 0x01)"), or null when it cannot be read.</summary>
        string MemoryFirmware();
        /// <summary>One byte (0..255), or -1 when it cannot be read.</summary>
        int ReadMemory(int address);
        /// <summary>Why the last read failed, "" while reading works.</summary>
        string MemoryError { get; }
    }

    /// <summary>
    /// An optional part of a memory's driver (IReadableMemory): the firmware family a firmware string
    /// names - the part every machine whose memory has the same layout shares, which an EC map lists as its "firmware".
    /// Only the driver knows how its maker writes those strings (MSI's "1A2BIMS1.101": the family "1A2BIMS"); the EC dump
    /// tool offers the driver's answer as the new map's firmware, and nothing without one. Until this day the engine
    /// guessed with MSI's rule for every string, and a string of another kind gave a family of a letter or two ("1.07":
    /// "1", "EC-2024.05": "EC-") that would have fitted unrelated firmware.
    /// </summary>
    public interface IFirmwareFamily
    {
        /// <summary>The family a firmware string names ("" when the string names none the driver knows). Never throws.</summary>
        string FirmwareFamily(string firmware);
    }

    /// <summary>One reading of a whole memory: the laptop's state in the user's words, when it was read, and every byte.</summary>
    public sealed class MemoryDump
    {
        /// <summary>The state the laptop was in, as the user named it ("Fan boost on"). Two dumps with one name are one state read twice.</summary>
        public string Label = "";
        public DateTime Taken;
        /// <summary>How long the read took.</summary>
        public double Seconds;
        /// <summary>Every byte; -1 where it could not be read.</summary>
        public int[] Bytes = new int[0];
        /// <summary>Why bytes could not be read (the memory's error after the read), "" when all were.</summary>
        public string Error = "";

        /// <summary>How many bytes could not be read.</summary>
        public int Unread
        {
            get { int n = 0; foreach (int b in Bytes) if (b < 0) n++; return n; }
        }

        /// <summary>The byte at an address; -1 when there is none or it was not read.</summary>
        public int At(int address) { return address >= 0 && address < Bytes.Length ? Bytes[address] : -1; }

        /// <summary>
        /// Reads a whole memory, one byte after another. progress gets the number of bytes read so far (on the calling
        /// thread); stop is asked before each byte - a stopped read returns null. The first byte that cannot be read
        /// does not end the read: a memory may refuse single addresses.
        /// </summary>
        public static MemoryDump Read(IReadableMemory memory, string label, Action<int> progress, Func<bool> stop)
        {
            if (memory == null) return null;
            int size;
            try { size = Math.Max(0, Math.Min(65536, memory.MemorySize)); } catch { size = 0; }   // a small memory by contract (EC RAM: 256): a driver's odd size makes no giant dump
            var d = new MemoryDump();
            d.Label = (label ?? "").Trim();
            d.Taken = DateTime.Now;
            d.Bytes = new int[size];
            var sw = Stopwatch.StartNew();
            for (int a = 0; a < size; a++)
            {
                if (stop != null && stop()) return null;
                int b;
                try { b = memory.ReadMemory(a); } catch { b = -1; }
                d.Bytes[a] = b >= 0 && b <= 255 ? b : -1;
                if (progress != null) progress(a + 1);
            }
            d.Seconds = sw.Elapsed.TotalSeconds;
            if (d.Unread > 0) { try { d.Error = memory.MemoryError ?? ""; } catch { d.Error = ""; } }
            return d;
        }

        /// <summary>The bytes as a hex table, 16 a row with the row's address in front ("60: 00 00 … 38"); "--" for a byte not read.</summary>
        public string HexTable()
        {
            var sb = new StringBuilder();
            for (int row = 0; row < Bytes.Length; row += 16)
            {
                sb.Append(row.ToString("X2", CultureInfo.InvariantCulture)).Append(':');
                for (int a = row; a < row + 16 && a < Bytes.Length; a++) sb.Append(' ').Append(Hex2(Bytes[a]));
                sb.Append("\r\n");
            }
            return sb.ToString();
        }

        /// <summary>A byte as two hex digits, "--" when it was not read.</summary>
        public static string Hex2(int b) { return b < 0 ? "--" : b.ToString("X2", CultureInfo.InvariantCulture); }
    }

    /// <summary>One byte that differs between two dumps.</summary>
    public sealed class MemoryChange
    {
        public int Address, Before, After;
        /// <summary>
        /// The byte changed while a state stayed - two dumps under one name differ there: a counter, a temperature, a
        /// fan. It says little about the change the user made.
        /// </summary>
        public bool Restless;
        /// <summary>Both states were read at least twice and the byte held within each: it followed the change the user made.</summary>
        public bool Steady;

        /// <summary>The bits that differ.</summary>
        public int Bits { get { return Before ^ After; } }

        /// <summary>The one bit that differs (0..7), or -1 when more than one does.</summary>
        public int SingleBit
        {
            get
            {
                int x = Bits;
                if (x == 0 || (x & (x - 1)) != 0) return -1;
                int bit = 0;
                while ((x >> bit) != 1) bit++;
                return bit;
            }
        }
    }

    /// <summary>
    /// What changed between dumps (the EC dump tool's reasoning, kept here so that the self-test checks it without a
    /// laptop). The user names the state before each read; reading a state twice shows which bytes change on their own.
    /// </summary>
    public static class MemoryCompare
    {
        /// <summary>
        /// The key that makes two labels one state: trimmed, case ignored ("" = an unnamed dump, a state of its own) - the
        /// Turkish İ and ı as i too (TypedText.Fold: "Fn KİLİDİ AÇIK" and "fn kilidi açık" were two states).
        /// </summary>
        public static string StateKey(string label) { return TypedText.Fold(label).Trim(); }

        /// <summary>The named dumps by state, in the order they were read.</summary>
        static Dictionary<string, List<MemoryDump>> Groups(IList<MemoryDump> dumps)
        {
            var groups = new Dictionary<string, List<MemoryDump>>();
            if (dumps == null) return groups;
            foreach (MemoryDump d in dumps)
            {
                if (d == null) continue;
                string k = StateKey(d.Label);
                if (k.Length == 0) continue;
                List<MemoryDump> g;
                if (!groups.TryGetValue(k, out g)) { g = new List<MemoryDump>(); groups[k] = g; }
                g.Add(d);
            }
            return groups;
        }

        /// <summary>How many dumps have the state of this one (0 for an unnamed dump).</summary>
        static int ReadsOfState(MemoryDump d, IList<MemoryDump> dumps)
        {
            if (d == null) return 0;
            string k = StateKey(d.Label);
            if (k.Length == 0) return 0;
            List<MemoryDump> g;
            return Groups(dumps).TryGetValue(k, out g) ? g.Count : 0;
        }

        /// <summary>The addresses whose byte differed between two dumps of one state: they change by themselves.</summary>
        public static HashSet<int> Restless(IList<MemoryDump> dumps)
        {
            var set = new HashSet<int>();
            foreach (List<MemoryDump> g in Groups(dumps).Values)
            {
                if (g.Count < 2) continue;
                int size = 0;
                foreach (MemoryDump d in g) size = Math.Max(size, d.Bytes.Length);
                for (int a = 0; a < size; a++)
                {
                    int first = -1;
                    foreach (MemoryDump d in g)
                    {
                        int b = d.At(a);
                        if (b < 0) continue;
                        if (first < 0) first = b;
                        else if (b != first) { set.Add(a); break; }
                    }
                }
            }
            return set;
        }

        /// <summary>
        /// The bytes that differ between before and after (both read), in address order. all = every dump the user
        /// took: it tells which bytes are restless and whether both states were read twice (steady changes).
        /// </summary>
        public static List<MemoryChange> Changes(MemoryDump before, MemoryDump after, IList<MemoryDump> all)
        {
            var list = new List<MemoryChange>();
            if (before == null || after == null || ReferenceEquals(before, after)) return list;
            IList<MemoryDump> dumps = all ?? new List<MemoryDump> { before, after };
            HashSet<int> restless = Restless(dumps);
            // steady needs two states - not one state read twice - each read at least twice
            bool twoStates = StateKey(before.Label).Length > 0 && StateKey(before.Label) != StateKey(after.Label);
            bool twice = twoStates && ReadsOfState(before, dumps) >= 2 && ReadsOfState(after, dumps) >= 2;
            int size = Math.Min(before.Bytes.Length, after.Bytes.Length);
            for (int a = 0; a < size; a++)
            {
                int b = before.Bytes[a], c = after.Bytes[a];
                if (b < 0 || c < 0 || b == c) continue;
                var ch = new MemoryChange();
                ch.Address = a; ch.Before = b; ch.After = c;
                ch.Restless = restless.Contains(a);   // one state compared with itself: every change is in the set
                ch.Steady = !ch.Restless && twice;
                list.Add(ch);
            }
            return list;
        }

        /// <summary>The order of the tool's list: steady changes first, then the ones seen once, the restless ones last; by address within.</summary>
        public static void Sort(List<MemoryChange> changes)
        {
            changes.Sort(delegate(MemoryChange x, MemoryChange y)
            {
                int rx = x.Steady ? 0 : x.Restless ? 2 : 1, ry = y.Steady ? 0 : y.Restless ? 2 : 1;
                return rx != ry ? rx.CompareTo(ry) : x.Address.CompareTo(y.Address);
            });
        }
    }

    /// <summary>
    /// A memory that is not there (the UI shots and the self-test): 256 made-up bytes with a made-up firmware string,
    /// a "temperature" that moves on its own and bytes the caller changes (Set) as if the user had switched something -
    /// the EC dump tool's work without a laptop. It knows no machine: which byte moves by itself and which bytes a switch
    /// moves are the caller's choice. Until then it held the reference machine's EC map - Cooler Boost at
    /// 0x98 bit 7, the Fn lock at 0xD9 bit 1, a firmware string at 0xA0 as MSI's EC has one - inside the engine;
    /// the moving byte was the reference EC's CPU temperature (0x68), fixed here. Any thread.
    /// </summary>
    public sealed class SimulatedMemory : IReadableMemory, IFirmwareFamily
    {
        readonly object _lock = new object();
        readonly int[] _bytes = new int[256];
        readonly int _restless;   // the byte that moves by itself: a step every full read
        int _reads;

        /// <summary>The firmware string it reports (made up: no maker's firmware family starts so). A constant: it was a public field nobody set.</summary>
        const string Firmware = "SIM1.001 (simulated)";
        /// <summary>The made-up family of that string (FirmwareFamily).</summary>
        const string Family = "SIM";

        /// <summary>restlessAddress: the byte that moves by itself, as a temperature does (a step every full read).</summary>
        public SimulatedMemory(int restlessAddress)
        {
            _restless = restlessAddress;
            // a plausible picture: empty rows and a table of rising values - every other byte is the caller's to Set
            for (int a = 0; a < 256; a++) _bytes[a] = a < 0x28 ? 0 : (a * 37 + 11) & 0xFF;
            for (int a = 0x50; a < 0x60; a++) _bytes[a] = 0;
        }

        public string MemoryName { get { return "EC RAM"; } }
        public int MemorySize { get { return 256; } }
        public string MemoryFirmware() { return Firmware; }
        public string MemoryError { get { return ""; } }
        public string FirmwareFamily(string firmware) { return firmware == Firmware ? Family : ""; }

        public int ReadMemory(int address)
        {
            if (address < 0 || address > 255) return -1;
            lock (_lock)
            {
                if (address == 0) _reads++;   // a new pass over the memory
                if (address == _restless) return 50 + _reads % 3;
                return _bytes[address];
            }
        }

        /// <summary>Changes a byte, as the laptop would after the user switched something.</summary>
        public void Set(int address, int value)
        {
            if (address < 0 || address > 255) return;
            lock (_lock) _bytes[address] = value & 0xFF;
        }
    }
}
