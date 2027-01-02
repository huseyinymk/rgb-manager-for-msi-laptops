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

// What the two self-tests share - compiled into the loop self-test and into the effect self-test (tools\loop-selftest.ps1,
// tools\effect-selftest.ps1), and with them wherever one of them is compiled for its IL alone; never into the app.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using System.Text.RegularExpressions;
using RgbManagerForMsiLaptops.Engine;

namespace SelfTestShared
{
    /// <summary>
    /// The test hooks: the members of the app a self-test uses that are there, or open, for the
    /// self-tests - no code of the app uses them; or the app never sets a value a self-test sets; or it never reads a
    /// value a self-test reads; or the app uses them in their own type alone and they are public or internal for a
    /// self-test (the first two kinds alone were named here, and 43 of the list's 96 hooks are of the other
    /// two) -, each on one list with why a self-test needs it (tests\test-hooks.txt; they stay so,
    /// named). The loop self-test holds the list against the IL (TestHookTests: a hook not on it, and an entry that is no
    /// hook, fail); the effect self-test lets a self-test's use keep a listed member of an effect open.
    /// </summary>
    static class TestHooks
    {
        /// <summary>The list's file, in the repository the self-test reads (Repo.Root).</summary>
        static string ListFile(string root) { return Path.Combine(root, @"tests\test-hooks.txt"); }

        // a line of the list: the member ("Type::Member", a method's or a constructor's with its parameters' types), " - "
        // and why a self-test needs it
        static readonly Regex Line = new Regex(@"^([A-Za-z_][\w.]*::(?:\.ctor|[A-Za-z_]\w*)(?:\([^()]*\))?) - (\S.*)$");

        /// <summary>
        /// The hooks of the list: the member as KeyOf names it, and why a self-test needs it. A line that is not a comment
        /// ("#"), not empty and not "Type::Member - why" (a reason of two words or more), and a member listed twice, go to
        /// problems with their line numbers.
        /// </summary>
        public static Dictionary<string, string> Read(string root, List<string> problems)
        {
            var hooks = new Dictionary<string, string>(StringComparer.Ordinal);
            string file = ListFile(root);
            if (!File.Exists(file)) { problems.Add(@"tests\test-hooks.txt is not there"); return hooks; }
            string[] lines = File.ReadAllText(file, Encoding.UTF8).Replace("\r\n", "\n").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string l = lines[i].Trim();
                if (l.Length == 0 || l.StartsWith("#", StringComparison.Ordinal)) continue;
                Match m = Line.Match(l);
                if (!m.Success || m.Groups[2].Value.Trim().IndexOf(' ') < 0) { problems.Add(@"tests\test-hooks.txt:" + (i + 1) + " is not \"Type::Member - why a self-test needs it\": " + l); continue; }
                if (hooks.ContainsKey(m.Groups[1].Value)) { problems.Add(@"tests\test-hooks.txt:" + (i + 1) + " lists " + m.Groups[1].Value + " a second time"); continue; }
                hooks[m.Groups[1].Value] = m.Groups[2].Value.Trim();
            }
            return hooks;
        }

        /// <summary>
        /// A member as the list names it: its type - a nested one after the types around it, joined with dots, no namespace
        /// -, "::" and its name; a method's or a constructor's (".ctor") with its parameters' types (TypeText) in brackets:
        /// "RenderLoop::TestStep(Double)", "SimulatedDevice::.ctor()".
        /// </summary>
        public static string KeyOf(MemberInfo m)
        {
            var mb = m as MethodBase;
            string name = m.Name;
            if (mb != null)
            {
                var ps = new List<string>();
                foreach (ParameterInfo p in mb.GetParameters()) ps.Add(TypeText(p.ParameterType));
                name = (mb is ConstructorInfo ? ".ctor" : m.Name) + "(" + string.Join(", ", ps.ToArray()) + ")";
            }
            return TypeName(m.DeclaringType) + "::" + name;
        }

        static string TypeName(Type t)
        {
            string n = t.Name;
            int tick = n.IndexOf('`');
            if (tick >= 0) n = n.Substring(0, tick);
            return t.DeclaringType != null ? TypeName(t.DeclaringType) + "." + n : n;
        }

