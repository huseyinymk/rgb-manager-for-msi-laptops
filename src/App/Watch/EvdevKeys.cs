// RGB Manager for MSI Laptops - lighting for the keyboards, light bars and lid logos of MSI laptops
// Copyright (C) 2026 Hüseyin Yamakoğlu <huseyin@yamakoglu.com>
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
using System.IO;
using System.Runtime.Versioning;
using RgbManagerForMsiLaptops.Core;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// The keyboards of Linux, for the effects and triggers that react to keys: /dev/input/event*, which
    /// the kernel lets only those read whom the computer's owner allowed (the group "input", as a rule) - a program that may
    /// read them hears every key typed. The app asks for nothing it does not need: they are open only while something reacts to
    /// keys, and which key it was goes to the lights and nowhere else. The app has run in Ubuntu under WSL alone: a real
    /// keyboard was never read this way yet.
    /// </summary>
    [SupportedOSPlatform("linux")]
    sealed class EvdevKeys : IDisposable
    {
        const int EV_KEY = 1, KEY_Q = 16, KEY_P = 25, Event = 24;   // struct input_event on 64 bit: the time 16, type 2, code 2, value 4

        readonly Action<int, bool> _key;   // a key's HID usage, and whether it went down
        readonly Action<string> _log;
        readonly Dictionary<string, int> _open = new Dictionary<string, int>();
        readonly byte[] _buffer = new byte[Event * 64];
        bool _said;

        public EvdevKeys(Action<int, bool> key, Action<string> log) { _key = key; _log = log; }

        public ICollection<int> Files { get { return _open.Values; } }

        /// <summary>Opens the keyboards that are there and not open yet.</summary>
        public void Look()
        {
            int found = 0, opened = 0;
            foreach (string d in Directory.Exists("/sys/class/input") ? Directory.GetDirectories("/sys/class/input", "event*") : new string[0])
            {
                if (!HasLetters(Libc.Text(d + "/device/capabilities/key"))) continue;
                found++;
                string file = "/dev/input/" + Path.GetFileName(d);
                if (_open.ContainsKey(file)) { opened++; continue; }
                int fd = Libc.open(file, Libc.O_RDONLY | Libc.O_NONBLOCK | Libc.O_CLOEXEC);
                if (fd < 0) continue;
                _open[file] = fd;
                opened++;
            }
            if (_said && opened < found) return;
            _said = opened < found;
            _log("Key input: " + opened + " of " + found + " keyboard(s) open" + (opened < found ? " - this account may not read the others (the group \"input\" may)" : ""));
        }

        /// <summary>
        /// A device with the letters from Q to P is a keyboard; a power button or a mouse is none. The kernel writes the keys a
        /// device has as numbers of 64 bits in hexadecimal, the highest first.
        /// </summary>
        static bool HasLetters(string capabilities)
        {
            if (string.IsNullOrEmpty(capabilities)) return false;
            string last = capabilities.Substring(capabilities.LastIndexOf(' ') + 1);
            ulong bits;
            if (!ulong.TryParse(last, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out bits)) return false;
            ulong letters = (1UL << (KEY_P + 1)) - (1UL << KEY_Q);
            return (bits & letters) == letters;
        }

        public void Read(int fd)
        {
            nint n = Libc.read(fd, _buffer, (nuint)_buffer.Length);
            if (n <= 0)
            {
                if (System.Runtime.InteropServices.Marshal.GetLastPInvokeError() != Libc.EAGAIN) Forget(fd);   // unplugged
                return;
            }
            for (int at = 0; at + Event <= n; at += Event)
            {
                if (BitConverter.ToUInt16(_buffer, at + 16) != EV_KEY) continue;
                int value = BitConverter.ToInt32(_buffer, at + 20);   // 0 = up, 1 = down, 2 = held: the repeats count as Windows' do
                _key(UsageOf(BitConverter.ToUInt16(_buffer, at + 18)), value != 0);
            }
        }

        void Forget(int fd)
        {
            foreach (KeyValuePair<string, int> kv in _open)
                if (kv.Value == fd) { _open.Remove(kv.Key); Libc.close(fd); return; }
        }

        public void Close()
        {
            foreach (int fd in _open.Values) Libc.close(fd);
            _open.Clear();
            _said = false;
        }

        public void Dispose() { Close(); }

        /// <summary>
        /// The HID usage of one of Linux' key codes, or -1. Up to F12 they are the PC's scan codes themselves, and the codes after
        /// them stand for the ones with a prefix and the keys of other countries' keyboards (linux/input-event-codes.h).
        /// </summary>
        static int UsageOf(int code)
        {
            if (code == KEY_PAUSE) return 0x48;
            int scan;
            if (_scan.TryGetValue(code, out scan)) return ScanCodes.UsageOf(scan & 0xFF, scan > 0xFF);
            return code > 0 && code <= 83 || code >= 86 && code <= 88 ? ScanCodes.UsageOf(code, false) : code >= 183 && code <= 194 ? 0x68 + code - 183 : -1;   // 183 .. 194: F13 .. F24
        }

        const int KEY_PAUSE = 119;
        static readonly Dictionary<int, int> _scan = new Dictionary<int, int>
        {
            { 89, 0x73 }, { 92, 0x79 }, { 93, 0x70 }, { 94, 0x7B },                                           // Ro, Henkan, Katakana-Hiragana, Muhenkan
            { 96, 0x11C }, { 97, 0x11D }, { 98, 0x135 }, { 99, 0x137 }, { 100, 0x138 },                       // the number pad's Enter, the right Ctrl, the number pad's /, Print Screen, AltGr
            { 102, 0x147 }, { 103, 0x148 }, { 104, 0x149 }, { 105, 0x14B }, { 106, 0x14D }, { 107, 0x14F },   // Home, up, Page Up, left, right, End
            { 108, 0x150 }, { 109, 0x151 }, { 110, 0x152 }, { 111, 0x153 },                                   // down, Page Down, Insert, Delete
            { 117, 0x59 }, { 121, 0x7E }, { 122, 0xF2 }, { 123, 0xF1 }, { 124, 0x7D },                        // the number pad's = and comma, Hangul, Hanja, Yen
            { 125, 0x15B }, { 126, 0x15C }, { 127, 0x15D }, { 116, 0x15E }                                    // the left and the right Win key, Menu, Power
        };
    }
}
