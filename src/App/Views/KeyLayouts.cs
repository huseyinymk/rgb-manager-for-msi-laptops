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
using System.Runtime.InteropServices;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// What the keyboard views print on the keys. A laptop's keys are printed in one layout (the
    /// reference keyboard: English US) while Windows may type another (the user's is Turkish Q on that US keyboard), so
    /// the user chooses what the views show - Settings, "Key legends":
    ///   "print"    the keyboard's own print, when its package says which layout that is (the zone's "print")
    ///   "windows"  the characters the current Windows keyboard layout types (the only choice at first)
    ///   a layout   one of the built-in tables below (English US / UK, Turkish Q / F, German, French)
    /// The tables are data of this file: nothing is loaded into Windows (no LoadKeyboardLayout) and nothing changes
    /// there. A key gets up to three legends: main (unshifted), shift and AltGr; letters are shown in capitals.
    /// </summary>
    public static class KeyLayouts
    {
        public const string Print = "print", Windows = "windows";

        /// <summary>The built-in layouts' ids (the settings name them: SettingsPage.LayoutName).</summary>
        public static readonly string[] Ids = { "en-US", "en-GB", "tr-Q", "tr-F", "de-DE", "fr-FR" };

        /// <summary>A key's legends: the character it types, the shifted one and the AltGr one ("" = none each).</summary>
        public struct Legends
        {
            public string Main, Shift, AltGr;
            public bool IsLetter;   // Main is a letter whose shifted form is its capital: printed as one large letter
        }

        static readonly Dictionary<string, Dictionary<int, string[]>> _tables = Build();

        /// <summary>true for the id of a built-in layout.</summary>
        public static bool IsKnown(string id) { return id != null && _tables.ContainsKey(id); }

        /// <summary>The built-in layout that types what the system's layout types, or null: what is most likely printed on the keys (the welcome).</summary>
        public static string OfSystem(IntPtr hkl)
        {
            foreach (string id in Ids)
            {
                bool same = true;
                for (int usage = 0x04; usage <= 0x38 && same; usage++)
                {
                    if (usage == 0x32) continue;   // (the ISO twin of the key before it: a layout's table has it, and Windows gives it no character)
                    Legends mine, theirs;
                    same = TryGet(id, usage, hkl, out mine) == TryGet(Windows, usage, hkl, out theirs) && mine.Main == theirs.Main && mine.Shift == theirs.Shift;
                }
                if (same) return id;
            }
            return null;
        }

        /// <summary>
        /// UI shots: what the system's layout types on the keys where layouts differ most - Q, [, ], ;, ', the ISO
        /// key beside the left Shift and I -, plain / with Shift, "-" for none. A Turkish Q: "Q Ğ Ü Ş İ &lt;&gt; I".
        /// </summary>
        internal static string SystemSample(IntPtr hkl)
        {
            var parts = new List<string>();
            foreach (int u in new[] { 0x14, 0x2F, 0x30, 0x33, 0x34, 0x64, 0x0C })
            {
                Legends l;
                parts.Add(TryGet(Windows, u, hkl, out l) ? l.Main + l.Shift : "-");
            }
            return string.Join(" ", parts);
        }

        /// <summary>
        /// A key's legends in the layout `source` ("windows" asks the system's current layout: Windows' hkl, on Linux the
        /// desktop's; else a built-in id), or false when the layout gives the key no character (Esc, F1, Shift, the arrows:
        /// the views keep their own).
        /// A key that types a space has no legend in any source: true with every text "" (Windows'
        /// layout gave the space bar none while a built-in layout had no row for it, and the views printed the package's
        /// label "Space" on it).
        /// </summary>
        public static bool TryGet(string source, int usage, IntPtr hkl, out Legends l)
        {
            l = new Legends();
            l.Main = ""; l.Shift = ""; l.AltGr = "";
            string[] row = null;
            if (source == Windows) row = FromWindows(usage, hkl);
            else
            {
                Dictionary<int, string[]> t;
                if (source != null && _tables.TryGetValue(source, out t) && !t.TryGetValue(usage, out row))
                {
                    if (usage >= 0x04 && usage <= 0x1D) row = LetterRow(((char)('a' + usage - 0x04)).ToString());   // a letter the table does not move
                    else if (usage == SpaceUsage) row = SpaceRow;                                                   // the space bar of every layout
                }
            }
            if (row == null || row[0].Length == 0) return false;
            if (row[0] == Space) return true;   // the key types a space: no legend
            CultureInfo c = CultureFor(source, hkl);
            l.Main = row[0]; l.Shift = row.Length > 1 ? row[1] : ""; l.AltGr = row.Length > 2 ? row[2] : "";
            l.IsLetter = l.Main.Length == 1 && char.IsLetter(l.Main[0]) && (l.Shift.Length == 0 || l.Shift == Capital(l.Main, c));
            if (l.IsLetter) { l.Main = Capital(l.Main, c); l.Shift = ""; }
            else
            {
                // a letter on a key of symbols (French é on 2) is printed in capitals too, as the lettering has them
                l.Main = Capital(l.Main, c);
                l.Shift = Capital(l.Shift, c);
                if (l.Shift == l.Main) l.Shift = "";
            }
            // an AltGr letter too, by the same rule: the tables and Windows' layout give letters
            // there (Turkish Q's i on the ı key, æ on A), and the lettering has capitals alone - a small letter is drawn with
            // its invariant capital, so the Turkish i came out "I", the ı key's own letter, in its AltGr corner. As the main
            // legends: İ, Æ (ß and µ have no capital of their own and stay)
            l.AltGr = Capital(l.AltGr, c);
            return true;
        }

        /// <summary>
        /// A one-letter legend in capitals the way the layout's language writes it (i -&gt; İ in
        /// Turkish) - only where the capital is the letter's own, in its script: the capital lowers back to the letter.
        /// French µ (a letter to .NET) has the Greek capital Mu, which lowers to μ, not to µ: it stays µ. It was drawn as
        /// "Μ", a Latin M to the eye, on the French layout's * key, and in Segoe UI on the reference drawing (whose µ
        /// glyph it never reached). Anything else is returned as it is.
        /// </summary>
        static string Capital(string s, CultureInfo c)
        {
            if (s.Length != 1 || !char.IsLetter(s[0])) return s;
            string up = s.ToUpper(c);
            return up != s && up.ToLower(c) == s ? up : s;
        }

        /// <summary>The space bar's HID usage, and what a layout types on it (a row of its own: no legend is printed).</summary>
        const int SpaceUsage = 0x2C;
        const string Space = " ";
        static readonly string[] SpaceRow = { Space, "", "" };

        /// <summary>Capitals the way the layout's language writes them (i -> İ in Turkish).</summary>
        static CultureInfo CultureFor(string source, IntPtr hkl)
        {
            try
            {
                if (source == Windows && OperatingSystem.IsLinux()) return DesktopCulture();
                if (source == Windows) return CultureInfo.GetCultureInfo((int)((long)hkl & 0xFFFF));
                if (source != null && source.StartsWith("tr-", StringComparison.Ordinal)) return CultureInfo.GetCultureInfo("tr-TR");
                if (source != null) return CultureInfo.GetCultureInfo(source);
            }
            catch { }
            return CultureInfo.InvariantCulture;
        }

        static CultureInfo _desktopCulture;
        static long _desktopCultureAt;

        /// <summary>
        /// The capitals of the desktop's layout: it names no language, and one with a
        /// dotless or a dotted I on a key writes Turkish capitals (Turkish Q and F, Azerbaijani). Looked at again two seconds
        /// later at the soonest - a keyboard's legends ask it for every key. (The first try looked at the I key alone: on a
        /// Turkish Q that one is the dotless one, and the legends came out "I\u0130" and "\u0131I" in WSL.)
        /// </summary>
        [System.Runtime.Versioning.SupportedOSPlatform("linux")]
        static CultureInfo DesktopCulture()
        {
            long now = Environment.TickCount64;
            CultureInfo c = _desktopCulture;
            if (c != null && now - _desktopCultureAt < 2000) return c;
            string name = "";
            for (int usage = 0x04; usage <= 0x38 && name.Length == 0; usage++)
            {
                string[] row = FromLinux(usage);
                if (row != null && (row[0] == "\u0131" || row[0] == "\u0130" || row[1] == "\u0130")) name = "tr-TR";
            }
            _desktopCulture = c = CultureInfo.GetCultureInfo(name);
            _desktopCultureAt = now;
            return c;
        }

        static string[] LetterRow(string lower) { return new[] { lower, "" , "" }; }

        // ------------------------------------------------------------------ Windows' current layout

        // the Unicode function by name: user32 has only MapVirtualKeyExA and
        // MapVirtualKeyExW, and a declaration with no character set binds the A one (harmless for the scan codes and virtual
        // keys asked here, but the one that turns a character through the system's ANSI code page)
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint MapVirtualKeyEx(uint uCode, uint uMapType, IntPtr dwhkl);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int ToUnicodeEx(uint wVirtKey, uint wScanCode, byte[] lpKeyState, [Out] char[] pwszBuff, int cchBuff, uint wFlags, IntPtr dwhkl);
        const uint MAPVK_VK_TO_VSC = 0, MAPVK_VSC_TO_VK_EX = 3;
        const uint KeepKeyboardState = 4;   // ToUnicodeEx: a dead key does not stay pressed for the next real key (Windows 10 1607+)

        /// <summary>
        /// The app's one question to a Windows keyboard layout: the character(s)
        /// a key types in the layout hkl with the modifiers given - Shift; Ctrl and Alt, which together are Windows' AltGr,
        /// down as AltGr holds them (the left Ctrl and the right Alt) -, asked and never typed (KeepKeyboardState: a dead key
        /// typed before stays waiting). null when the key types none or a control character (Esc, Enter, Ctrl+A's); a dead
        /// key gives the accent it waits with (^ ¨ ´). The key legends ask it (Char) and so does the hotkey box
        /// (HotkeyManager.TypedBy, TypedChar), each with its own rule for a space; the hotkey box had a second copy of the
        /// query, and the loop self-test holds the app to this one (LegendSourceTests).
        /// </summary>
        internal static string Typed(uint vk, uint scan, IntPtr hkl, bool shift, bool ctrl, bool alt)
        {
            try
            {
                var state = new byte[256];
                state[vk & 0xFF] = 0x80;                                                       // the key itself, down
                if (shift) { state[0x10] = 0x80; state[0xA0] = 0x80; }                         // VK_SHIFT, VK_LSHIFT
                if (ctrl) { state[0x11] = 0x80; state[0xA2] = 0x80; }                          // VK_CONTROL, VK_LCONTROL
                if (alt) { state[0x12] = 0x80; state[0xA5] = 0x80; }                           // VK_MENU, VK_RMENU
                var buffer = new char[8];
                int n = ToUnicodeEx(vk, scan, state, buffer, buffer.Length, KeepKeyboardState, hkl);
                if (n == 0) return null;
                string typed = n < 0 ? buffer[0].ToString() : new string(buffer, 0, Math.Min(n, buffer.Length));   // n < 0: a dead key
                return typed.Length == 0 || char.IsControl(typed[0]) ? null : typed;
            }
            catch { return null; }
        }

        /// <summary>A virtual key's scan code in the layout hkl, 0 for none - for Typed, where the caller has the virtual key alone (the hotkey box).</summary>
        internal static uint ScanOf(uint vk, IntPtr hkl)
        {
            try { return MapVirtualKeyEx(vk, MAPVK_VK_TO_VSC, hkl); }
            catch { return 0; }
        }

        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, IntPtr pid);
        [DllImport("user32.dll")] static extern IntPtr GetKeyboardLayout(uint idThread);

        /// <summary>
        /// The key a letter A .. Z sits on - its HID usage code, 0 when the layout has none - in the layout the window
        /// in front types in: what the shortcut guide lights for Ctrl+A (ShortcutGuideEffect.KeyOfLetter). Any thread.
        /// </summary>
        public static int KeyOfLetter(char letter)
        {
            if (OperatingSystem.IsLinux())
            {
                for (int usage = 0x04; usage <= 0x38; usage++)
                {
                    string[] row = FromLinux(usage);
                    if (row != null && row[0].Length == 1 && char.ToUpperInvariant(row[0][0]) == letter) return usage;
                }
                return 0;
            }
            uint scan = ScanOf(letter, InFront());   // (a letter's virtual key is the letter)
            return scan != 0 ? Math.Max(0, ScanCodes.UsageOf((int)scan, false)) : 0;
        }

        /// <summary>The layout the window in front types in; on Linux the desktop's (X11.LayoutNow), one for all windows. Any thread.</summary>
        public static IntPtr InFront()
        {
            return OperatingSystem.IsLinux() ? RgbManagerForMsiLaptops.Core.X11.LayoutNow() : GetKeyboardLayout(GetWindowThreadProcessId(GetForegroundWindow(), IntPtr.Zero));
        }

        /// <summary>
        /// The virtual key of a numeric keypad key with Num Lock on - what its legend shows (1..9, 0,
        /// the decimal mark): the scan code alone maps to the Num Lock off key (End, Delete...), which types nothing, and the
        /// package's label "." stood on the decimal key of a layout that types "," there (Turkish, German). 0: not one.
        /// </summary>
        static uint KeypadVk(int usage)
        {
            if (usage >= 0x59 && usage <= 0x61) return (uint)(0x61 + usage - 0x59);   // VK_NUMPAD1 .. VK_NUMPAD9
            if (usage == 0x62) return 0x60;                                           // VK_NUMPAD0
            if (usage == 0x63) return 0x6E;                                           // VK_DECIMAL
            return 0;
        }

        /// <summary>The key's characters in the layout hkl: plain, with Shift and with AltGr (Ctrl + Alt) - asked, never typed.</summary>
        static string[] FromWindows(int usage, IntPtr hkl)
        {
            if (OperatingSystem.IsLinux()) return FromLinux(usage);
            int scan = ScanCodes.ScanOf(usage);
            if (scan < 0 || hkl == IntPtr.Zero) return null;
            try
            {
                uint sc = (uint)(scan & 0xFF) | ((scan & 0x100) != 0 ? 0xE000u : 0u);
                uint vk = KeypadVk(usage);
                if (vk == 0) vk = MapVirtualKeyEx(sc, MAPVK_VSC_TO_VK_EX, hkl);
                if (vk == 0) return null;
                string plain = Char(vk, scan, hkl, false, false);
                if (plain == null) return null;
                if (plain == Space) return SpaceRow;
                string shift = Char(vk, scan, hkl, true, false) ?? "", altGr = Char(vk, scan, hkl, false, true) ?? "";
                return new[] { plain, shift == Space ? "" : shift, altGr == Space ? "" : altGr };
            }
            catch { return null; }
        }

        /// <summary>
        /// The layout the desktop uses (X11.Legends): "Windows' layout" read Windows alone,
        /// and on Linux every key had its package's label. The keys of characters have their PC scan code as their Linux key
        /// code (linux/input-event-codes.h: 1 to 88), the ones with a prefix are no characters' keys.
        /// </summary>
        [System.Runtime.Versioning.SupportedOSPlatform("linux")]
        static string[] FromLinux(int usage)
        {
            int scan = ScanCodes.ScanOf(usage);
            string plain, shift, altGr;
            if (scan <= 0 || scan > 88 || !RgbManagerForMsiLaptops.Core.X11.Legends(scan, out plain, out shift, out altGr) || plain == null) return null;
            if (char.IsWhiteSpace(plain[0])) return SpaceRow;
            return new[] { plain, shift == null || char.IsWhiteSpace(shift[0]) ? "" : shift, altGr == null || char.IsWhiteSpace(altGr[0]) ? "" : altGr };
        }

        /// <summary>
        /// A key's legend character in the layout hkl, plain, with Shift or with AltGr (Ctrl + Alt): the first character Typed
        /// gives (a dead key's accent ^ ¨ ´ too), null for none - Esc, Enter, Tab, Backspace - and Space for a space of any
        /// kind (the space bar has no legend).
        /// </summary>
        static string Char(uint vk, int scan, IntPtr hkl, bool shift, bool altGr)
        {
            string typed = Typed(vk, (uint)(scan & 0xFF), hkl, shift, altGr, altGr);
            if (typed == null) return null;
            if (char.IsWhiteSpace(typed[0])) return Space;
            return typed[0].ToString();
        }

        // ------------------------------------------------------------------ the built-in tables

        /// <summary>
        /// Every table: HID usage -> { main, shift, AltGr } of the keys that differ from plain letters. Usages: 0x04 A ..
        /// 0x1D Z, 0x1E 1 .. 0x27 0, 0x2D - key, 0x2E = key, 0x2F [ key, 0x30 ] key, 0x31 \ key (ANSI, above Enter),
        /// 0x32 the ISO key left of Enter, 0x33 ; key, 0x34 ' key, 0x35 ` key, 0x36 , key, 0x37 . key, 0x38 / key, 0x64 the
        /// ISO key right of left Shift, 0x63 the numeric keypad's decimal key. A letter key missing from a table types its own
        /// letter (LetterRow). The letters' AltGr characters are in the tables - Turkish Q's @ € ₺ on
        /// Q E T, German @ € µ on Q E M, French € on E - and so is the keypad's decimal mark ("," in Turkish and German): a
        /// picture labelled from a table showed neither, where Windows' layout has them (a check compared tr-Q with the
        /// installed Turkish Q layout). So are Turkish F's - @ on F, € on E, ₺ on T and the
        /// rest of its AltGr row by row - and English UK's - the acute vowels á é í ó ú and the # key's backslash -, as
        /// Windows' Turkish F and United Kingdom layouts type them (compared key by key with those layouts' tables). At first only
        /// tr-Q, de-DE and fr-FR were filled in, and a picture labelled in Turkish F or English UK showed none of them. The one
        /// left out is Turkish F's AltGr on the comma key, a soft hyphen, which shows nothing.
        /// </summary>
        static Dictionary<string, Dictionary<int, string[]>> Build()
        {
            var all = new Dictionary<string, Dictionary<int, string[]>>(StringComparer.Ordinal);

            all["en-US"] = Table(
                0x35, "`", "~", "", 0x1E, "1", "!", "", 0x1F, "2", "@", "", 0x20, "3", "#", "", 0x21, "4", "$", "", 0x22, "5", "%", "",
                0x23, "6", "^", "", 0x24, "7", "&", "", 0x25, "8", "*", "", 0x26, "9", "(", "", 0x27, "0", ")", "", 0x2D, "-", "_", "",
                0x2E, "=", "+", "", 0x2F, "[", "{", "", 0x30, "]", "}", "", 0x31, "\\", "|", "", 0x32, "\\", "|", "", 0x33, ";", ":", "",
                0x34, "'", "\"", "", 0x36, ",", "<", "", 0x37, ".", ">", "", 0x38, "/", "?", "", 0x64, "\\", "|", "",
                0x63, ".", "", "");

            all["en-GB"] = Table(
                0x35, "`", "¬", "¦", 0x1E, "1", "!", "", 0x1F, "2", "\"", "", 0x20, "3", "£", "", 0x21, "4", "$", "€", 0x22, "5", "%", "",
                0x23, "6", "^", "", 0x24, "7", "&", "", 0x25, "8", "*", "", 0x26, "9", "(", "", 0x27, "0", ")", "", 0x2D, "-", "_", "",
                0x2E, "=", "+", "", 0x2F, "[", "{", "", 0x30, "]", "}", "", 0x31, "#", "~", "\\", 0x32, "#", "~", "\\", 0x33, ";", ":", "",
                0x34, "'", "@", "", 0x36, ",", "<", "", 0x37, ".", ">", "", 0x38, "/", "?", "", 0x64, "\\", "|", "",
                // the vowels' AltGr acutes, as Windows' United Kingdom layout types them
                0x04, "a", "A", "á", 0x08, "e", "E", "é", 0x0C, "i", "I", "í", 0x12, "o", "O", "ó", 0x18, "u", "U", "ú",
                0x63, ".", "", "");

            all["tr-Q"] = Table(
                0x35, "\"", "é", "<", 0x1E, "1", "!", ">", 0x1F, "2", "'", "£", 0x20, "3", "^", "#", 0x21, "4", "+", "$", 0x22, "5", "%", "½",
                0x23, "6", "&", "", 0x24, "7", "/", "{", 0x25, "8", "(", "[", 0x26, "9", ")", "]", 0x27, "0", "=", "}", 0x2D, "*", "?", "\\",
                0x2E, "-", "_", "|", 0x2F, "ğ", "Ğ", "¨", 0x30, "ü", "Ü", "~", 0x31, ",", ";", "`", 0x32, ",", ";", "`", 0x33, "ş", "Ş", "´",
                0x34, "i", "İ", "", 0x36, "ö", "Ö", "", 0x37, "ç", "Ç", "", 0x38, ".", ":", "", 0x64, "<", ">", "|",
                0x0C, "ı", "I", "i",
                // the letters' AltGr characters, and the keypad's decimal comma
                0x14, "q", "Q", "@", 0x08, "e", "E", "€", 0x17, "t", "T", "₺", 0x04, "a", "A", "æ", 0x16, "s", "S", "ß",
                0x63, ",", "", "");

            all["tr-F"] = Table(
                0x35, "+", "*", "¬", 0x1E, "1", "!", "¹", 0x1F, "2", "\"", "²", 0x20, "3", "^", "#", 0x21, "4", "$", "¼", 0x22, "5", "%", "½",
                0x23, "6", "&", "¾", 0x24, "7", "'", "{", 0x25, "8", "(", "[", 0x26, "9", ")", "]", 0x27, "0", "=", "}", 0x2D, "/", "?", "\\",
                0x2E, "-", "_", "|",
                // row Q: F G Ğ I O D R N H P Q W - the three rows of letters with their AltGr characters
                0x14, "f", "F", "@", 0x1A, "g", "G", "", 0x08, "ğ", "Ğ", "", 0x15, "ı", "I", "¶", 0x17, "o", "O", "", 0x1C, "d", "D", "¥",
                0x18, "r", "R", "", 0x0C, "n", "N", "", 0x12, "h", "H", "ø", 0x13, "p", "P", "£", 0x2F, "q", "Q", "¨", 0x30, "w", "W", "~",
                // row A: U İ E A Ü T K M L Y Ş X
                0x04, "u", "U", "æ", 0x16, "i", "İ", "ß", 0x07, "e", "E", "€", 0x09, "a", "A", "", 0x0A, "ü", "Ü", "", 0x0B, "t", "T", "₺",
                0x0D, "k", "K", "", 0x0E, "m", "M", "", 0x0F, "l", "L", "", 0x33, "y", "Y", "´", 0x34, "ş", "Ş", "", 0x31, "x", "X", "`",
                0x32, "x", "X", "`",
                // row Z: < J Ö V C Ç Z S B . , (the comma key's AltGr, a soft hyphen, shows nothing: none)
                0x64, "<", ">", "|", 0x1D, "j", "J", "«", 0x1B, "ö", "Ö", "»", 0x06, "v", "V", "¢", 0x19, "c", "C", "", 0x05, "ç", "Ç", "",
                0x11, "z", "Z", "", 0x10, "s", "S", "µ", 0x36, "b", "B", "×", 0x37, ".", ":", "÷", 0x38, ",", ";", "",
                0x63, ",", "", "");   // the keypad's decimal comma

            all["de-DE"] = Table(
                0x35, "^", "°", "", 0x1E, "1", "!", "", 0x1F, "2", "\"", "²", 0x20, "3", "§", "³", 0x21, "4", "$", "", 0x22, "5", "%", "",
                0x23, "6", "&", "", 0x24, "7", "/", "{", 0x25, "8", "(", "[", 0x26, "9", ")", "]", 0x27, "0", "=", "}", 0x2D, "ß", "?", "\\",
                0x2E, "´", "`", "", 0x2F, "ü", "Ü", "", 0x30, "+", "*", "~", 0x31, "#", "'", "", 0x32, "#", "'", "", 0x33, "ö", "Ö", "",
                0x34, "ä", "Ä", "", 0x36, ",", ";", "", 0x37, ".", ":", "", 0x38, "-", "_", "", 0x64, "<", ">", "|",
                0x1C, "z", "Z", "", 0x1D, "y", "Y", "",
                0x14, "q", "Q", "@", 0x08, "e", "E", "€", 0x10, "m", "M", "µ", 0x63, ",", "", "");   // AltGr on Q E M, the decimal comma

            all["fr-FR"] = Table(
                0x35, "²", "", "", 0x1E, "&", "1", "", 0x1F, "é", "2", "~", 0x20, "\"", "3", "#", 0x21, "'", "4", "{", 0x22, "(", "5", "[",
                0x23, "-", "6", "|", 0x24, "è", "7", "`", 0x25, "_", "8", "\\", 0x26, "ç", "9", "^", 0x27, "à", "0", "@", 0x2D, ")", "°", "]",
                0x2E, "=", "+", "}", 0x2F, "^", "¨", "", 0x30, "$", "£", "¤", 0x31, "*", "µ", "", 0x32, "*", "µ", "", 0x33, "m", "M", "",
                0x34, "ù", "%", "", 0x36, ";", ".", "", 0x37, ":", "/", "", 0x38, "!", "§", "", 0x64, "<", ">", "",
                0x14, "a", "A", "", 0x1A, "z", "Z", "", 0x04, "q", "Q", "", 0x1D, "w", "W", "", 0x10, ",", "?", "",
                0x08, "e", "E", "€", 0x63, ".", "", "");   // AltGr € on E, the keypad's decimal point
            return all;
        }

        static Dictionary<int, string[]> Table(params object[] v)
        {
            var t = new Dictionary<int, string[]>();
            // four values a key: usage, main, shift, AltGr
            for (int i = 0; i + 3 < v.Length; i += 4) t[(int)v[i]] = new[] { (string)v[i + 1], (string)v[i + 2], (string)v[i + 3] };
            return t;
        }
    }
}
