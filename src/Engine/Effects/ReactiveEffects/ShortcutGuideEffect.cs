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

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>An effect that may show something of its own for the program in front (RgbAppContext.NeedsForegroundWatch watches it while one does).</summary>
    public interface IFollowsProgram : IEffect { bool NeedsProgram(EffectParams p); }

    /// <summary>
    /// One list of shortcuts of the Shortcut guide: the keys that have to be held (a mask of Shortcut.Ctrl .. Win), the keys
    /// that light meanwhile (HID usages: the same list fits every keyboard), their color, and the program it is for ("" =
    /// every one). In a layer's settings it is a JSON object, which the list's editor writes (ToObject, From).
    /// </summary>
    public sealed class ShortcutList
    {
        public const int Ctrl = 1, Shift = 2, Alt = 4, AltGr = 8, Win = 16;
        static readonly string[] HeldNames = { "ctrl", "shift", "alt", "altgr", "win" };
        /// <summary>The most lists a layer has room for.</summary>
        public const int MostLists = 40;

        public int Held;
        public List<int> Keys = new List<int>();
        public string Color = "#00c8ff", Program = "";

        /// <summary>A list as the layer's settings keep it, or null for anything that is none (a damaged file).</summary>
        public static ShortcutList From(object o)
        {
            var d = o as Dictionary<string, object>;
            if (d == null) return null;
            object held, keys, color, program;
            var l = new ShortcutList();
            d.TryGetValue("held", out held); d.TryGetValue("keys", out keys); d.TryGetValue("color", out color); d.TryGetValue("program", out program);
            foreach (string s in ((held as string) ?? "").Split('+')) { int n = Array.IndexOf(HeldNames, s.Trim()); if (n >= 0) l.Held |= 1 << n; }
            var list = keys as System.Collections.IEnumerable;
            if (list != null && !(keys is string))
                foreach (object k in list) { double usage; if (EffectParams.TryNumber(k, out usage) && usage >= 1 && usage <= 255 && !l.Keys.Contains((int)usage)) l.Keys.Add((int)usage); }
            if (EffectParams.ParseHex(color as string) != null) l.Color = (string)color;
            l.Program = (program as string ?? "").Trim();
            return l.Held != 0 ? l : null;   // (without a held key it would stand there for good)
        }

        public Dictionary<string, object> ToObject()
        {
            var held = new List<string>();
            for (int n = 0; n < HeldNames.Length; n++) if ((Held & 1 << n) != 0) held.Add(HeldNames[n]);
            var keys = new List<object>();
            foreach (int k in Keys) keys.Add((double)k);
            return new Dictionary<string, object> { { "held", string.Join("+", held.ToArray()) }, { "keys", keys }, { "color", Color }, { "program", Program } };
        }
    }

    /// <summary>
    /// Shortcut guide: while Ctrl, Shift, Alt, AltGr or the Windows key is held, the keys that do
    /// something with it light up, and the rest of the keyboard goes dark; with nothing held the layer is not there and the
    /// ones under it show. The common shortcuts are its own; the user adds lists for any combination: one for every program
    /// stands beside the common one, one for a single program takes its place while that program is in front. State: A[0] = how far it has
    /// come up (it fades), Tag = the combination shown last, which it fades out with.
    /// </summary>
    public class ShortcutGuideEffect : EffectBase, IInputEffect, IPerKeyEffect, ISelfShowing, IKeepsStateOnEdit, IFollowsProgram
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Shortcuts("lists", "Lists of your own", "Keys of your own for a combination, for every program or for one.").InGroup("Shortcuts"),
            ParamSpec.Bool("common", "Common shortcuts", true, "Copy, paste, undo, the desktop, the file explorer and so on.").InGroup("Shortcuts"),
            ParamSpec.Color("color", "Color", "#ffffff", "Color of the common shortcuts.").InGroup("Colors").When("common", "true"),
            ParamSpec.Color("heldColor", "Held keys", "#ff8000", "Color of the keys that are held (black = they stay dark).").InGroup("Colors"),
            EffectSupport.Background("#020202", "Color of every other key while the guide shows."),
            ParamSpec.Number("fade", "Fade", 0.12, 0, 1, 0.02, "s", "How long the guide takes to come and go.").InGroup("Motion")
        };

        class Cfg : EffectConfig
        {
            public List<ShortcutList> Lists; public List<int[]> ListColors; public List<string> Programs; public bool Common; public int[] Color, Held, Bg; public double Fade;
            public int[] Usages;      // per LED: its key
            public int[] Far;         // per key without a LED (the layout's virtual keys): its usage
            public int[][] Shown;     // per LED: its color in the combination shown (null = none)
            public int For = -1; public string ForProgram; public nint ForLayout; public bool Any;   // what Shown was worked out for, and whether it has any
        }

        public override string Id { get { return "shortcuts"; } }
        public override string Name { get { return "Shortcut guide"; } }
        public override string Category { get { return "Reactive"; } }
        public override string Description { get { return "Hold Ctrl, Shift, Alt or the Windows key, and the keys that do something with it light up."; } }
        public override ParamSpec[] Params { get { return _params; } }
        public bool ShowsWhenStill(EffectParams p) { return false; }
        public bool NeedsProgram(EffectParams p) { return ListsOf(p).Exists(l => l.Program.Length > 0); }

        /// <summary>The program in front, by its file name ("blender.exe"): the app tells it (RgbAppContext.OnForegroundApp).</summary>
        public static volatile string ProgramInFront = "";

        /// <summary>The key a letter sits on - its usage code, 0 = not known - in the layout typed in now; the app sets it (a French Ctrl+A is where an American Q is). Without it: the American place.</summary>
        public static Func<char, int> KeyOfLetter;
        /// <summary>A number for the layout typed in now, asked at every frame of a held combination: with another one the letters are looked up again. The app sets it.</summary>
        public static Func<nint> Layout;

        static List<ShortcutList> ListsOf(EffectParams p)
        {
            var lists = new List<ShortcutList>(); List<object> given = p.List("lists");
            if (given != null) foreach (object o in given) { ShortcutList l = ShortcutList.From(o); if (l != null && lists.Count < ShortcutList.MostLists) lists.Add(l); }
            return lists;
        }

        // the keys of the common shortcuts that are no characters: their usage codes, out of the characters' way
        const int Key = 0x100,
            Enter = Key + 0x28, Esc = Key + 0x29, Backspace = Key + 0x2A, Tab = Key + 0x2B, Space = Key + 0x2C, F4 = Key + 0x3D, F5 = Key + 0x3E,
            F10 = Key + 0x43, PrtScr = Key + 0x46, Pause = Key + 0x48, Insert = Key + 0x49, Home = Key + 0x4A, PageUp = Key + 0x4B, Delete = Key + 0x4C,
            End = Key + 0x4D, PageDown = Key + 0x4E, Right = Key + 0x4F, Left = Key + 0x50, Down = Key + 0x51, Up = Key + 0x52, KpMinus = Key + 0x56,
            KpPlus = Key + 0x57;

        /// <summary>The shortcuts Windows and most programs share, by the held keys: characters as they are typed, other keys by name.</summary>
        static readonly Dictionary<int, int[]> CommonKeys = new Dictionary<int, int[]>
        {
            { ShortcutList.Ctrl, new[] { 'A', 'B', 'C', 'F', 'H', 'I', 'N', 'O', 'P', 'R', 'S', 'T', 'U', 'V', 'W', 'X', 'Y', 'Z', '0', KpPlus, KpMinus, Tab, Home, End, Left, Right, Delete, Backspace, F4, F5, Esc } },
            { ShortcutList.Alt, new[] { Tab, F4, Esc, Enter, Space, Left, Right, Up } },
            { ShortcutList.Win, new[] { 'A', 'D', 'E', 'G', 'H', 'I', 'K', 'L', 'M', 'N', 'P', 'Q', 'R', 'S', 'T', 'U', 'V', 'W', 'X', 'Z', '1', '2', '3', '4', '5', '6', '7', '8', '9', '0', Tab, Space, Up, Down, Left, Right, Home, PrtScr, KpPlus, KpMinus, Pause } },
            { ShortcutList.Shift, new[] { Tab, Delete, Insert, Home, End, PageUp, PageDown, Left, Right, Up, Down, F10 } },
            { ShortcutList.Ctrl | ShortcutList.Shift, new[] { Esc, 'N', 'S', 'T', 'V', 'Z', Tab, Left, Right, Home, End } },
            { ShortcutList.Win | ShortcutList.Shift, new[] { 'S', 'R', 'M', Left, Right, Up, Down } },
            { ShortcutList.Win | ShortcutList.Ctrl, new[] { 'D', F4, Left, Right, Enter } },
            { ShortcutList.Ctrl | ShortcutList.Alt, new[] { Delete, Tab } }
        };

        /// <summary>The usage code of a key of the common table.</summary>
        static int UsageOf(int key)
        {
            if (key >= Key) return key - Key;
            if (key >= '1' && key <= '9') return 0x1E + key - '1';
            if (key == '0') return 0x27;
            Func<char, int> place = KeyOfLetter; int usage = place != null ? place((char)key) : 0;
            return usage > 0 ? usage : 0x04 + key - 'A';
        }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg; EffectState st = ctx.State;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Lists = ListsOf(p); c.ListColors = c.Lists.ConvertAll(l => EffectParams.ParseHex(l.Color)); c.Programs = c.Lists.ConvertAll(l => TriggerKinds.BareProcess(l.Program)); c.Common = p.Bool("common", true);
                c.Color = p.Color("color", "#ffffff"); c.Held = p.Color("heldColor", "#ff8000"); c.Bg = p.Color("bg", "#020202"); c.Fade = p.Num("fade", 0.12);
                c.Usages = EffectSupport.KeyUsages(ctx); c.Shown = new int[ctx.Leds.Length][];
                KeyboardLayout layout = ctx.Zone.Layout; c.Far = layout != null ? layout.VirtualKeys.ConvertAll(k => k.Usage).ToArray() : new int[0];
                c.Stamp(ctx); st.Extra = c;
            }
            if (st.A == null || st.A.Length < 1) st.A = new double[1];
            int held = HeldNow(c, ctx.Input);
            bool any = held != 0 && Fill(c, held);
            st.A[0] = c.Fade <= 0 ? (any ? 1 : 0) : ColorMath.Clamp01(st.A[0] + (any ? 1 : -1) * ctx.Dt / c.Fade);
            ctx.Show = st.A[0];
            if (st.A[0] <= 0) return;
            if (any) st.Tag = held;   // the held keys, and what they fade out with once they are let go
            for (int i = 0; i < c.Shown.Length; i++)
            {
                int bit = BitOf(c.Usages[i]);
                int[] col = bit != 0 && (st.Tag & bit) != 0 ? c.Held : c.Shown[i];
                ColorMath.Set(ctx.Rgb, i * 3, col ?? c.Bg, 1.0);
            }
        }

        /// <summary>The bit of a key that is held for a shortcut (ShortcutList.Ctrl .. Win), 0 for any other.</summary>
        public static int BitOf(int usage)
        {
            switch (usage)
            {
                case 0xE0: case 0xE4: return ShortcutList.Ctrl;
                case 0xE1: case 0xE5: return ShortcutList.Shift;
                case 0xE2: return ShortcutList.Alt;
                case 0xE6: return ShortcutList.AltGr;
                case 0xE3: case 0xE7: return ShortcutList.Win;
                default: return 0;
            }
        }

        static int HeldNow(Cfg c, InputFrame f)
        {
            int held = 0;
            if (f == null) return 0;
            if (f.Held != null) for (int i = 0; i < c.Usages.Length && i < f.Held.Length; i++) if (f.Held[i]) held |= BitOf(c.Usages[i]);
            if (f.VirtualHeld != null) for (int i = 0; i < c.Far.Length && i < f.VirtualHeld.Length; i++) if (f.VirtualHeld[i]) held |= BitOf(c.Far[i]);
            return held;
        }

        /// <summary>
        /// Works out the keys that light for a combination - when it, the program in front or the layout has changed - and says whether
        /// there are any. A right Alt is AltGr, or the Alt it is on a keyboard without one; and where Windows sends a Ctrl
        /// along with AltGr, that Ctrl is none: the combination as it is comes first, then without it.
        /// </summary>
        static bool Fill(Cfg c, int held)
        {
            string program = ProgramInFront;
            Func<nint> typed = Layout; nint layout = typed != null ? typed() : 0;
            if (c.For == held && c.ForProgram == program && c.ForLayout == layout) return c.Any;
            c.For = held; c.ForProgram = program; c.ForLayout = layout;
            string bare = TriggerKinds.BareProcess(program);
            c.Any = Try(c, held, bare);
            if (!c.Any && (held & ShortcutList.AltGr) != 0)
            {
                int plain = held & ~ShortcutList.AltGr;
                c.Any = Try(c, held & ~ShortcutList.Ctrl, bare) || Try(c, plain | ShortcutList.Alt, bare) || Try(c, plain & ~ShortcutList.Ctrl | ShortcutList.Alt, bare);
            }
            return c.Any;
        }

        static bool Try(Cfg c, int held, string program)
        {
            Array.Clear(c.Shown, 0, c.Shown.Length);
            bool common = c.Common, any = false; int[] keys;
            for (int n = 0; n < c.Lists.Count; n++) if (c.Lists[n].Held == held && c.Programs[n].Length > 0 && c.Programs[n] == program) common = false;   // (the program's own say)
            if (common && CommonKeys.TryGetValue(held, out keys))
                foreach (int key in keys) any |= Light(c, UsageOf(key), c.Color);
            for (int n = 0; n < c.Lists.Count; n++)
                if (c.Lists[n].Held == held && (c.Programs[n].Length == 0 || c.Programs[n] == program))
                    foreach (int usage in c.Lists[n].Keys) any |= Light(c, usage, c.ListColors[n]);
            return any;
        }

        static bool Light(Cfg c, int usage, int[] color)
        {
            bool any = false;
            for (int i = 0; i < c.Shown.Length; i++) if (c.Usages[i] == usage) { c.Shown[i] = color; any = true; }
            return any;
        }
    }
}
