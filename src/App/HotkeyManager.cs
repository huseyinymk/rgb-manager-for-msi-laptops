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
using System.Runtime.InteropServices;
using RgbManagerForMsiLaptops.Ui;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// Global hotkeys (RegisterHotKey on the watch's window: WindowsWatch): next / previous profile, lights on-off, brightness up /
    /// down, automation on-off. A hotkey is stored as text ("Ctrl+Alt+F9"); Parse / Format convert, DisplayText writes
    /// it for the eye. Registration failures are reported per action: the combination is taken by another program
    /// (Failed), or by another action of this app (Duplicates). While a hotkey box records,
    /// the registrations are let go (Suspend / Resume). A registered one that types is named in
    /// the note with the box's reason (Note, TypesWhy). The window's thread, but for the note.
    /// </summary>
    public sealed class HotkeyManager : IDisposable
    {
        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint vk);
        [DllImport("user32.dll", SetLastError = true)] static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        // what a key types is asked of the layout in one place, KeyLayouts.Typed (the loop
        // self-test holds the app to it: LegendSourceTests); the layouts of this session are listed here (Layouts)
        [DllImport("user32.dll")] static extern int GetKeyboardLayoutList(int count, [Out] IntPtr[] layouts);

        const uint MOD_ALT = 1, MOD_CONTROL = 2, MOD_SHIFT = 4, MOD_NOREPEAT = 0x4000;   // (no MOD_WIN: Win combinations are refused, Parse)
        public const int WM_HOTKEY = 0x0312;

        public enum Action { NextProfile = 1, PrevProfile = 2, ToggleLights = 3, BrightnessUp = 4, BrightnessDown = 5, ToggleAutomation = 6 }

        readonly IntPtr _hwnd;
        readonly Dictionary<int, Action> _registered = new Dictionary<int, Action>();
        readonly Dictionary<Action, Keys> _failed = new Dictionary<Action, Keys>();       // refused: another program holds the combination
        readonly Dictionary<Action, Keys> _duplicates = new Dictionary<Action, Keys>();   // not registered: an action before it in the settings' order has the same one
        readonly Dictionary<Action, Keys> _accepted = new Dictionary<Action, Keys>();   // what Windows took at the last Apply, by action - kept while suspended, as Failed is: Note
        bool _suspended;   // Suspend: nothing is held with Windows until Resume

        public HotkeyManager(IntPtr hwnd) { _hwnd = hwnd; }

        /// <summary>
        /// Registers the combinations of the settings (unregistering the previous ones first), in the order of the
        /// Settings' boxes. A combination an earlier action has already is not registered again: it
        /// is a duplicate. While suspended (a hotkey box records) the registrations are tried
        /// for the note alone - a combination another program holds fails here as well - and let go again at once.
        /// </summary>
        public void Apply(RgbManagerForMsiLaptops.Engine.AppSettings s)
        {
            Clear();
            var given = new HashSet<Keys>();
            Register(Action.NextProfile, s.HotkeyNextProfile, given);
            Register(Action.PrevProfile, s.HotkeyPrevProfile, given);
            Register(Action.ToggleLights, s.HotkeyToggleLights, given);
            Register(Action.BrightnessUp, s.HotkeyBrightnessUp, given);
            Register(Action.BrightnessDown, s.HotkeyBrightnessDown, given);
            Register(Action.ToggleAutomation, s.HotkeyToggleAutomation, given);
            if (_suspended) Release();
        }

        /// <summary>
        /// Lets every registered hotkey go until Resume: a hotkey box of the Settings page has the
        /// focus and records, and Windows hands a registered combination to the window as WM_HOTKEY, never to the box that
        /// has the focus - the box stayed empty and the action ran, so a combination could not be moved to another action
        /// nor entered again, and the note "Already given to a hotkey above" could not be reached from the page. What the
        /// last Apply found refused (Failed, Duplicates) stays for the note; a WM_HOTKEY still on its way finds no action
        /// (ActionOf).
        /// </summary>
        public void Suspend()
        {
            _suspended = true;
            Release();
        }

        /// <summary>Registers the settings' hotkeys again after Suspend (Apply); nothing when not suspended.</summary>
        public void Resume(RgbManagerForMsiLaptops.Engine.AppSettings s)
        {
            if (!_suspended) return;
            _suspended = false;
            Apply(s);
        }

        /// <summary>Registers one action's combination; given: the combinations the actions before it have.</summary>
        void Register(Action action, string text, HashSet<Keys> given)
        {
            Keys keys = Parse(text);
            if (keys == Keys.None) return;
            if (!given.Add(keys)) { _duplicates[action] = keys; return; }
            uint mods = 0;
            if ((keys & Keys.Control) != 0) mods |= MOD_CONTROL;
            if ((keys & Keys.Alt) != 0) mods |= MOD_ALT;
            if ((keys & Keys.Shift) != 0) mods |= MOD_SHIFT;
            Keys vk = keys & Keys.KeyCode;
            bool ok = false;
            try { ok = RegisterHotKey(_hwnd, (int)action, mods | MOD_NOREPEAT, (uint)vk); } catch { }
            if (ok) { _registered[(int)action] = action; _accepted[action] = keys; }
            else _failed[action] = keys;
        }

        void Clear()
        {
            Release();
            _failed.Clear();
            _duplicates.Clear();
            _accepted.Clear();
        }

        /// <summary>Unregisters what is registered with Windows; what was refused (Failed, Duplicates) stays (Suspend).</summary>
        void Release()
        {
            foreach (int id in _registered.Keys) { try { UnregisterHotKey(_hwnd, id); } catch { } }
            _registered.Clear();
        }

        /// <summary>For the log, a line each: what was not registered and why; "" for nothing. A combination a hotkey before it has already is the app's own, not another program's.</summary>
        public string Refusals()
        {
            var lines = new List<string>();
            foreach (KeyValuePair<Action, Keys> kv in _failed) lines.Add("Hotkey " + Format(kv.Value) + " (" + kv.Key + ") is in use by another program");
            foreach (KeyValuePair<Action, Keys> kv in _duplicates) lines.Add("Hotkey " + Format(kv.Value) + " (" + kv.Key + ") is given to another hotkey of this app before it - not registered");
            return string.Join("\n", lines);
        }

        /// <summary>
        /// The note under the Settings' hotkey boxes: the combinations that were not registered,
        /// and why - another program holds them, or a box above has the same one - in the boxes' order; "" for none. It
        /// was written for the box just changed alone: the hotkeys refused at the start went into the log only.
        /// And a registered one that types - Shift with a key that types, Ctrl+Alt with a key a
        /// keyboard layout of this session gives an AltGr character -, in the words the box refuses such a press with
        /// (TypesWhy): the box once took them, and a text written by hand may have one. It stays registered - the user
        /// chose it -, but the box showed it with nothing said, while the same press in the box was refused.
        /// </summary>
        public string Note()
        {
            var lines = new List<string>();
            if (_failed.Count > 0) lines.Add(L.T("In use by another program (not registered):") + " " + Listed(_failed));
            if (_duplicates.Count > 0) lines.Add(L.T("Already given to a hotkey above (not registered):") + " " + Listed(_duplicates));
            if (_accepted.Count > 0)
            {
                IntPtr[] layouts = Layouts();
                var actions = new List<Action>(_accepted.Keys);
                actions.Sort();
                foreach (Action a in actions)
                {
                    string why = TypesWhy(_accepted[a], layouts);
                    if (why != null) lines.Add(why);
                }
            }
            return string.Join("\r\n", lines.ToArray());
        }

        /// <summary>The combinations of a failure list as the eye reads them (DisplayText), in the actions' order, comma-separated.</summary>
        static string Listed(Dictionary<Action, Keys> byAction)
        {
            var actions = new List<Action>(byAction.Keys);
            actions.Sort();
            var texts = new List<string>();
            foreach (Action a in actions) texts.Add(DisplayText(byAction[a]));
            return string.Join(", ", texts.ToArray());
        }

        /// <summary>The action of a WM_HOTKEY id, or null.</summary>
        public Action? ActionOf(int id)
        {
            Action a;
            return _registered.TryGetValue(id, out a) ? (Action?)a : null;
        }

        // ---- text form ----

        /// <summary>"Ctrl+Alt+F9" → Keys (with modifier flags); Keys.None for empty / unparsable text.</summary>
        public static Keys Parse(string text)
        {
            if (string.IsNullOrEmpty(text)) return Keys.None;
            Keys result = Keys.None;
            foreach (string raw in text.Split('+'))
            {
                string p = raw.Trim();
                if (p.Length == 0) continue;
                string lower = p.ToLowerInvariant();
                if (lower == "ctrl" || lower == "control") { result |= Keys.Control; continue; }
                if (lower == "alt") { result |= Keys.Alt; continue; }
                if (lower == "shift") { result |= Keys.Shift; continue; }
                // Win combinations are reserved by Windows: such a text is no hotkey at all. The Win
                // part was dropped and the rest kept - a hand-edited "Win+F2" registered a bare F2 system-wide
                if (lower == "win") return Keys.None;
                Keys k;
                // a digit must not reach Enum.Parse: it accepts numeric strings as enum VALUES ("1" = Keys.LButton).
                // The keys of digits are the ASCII digits 0-9 alone: char.IsDigit took another
                // script's digit as well, and a hand-edited "Ctrl+" with the Arabic-Indic three made a key code past the
                // keyboard's (0x663) that Windows was asked to register - the note then said another program used it. Such a
                // digit is no key at all (the line below)
                if (p.Length == 1 && p[0] >= '0' && p[0] <= '9') k = (Keys)('0' + (p[0] - '0'));
                else if (char.IsDigit(p[0]) || p[0] == '-') return Keys.None;
                else if (p.IndexOf(',') >= 0) return Keys.None;   // Enum.Parse would OR a list of names ("A,B")
                else
                {
                    try { k = (Keys)Enum.Parse(typeof(Keys), p, true); }
                    catch { return Keys.None; }
                }
                // a modifier's own key, a mouse button or one of the enum's masks is no key of a
                // hotkey - Enum.Parse knows their names: a hand-edited "Ctrl+LWin" was taken and never registered, without
                // a word; "Ctrl+KeyCode" asked Windows for a key 0xFFFF and was called taken by another program
                if (!IsHotkeyKey(k)) return Keys.None;
                // one key per combination: a second one was OR-ed into the first - key codes
                // are numbers, not flags, so a hand-edited "Ctrl+A+B" registered Ctrl+C (0x41 | 0x42 = 0x43)
                if ((result & Keys.KeyCode) != Keys.None) return Keys.None;
                result |= k;
            }
            if ((result & Keys.KeyCode) == Keys.None) return Keys.None;
            return result;
        }

        /// <summary>
        /// true for a value Enum.Parse gave that is one key a hotkey can have: a key code alone (no
        /// modifier flag, none of the masks KeyCode and Modifiers), and not a mouse button nor a modifier's own key (Ctrl,
        /// Shift, Alt - "Menu" -, Win, their left and right ones) - the modifiers are the flags before the key.
        /// </summary>
        static bool IsHotkeyKey(Keys k)
        {
            if (k == Keys.None || (k & ~Keys.KeyCode) != Keys.None || k == Keys.KeyCode) return false;
            switch (k)
            {
                case Keys.LButton: case Keys.RButton: case Keys.MButton: case Keys.XButton1: case Keys.XButton2:
                case Keys.ShiftKey: case Keys.ControlKey: case Keys.Menu: case Keys.LWin: case Keys.RWin:
                case Keys.LShiftKey: case Keys.RShiftKey: case Keys.LControlKey: case Keys.RControlKey: case Keys.LMenu: case Keys.RMenu:
                    return false;
            }
            return true;
        }

        /// <summary>
        /// Keys → "Ctrl+Alt+F9" ("" for none): the text the settings keep and Parse reads back - the key's name in the
        /// Keys enum ("Next", "Oemcomma"). What the eye reads is DisplayText's.
        /// </summary>
        public static string Format(Keys keys)
        {
            Keys code = keys & Keys.KeyCode;
            if (code == Keys.None || code == Keys.ControlKey || code == Keys.ShiftKey || code == Keys.Menu) return "";
            var parts = new List<string>();
            if ((keys & Keys.Control) != 0) parts.Add("Ctrl");
            if ((keys & Keys.Alt) != 0) parts.Add("Alt");
            if ((keys & Keys.Shift) != 0) parts.Add("Shift");
            string name = code.ToString();
            if (code >= Keys.D0 && code <= Keys.D9) name = ((char)('0' + (code - Keys.D0))).ToString();
            parts.Add(name);
            return string.Join("+", parts.ToArray());
        }

        /// <summary>
        /// Keys → the combination as the keyboard names it ("Ctrl+Alt+Page Down", "Ctrl+Enter",
        /// "Ctrl+Ş"; "" for none) - the hotkey boxes and the Settings note show it. Format's names are the Keys enum's,
        /// which the settings keep: Page Down was "Next", Enter "Return", Caps Lock "Capital", and the keys of signs
        /// "Oem1" or "Oemcomma" - on a Turkish keyboard nobody could tell which key that was.
        /// </summary>
        public static string DisplayText(Keys keys)
        {
            Keys code = keys & Keys.KeyCode;
            if (code == Keys.None || code == Keys.ControlKey || code == Keys.ShiftKey || code == Keys.Menu) return "";
            var parts = new List<string>();
            if ((keys & Keys.Control) != 0) parts.Add("Ctrl");
            if ((keys & Keys.Alt) != 0) parts.Add("Alt");
            if ((keys & Keys.Shift) != 0) parts.Add("Shift");
            parts.Add(KeyName(code));
            return string.Join("+", parts.ToArray());
        }

        /// <summary>
        /// The names of the keys whose Keys name is not what their key cap says (the names Windows
        /// itself writes for them in English); the keys of signs are their character (KeyName), the rest their Keys name in
        /// words. Key cap names are not translated, as "Ctrl", "Alt" and "Shift" are not.
        /// </summary>
        static readonly Dictionary<Keys, string> KeyNames = new Dictionary<Keys, string>
        {
            { Keys.Back, "Backspace" }, { Keys.Return, "Enter" }, { Keys.Capital, "Caps Lock" }, { Keys.Escape, "Esc" },
            { Keys.PageUp, "Page Up" }, { Keys.Next, "Page Down" }, { Keys.Snapshot, "Print Screen" }, { Keys.Scroll, "Scroll Lock" },
            { Keys.NumLock, "Num Lock" }, { Keys.Multiply, "Num *" }, { Keys.Add, "Num +" }, { Keys.Subtract, "Num -" },
            { Keys.Decimal, "Num ." }, { Keys.Divide, "Num /" }, { Keys.Apps, "Menu" }, { Keys.Cancel, "Break" }
        };

        /// <summary>
        /// One key's name for the eye: a digit as itself, a key of the number pad as "Num 5", a key
        /// of KeyNames by that name, a key of signs (the Keys "Oem" keys) by the character this keyboard layout gives it
        /// (TypedChar), and any other by its Keys name in words ("BrowserBack": "Browser Back").
        /// </summary>
        static string KeyName(Keys code)
        {
            if (code >= Keys.D0 && code <= Keys.D9) return ((char)('0' + (code - Keys.D0))).ToString();
            if (code >= Keys.NumPad0 && code <= Keys.NumPad9) return "Num " + (char)('0' + (code - Keys.NumPad0));
            string name;
            if (KeyNames.TryGetValue(code, out name)) return name;
            string typed = TypedChar(code, KeyLabels.CurrentLayout());
            if (typed != null) return typed;
            return Words(code.ToString());
        }

        /// <summary>
        /// A key of signs (VK_OEM_1 .. VK_OEM_8, VK_OEM_PLUS .. VK_OEM_PERIOD, VK_OEM_102) as the
        /// character a keyboard layout (KeyName: this thread's) puts on it with no modifier ("ş", ",", "-"), as a capital by
        /// that layout's language - the "i" key of the Turkish layout is "İ"; null for any other key and when the layout
        /// gives none. A dead key (an accent) gives its character too. Asked through
        /// KeyLayouts.Typed (Unicode): MapVirtualKey's declaration named no character set, so it was bound to MapVirtualKeyA
        /// (user32 has only the A and W functions), whose character may come through the system's ANSI code page - on a
        /// Turkish Windows the ş and ğ keys could be named "Þ" and "Ð", and the note then said "Shift+Þ types "Ş"".
        /// Static, the layout given: the loop self-test asks it of the Turkish Q layout.
        /// </summary>
        static string TypedChar(Keys code, IntPtr layout)
        {
            if (!IsSignKey(code) || layout == IntPtr.Zero) return null;
            uint vk = (uint)code;
            string typed = KeyLayouts.Typed(vk, KeyLayouts.ScanOf(vk, layout), layout, false, false, false);
            if (typed == null || char.IsWhiteSpace(typed[0])) return null;
            System.Globalization.CultureInfo culture;
            try { culture = new System.Globalization.CultureInfo((int)((long)layout & 0xFFFF)); }
            catch { culture = System.Globalization.CultureInfo.InvariantCulture; }
            return char.ToUpper(typed[0], culture).ToString();
        }

        /// <summary>
        /// A key of signs: VK_OEM_1 .. VK_OEM_8, VK_OEM_PLUS .. VK_OEM_PERIOD, VK_OEM_102 - TypedChar names it by its character,
        /// and with Shift alone it types one (IsTypingKey).
        /// </summary>
        static bool IsSignKey(Keys code)
        {
            int vk = (int)code;
            return (vk >= 0xBA && vk <= 0xC0) || (vk >= 0xDB && vk <= 0xDF) || vk == 0xE2;
        }

        /// <summary>
        /// A key that types with Shift alone: a letter, a digit, a key of signs, the space bar -
        /// Shift with it is how a capital, a sign or a space is typed, so no such combination is a hotkey (TypesWhy,
        /// its one user, so private).
        /// </summary>
        static bool IsTypingKey(Keys code)
        {
            return (code >= Keys.A && code <= Keys.Z) || (code >= Keys.D0 && code <= Keys.D9) || code == Keys.Space || IsSignKey(code);
        }

        /// <summary>
        /// The character a combination types with a keyboard layout, or null when it types none
        /// (a control character - Ctrl+A gives one - is none): "@" for Ctrl+Alt+Q on the Turkish Q layout, where Windows
        /// takes Ctrl+Alt for AltGr, "/" for Shift+7 there; a dead key gives the accent it waits with.
        /// Asked of the layout through the app's one query, KeyLayouts.Typed, with the combination's modifiers down:
        /// this class had a second copy of it (its own ToUnicodeEx and MapVirtualKeyEx), and
        /// the two could differ. TypesWhy is its one user.
        /// </summary>
        static string TypedBy(Keys combination, IntPtr layout)
        {
            uint vk = (uint)(combination & Keys.KeyCode);
            return KeyLayouts.Typed(vk, KeyLayouts.ScanOf(vk, layout), layout, (combination & Keys.Shift) != 0, (combination & Keys.Control) != 0, (combination & Keys.Alt) != 0);
        }

        /// <summary>
        /// Why a combination cannot be a hotkey because it types, or null when it types nothing:
        /// Shift alone with a key that types (IsTypingKey: a letter, a digit, a sign, the space bar) - a hotkey Shift+A took
        /// the capital A from every program -, and Ctrl+Alt with a key that one of the keyboard layouts (layouts: the one in
        /// use first, Layouts) gives a character with those keys down - Windows takes Ctrl+Alt for AltGr, so on the Turkish Q
        /// layout the natural Ctrl+Alt+Q is AltGr+Q, "@", and Ctrl+Alt+7 "{": neither could be typed anywhere any more, and
        /// nothing said why. One text for both places that say it: the box refuses such a press
        /// with it (HotkeyBox.Recorded), and the note names a registered one with it (Note).
        /// </summary>
        internal static string TypesWhy(Keys combination, IntPtr[] layouts)
        {
            Keys code = combination & Keys.KeyCode, mods = combination & Keys.Modifiers;
            if (layouts == null) layouts = new IntPtr[0];
            if (mods == Keys.Shift && IsTypingKey(code))
            {
                // the character itself where the layout in use tells it (the space bar's is said in words)
                string shifted = code == Keys.Space || layouts.Length == 0 ? null : TypedBy(combination, layouts[0]);
                return shifted != null ? L.F("{0} types \"{1}\" in every program, so it cannot be a hotkey: add Ctrl or Alt to it.", DisplayText(combination), shifted)
                                       : L.F("{0} types a character in every program, so it cannot be a hotkey: add Ctrl or Alt to it.", DisplayText(combination));
            }
            if ((mods & (Keys.Control | Keys.Alt)) == (Keys.Control | Keys.Alt))
                foreach (IntPtr layout in layouts)
                {
                    string typed = TypedBy(combination, layout);
                    if (typed == null) continue;
                    return L.F("{0} types \"{1}\" with a keyboard layout of this computer (Windows takes Ctrl+Alt for AltGr), so as a hotkey it would take that character from every program: choose another combination.", DisplayText(combination), typed);
                }
            return null;
        }

        /// <summary>
        /// The keyboard layouts of this session: the one the user types with now first (this
        /// thread's: KeyLabels.CurrentLayout), then the others Windows lists (Win+Space switches between them) - a hotkey
        /// takes its combination from every program whichever of them is on. Empty when Windows tells none.
        /// </summary>
        internal static IntPtr[] Layouts()
        {
            var list = new List<IntPtr>();
            try
            {
                IntPtr current = KeyLabels.CurrentLayout();
                if (current != IntPtr.Zero) list.Add(current);
                int n = GetKeyboardLayoutList(0, null);
                if (n > 0)
                {
                    var all = new IntPtr[n];
                    n = GetKeyboardLayoutList(all.Length, all);
                    for (int i = 0; i < n && i < all.Length; i++) if (!list.Contains(all[i])) list.Add(all[i]);
                }
            }
            catch { }
            return list.ToArray();
        }

        /// <summary>
        /// The question a hotkey box asks before it takes a combination that every program (or
        /// most) uses for a command of its own - what it does there, and that a hotkey would take it from them -, or null for
        /// any other. A hotkey takes its combination from the whole session: as one, Ctrl+C copied nowhere any more, and a
        /// combination pressed by mistake was recorded at once. One wording a shortcut, so each language says it whole.
        /// And every program's ways to select text and move through it, each in words of its own:
        /// Shift with an arrow, Home, End, Page Up or Page Down selects; Ctrl with an arrow moves by a word or a paragraph,
        /// with Home or End to the start or the end of the document, and Ctrl+Shift with them selects so; Alt with a digit of
        /// the number pad types a character by its code. The box took them without a question - Shift with a key that types
        /// nothing passed the rule -, and as hotkeys they took that from every program, as Ctrl+C took copying.
        /// </summary>
        internal static string StandardUse(Keys combination)
        {
            Keys code = combination & Keys.KeyCode;
            if ((combination & Keys.Modifiers) == Keys.Alt && code >= Keys.NumPad0 && code <= Keys.NumPad9)
                return L.T("This combination is part of typing a character by its code in every program (Alt with the digits of the number pad): as a hotkey of this app those codes could no longer be typed. Use it anyway?");
            switch (combination)
            {
                case Keys.Shift | Keys.Left: case Keys.Shift | Keys.Right: case Keys.Shift | Keys.Up: case Keys.Shift | Keys.Down:
                case Keys.Shift | Keys.Home: case Keys.Shift | Keys.End: case Keys.Shift | Keys.PageUp: case Keys.Shift | Keys.PageDown:
                    return L.T("This combination selects text in every program: as a hotkey of this app it would no longer select anywhere. Use it anyway?");
                case Keys.Control | Keys.Shift | Keys.Left: case Keys.Control | Keys.Shift | Keys.Right:
                    return L.T("This combination selects text a word at a time in every program: as a hotkey of this app it would no longer select so anywhere. Use it anyway?");
                case Keys.Control | Keys.Shift | Keys.Up: case Keys.Control | Keys.Shift | Keys.Down:
                    return L.T("This combination selects text a paragraph at a time in most programs: as a hotkey of this app it would no longer select so anywhere. Use it anyway?");
                case Keys.Control | Keys.Shift | Keys.Home: case Keys.Control | Keys.Shift | Keys.End:
                    return L.T("This combination selects text to the start or the end of the document in every program: as a hotkey of this app it would no longer select so anywhere. Use it anyway?");
                case Keys.Control | Keys.Left: case Keys.Control | Keys.Right:
                    return L.T("This combination moves the cursor a word at a time in every program: as a hotkey of this app it would no longer move it so anywhere. Use it anyway?");
                case Keys.Control | Keys.Up: case Keys.Control | Keys.Down:
                    return L.T("This combination moves the cursor a paragraph at a time, or scrolls, in most programs: as a hotkey of this app it would no longer do so anywhere. Use it anyway?");
                case Keys.Control | Keys.Home: case Keys.Control | Keys.End:
                    return L.T("This combination goes to the start or the end of the document in every program: as a hotkey of this app it would no longer go there anywhere. Use it anyway?");
                case Keys.Control | Keys.C:
                case Keys.Control | Keys.Insert:
                    return L.T("This combination is Copy in every program: as a hotkey of this app it would no longer copy anywhere. Use it anyway?");
                case Keys.Control | Keys.V:
                case Keys.Shift | Keys.Insert:
                    return L.T("This combination is Paste in every program: as a hotkey of this app it would no longer paste anywhere. Use it anyway?");
                case Keys.Control | Keys.X: return L.T("This combination is Cut in every program: as a hotkey of this app it would no longer cut anywhere. Use it anyway?");
                case Keys.Control | Keys.Z: return L.T("This combination is Undo in every program: as a hotkey of this app it would no longer undo anywhere. Use it anyway?");
                case Keys.Control | Keys.Y: return L.T("This combination is Redo in most programs: as a hotkey of this app it would no longer redo anywhere. Use it anyway?");
                case Keys.Control | Keys.A: return L.T("This combination is Select all in every program: as a hotkey of this app it would no longer select everything anywhere. Use it anyway?");
                case Keys.Control | Keys.S: return L.T("This combination is Save in every program: as a hotkey of this app it would no longer save anywhere. Use it anyway?");
                case Keys.Control | Keys.F: return L.T("This combination is Find in every program: as a hotkey of this app it would no longer open the search anywhere. Use it anyway?");
                case Keys.Control | Keys.P: return L.T("This combination is Print in every program: as a hotkey of this app it would no longer print anywhere. Use it anyway?");
                case Keys.Control | Keys.N: return L.T("This combination is New (a new window or document) in every program: as a hotkey of this app it would no longer open one anywhere. Use it anyway?");
                case Keys.Control | Keys.O: return L.T("This combination is Open in every program: as a hotkey of this app it would no longer open a file anywhere. Use it anyway?");
                case Keys.Control | Keys.T: return L.T("This combination opens a new tab in the browsers: as a hotkey of this app it would no longer open one. Use it anyway?");
                case Keys.Control | Keys.W:
                case Keys.Control | Keys.F4:
                    return L.T("This combination closes the tab or the document in most programs: as a hotkey of this app it would no longer close them. Use it anyway?");
                case Keys.Alt | Keys.F4: return L.T("This combination closes the window in every program: as a hotkey of this app it would no longer close any window. Use it anyway?");
                case Keys.Alt | Keys.Space: return L.T("This combination opens the window menu in every program: as a hotkey of this app it would no longer open it. Use it anyway?");
                case Keys.F1: return L.T("This key is Help in every program: as a hotkey of this app it would no longer open the help anywhere. Use it anyway?");
                case Keys.F5: return L.T("This key refreshes the page in the browsers and the folder in File Explorer: as a hotkey of this app it would no longer refresh them. Use it anyway?");
            }
            return null;
        }

        /// <summary>A Keys name in words: a space before each capital that follows a small letter ("VolumeUp": "Volume Up").</summary>
        static string Words(string name)
        {
            var sb = new System.Text.StringBuilder(name.Length + 4);
            for (int i = 0; i < name.Length; i++)
            {
                if (i > 0 && char.IsUpper(name[i]) && char.IsLower(name[i - 1])) sb.Append(' ');
                sb.Append(name[i]);
            }
            return sb.ToString();
        }

        public void Dispose() { Clear(); }
    }

    /// <summary>
    /// A box that records a key combination: click it, press the keys (with Ctrl / Alt / Shift), done. Backspace
    /// or Delete clears it. Shows the combination as the keyboard names it (HotkeyManager.DisplayText); Text2 is the
    /// settings' text of it (Format). A combination that types is refused, and why is
    /// Refusal - so are a key alone that is no F-key and a press with a Win key down -; a shortcut
    /// of every program is asked about first. UI thread only.
    /// </summary>
    public class HotkeyBox : DarkControl
    {
        Keys _keys = Keys.None;
        string _refusal = "";   // Refusal
        bool _asking;           // the question about a shortcut of every program is open (Record)

        public event EventHandler HotkeyChanged;

        /// <summary>Raised when Refusal changes: the Settings page writes it under the boxes.</summary>
        public event EventHandler RefusalChanged;

        public HotkeyBox() : base(true)
        {
            Cursor = CursorShape.Hand;
            Size = Theme.SZ(160, 28);
        }

        Keys Hotkey
        {
            get { return _keys; }
            set { if (_keys == value) return; _keys = value; Invalidate(); if (HotkeyChanged != null) HotkeyChanged(this, EventArgs.Empty); }
        }

        public string Text2 { get { return HotkeyManager.Format(_keys); } }

        public void SetSilent(string text) { _keys = HotkeyManager.Parse(text); Invalidate(); }

        /// <summary>
        /// Why the box's last key press recorded nothing - a combination that types a character
        /// (Recorded says which), a key alone that is no F-key, a press with a Win key down -; "" once
        /// a press records one or clears the box, and once the box has lost the focus. A refused press left the box as it was
        /// and said nothing.
        /// </summary>
        public string Refusal { get { return _refusal; } }

        void SetRefusal(string text)
        {
            if (text == null) text = "";
            if (text == _refusal) return;
            _refusal = text;
            if (RefusalChanged != null) RefusalChanged(this, EventArgs.Empty);
        }

        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { Focus(); } }

        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); SetRefusal(""); }

        /// <summary>
        /// Every key is the box's to record - but Tab / Shift+Tab and Esc, which move on or leave: they
        /// were input keys too, so the container never got them (ProcessCmdKey below lets them go, and an input key skips
        /// ProcessDialogKey, where Tab moves the focus) - the keyboard could not leave the first hotkey box.
        /// </summary>
        protected override bool IsInputKey(Keys keyData)
        {
            Keys code = keyData & Keys.KeyCode;
            return code != Keys.Tab && code != Keys.Escape;
        }

        [DllImport("user32.dll")] static extern short GetKeyState(int virtualKey);
        const int VK_LWIN = 0x5B, VK_RWIN = 0x5C;

        protected override bool ProcessCmdKey(Keys keyData)
        {
            if (!Focused) return base.ProcessCmdKey(keyData);
            Keys code = keyData & Keys.KeyCode;
            if (code == Keys.Back || code == Keys.Delete) { SetRefusal(""); Hotkey = Keys.None; return true; }
            if (code == Keys.Escape || code == Keys.Tab) return base.ProcessCmdKey(keyData);
            // the state of the Win keys when this key was pressed (GetKeyState: as the message queue saw it)
            bool win = GetKeyState(VK_LWIN) < 0 || GetKeyState(VK_RWIN) < 0;
            string why;
            Keys recorded = Recorded(keyData, win, HotkeyManager.Layouts(), out why);
            // a refusal is said under the boxes; a modifier's own key (nothing recorded, nothing to say)
            // leaves the note of the press before it while the next combination is being held
            if (why != null) SetRefusal(why);
            else if (recorded != Keys.None) SetRefusal("");
            if (recorded != Keys.None && recorded != _keys) Record(recorded);
            return true;   // every other key is the box's (it records or ignores it, never types it)
        }

        /// <summary>
        /// Takes a combination a key press recorded - after a question when it is a shortcut of
        /// every program (HotkeyManager.StandardUse: Ctrl+C is Copy everywhere, Alt+F4 closes the window,
        /// Shift+Left selects text, Ctrl+Left moves a word): a hotkey takes it
        /// from every program, and one pressed by mistake was recorded at once without a word. The question comes once the
        /// key press has been handled (a dialog page runs a message loop of its own), with Enter on No; one question at a
        /// time - a press while it is open is the dialog's.
        /// </summary>
        void Record(Keys combination)
        {
            string question = HotkeyManager.StandardUse(combination);
            if (question == null) { Hotkey = combination; return; }
            if (_asking || !IsHandleCreated) return;
            _asking = true;
            try
            {
                BeginInvoke((Action)delegate
                {
                    try { if (!IsDisposed && Dialogs.Confirm(FindForm(), L.T("Hotkeys"), question, L.T("Yes"), L.T("No"), true)) Hotkey = combination; }
                    finally { _asking = false; }
                });
            }
            catch { _asking = false; }
        }

        /// <summary>
        /// The combination a key press records, or Keys.None for none: a modifier's own key records nothing (the box waits
        /// for the key), and a bare key only when it is an F-key (a bare letter would eat normal typing).
        /// Nothing while a Win key is down (win): a key's modifier flags do not hold Win, so Win+F5 recorded a
        /// bare F5 - a hotkey that took F5 from every program -, and Win+Ctrl+F9 "Ctrl+F9"; Parse refuses a Win part of a
        /// hand-edited text for the same reason. Nor a combination that types (HotkeyManager.
        /// TypesWhy, with the keyboard layouts given - layouts: the one in use first, HotkeyManager.Layouts): Shift alone with
        /// a key that types, Ctrl+Alt with a key that gives an AltGr character. why: the reason of a refusal (the Settings
        /// page writes it under the boxes), else null - a key alone that is no F-key and a press with
        /// a Win key down have theirs too: they left the box as it was and said nothing. A modifier's own key has none: it is
        /// the start of a combination, and the note would change at the first key of every one. Static: the loop self-test
        /// asks it for the presses it cannot make, with the layouts it chooses.
        /// </summary>
        internal static Keys Recorded(Keys keyData, bool win, IntPtr[] layouts, out string why)
        {
            why = null;
            Keys code = keyData & Keys.KeyCode;
            if (code == Keys.ControlKey || code == Keys.ShiftKey || code == Keys.Menu || code == Keys.LWin || code == Keys.RWin) return Keys.None;
            if (win) { why = L.T("Combinations with the Windows key belong to Windows: choose one without it."); return Keys.None; }
            Keys mods = keyData & Keys.Modifiers;
            if (mods == Keys.None && !(code >= Keys.F1 && code <= Keys.F24)) { why = L.T("A key alone can only be an F-key: add Ctrl or Alt to it."); return Keys.None; }
            Keys combination = code | mods;
            why = HotkeyManager.TypesWhy(combination, layouts);
            return why == null ? combination : Keys.None;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            System.Drawing.RectangleF r = Inset(ClientRectangle, 0.5f);
            float rad = Theme.SF(5);
            Theme.FillRoundRect(g, r, rad, Enabled ? Theme.Panel2 : Theme.Panel);
            Theme.DrawRoundRect(g, r, rad, (Focused || IsHover) ? Theme.BorderLight : Theme.Border, Theme.SF(1));
            string text = _keys == Keys.None ? (Focused ? L.T("Press a key combination…") : L.T("None")) : HotkeyManager.DisplayText(_keys);   // the key cap's names
            UiUtil.DrawText(g, text, Theme.Body, new System.Drawing.Rectangle(Theme.S(8), 0, Width - Theme.S(16), Height), _keys == Keys.None ? Theme.TextMuted : Theme.Text, UiUtil.TfLeft);
        }
    }
}
