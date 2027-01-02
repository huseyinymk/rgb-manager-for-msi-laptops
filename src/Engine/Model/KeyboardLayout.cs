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
using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>A key of a keyboard zone (from its device package): its LED, the physical key, its place and its cap in the picture.</summary>
    public sealed class KeyDef
    {
        public int Code;         // the LED id, numbered by the driver (e.g. the reference keyboard's: the key's HID usage)
        public int Usage;        // the physical key: its HID usage code (scan codes lead here)
        public string Label;     // the package's legend, printed where the key layout has no character for it (KeyLabels)
        public double X, Y, W, H;
        public int Row;          // logical row (row based effects)
        public string Group;     // "main", "fkeys", "nav", "arrows", "numpad" (selection presets)
        public int[] Photo;      // the key cap's rectangle in the zone's picture (x, y, w, h), or null
        /// <summary>The key's own little indicator LED and what it shows (KeyIndicators: "fnLock", "capsLock" …), or null.</summary>
        public string Indicator;
        /// <summary>
        /// The colors of that indicator LED (the package's "indicatorColor"), or null: the view's
        /// white. A power LED that turns amber while the discrete GPU is on says so here - until then the view applied
        /// that one laptop family's rule to every package's power key.
        /// </summary>
        public IndicatorLight IndicatorLight;
        /// <summary>
        /// What the key switches together with Fn, where an effect shows that state on it
        /// (KeyFunctions: "touchpad", "performanceMode"; the package's "fn"), or null. A key's Fn function is printed on it
        /// as an icon and has no LED of its own: the lock-key effect lights the key in RGB instead.
        /// </summary>
        public string Fn;

        public double CenterX { get { return X + W / 2.0; } }
        public double CenterY { get { return Y + H / 2.0; } }
    }

    /// <summary>
    /// The standard PC scan codes (set 1 make codes, what RawInput reports; the E0 prefix adds 0x100) and the HID
    /// usage code of each key. A physical position, whatever the Windows keyboard layout (Turkish Q included); Fn is
    /// handled by the laptop's embedded controller and never reaches Windows.
    /// </summary>
    public static class ScanCodes
    {
        static readonly Dictionary<int, int> _usage = Build();
        static readonly Dictionary<int, int> _scan = Reverse(_usage);
        // the codes a key sends while a modifier is held, as Microsoft's scan code table ("Keyboard
        // Scan Code Specification", set 1) gives them: Print Screen with Alt is SysRq, 0x54, and Pause with Ctrl is Break,
        // E0 46. They lead to the key (UsageOf) - a press of Alt+PrtSc or Ctrl+Pause reached no LED, the reference keyboard's
        // PrtSc has one - but are not its own code: ScanOf keeps the key's own (PrtSc E0 37; none for Pause, whose own is
        // E1 1D 45), which Windows' layouts are asked with. Not pressed on a keyboard here
        static readonly Dictionary<int, int> _alias = Aliases();

        /// <summary>The HID usage code of a key, or -1 for a code no key of the table has.</summary>
        public static int UsageOf(int makeCode, bool e0)
        {
            int u, code = (e0 ? 0x100 : 0) | (makeCode & 0xFF);
            return _usage.TryGetValue(code, out u) || _alias.TryGetValue(code, out u) ? u : -1;
        }

        /// <summary>
        /// The HID usage code of a key from what Windows says of a keystroke - its virtual key and its
        /// scan code with the E0 prefix -, or -1: the scan code's (UsageOf), but for the two keys whose scan code is not theirs
        /// alone, which the virtual key tells apart. Pause sends E1 1D 45 and RawInput hands over the 45 - Num Lock's code -;
        /// a keystroke message (WM_KEYDOWN) gives Pause 0x45 without the extended flag and Num Lock 0x45 with it (Windows counts
        /// Num Lock among the extended keys). The window's key listener (RawInput) and the LED mapping tool's "Press the key"
        /// (the keystroke message) both ask here: the tool took the scan code alone, so Pause was learnt as Num Lock and Num
        /// Lock not at all. (The keystroke message's codes are Microsoft's documentation's; not pressed on a keyboard here.)
        /// </summary>
        public static int UsageOfKey(int virtualKey, int makeCode, bool e0)
        {
            if (virtualKey == VkPause) return PauseUsage;
            if (virtualKey == VkNumLock) return NumLockUsage;
            return UsageOf(makeCode, e0);
        }

        // the two virtual keys UsageOfKey goes by, and their keys' HID usage codes
        const int VkPause = 0x13, VkNumLock = 0x90, PauseUsage = 0x48, NumLockUsage = 0x53;

        static Dictionary<int, int> Aliases()
        {
            var a = new Dictionary<int, int>();
            a[0x54] = 0x46;    // Alt + Print Screen: SysRq -> Print Screen
            a[0x146] = 0x48;   // Ctrl + Pause: Break (E0 46) -> Pause
            return a;
        }

        /// <summary>The scan code (set 1 make code, E0 prefix as 0x100) of the key with a HID usage code, or -1.</summary>
        public static int ScanOf(int usage)
        {
            int s;
            return _scan.TryGetValue(usage, out s) ? s : -1;
        }

        static Dictionary<int, int> Reverse(Dictionary<int, int> usage)
        {
            var r = new Dictionary<int, int>();
            foreach (KeyValuePair<int, int> kv in usage) if (!r.ContainsKey(kv.Value)) r[kv.Value] = kv.Key;
            return r;
        }

        static Dictionary<int, int> Build()
        {
            int[,] table =
            {
                { 0x01, 0x29 }, { 0x02, 0x1E }, { 0x03, 0x1F }, { 0x04, 0x20 }, { 0x05, 0x21 }, { 0x06, 0x22 }, { 0x07, 0x23 }, { 0x08, 0x24 },
                { 0x09, 0x25 }, { 0x0A, 0x26 }, { 0x0B, 0x27 }, { 0x0C, 0x2D }, { 0x0D, 0x2E }, { 0x0E, 0x2A }, { 0x0F, 0x2B },
                { 0x10, 0x14 }, { 0x11, 0x1A }, { 0x12, 0x08 }, { 0x13, 0x15 }, { 0x14, 0x17 }, { 0x15, 0x1C }, { 0x16, 0x18 }, { 0x17, 0x0C },
                { 0x18, 0x12 }, { 0x19, 0x13 }, { 0x1A, 0x2F }, { 0x1B, 0x30 }, { 0x1C, 0x28 }, { 0x1D, 0xE0 },
                { 0x1E, 0x04 }, { 0x1F, 0x16 }, { 0x20, 0x07 }, { 0x21, 0x09 }, { 0x22, 0x0A }, { 0x23, 0x0B }, { 0x24, 0x0D }, { 0x25, 0x0E },
                { 0x26, 0x0F }, { 0x27, 0x33 }, { 0x28, 0x34 }, { 0x29, 0x35 }, { 0x2A, 0xE1 }, { 0x2B, 0x31 },
                { 0x2C, 0x1D }, { 0x2D, 0x1B }, { 0x2E, 0x06 }, { 0x2F, 0x19 }, { 0x30, 0x05 }, { 0x31, 0x11 }, { 0x32, 0x10 }, { 0x33, 0x36 },
                { 0x34, 0x37 }, { 0x35, 0x38 }, { 0x36, 0xE5 }, { 0x37, 0x55 }, { 0x38, 0xE2 }, { 0x39, 0x2C }, { 0x3A, 0x39 },
                { 0x3B, 0x3A }, { 0x3C, 0x3B }, { 0x3D, 0x3C }, { 0x3E, 0x3D }, { 0x3F, 0x3E }, { 0x40, 0x3F }, { 0x41, 0x40 }, { 0x42, 0x41 },
                { 0x43, 0x42 }, { 0x44, 0x43 }, { 0x45, 0x53 }, { 0x46, 0x47 },
                { 0x47, 0x5F }, { 0x48, 0x60 }, { 0x49, 0x61 }, { 0x4A, 0x56 }, { 0x4B, 0x5C }, { 0x4C, 0x5D }, { 0x4D, 0x5E }, { 0x4E, 0x57 },
                { 0x4F, 0x59 }, { 0x50, 0x5A }, { 0x51, 0x5B }, { 0x52, 0x62 }, { 0x53, 0x63 }, { 0x56, 0x64 }, { 0x57, 0x44 }, { 0x58, 0x45 },
                { 0x11C, 0x58 }, { 0x11D, 0xE4 }, { 0x135, 0x54 }, { 0x137, 0x46 }, { 0x138, 0xE6 }, { 0x147, 0x4A }, { 0x148, 0x52 }, { 0x149, 0x4B },
                { 0x14B, 0x50 }, { 0x14D, 0x4F }, { 0x14F, 0x4D }, { 0x150, 0x51 }, { 0x151, 0x4E }, { 0x152, 0x49 }, { 0x153, 0x4C },
                { 0x15B, 0xE3 }, { 0x15C, 0xE7 }, { 0x15D, 0x65 }, { 0x15E, 0x66 },
                // the keys of the Japanese (JIS), Brazilian (ABNT) and Korean keyboards and the rarer
                // standard ones, as Microsoft's scan code table ("Keyboard Scan Code Specification", set 1) gives them:
                // Ro / ABNT's "/ ?" (International1), Katakana-Hiragana (International2), Yen (International3), Henkan
                // (International4), Muhenkan (International5), the keypad comma of ABNT (Keypad Comma), the Korean Hangul
                // and Hanja keys (LANG1 / LANG2), keypad = and F13-F24. A package may give these keys LEDs (the rules take
                // any key 0x01..0xFF); without the rows a press never reached them and no layout named them. Not seen on
                // a keyboard here: the reference keyboard has none of them, and how a Korean keyboard's driver reports
                // Hangul / Hanja (these codes, or right Alt / right Ctrl) depends on that driver.
                { 0x73, 0x87 }, { 0x70, 0x88 }, { 0x7D, 0x89 }, { 0x79, 0x8A }, { 0x7B, 0x8B }, { 0x7E, 0x85 },
                { 0xF2, 0x90 }, { 0xF1, 0x91 }, { 0x59, 0x67 },
                { 0x64, 0x68 }, { 0x65, 0x69 }, { 0x66, 0x6A }, { 0x67, 0x6B }, { 0x68, 0x6C }, { 0x69, 0x6D }, { 0x6A, 0x6E }, { 0x6B, 0x6F },
                { 0x6C, 0x70 }, { 0x6D, 0x71 }, { 0x6E, 0x72 }, { 0x76, 0x73 }
            };
            var map = new Dictionary<int, int>();
            for (int r = 0; r < table.GetLength(0); r++) map[table[r, 0]] = table[r, 1];
            return map;
        }
    }

    /// <summary>
    /// The keys of a keyboard zone, read from its device package (docs/guides/device-packages.md): where each key is
    /// (the package's own units: key units, a letter key 1 wide - the reference keyboard's are square,
    /// a main row 1 high and its function row 0.61, as on the keyboard), which LED it has, which physical key it is,
    /// and its cap in the zone's picture; the keys without a LED that still have a place (e.g. the reference keyboard's
    /// space bar: a key press there starts a ripple across its width). Everything the app used to take from one
    /// keyboard's layout in code: the LED positions effects draw with, the scan code of a pressed key, the selection
    /// presets. On a zone keyboard several keys share one LED id: the zone's LEDs are each id once, placed
    /// in the middle of their keys, and a key leads to its zone's LED (LedIndexOfKey). Immutable once read.
    /// </summary>
    public sealed class KeyboardLayout
    {
        public string PackageId = "", ZoneId = "";
        public double TotalW = 1, TotalH = 1;
        /// <summary>true: LedPoint.Y = the key's logical row centre (RowCentre: a numpad in step with the main rows); false: physical.</summary>
        public bool SnapRows;
        /// <summary>The zone's picture (a file of the package, "" = none; the view then draws the keys) and its size in pixels.</summary>
        public string ImageFile = "";
        public int ImageWidth, ImageHeight;
        /// <summary>
        /// The zone's drawing (a JSON file of the package, "" = none): the keyboard's look as vectors - caps, lettering,
        /// icons, indicator dots - which the app draws at run time (the view's KeyboardDrawing). It
        /// comes before a picture; a zone with neither is drawn plainly from its keys.
        /// </summary>
        public string DrawingFile = "";
        /// <summary>The layout the keys are printed in (the zone's "print": "en-US" ...), "" when the package does not say.</summary>
        public string Print = "";
        /// <summary>
        /// The keys with a LED, in the package's order. On a keyboard with a LED per key that is the order of the zone's LEDs;
        /// on a zone keyboard several keys share one LED id, and the zone's LEDs are each id once (Leds,
        /// LedIndexOfKey).
        /// </summary>
        public readonly List<KeyDef> Keys = new List<KeyDef>();
        /// <summary>The keys without a LED that have a place (their Code is 0).</summary>
        public readonly List<KeyDef> VirtualKeys = new List<KeyDef>();

        Package _package;
        readonly Dictionary<int, int> _indexByUsage = new Dictionary<int, int>();
        readonly Dictionary<int, int> _virtualByUsage = new Dictionary<int, int>();
        // the zone's LEDs: each LED id once, in the order of its first key - one per key on a keyboard with a LED
        // per key (and on a design, whose keys have no id yet: each key its own), a zone's keys each on a zone keyboard
        readonly List<List<int>> _keysOfLed = new List<List<int>>();          // LED index -> its keys (indices into Keys)
        readonly List<int> _ledOfKey = new List<int>();                       // key index -> LED index
        readonly Dictionary<int, int> _ledByCode = new Dictionary<int, int>();   // LED id -> LED index

        /// <summary>Made by FromPackage only.</summary>
        KeyboardLayout() { }

        /// <summary>The picture's bytes (PNG), or null without one.</summary>
        public byte[] ReadImage() { return _package != null && ImageFile.Length > 0 ? _package.ReadFile(ImageFile) : null; }

        /// <summary>The drawing's bytes (UTF-8 JSON), or null without one.</summary>
        public byte[] ReadDrawing() { return _package != null && DrawingFile.Length > 0 ? _package.ReadFile(DrawingFile) : null; }

        /// <summary>
        /// The LEDs, positions normalised to 0..1 (a new array each call): each LED id once, in the order of its first key.
        /// A LED of one key sits at the key's centre (KeyPoint); a LED a zone keyboard's keys share sits at
        /// the middle of their light (ZonePoint) - one LED colors them all, so an effect colors it from one point.
        /// </summary>
        public LedPoint[] Leds()
        {
            var pts = new LedPoint[_keysOfLed.Count];
            for (int i = 0; i < pts.Length; i++)
            {
                List<int> keys = _keysOfLed[i];
                pts[i] = keys.Count == 1 ? KeyPoint(keys[0]) : ZonePoint(keys);
            }
            return pts;
        }

        /// <summary>
        /// A key's own place in LedPoint units (index into Keys), null for none: where the LED of that key
        /// alone sits, and where a key press starts a ripple - on a zone keyboard the key itself, not its zone's middle.
        /// </summary>
        public LedPoint KeyPoint(int key)
        {
            if (key < 0 || key >= Keys.Count) return null;
            KeyDef kd = Keys[key];
            var lp = new LedPoint();
            lp.Id = kd.Code;
            lp.X = (float)(kd.CenterX / TotalW);
            lp.PY = (float)(kd.CenterY / TotalH);
            // snapped to where its row's keys sit (RowCentre), not to row + 0.5: see RowCentre
            lp.Y = SnapRows ? (float)(RowCentre(kd.Row) / TotalH) : lp.PY;
            lp.Row = kd.Row;
            lp.Left = lp.Right = (float)(kd.W / 2 / TotalW);
            lp.Top = lp.Bottom = (float)(kd.H / 2 / TotalH);
            // the places of a key wider or taller than a letter key by a quarter or more, its ends half a letter key inside: what
            // passes the Enter key's right half passes one of them (WideKeys). One more for every further key
            int nx = PlacesAlong(kd.W), ny = PlacesAlong(kd.H);
            if (nx * ny > 1)
            {
                lp.Parts = new LedPoint[nx * ny];
                for (int i = 0; i < lp.Parts.Length; i++)
                {
                    var part = new LedPoint();
                    double dx = nx > 1 ? (i % nx / (nx - 1.0) - 0.5) * (kd.W - 1) : 0, dy = ny > 1 ? (i / nx / (ny - 1.0) - 0.5) * (kd.H - 1) : 0;
                    part.Id = lp.Id; part.X = (float)((kd.CenterX + dx) / TotalW); part.PY = (float)((kd.CenterY + dy) / TotalH);
                    part.Y = (float)(lp.Y + dy / TotalH); part.Row = kd.Row + (ny > 1 ? i / nx : 0);
                    lp.Parts[i] = part;
                }
            }
            return lp;
        }

        static int PlacesAlong(double size) { return size < 1.25 ? 1 : (int)Math.Ceiling(size - 1e-6); }

        /// <summary>
        /// The place of a LED a zone of keys shares: the middle of the keys' area - each key weighs its size, a
        /// space bar more than a letter -, the height effects draw with likewise (the rows' centres with snapRows), and the
        /// logical row nearest the keys' mean row.
        /// </summary>
        LedPoint ZonePoint(List<int> keys)
        {
            double area = 0, x = 0, py = 0, y = 0, row = 0;
            foreach (int i in keys)
            {
                KeyDef kd = Keys[i];
                double a = Math.Max(kd.W * kd.H, 1e-6);   // (the rules give every key a size; a key of none still counts)
                area += a;
                x += a * kd.CenterX;
                py += a * kd.CenterY;
                y += a * (SnapRows ? RowCentre(kd.Row) : kd.CenterY);
                row += a * kd.Row;
            }
            var lp = new LedPoint();
            lp.Id = Keys[keys[0]].Code;
            lp.X = (float)(x / area / TotalW);
            lp.PY = (float)(py / area / TotalH);
            lp.Y = (float)(y / area / TotalH);
            lp.Row = (int)Math.Round(row / area, MidpointRounding.AwayFromZero);
            // its area is its keys', and its places are theirs. The one LED of a keyboard lit as a whole stays a
            // point: whatever moves over the keyboard is always over it, and it would be lit all the time
            if (_keysOfLed.Count > 1)
            {
                var parts = new List<LedPoint>();
                foreach (int i in keys)
                {
                    LedPoint k = KeyPoint(i);
                    lp.Left = Math.Max(lp.Left, lp.X - (k.X - k.Left)); lp.Right = Math.Max(lp.Right, k.X + k.Right - lp.X);
                    lp.Top = Math.Max(lp.Top, lp.Y - (k.Y - k.Top)); lp.Bottom = Math.Max(lp.Bottom, k.Y + k.Bottom - lp.Y);
                    if (k.Parts != null) parts.AddRange(k.Parts);
                    else parts.Add(k);
                }
                lp.Parts = parts.ToArray();
            }
            return lp;
        }

        /// <summary>Some LED colors more than one key: a zone keyboard (one LED per zone of keys).</summary>
        public bool SharesLeds { get { return _keysOfLed.Count < Keys.Count; } }

        /// <summary>The keys a LED lights (indices into Keys; the LED's index among Leds), empty for none: one key, or the keys of a zone.</summary>
        public IList<int> KeysOfLed(int led)
        {
            return led >= 0 && led < _keysOfLed.Count ? (IList<int>)_keysOfLed[led].AsReadOnly() : new int[0];
        }

        // where each logical row's keys sit (RowCentres), set once the keys are read; null = none read yet
        double[] _rowCentres;

        /// <summary>
        /// The height, in key units from the top, at which a logical row's keys sit: the median of
        /// the centres of the row's keys (with and without a LED). "snapRows" puts every LED of the row there, and a key
        /// without a LED (e.g. a space bar) is placed there too. It was row + 0.5, which is right only on a keyboard whose
        /// rows are all 1 high from the top - the reference keyboard's places were measured that way
        /// once, and every design with a half-height function row already missed it (its numpad and main keys were put up
        /// to 0.4 of a row off the keys beside them). Since the reference keyboard has the real keyboard's proportions (a
        /// function row 0.61 high, main rows 1), row + 0.5 would have put its rows evenly again, the function row as
        /// tall as the others - the very thing its new places fix. The median, not the mean: the numpad's and the arrows'
        /// keys of a row sit a little higher or lower than the main block's, and a row is where most of its keys are.
        /// A row without a key keeps row + 0.5.
        /// </summary>
        public double RowCentre(int row)
        {
            double[] c = _rowCentres;
            return c != null && row >= 0 && row < c.Length && !double.IsNaN(c[row]) ? c[row] : row + 0.5;
        }

        /// <summary>RowCentre for every row a key has (NaN for a row between them without one).</summary>
        static double[] RowCentres(List<KeyDef> keys, List<KeyDef> virtualKeys)
        {
            int rows = 0;
            foreach (KeyDef k in keys) rows = Math.Max(rows, k.Row + 1);
            foreach (KeyDef k in virtualKeys) rows = Math.Max(rows, k.Row + 1);
            var centres = new double[rows];
            var ys = new List<double>();
            for (int r = 0; r < rows; r++)
            {
                ys.Clear();
                foreach (KeyDef k in keys) if (k.Row == r) ys.Add(k.CenterY);
                foreach (KeyDef k in virtualKeys) if (k.Row == r) ys.Add(k.CenterY);
                if (ys.Count == 0) { centres[r] = double.NaN; continue; }
                ys.Sort();
                int m = ys.Count / 2;
                centres[r] = ys.Count % 2 == 1 ? ys[m] : (ys[m - 1] + ys[m]) / 2.0;
            }
            return centres;
        }

        /// <summary>Index of a LED id among the LEDs (Leds), or -1.</summary>
        public int LedIndexOfCode(int code)
        {
            int i;
            return _ledByCode.TryGetValue(code, out i) ? i : -1;
        }

        /// <summary>The LED of a key (index into Keys) among the LEDs (Leds), or -1: the key's own, or its zone's on a zone keyboard.</summary>
        public int LedIndexOfKey(int key) { return key >= 0 && key < _ledOfKey.Count ? _ledOfKey[key] : -1; }

        /// <summary>Index of the LED of the key a scan code stands for, or -1 (a key without a LED, an unknown code).</summary>
        public int LedIndexFromScan(int makeCode, bool e0) { return LedIndexOfUsage(ScanCodes.UsageOf(makeCode, e0)); }

        /// <summary>Index of the LED of the key with a HID usage code (its zone's on a zone keyboard), or -1.</summary>
        public int LedIndexOfUsage(int usage) { return LedIndexOfKey(KeyIndexOfUsage(usage)); }

        /// <summary>
        /// Index of the key with a HID usage code among the keys with a LED (into Keys), or -1 - the key
        /// itself, which on a zone keyboard is not its LED's index.
        /// </summary>
        public int KeyIndexOfUsage(int usage)
        {
            int i;
            return usage >= 0 && _indexByUsage.TryGetValue(usage, out i) ? i : -1;
        }

        /// <summary>Index of the LED-less key a scan code stands for (into VirtualKeys), or -1.</summary>
        public int VirtualKeyFromScan(int makeCode, bool e0) { return VirtualKeyOfUsage(ScanCodes.UsageOf(makeCode, e0)); }

        /// <summary>Index of the LED-less key with a HID usage code (into VirtualKeys), or -1.</summary>
        public int VirtualKeyOfUsage(int usage)
        {
            int i;
            return usage >= 0 && _virtualByUsage.TryGetValue(usage, out i) ? i : -1;
        }

        /// <summary>
        /// The first key with a LED whose own indicator LED shows this (KeyIndicators), in LED
        /// order, or null: where a keyboard's mute or Fn lock LED sits is its package's to say.
        /// </summary>
        public KeyDef KeyWithIndicator(string indicator)
        {
            if (indicator == null) return null;
            foreach (KeyDef k in Keys) if (k.Indicator == indicator) return k;
            return null;
        }

        /// <summary>The first key with a LED that switches this with Fn (KeyFunctions), in LED order, or null.</summary>
        public KeyDef KeyWithFn(string fn)
        {
            if (fn == null) return null;
            foreach (KeyDef k in Keys) if (k.Fn == fn) return k;
            return null;
        }

        public int VirtualKeyCount { get { return VirtualKeys.Count; } }

        /// <summary>The place of a LED-less key in LedPoint units, or null for an unknown index.</summary>
        public LedPoint VirtualPoint(int virtualKey)
        {
            if (virtualKey < 0 || virtualKey >= VirtualKeys.Count) return null;
            KeyDef k = VirtualKeys[virtualKey];
            var lp = new LedPoint();
            lp.Id = k.Usage;
            lp.X = (float)(k.CenterX / TotalW);
            // as a LED key's (Leds): Y its row's centre with snapRows, else its own. It was row + 0.5
            // on every keyboard - off the keys beside it on one whose rows are not 1 high from the top (RowCentre).
            // PY the key's own physical centre, as LedPoint promises and a LED key's is: it took the
            // row's centre with snapRows too (nothing read a place's PY - the key events take X and Y)
            lp.PY = (float)(k.CenterY / TotalH);
            lp.Y = SnapRows ? (float)(RowCentre(k.Row) / TotalH) : lp.PY;
            lp.Row = k.Row;
            return lp;
        }

        /// <summary>Half the width of a LED-less key in LedPoint X units (a space bar spans about a third of the board).</summary>
        public float VirtualHalfWidth(int virtualKey)
        {
            return virtualKey >= 0 && virtualKey < VirtualKeys.Count ? (float)(VirtualKeys[virtualKey].W / 2.0 / TotalW) : 0f;
        }

        /// <summary>Half the width of a key with a LED (index into Keys) in LedPoint X units.</summary>
        public float KeyHalfWidth(int index) { return index >= 0 && index < Keys.Count ? (float)(Keys[index].W / 2.0 / TotalW) : (float)(0.5 / TotalW); }

        /// <summary>The key groups KeyGroup knows, in menu order.</summary>
        public static readonly string[] GroupNames = { "wasd", "arrows", "numpad", "fkeys", "numbers", "letters", "modifiers", "nav", "left", "right" };

        /// <summary>
        /// The LED ids of a key group: "wasd", "numbers" (1..0 - =), "letters" (A..Z), "modifiers" (Shift / Ctrl / Alt /
        /// Win / AltGr, 0xE0..0xE7, and Fn) by their HID usage codes - Fn has none: 0xF0 is the one the packages give it
        /// (docs/guides/device-packages.md, a code no other key has) -; "arrows", "numpad", "fkeys", "nav" as the package
        /// groups them; "left" / "right" by their place (halves of the keyboard). Unknown names give an empty list. In the
        /// keys' order, each LED id once (a zone keyboard's keys of one group share LEDs).
        /// </summary>
        public List<int> KeyGroup(string name)
        {
            var ids = new List<int>();
            if (name == null) return ids;
            name = name.ToLowerInvariant();
            foreach (KeyDef k in Keys)
            {
                int u = k.Usage;
                bool take;
                switch (name)
                {
                    case "wasd": take = u == 0x1A || u == 0x04 || u == 0x16 || u == 0x07; break;
                    case "arrows": take = k.Group == "arrows"; break;
                    case "numpad": take = k.Group == "numpad"; break;
                    case "fkeys": take = k.Group == "fkeys"; break;
                    case "numbers": take = u >= 0x1E && u <= 0x27 || u == 0x2D || u == 0x2E; break;
                    case "letters": take = u >= 0x04 && u <= 0x1D; break;
                    case "modifiers": take = (u >= 0xE0 && u <= 0xE7) || u == 0xF0; break;   // 0xF0: Fn, by the packages' own code (it has no HID usage)
                    case "nav": take = k.Group == "nav"; break;
                    case "left": take = k.CenterX < TotalW / 2.0; break;
                    case "right": take = k.CenterX >= TotalW / 2.0; break;
                    default: take = false; break;
                }
                if (take && !ids.Contains(k.Code)) ids.Add(k.Code);
            }
            return ids;
        }

        // ------------------------------------------------------------------ from a package

        /// <summary>The keyboard zone zoneId of a device package; null with the reason when it has none (the validator has seen the package).</summary>
        public static KeyboardLayout FromPackage(Package p, string zoneId, out string error)
        {
            error = null;
            Dictionary<string, object> z = FindZone(p, zoneId);
            if (z == null) { error = (p != null ? p.Id : "?") + ": no zone '" + zoneId + "'"; return null; }
            if (PackageJson.GetString(z, "type") != "keyboard") { error = p.Id + ": the zone '" + zoneId + "' is not a keyboard"; return null; }
            var l = new KeyboardLayout();
            l._package = p;
            l.PackageId = p.Id; l.ZoneId = zoneId;
            List<object> size = PackageJson.GetArray(z, "size");
            if (size != null && size.Count == 2) { PackageJson.TryNumber(size[0], out l.TotalW); PackageJson.TryNumber(size[1], out l.TotalH); }
            l.SnapRows = PackageJson.Get(z, "snapRows") is bool && (bool)PackageJson.Get(z, "snapRows");
            l.ImageFile = PackageJson.GetString(z, "image") ?? "";
            l.DrawingFile = PackageJson.GetString(z, "drawing") ?? "";
            l.Print = PackageJson.GetString(z, "print") ?? "";
            List<object> isz = PackageJson.GetArray(z, "imageSize");
            if (isz != null && isz.Count == 2) { PackageJson.TryInt(isz[0], out l.ImageWidth); PackageJson.TryInt(isz[1], out l.ImageHeight); }
            List<object> keys = PackageJson.GetArray(z, "keys");
            bool design = p.IsDesign;   // a design only: its keys have no LED ids yet (Code -1) - read for the LED mapping tool
            if (keys != null)
                foreach (object o in keys)
                {
                    KeyDef k = ReadKey(o as Dictionary<string, object>, true, design);
                    if (k == null) continue;
                    // the first key with a usage is the one found
                    if (k.Usage > 0 && !l._indexByUsage.ContainsKey(k.Usage)) l._indexByUsage[k.Usage] = l.Keys.Count;
                    // the key's LED among the zone's LEDs: a new one for an id not seen before - and for a design's
                    // key, which has none yet -, else the LED the id's first key has (a zone keyboard's keys share it)
                    int led;
                    if (k.Code < 0 || !l._ledByCode.TryGetValue(k.Code, out led))
                    {
                        led = l._keysOfLed.Count;
                        l._keysOfLed.Add(new List<int>());
                        if (k.Code >= 0) l._ledByCode[k.Code] = led;
                    }
                    l._keysOfLed[led].Add(l.Keys.Count);
                    l._ledOfKey.Add(led);
                    l.Keys.Add(k);
                }
            List<object> virt = PackageJson.GetArray(z, "virtualKeys");
            if (virt != null)
                foreach (object o in virt)
                {
                    KeyDef k = ReadKey(o as Dictionary<string, object>, false, false);
                    if (k == null) continue;
                    if (!l._virtualByUsage.ContainsKey(k.Usage)) l._virtualByUsage[k.Usage] = l.VirtualKeys.Count;   // the first one, as with the keys above
                    l.VirtualKeys.Add(k);
                }
            l._rowCentres = RowCentres(l.Keys, l.VirtualKeys);   // once, from every key read
            return l;
        }

        static KeyDef ReadKey(Dictionary<string, object> d, bool withLed, bool ledOptional)
        {
            if (d == null) return null;
            var k = new KeyDef();
            int led = 0, usage, row;
            if (withLed && !PackageJson.TryInt(PackageJson.Get(d, "led"), out led))
            {
                if (!ledOptional) return null;
                led = -1;   // a design's key: no LED id yet
            }
            // a key without "key" has no known usage (0) - a design's key nobody has pressed yet; the package rules require
            // it on every key of a finished package. Until then the LED id stood in for it: one make's scheme.
            if (!PackageJson.TryInt(PackageJson.Get(d, "key"), out usage)) usage = 0;
            k.Code = led; k.Usage = usage;
            k.Label = PackageJson.GetString(d, "label") ?? "";
            PackageJson.TryNumber(PackageJson.Get(d, "x"), out k.X); PackageJson.TryNumber(PackageJson.Get(d, "y"), out k.Y);
            PackageJson.TryNumber(PackageJson.Get(d, "w"), out k.W); PackageJson.TryNumber(PackageJson.Get(d, "h"), out k.H);
            if (PackageJson.TryInt(PackageJson.Get(d, "row"), out row)) k.Row = Math.Max(0, Math.Min(PackageValidator.MaxKeyboardHeight - 1, row));   // the rules' key rows (the effects index by it)
            k.Group = PackageJson.GetString(d, "group") ?? "main";
            k.Indicator = PackageJson.GetString(d, "indicator");
            // the indicator's colors and the key's Fn function (the rules have checked both)
            if (k.Indicator != null) k.IndicatorLight = IndicatorLight.FromJson(PackageJson.GetObject(d, "indicatorColor"));
            k.Fn = PackageJson.GetString(d, "fn");
            List<object> ph = PackageJson.GetArray(d, "photo");
            if (ph != null && ph.Count == 4)
            {
                var r = new int[4];
                bool ok = true;
                for (int i = 0; i < 4; i++) if (!PackageJson.TryInt(ph[i], out r[i])) ok = false;
                if (ok) k.Photo = r;
            }
            return k;
        }

        /// <summary>A zone object of a device package by its id, or null.</summary>
        internal static Dictionary<string, object> FindZone(Package p, string zoneId)
        {
            if (p == null) return null;
            List<object> zones = PackageJson.GetArray(p.Manifest, "zones");
            if (zones == null) return null;
            foreach (object o in zones)
            {
                var z = o as Dictionary<string, object>;
                if (z != null && PackageJson.GetString(z, "id") == zoneId) return z;
            }
            return null;
        }
    }

    /// <summary>
    /// What the little indicator LED of a key can show (a keyboard package's "indicator": which keys have one is the
    /// package's to say). The view lights the dot while the state is on, in the colors of the key's "indicatorColor"
    /// (white without it); "power" is lit whenever the machine runs. Every name but "power" is also the
    /// standard yes / no signal the dot shows (SignalOf) - the view and the lock-key effect read it through the bus.
    /// </summary>
    public static class KeyIndicators
    {
        public const string FnLock = "fnLock", Mute = "mute", MicMute = "micMute", CapsLock = "capsLock", NumLock = "numLock",
                            ScrollLock = "scrollLock", TouchpadOff = "touchpadOff", Power = "power";

        /// <summary>
        /// The standard signal an indicator shows (SignalNames: the same name), null for
        /// "power" - lit whenever the machine runs - and for a name that is not an indicator. Any yes / no signal
        /// is one: the names above are the LEDs the app's own packages have.
        /// </summary>
        public static string SignalOf(string indicator)
        {
            switch (indicator)
            {
                case FnLock: return SignalNames.FnLock;
                case Mute: return SignalNames.Mute;
                case MicMute: return SignalNames.MicMute;
                case CapsLock: return SignalNames.CapsLock;
                case NumLock: return SignalNames.NumLock;
                case ScrollLock: return SignalNames.ScrollLock;
                case TouchpadOff: return SignalNames.TouchpadOff;
                case Power: return null;
                default: return Readings.IsYesNo(indicator) ? indicator : null;   // any other yes / no signal, a package's own too
            }
        }
    }

    /// <summary>
    /// What a key switches together with Fn, where an effect shows that state on the key (a
    /// keyboard package's "fn"; the package rules repeat the names). One field for every such key: a keyboard prints the
    /// function as an icon, without a LED of its own - the lock-key effect lights the key in RGB instead.
    /// </summary>
    public static class KeyFunctions
    {
        /// <summary>The key that switches the touchpad off and on: lit while the touchpad is off (SignalNames.TouchpadOff).</summary>
        public const string Touchpad = "touchpad";
        /// <summary>The key that switches the performance mode: colored by the mode the machine is in (SignalNames.Scenario).</summary>
        public const string PerformanceMode = "performanceMode";
    }

    /// <summary>
    /// The colors of a key's indicator LED while it is lit - a package's "indicatorColor":
    ///   { "color": "#f4f4f4", "signal": "dgpuActive", "signalColor": "#ff9a1e" }
    /// "color" while the state it shows is on (-1 here = not given: the view's white), "signalColor" instead while the
    /// yes / no signal "signal" reads on. Example: a power LED that glows white, amber while the discrete GPU is on - a
    /// rule the keyboard view applied to every package's power key until it became this package data; which laptops do
    /// so is their packages' to say (this summary named a maker and the reference machine). Immutable
    /// once read.
    /// </summary>
    public sealed class IndicatorLight
    {
        /// <summary>0xRRGGBB while lit, -1 = not given.</summary>
        readonly int Rgb;
        /// <summary>A standard yes / no signal, or null.</summary>
        public readonly string Signal;
        /// <summary>0xRRGGBB while Signal reads on, -1 = none.</summary>
        readonly int SignalRgb;

        IndicatorLight(int rgb, string signal, int signalRgb)
        {
            Rgb = rgb; Signal = string.IsNullOrEmpty(signal) ? null : signal; SignalRgb = Signal != null ? signalRgb : -1;
        }

        /// <summary>The color right now (0xRRGGBB): signalColor while the signal reads on (asking keeps its driver reading it), else color, else fallback. Any thread.</summary>
        public int Now(int fallback)
        {
            if (Signal != null && SignalRgb >= 0 && SignalBus.IsOn(Signal)) return SignalRgb;
            return Rgb >= 0 ? Rgb : fallback;
        }

        /// <summary>From a package's "indicatorColor" object (the rules have checked it); null for none.</summary>
        public static IndicatorLight FromJson(Dictionary<string, object> d)
        {
            if (d == null) return null;
            return new IndicatorLight(Hex(PackageJson.GetString(d, "color")), PackageJson.GetString(d, "signal"), Hex(PackageJson.GetString(d, "signalColor")));
        }

        /// <summary>As a package writes it (the LED mapping tool carries it over).</summary>
        public Dictionary<string, object> ToJson()
        {
            var d = new Dictionary<string, object>();
            if (Rgb >= 0) d["color"] = HexOf(Rgb);
            if (Signal != null) { d["signal"] = Signal; if (SignalRgb >= 0) d["signalColor"] = HexOf(SignalRgb); }
            return d;
        }

        /// <summary>"#rrggbb" as 0xRRGGBB, -1 for anything else.</summary>
        static int Hex(string s)
        {
            int[] c = EffectParams.ParseHex(s);
            return c != null && s.Trim().StartsWith("#", StringComparison.Ordinal) ? (c[0] << 16) | (c[1] << 8) | c[2] : -1;   // (ordinal, as every comparison of the app's texts)
        }

        static string HexOf(int rgb) { return "#" + (rgb & 0xFFFFFF).ToString("x6"); }

        /// <summary>A text for comparisons and logs ("#f4f4f4 dgpuActive #ff9a1e").</summary>
        public override string ToString()
        {
            return (Rgb >= 0 ? HexOf(Rgb) : "-") + (Signal != null ? " " + Signal + " " + (SignalRgb >= 0 ? HexOf(SignalRgb) : "-") : "");
        }
    }
}