        /// <summary>
        /// A type as a parameter's is written - in the list, and in the loop self-test's names of its members (EngineIl):
        /// its name without the namespace, a generic one with its arguments ("List&lt;String&gt;"), an array's with "[]", a
        /// ref or out one with "&amp;".
        /// </summary>
        public static string TypeText(Type t)
        {
            if (t.IsByRef) return TypeText(t.GetElementType()) + "&";
            if (t.IsArray) return TypeText(t.GetElementType()) + "[" + new string(',', t.GetArrayRank() - 1) + "]";
            if (t.IsPointer) return TypeText(t.GetElementType()) + "*";
            string n = t.Name;
            int tick = n.IndexOf('`');
            if (tick >= 0) n = n.Substring(0, tick);
            if (t.IsGenericType) n += "<" + string.Join(",", Array.ConvertAll(t.GetGenericArguments(), TypeText)) + ">";
            return n;
        }
    }

    /// <summary>
    /// The self-tests' one reader of IL bytes: a method body's instructions in order - each one's
    /// place, its opcode, where its operand starts and where the next one starts. The loop self-test's code scans
    /// (EngineIl, DeadCode), its check of the tests' headings and its check of the numbers in the self-tests' texts read a
    /// body through it: three loops over the bytes, each with the operand sizes written out, stood in its place until
    /// then. So does the effect self-test's scan of the effects' code (ScanIl), which had a fourth such loop
    /// and a table of the opcodes of its own - the reader lived in the loop self-test alone until then.
    /// </summary>
    static class Il
    {
        static readonly Dictionary<short, OpCode> Ops = new Dictionary<short, OpCode>();

        static Il()
        {
            foreach (FieldInfo f in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                OpCode o = (OpCode)f.GetValue(null);
                Ops[o.Value] = o;
            }
        }

        /// <summary>One instruction: At = its offset, Op = its opcode, Operand = the offset of its operand's first byte, Next = the offset of the one after it.</summary>
        public struct Ins { public int At, Operand, Next; public OpCode Op; }

        /// <summary>The instructions of a method's IL bytes, in order. An opcode .NET does not know throws, naming the method: its body cannot be read.</summary>
        public static List<Ins> Decode(byte[] il, MethodBase m)
        {
            var list = new List<Ins>();
            int i = 0;
            while (i < il.Length)
            {
                var ins = new Ins();
                ins.At = i;
                short v = il[i];
                if (v == 0xFE && i + 1 < il.Length) { v = (short)(0xFE00 | il[i + 1]); i += 2; } else i += 1;
                if (!Ops.TryGetValue(v, out ins.Op)) throw new InvalidOperationException("unknown IL opcode 0x" + v.ToString("x") + " in " + m.DeclaringType + "." + m.Name);
                ins.Operand = i;
                switch (ins.Op.OperandType)
                {
                    case OperandType.InlineNone: break;
                    case OperandType.ShortInlineBrTarget: case OperandType.ShortInlineI: case OperandType.ShortInlineVar: i += 1; break;
                    case OperandType.InlineVar: i += 2; break;
                    case OperandType.InlineI8: case OperandType.InlineR: i += 8; break;
                    case OperandType.InlineSwitch: i += 4 + 4 * BitConverter.ToInt32(il, i); break;
                    default: i += 4; break;   // a metadata token, a 32-bit number or a branch's distance
                }
                ins.Next = i;
                list.Add(ins);
            }
            return list;
        }

        /// <summary>An instruction's 32-bit operand: a metadata token (a method, a field, a type, a string).</summary>
        public static int Token(byte[] il, Ins ins) { return BitConverter.ToInt32(il, ins.Operand); }

        /// <summary>The offsets a branch or a switch goes to; none for any other instruction.</summary>
        public static int[] Targets(byte[] il, Ins ins)
        {
            switch (ins.Op.OperandType)
            {
                case OperandType.ShortInlineBrTarget: return new[] { ins.Next + (sbyte)il[ins.Operand] };
                case OperandType.InlineBrTarget: return new[] { ins.Next + BitConverter.ToInt32(il, ins.Operand) };
                case OperandType.InlineSwitch:
                    {
                        int n = BitConverter.ToInt32(il, ins.Operand);
                        var to = new int[n];
                        for (int k = 0; k < n; k++) to[k] = ins.Next + BitConverter.ToInt32(il, ins.Operand + 4 + 4 * k);
                        return to;
                    }
                default: return new int[0];
            }
        }
    }

    /// <summary>
    /// The key a LED id lights in a keyboard layout - its first key, the key itself on a keyboard with a LED
    /// per key -, or null for an id the layout has not: how the self-tests look a key up by its LED. The app's
    /// KeyboardLayout.Find did it until a zone keyboard's LED became a zone of keys, after which no code of the app needed it.
    /// </summary>
    static class KeyLookup
    {
        public static RgbManagerForMsiLaptops.Engine.KeyDef OfLed(RgbManagerForMsiLaptops.Engine.KeyboardLayout layout, int code)
        {
            IList<int> keys = layout.KeysOfLed(layout.LedIndexOfCode(code));
            return keys.Count > 0 ? layout.Keys[keys[0]] : null;
        }
    }

    /// <summary>
    /// The repository a self-test reads: the folder its script names in RMFML_REPO -
    /// tools\loop-selftest.ps1 and tools\effect-selftest.ps1 run the test from a folder of their own under TEMP, beside a
    /// copy of the app's exe -, else the folder above the one the test runs from (a test run from bin\ by hand). Each
    /// self-test wrote that second way out wherever it needed the repository: 25 times in the loop self-test (one of them
    /// as EngineIl.Root), 5 times in the effect self-test.
    /// </summary>
    static class Repo
    {
        public static string Root
        {
            get
            {
                string named = Environment.GetEnvironmentVariable("RMFML_REPO");
                if (!string.IsNullOrEmpty(named) && Directory.Exists(named)) return named.TrimEnd('\\');
                return Path.GetDirectoryName(AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'));
            }
        }
    }

    /// <summary>
    /// The 25 sample profiles (tests/fixtures/profiles), by name: designs of every kind, for the checks that want
    /// more than the one profile the app starts with.
    /// </summary>
    static class SampleProfiles
    {
        public static List<Profile> All()
        {
            string[] files = Directory.GetFiles(Path.Combine(Repo.Root, @"tests\fixtures\profiles"), "*.json");
            Array.Sort(files, StringComparer.Ordinal);
            var all = new List<Profile>();
            foreach (string f in files)
            {
                Profile p = AppStore.ParseProfile(File.ReadAllText(f, Encoding.UTF8));
                AppStore.NormalizeProfile(p);   // as the store loads one
                all.Add(p);
            }
            return all;
        }

        public static Profile Named(string name) { return All().Find(p => p.Name == name); }
    }

    /// <summary>
    /// The machine's readings held still for a self-test's run, by the engine's own hooks: the
    /// volume (60 %, not muted) and the screen's brightness (40 %) - no Core Audio volume read, no WMI query or event
    /// subscription (SystemLevels.TestSet) -, the GPU, network and disk meters (45 %, 3 MB and 400 kB a second, 25 %: no
    /// performance counter and no adapter's counters, SystemStats.TestSet), the sound's and the microphone's mute, the
    /// touchpad's switch and the discrete GPU (all off: no Core Audio, registry or device-list read,
    /// SystemIndicators.TestSet), the screen (a still picture: no capture, ScreenSampler.TestGrid) and the sound playing
    /// (silence: no loopback stream, AudioCapture.TestHeld). Until then the self-tests' effects and pages read the
    /// machine's sound, screen, WMI and performance counters wherever no check held them - against their headers' "touches
    /// no hardware", and with pictures that changed from machine to machine. Each self-test's Main holds them first
    /// (Hold) and lets go last (Release); a check that sets one of them for itself puts the run's back after it (Hold, in a
    /// finally), and a check of a live sampler itself lets go for its own time (Release, then Hold) - its summary says so,
    /// and its self-test's header lists what stays live.
    /// </summary>
    static class HeldReadings
    {
        const double Volume = 0.6, Brightness = 0.4, Gpu = 0.45, NetDown = 3e6, NetUp = 4e5, Disk = 0.25;

        /// <summary>The screen's still picture: red across the grid, green down it, blue the two together - each cell a color of its own.</summary>
        static readonly byte[] Screen = MakeScreen();

        static byte[] MakeScreen()
        {
            int w = RgbManagerForMsiLaptops.Engine.ScreenSampler.GridW, h = RgbManagerForMsiLaptops.Engine.ScreenSampler.GridH;
            var g = new byte[w * h * 3];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int o = (y * w + x) * 3;
                    g[o] = (byte)(x * 255 / (w - 1)); g[o + 1] = (byte)(y * 255 / (h - 1)); g[o + 2] = (byte)((x + y) * 255 / (w + h - 2));
                }
            return g;
        }

        /// <summary>Holds every reading at the run's values (any thread; again and again: it sets what it sets).</summary>
        public static void Hold()
        {
            RgbManagerForMsiLaptops.Engine.SystemLevels.TestSet(Volume, false, Brightness);
            RgbManagerForMsiLaptops.Engine.SystemStats.TestSet(Gpu, NetDown, NetUp, Disk);
            RgbManagerForMsiLaptops.Engine.SystemIndicators.TestSet(true, false, false, false, 0);
            RgbManagerForMsiLaptops.Engine.ScreenSampler.TestGrid = Screen;
            RgbManagerForMsiLaptops.Engine.AudioCapture.TestHeld = true;
        }

        /// <summary>
        /// The machine's readings again: its samplers read it from their next pass on. The volume and the brightness are
        /// unknown until then: the held values left there would pass for the machine's.
        /// </summary>
        public static void Release()
        {
            RgbManagerForMsiLaptops.Engine.SystemLevels.TestSet(-1, false, -1);
            RgbManagerForMsiLaptops.Engine.SystemLevels.TestSet(-2, false, 0);
            RgbManagerForMsiLaptops.Engine.SystemStats.TestSet(-1, 0, 0, 0);
            RgbManagerForMsiLaptops.Engine.SystemIndicators.TestSet(false, false, false, false, -1);
            RgbManagerForMsiLaptops.Engine.ScreenSampler.TestGrid = null;
            RgbManagerForMsiLaptops.Engine.AudioCapture.TestHeld = false;
        }

        /// <summary>
        /// The hooks' state as a text, what the self-tests' sections compare before and after a
        /// test (a test that held a reading otherwise and let an exception out before it set the run's back left it for
        /// every test after it): whether each reading is held, and the fixed values of the meters and the indicators, read
        /// from the hooks' own fields - a look through a reading's getter would ask the machine where the hold is gone, and
        /// mark the costly meters asked, which the loop self-test counts. The volume's and the brightness's values are not
        /// in it: the level reader's thread, let go by a check of it, may write a reading of its own in the moment the hold
        /// comes back (its write is not under a lock), and the text would differ for nothing.
        /// </summary>
        public static string State()
        {
            var parts = new List<string>();
            Type levels = typeof(RgbManagerForMsiLaptops.Engine.SystemLevels), stats = typeof(RgbManagerForMsiLaptops.Engine.SystemStats), indicators = typeof(RgbManagerForMsiLaptops.Engine.SystemIndicators);
            parts.Add("levels held " + FieldText(levels, "_test"));
            foreach (string f in new[] { "_testMeters", "_gpu", "_disk", "_netDown", "_netUp" }) parts.Add("meters " + f + " " + FieldText(stats, f));
            foreach (string f in new[] { "_test", "_audioMuted", "_micMuted", "_touchpadOff", "_gpuState" }) parts.Add("indicators " + f + " " + FieldText(indicators, f));
            byte[] grid = RgbManagerForMsiLaptops.Engine.ScreenSampler.TestGrid;
            parts.Add("screen " + (grid == null ? "live" : ReferenceEquals(grid, Screen) ? "held" : "a picture of a test's"));
            parts.Add("sound " + (RgbManagerForMsiLaptops.Engine.AudioCapture.TestHeld ? "held" : "live"));
            return string.Join(", ", parts.ToArray());
        }

        static string FieldText(Type type, string field)
        {
            FieldInfo f = type.GetField(field, BindingFlags.NonPublic | BindingFlags.Static);
            return f == null ? "(no field " + type.Name + "." + field + ": the check reads it by name)" : Convert.ToString(f.GetValue(null), System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    /// <summary>
    /// A time limit for each part of a self-test's run (its Main's sections, Enter / Leave): a part
    /// that runs past it ends the self-test with exit code 1 and a FAIL line that names it. A check that hangs never ends
    /// otherwise - the effect self-test, given an effect fed 1e9 by a broken clamp, ran 11.7 minutes without a line, and
    /// its script waited for it without a limit. The limit is generous (the slowest part takes about a minute on the
    /// reference machine): it is there for a hang, not for a slow machine.
    /// The time a part has run is a Stopwatch's, a monotonic clock (the rule for every
    /// wait): it was the wall clock's - DateTime.UtcNow minus the part's start -, and a clock set forward meanwhile (a time
    /// sync, by hand) ended a part that ran well with "ran past its time limit", one set back let a hang run on past it.
    /// </summary>
    static class Watchdog
    {
        const int LimitSeconds = 600;
        static readonly object _gate = new object();
        static string _part;
        static readonly System.Diagnostics.Stopwatch _since = new System.Diagnostics.Stopwatch();   // how long the part has run
        static System.Threading.Thread _thread;

        /// <summary>The part that starts now (its name for the FAIL line); the watching thread starts with the first one.</summary>
        public static void Enter(string part)
        {
            lock (_gate)
            {
                _part = part; _since.Restart();
                if (_thread == null) { _thread = new System.Threading.Thread(Watch); _thread.IsBackground = true; _thread.Start(); }
            }
        }

        /// <summary>The part has ended.</summary>
        public static void Leave() { lock (_gate) _part = null; }

        static void Watch()
        {
            while (true)
            {
                System.Threading.Thread.Sleep(2000);
                string late = null;
                lock (_gate) { if (_part != null && _since.Elapsed.TotalSeconds > LimitSeconds) late = _part; }
                if (late == null) continue;
                Console.WriteLine("FAIL  " + late + ": ran past its time limit of " + LimitSeconds + " s - the self-test stops here");
                Console.Out.Flush();
                Environment.Exit(1);
            }
        }
    }
}
