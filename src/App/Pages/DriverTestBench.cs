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
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using RgbManagerForMsiLaptops.Ui;
using RgbManagerForMsiLaptops.Core;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// The driver test bench (docs/guides/light-drivers.md section 8; Settings › Developers): a full-page list of tests
    /// for one controller the app drives, each of which checks what its driver says it can do - pictures in red, green
    /// and blue, the LED order, the frame rate (600 pictures - 60 in the UI shots - at the device's own pace, at most
    /// 60 a second (FrameRate): no failure, the hand-over median below FrameStats.MedianLimitMs and its 95th percentile
    /// below FrameStats.P95LimitMs), the device's busy flag while its memory is written, a color table and a
    /// program played from the memory, the key reaction, a rescan in the middle of a stream, sleep and wake - and at
    /// the end whether every capability it declares was measured. The pictures go out as volatile frames
    /// (RenderLoop.SetDeviceFrame); the tests that write the controller's memory ask first - the color table, the program
    /// and the key reaction write theirs through RenderLoop.SetTestDesigns with inMemory, the busy test has the device
    /// write its memory once more with what it holds (ILightingDevice.Reapply: the summary named
    /// SetTestDesigns for every one). The tests that need the user's eyes ask on the page; the report comes as text (to paste) and as
    /// JSON (to save). UI thread only (the steady streams run on a worker).
    /// </summary>
    public sealed class DriverTestBench : DialogPanel
    {
        enum Result { NotRun, Running, Passed, Failed, Skipped, Incomplete }

        /// <summary>
        /// One test of the bench. Its name, why it cannot run and what came of it are sentences
        /// (RgbManagerForMsiLaptops.Engine.Sentence): the page shows them in the app's language, the report - for an
        /// issue, its headings and data English - in English. The page's translated text went into the report until
        /// then, and a Turkish bench gave a report half in Turkish.
        /// </summary>
        sealed class Test
        {
            public string Id, Description;
            public Sentence Title;            // its name (Name: as the page shows it)
            public LightCaps Measures;        // the capabilities it measures (None: none)
            public bool WritesMemory;         // asks before it runs
            public bool Optional;             // "Run all" leaves it out (sleep and wake)
            public Sentence Unavailable;      // why it cannot run on this device, or null
            public Func<Test, Task> Run;
            public Result Status;
            public readonly List<Sentence> Said = new List<Sentence>();   // what came of it, sentence by sentence
            public bool Lines;                // the sentences stand one a line (the honesty test's capabilities), else one after another
            public readonly Dictionary<string, object> Data = new Dictionary<string, object>();

            public string Name { get { return L.T(Title); } }
            /// <summary>What came of it as the page shows it, in the app's language.</summary>
            public string Detail { get { return Words(false); } }
            /// <summary>What came of it in English: the report's and the log's.</summary>
            public string English { get { return Words(true); } }

            string Words(bool english)
            {
                var parts = new List<string>();
                foreach (Sentence s in Said) parts.Add(english ? s.Text : L.T(s));
                return string.Join(Lines ? "\r\n" : " ", parts.ToArray());
            }

            /// <summary>What came of it, one sentence (what was said before goes).</summary>
            public void Say(Sentence s) { Said.Clear(); if (s != null) Said.Add(s); }
        }

        /// <summary>
        /// A list of sentences or names as one sentence, "a, b, c": each item in the app's language on the page
        /// (L.T of a sentence translates its values that are sentences), in English in the report. The pattern is made here
        /// and is the bench's own (Sentence.Joined: L.T fills it as it is). It went through the
        /// pack as a sentence's format, on the word that no such key was there: two items with a space between them are
        /// "{0} {1}", a key of the effects' summaries in the pack - its translation would have been the
        /// bench's too.
        /// </summary>
        static Sentence ListOf(IEnumerable<object> items, string glue)
        {
            var values = new List<object>(items);
            var format = new StringBuilder();
            for (int i = 0; i < values.Count; i++) { if (i > 0) format.Append(glue); format.Append('{').Append(i).Append('}'); }
            return Sentence.Joined(format.ToString(), values.ToArray());
        }

        /// <summary>
        /// A zone named in a result: its word in the app's language on the page
        /// (ZoneText.Label), its id in the report and the log - as the report's "Zones:" line and its data name the zones.
        /// The zone's word went into the English report as it was ("The LEDs lit in order: Klavye."). A sentence's value is
        /// written for what the sentence is filled with: the page's L.T gives the language's number format (L.Numbers),
        /// the report's Sentence.Text the invariant culture (as Fixed writes its decimal mark).
        /// </summary>
        sealed class ZoneName : IFormattable
        {
            readonly ZoneInfo _zone;
            public ZoneName(ZoneInfo zone) { _zone = zone; }
            public string ToString(string format, IFormatProvider provider) { return ReferenceEquals(provider, CultureInfo.InvariantCulture) ? _zone.Id : ZoneText.Label(_zone); }
        }

        /// <summary>The controller's zones as a result names them (ZoneName): "Keyboard, Matrix bar" on the page, "keyboard, bar" in the report.</summary>
        Sentence ZoneList() { return ListOf(_zones.ConvertAll(z => (object)new ZoneName(z)), ", "); }

        /// <summary>
        /// A number with a set count of decimals as a sentence's value: written with the decimal mark of what the
        /// sentence is filled with - the language's on the page (L.F gives its numbers' format), a dot in the report.
        /// </summary>
        sealed class Fixed : IFormattable
        {
            readonly double _value;
            readonly string _format;
            public Fixed(double value, string format) { _value = value; _format = format; }
            public string ToString(string format, IFormatProvider provider) { return _value.ToString(_format, provider); }
        }

        readonly RgbAppContext _app;
        readonly PackageChoice _choice;
        readonly ILightingDevice _dev;
        readonly string _key;
        readonly List<ZoneInfo> _zones;
        readonly List<Test> _tests = new List<Test>();
        Test _current;
        /// <summary>The test that runs now, or null. The page stays on it while it runs: its progress and its question belong to it.</summary>
        Test _runningTest;
        bool _running;
        volatile bool _closing;   // read by the steady streams' worker loops
        TaskCompletionSource<bool?> _answer;
        /// <summary>The key reaction test is on: the user presses keys to see them light (ProcessDialogKey).</summary>
        bool _keysPressed;
        /// <summary>
        /// UI shots: the steady streams are short (a picture run of 60 instead of 600) - and the frame rate test says so
        /// (it said "600 pictures" over a run of 60, and the guides' test took the text for the run).
        /// </summary>
        public bool Quick
        {
            get { return _quick; }
            set
            {
                _quick = value;
                Test frames = _tests.Find(x => x.Id == "frames");
                if (frames != null) frames.Description = FramesText();
            }
        }
        bool _quick;

        /// <summary>How many pictures the frame rate test sends (FramesText and RunFrames).</summary>
        int FramePictures { get { return _quick ? 60 : 600; } }

        /// <summary>
        /// The frame rate test's pace: the device's own limit (DeviceTiming.MaxFps), at most 60 a second - the
        /// loop sends no more than that since then. It was 60 a second for every device, faster than a slow one takes.
        /// </summary>
        int FrameRate
        {
            get
            {
                int fps = 60;
                DeviceTiming tm = _dev != null ? RgbAppContext.TimingOf(_dev) : null;
                if (tm != null && tm.MaxFps > 0) fps = Math.Min(60, tm.MaxFps);
                return fps;
            }
        }

        string FramesText()
        {
            return L.F("A stream at {3} a second ({2} in all). Passes when the device takes every picture: the median below {0} ms, 95% of them below {1} ms.", FrameStats.MedianLimitMs, FrameStats.P95LimitMs, FramePictures, FrameRate);
        }

        readonly Panel _left;
        readonly DarkLabel _info;
        readonly DarkListView _list;
        readonly DarkLabel _name, _desc, _state, _question, _detail;
        readonly DarkButton _run, _yes, _no;
        readonly Panel _bar;
        readonly DarkButton _runAll, _copy, _save;

        public DriverTestBench(RgbAppContext app, PackageChoice choice)
        {
            _app = app;
            _choice = choice;
            _key = choice != null && choice.Controller != null ? choice.Controller.Key : "";
            _dev = app.DeviceOfKey(_key);
            _zones = app.ZonesOfDevice(_key);
            Title = L.T("Driver test bench");
            Resizable = true;
            Size = Theme.SZ(1100, 700);
            OkButton = null;

            _left = new Panel(); _left.BackColor = Theme.Bg; Controls.Add(_left);
            _info = new DarkLabel(); _info.AutoSize = false; _info.Wrap = true; _info.Dim = true; _left.Controls.Add(_info);
            _list = new DarkListView(); _list.ShowGroups = false;
            _list.SelectedChanged += delegate
            {
                // while a test runs the page stays on it: its progress line and its question would otherwise show
                // under another test's name (the selection goes back to it)
                if (_runningTest != null) { _list.SetSelectedIndexSilent(_tests.IndexOf(_runningTest)); return; }
                ShowTest(_list.SelectedIndex >= 0 && _list.SelectedIndex < _tests.Count ? _tests[_list.SelectedIndex] : null);
            };
            Explain.Set(_list, L.T("Tests"), L.T("Click a test to see what it checks and to run it."));
            _left.Controls.Add(_list);

            _name = new DarkLabel(); _name.Bold = true; _name.FontPx = 15; _name.AutoSize = false; Controls.Add(_name);
            _desc = new DarkLabel(); _desc.AutoSize = false; _desc.Wrap = true; _desc.Dim = true; Controls.Add(_desc);
            _run = new DarkButton(L.T("Run test")); _run.Primary = true; _run.AutoSizeToText = true; _run.Click += delegate { RunOne(_current); }; Controls.Add(_run);
            Explain.Set(_run, L.T("Run test"), L.T("Runs the test shown. A test that writes the controller's memory asks first."));
            _state = new DarkLabel(); _state.AutoSize = false; _state.Wrap = true; Controls.Add(_state);
            _question = new DarkLabel(); _question.AutoSize = false; _question.Wrap = true; _question.Bold = true; Controls.Add(_question);
            _yes = new DarkButton(L.T("Yes")); _yes.AutoSizeToText = true; _yes.Click += delegate { Answer(true); }; Controls.Add(_yes);
            _no = new DarkButton(L.T("No")); _no.AutoSizeToText = true; _no.Click += delegate { Answer(false); }; Controls.Add(_no);
            // (without these the answers have nothing to say in the explain mode)
            Explain.Set(_yes, L.T("Yes"), L.T("Yes: what the question asks about happened."));
            Explain.Set(_no, L.T("No"), L.T("Answers the test's question above with no: the lights did not do what it asked about."));
            _detail = new DarkLabel(); _detail.AutoSize = false; _detail.Wrap = true; Controls.Add(_detail);

            _bar = new Panel(); _bar.BackColor = Theme.Panel; Controls.Add(_bar);
            _runAll = new DarkButton(L.T("Run all")); _runAll.AutoSizeToText = true; _runAll.Primary = true; _runAll.Click += delegate { RunAll(); }; _bar.Controls.Add(_runAll);
            Explain.Set(_runAll, L.T("Run all"), L.T("Runs every test one after another."));
            _copy = new DarkButton(L.T("Copy report")); _copy.AutoSizeToText = true; _copy.Click += delegate { Dialogs.CopyText(this, Title, ReportText(), L.T("The test report was copied to the clipboard.")); }; _bar.Controls.Add(_copy);
            Explain.Set(_copy, L.T("Copy report"), L.T("Copies the report as text."));
            _save = new DarkButton(L.T("Save report")); _save.AutoSizeToText = true; _save.Click += delegate { SaveReport(); }; _bar.Controls.Add(_save);
            Explain.Set(_save, L.T("Save report"), L.T("Saves the report as a JSON file, with the text beside it."));

            BuildTests();
            FillInfo();
            RefreshList();
            _list.SetSelectedIndexSilent(0);
            ShowTest(_tests.Count > 0 ? _tests[0] : null);
        }

        // ------------------------------------------------------------------ the tests

        LightCaps Caps { get { return _dev != null ? RgbAppContext.CapsOf(_dev) : LightCaps.None; } }   // (a Caps that throws reads as the engine reads it: frames only)

        void BuildTests()
        {
            LightCaps caps = Caps;
            bool stream = (caps & LightCaps.Stream) != 0;
            Sentence noStream = stream ? null : new Sentence("The driver says the device takes no pictures (Stream).");
            Add("zones", new Sentence("Zones red, green, blue"), L.T("Every LED shows red, then green, then blue: you say whether all of them do."), LightCaps.Stream, false, false, noStream, RunZones);
            Add("order", new Sentence("LED order"), L.T("The LEDs light one by one: you say whether they go in the zone's order."), LightCaps.Stream, false, false, noStream, RunOrder);
            Add("frames", new Sentence("Frame rate"), FramesText(), LightCaps.Stream, false, false, noStream, RunFrames);
            bool memory = (caps & (LightCaps.PersistentTable | LightCaps.DevicePrograms)) != 0;
            // it measures either kind of memory the device has (PersistentTable alone - for a device with
            // programs only its result never reached "Capability honesty")
            Add("busy", new Sentence("Busy while the memory is written"), L.T("The memory is written while pictures stream: no picture may fail. Writes the controller's memory (asked first)."), LightCaps.PersistentTable | LightCaps.DevicePrograms, true, false,
                !stream ? noStream : !memory ? new Sentence("The driver says the device has no memory the app writes.") : null, RunBusy);
            Add("table", new Sentence("Color table in the memory"), L.T("A green table plays from the memory, then the lighting comes back. Writes the controller's memory (asked first)."), LightCaps.PersistentTable, true, false,
                (caps & LightCaps.PersistentTable) == 0 ? new Sentence("The driver says the device keeps no color table (PersistentTable).") : null, RunTable);
            Add("program", new Sentence("Program in the device"), L.T("A color cycle plays from the memory, then the lighting comes back. Writes the controller's memory (asked first)."), LightCaps.DevicePrograms, true, false,
                (caps & LightCaps.DevicePrograms) == 0 ? new Sentence("The driver says the device plays no programs of its own (DevicePrograms).") : null, RunProgram);
            bool keyboard = _zones.Exists(z => z.Type == ZoneType.Keyboard);
            Add("reactive", new Sentence("Key reaction"), L.T("The controller lights the keys when pressed: you press a few and say whether they lit. Writes the controller's memory (asked first)."), LightCaps.Reactive, true, false,
                (caps & LightCaps.Reactive) == 0 ? new Sentence("The driver says the device has no key reaction of its own (Reactive).") : !keyboard ? new Sentence("The controller drives no keyboard zone here.") : null, RunReactive);
            Add("rescan", new Sentence("Rescan"), L.T("The driver looks for its controller again while pictures stream: they must go on after it."), LightCaps.None, false, false,
                !stream ? noStream : !(_dev is IRescannable) ? new Sentence("The driver has no rescan (IRescannable).") : null, RunRescan);
            Add("sleep", new Sentence("Sleep and wake (optional)"), L.T("Put the laptop to sleep and wake it: you say whether the lights are as before. \"Run all\" leaves it out."), LightCaps.None, false, true, null, RunSleep);
            Add("honesty", new Sentence("Capability honesty"), L.T("Everything the driver says it can do must have passed at least one test."), LightCaps.None, false, false, null, RunHonesty);
        }

        void Add(string id, Sentence title, string desc, LightCaps measures, bool writes, bool optional, Sentence unavailable, Func<Test, Task> run)
        {
            var t = new Test();
            t.Id = id; t.Title = title; t.Description = desc; t.Measures = measures; t.WritesMemory = writes; t.Optional = optional;
            t.Unavailable = _dev == null ? new Sentence("The app does not drive this controller.") : unavailable;
            t.Run = run;
            t.Status = t.Unavailable != null ? Result.Skipped : Result.NotRun;
            if (t.Unavailable != null) t.Say(t.Unavailable);
            _tests.Add(t);
        }

        static string StatusText(Result r)
        {
            switch (r)
            {
                case Result.Running: return L.T("Running…");
                case Result.Passed: return L.T("Passed");
                case Result.Failed: return L.T("Failed");
                case Result.Skipped: return L.T("Not for this device");
                case Result.Incomplete: return L.T("Incomplete");
                default: return L.T("Not run");
            }
        }

        // ------------------------------------------------------------------ running

        async void RunOne(Test t)
        {
            if (t == null || _running || t.Unavailable != null) return;
            if (t.WritesMemory && !Dialogs.Confirm(FindForm(), t.Name, L.T("This test writes the controller's memory, and writes the lighting from before back after it. Run it?"), L.T("Run test"), L.T("Cancel"), false)) return;
            await RunTest(t);
        }

        async void RunAll()
        {
            if (_running) return;
            bool memory = _tests.Exists(x => x.WritesMemory && x.Unavailable == null);
            bool writes = memory && Dialogs.Confirm(FindForm(), L.T("Run all"), L.T("Some of the tests write the controller's memory (and write the lighting from before back after them). Run those too?"), L.T("Run them too"), L.T("Leave them out"), false);
            foreach (Test t in _tests)
            {
                if (_closing) return;
                if (t.Unavailable != null || t.Optional || (t.WritesMemory && !writes)) continue;
                _list.SetSelectedIndexSilent(_tests.IndexOf(t));
                ShowTest(t);
                await RunTest(t);
            }
        }

        async Task RunTest(Test t)
        {
            _running = true;
            _runningTest = t;
            t.Status = Result.Running; t.Said.Clear(); t.Lines = false; t.Data.Clear();
            _app.Store.Log("Test bench: " + t.Id + " on " + _key);
            ShowResult(t);
            try { await t.Run(t); }
            catch (Exception ex) { t.Status = Result.Failed; t.Lines = false; t.Say(new Sentence("The test stopped: {0}", ex.Message)); }   // (not L.Why: the report is English)
            finally
            {
                _running = false;
                _runningTest = null;
                HideQuestion();
            }
            if (t.Status == Result.Running) t.Status = Result.Incomplete;   // closed in the middle
            string said = t.English;   // (the log is English, as the report)
            _app.Store.Log("Test bench: " + t.Id + " " + t.Status + (said.Length > 0 ? " - " + said.Replace("\r\n", " ") : ""));
            if (!_closing) ShowResult(t);
        }

        /// <summary>
        /// Shows a question under the test and waits for Yes or No (null: the page was left).
        /// Once the bench is closing, null at once and nothing shown: a test closed during one of its pauses (Task.Delay)
        /// came here after the close and waited on a question nobody could answer any more - it never ended, RunTest's end
        /// never ran and the log never said the test was Incomplete. The tests look at _closing after each pause as well.
        /// </summary>
        Task<bool?> Ask(string question)
        {
            if (_closing)
            {
                var none = new TaskCompletionSource<bool?>();
                none.SetResult(null);
                return none.Task;
            }
            _answer = new TaskCompletionSource<bool?>();
            _question.Text = question;
            _question.Visible = _yes.Visible = _no.Visible = true;
            LayoutAll();
            return _answer.Task;
        }

        void Answer(bool yes)
        {
            TaskCompletionSource<bool?> a = _answer;
            _answer = null;
            HideQuestion();
            if (a != null) a.TrySetResult(yes);
        }

        void HideQuestion()
        {
            if (_closing) return;   // a test that ends after the close (RunTest's end) leaves the closed page alone
            _question.Visible = _yes.Visible = _no.Visible = false;
            LayoutAll();
        }

        void Progress(string text)
        {
            if (_closing) return;
            _state.Text = text;
            _state.TextColor = null;
            LayoutAll();
        }

        // ------------------------------------------------------------------ pictures (volatile frames by LED id)

        /// <summary>Every LED of the controller's zones, in zone order, as many as one frame carries.</summary>
        int[] AllIds()
        {
            var ids = new List<int>();
            foreach (ZoneInfo z in _zones) foreach (LedPoint p in z.Leds) if (!ids.Contains(p.Id)) ids.Add(p.Id);
            int max = MaxFrame;
            if (max > 0 && ids.Count > max) ids.RemoveRange(max, ids.Count - max);
            return ids.ToArray();
        }

        int MaxFrame { get { DeviceTiming tm = _dev != null ? RgbAppContext.TimingOf(_dev) : null; return tm != null ? tm.MaxFrameLeds : 0; } }

        void Picture(int[] ids, byte[] rgb) { _app.Loop.SetDeviceFrame(_key, ids, rgb); }

        void EndPicture() { _app.Loop.SetDeviceFrame(_key, null, null); }

        static byte[] Fill(int n, int r, int g, int b)
        {
            var rgb = new byte[n * 3];
            for (int i = 0; i < n; i++) { rgb[i * 3] = (byte)r; rgb[i * 3 + 1] = (byte)g; rgb[i * 3 + 2] = (byte)b; }
            return rgb;
        }

        /// <summary>A picture of the i-th step of a run: a hue that moves along the LEDs (every picture differs from the last).</summary>
        static byte[] Moving(int n, int step)
        {
            var rgb = new byte[n * 3];
            for (int i = 0; i < n; i++)
            {
                double h = ((i * 7 + step * 11) % 360) / 60.0;
                int sector = (int)h % 6; double f = h - Math.Floor(h);
                int up = (int)(255 * f), down = 255 - up;
                int r = 0, g = 0, b = 0;
                switch (sector) { case 0: r = 255; g = up; break; case 1: r = down; g = 255; break; case 2: g = 255; b = up; break; case 3: g = down; b = 255; break; case 4: r = up; b = 255; break; default: r = 255; b = down; break; }
                rgb[i * 3] = (byte)r; rgb[i * 3 + 1] = (byte)g; rgb[i * 3 + 2] = (byte)b;
            }
            return rgb;
        }

        string ZoneNames()
        {
            var names = new List<string>();
            foreach (ZoneInfo z in _zones) names.Add(ZoneText.Label(z));
            return string.Join(", ", names.ToArray());
        }

        // ------------------------------------------------------------------ the tests themselves

        async Task RunZones(Test t)
        {
            int[] ids = AllIds();
            string[] questions = { L.T("Are all the lights red now - every one of them?"), L.T("Are all the lights green now - every one of them?"), L.T("Are all the lights blue now - every one of them?") };
            int[][] colors = { new[] { 255, 0, 0 }, new[] { 0, 255, 0 }, new[] { 0, 0, 255 } };
            string[] names = { "red", "green", "blue" };
            var wrong = new List<Sentence>();
            try
            {
                for (int c = 0; c < 3; c++)
                {
                    // the zones first, as a list: "{1} bölgesinin" (of the zone) was said of every
                    // zone of the controller at once ("Matrix bar, Kapak logosu bölgesinin 53 LED'i")
                    Progress(L.F("{0}: {1}, color {2} of 3.", ZoneNames(), L.Count(ids.Length, "1 LED", "{0} LEDs"), c + 1));   // (a controller of one LED read "1 LEDs")
                    Picture(ids, Fill(ids.Length, colors[c][0], colors[c][1], colors[c][2]));
                    await Task.Delay(300);
                    if (_closing) return;   // closed during the pause: Incomplete (RunTest)
                    bool? a = await Ask(questions[c]);
                    if (a == null) return;
                    t.Data[names[c]] = a.Value;   // the report's data by the English words
                    if (!a.Value) wrong.Add(new Sentence(names[c]));   // the page's text in the user's language ("red, blue" in Turkish) - the report's in English
                }
            }
            finally { EndPicture(); }
            t.Data["leds"] = ids.Length;
            t.Status = wrong.Count == 0 ? Result.Passed : Result.Failed;
            // a controller of one LED read "1 LEDs"
            t.Say(wrong.Count == 0
                ? (ids.Length == 1 ? new Sentence("1 LED showed red, green and blue.") : new Sentence("{0} LEDs showed red, green and blue.", ids.Length))
                : new Sentence("Not right: {0}", ListOf(wrong, ", ")));
        }

        async Task RunOrder(Test t)
        {
            var wrong = new List<object>();   // the zones that were not in order (ZoneName: the word on the page, the id in the report)
            int max = MaxFrame > 0 ? MaxFrame : LedFinder.DefaultFrameLeds;
            foreach (ZoneInfo z in _zones)
            {
                string zn = ZoneText.Label(z);
                try
                {
                    int prev = -1;
                    for (int i = 0; i < z.Leds.Length; i++)
                    {
                        if (_closing) return;
                        if (i % 10 == 0) Progress(L.F("{0}: LED {1} of {2}.", zn, i + 1, z.Leds.Length));
                        byte[] rgb;
                        int[] ids = LedFinder.Frame(new[] { z.Leds[i].Id }, prev >= 0 ? new[] { prev } : null, null, max, new[] { 255, 255, 255 }, out rgb);
                        Picture(ids, rgb);
                        prev = z.Leds[i].Id;
                        await Task.Delay(z.Leds.Length > 60 ? 70 : 150);
                        if (_closing) return;   // closed during the pause - the last LED's too
                    }
                }
                finally { EndPicture(); }
                // the zone's word inside the sentence: its row label (zn) put a capital in the
                // middle of it ("go through Lid logo one LED after another")
                bool? a = await Ask(L.F("Did the light go through the {0} one LED after another, in order - a keyboard row by row from its top left, a strip from its left end?", ZoneText.InSentence(z)));
                if (a == null) return;
                t.Data[z.Id] = a.Value;
                if (!a.Value) wrong.Add(new ZoneName(z));
            }
            t.Status = wrong.Count == 0 ? Result.Passed : Result.Failed;
            t.Say(wrong.Count == 0 ? new Sentence("The LEDs lit in order: {0}.", ZoneList()) : new Sentence("Not in order: {0}", ListOf(wrong, ", ")));
        }

        async Task RunFrames(Test t)
        {
            int[] ids = AllIds();
            int n = FramePictures, rate = FrameRate;
            _app.Loop.TakeDeviceFrameTimes(_key);   // what came before is not this run's
            Progress(L.F("{0} pictures at {1} a second…", n, rate));
            double seconds = 0;
            await Task.Run(delegate
            {
                var sw = Stopwatch.StartNew();
                for (int i = 0; i < n && !_closing; i++)
                {
                    double due = i * 1000.0 / rate;
                    while (sw.Elapsed.TotalMilliseconds < due) Thread.Sleep(1);
                    Picture(ids, Moving(ids.Length, i));
                }
                seconds = sw.Elapsed.TotalSeconds;
                Thread.Sleep(150);   // the last pictures reach the device before the run ends
            });
            // the times are taken while the pictures are still on: the loop drops them when the pictures end
            // - the same in the busy and the rescan tests
            double[] times = _app.Loop.TakeDeviceFrameTimes(_key);
            EndPicture();
            // cut off by the page closing: the test stays unfinished - Incomplete (RunTest) - where it was judged on the pictures it
            // had sent (48 of 600 could pass); the same after the busy and the rescan tests' streams
            if (_closing) return;
            FrameStats s = FrameStats.Of(times);
            t.Data["pictures"] = n; t.Data["seconds"] = Math.Round(seconds, 2); t.Data["sent"] = s.Sent; t.Data["failed"] = s.Failed;
            t.Data["medianMs"] = Math.Round(s.Median, 2); t.Data["p95Ms"] = Math.Round(s.P95, 2); t.Data["maxMs"] = Math.Round(s.Max, 2);
            t.Status = s.Passes ? Result.Passed : Result.Failed;
            // the numbers as the language writes them ("1,0 sn'de"): they had a dot in every language -
            // on the page; the report writes them with a dot (Fixed)
            var said = new Sentence("{0} pictures in {1} s: {2} went out, {3} failed; hand-over median {4} ms, 95% {5} ms, longest {6} ms.",
                n, new Fixed(seconds, "0.0"), s.Sent, s.Failed, new Fixed(s.Median, "0.00"), new Fixed(s.P95, "0.00"), new Fixed(s.Max, "0.00"));
            // one text of the pack with the result, not a sentence joined to it by a space
            t.Say(s.Sent == 0 ? new Sentence("{0} No picture reached the device.", said) : said);
        }

        async Task RunBusy(Test t)
        {
            int[] ids = AllIds();
            ILightingDevice d = _dev;
            _app.Loop.TakeDeviceFrameTimes(_key);
            Progress(L.T("Streaming; the memory is written after half a second…"));
            bool busySeen = false; double busyStart = -1, busyEnd = -1;
            string error = null;   // why the write failed: the result says it, as the rescan test's does
            await Task.Run(delegate
            {
                var sw = Stopwatch.StartNew();
                int step = 0; bool written = false;
                while (sw.ElapsedMilliseconds < 3000 && !_closing)
                {
                    if (sw.ElapsedMilliseconds >= step * 33) { Picture(ids, Moving(ids.Length, step)); step++; }
                    if (!written && sw.ElapsedMilliseconds >= 500) { written = true; try { d.Reapply(); } catch (Exception ex) { error = ex.Message; } }
                    bool b = RgbAppContext.BusyOf(d);
                    double now = sw.Elapsed.TotalMilliseconds;
                    if (b) { busySeen = true; if (busyStart < 0) busyStart = now; busyEnd = -1; }
                    else if (busyStart >= 0 && busyEnd < 0) busyEnd = now;
                    Thread.Sleep(2);
                }
                Thread.Sleep(150);
            });
            double[] times = _app.Loop.TakeDeviceFrameTimes(_key);   // (while the pictures are on: RunFrames)
            EndPicture();
            if (_closing) return;   // cut off by the page closing: Incomplete (RunTest)
            FrameStats s = FrameStats.Of(times);
            double busyMs = busyStart >= 0 && busyEnd > busyStart ? busyEnd - busyStart : 0;
            t.Data["busySeen"] = busySeen; t.Data["busyMs"] = Math.Round(busyMs); t.Data["sent"] = s.Sent; t.Data["failed"] = s.Failed;
            if (error != null) t.Data["error"] = error;
            t.Status = error == null && busySeen && s.Sent > 0 && s.Failed == 0 ? Result.Passed : Result.Failed;
            // each result one text of the pack, its numbers inside it: the two sentences were joined with a
            // space by hand, which a language that puts no space between sentences (Chinese, Japanese) does not write.
            // A write that failed - the driver's Reapply threw - is the result: the memory was never
            // written, and the test said only that the device never said it was busy (RunTest logs the result).
            // The pictures are counted after a label: a count of one read "1 pictures".
            t.Say(error != null
                ? new Sentence("The memory write failed ({0}). Pictures that went out: {1}, failed: {2}.", error, s.Sent, s.Failed)
                : busySeen
                ? new Sentence("The device said it was busy for {0} ms. Pictures that went out: {1}, failed: {2}.", Math.Round(busyMs), s.Sent, s.Failed)
                : new Sentence("The device never said it was busy. Pictures that went out: {0}, failed: {1}.", s.Sent, s.Failed));
        }

        /// <summary>A design written into the memory of the controller's zones for a while (the bench's memory tests), then the lighting from before.</summary>
        async Task<bool?> InMemory(string effectId, Dictionary<string, object> prm, bool keyboardOnly, string question, Test t)
        {
            var designs = new Dictionary<string, DeviceDesign>(StringComparer.Ordinal);
            foreach (ZoneInfo z in _zones)
            {
                if (keyboardOnly && z.Type != ZoneType.Keyboard) continue;
                DeviceDesign d = DeviceDesign.Single(effectId, prm != null ? new Dictionary<string, object>(prm) : new Dictionary<string, object>());
                d.Mode = RenderMode.Hardware;
                d.IgnoresMaster = true;   // the lights off must not hide the test
                designs[z.Id] = d;
            }
            try
            {
                _app.Loop.SetTestDesigns(designs, true);
                Progress(L.T("Writing the controller's memory…"));
                await Task.Delay(1800);
                if (_closing) return null;   // closed while the memory was written: Incomplete (RunTest)
                t.Data["modes"] = Modes();
                _zonesNow = ZonesNow();
                Progress(L.T(new Sentence("Zones now: {0}.", _zonesNow)));
                return await Ask(question);
            }
            finally
            {
                _app.Loop.SetTestDesigns(null);
                Progress(L.T("The lighting from before is written back."));
            }
        }

        /// <summary>The zones' modes of the last memory test (ZonesNow): its result names them (set before the test asks, so before any result).</summary>
        Sentence _zonesNow;

        /// <summary>What the loop does with the controller's zones now, from its stats, for the report's data: by zone id and mode ("keyboard hardware").</summary>
        string Modes()
        {
            var parts = new List<string>();
            foreach (KeyValuePair<ZoneInfo, string> zm in ZoneModes()) parts.Add(zm.Key.Id + " " + zm.Value);
            return string.Join(", ", parts.ToArray());
        }

        /// <summary>
        /// The same for the result: by the zone's word and what the mode means ("Keyboard (from the memory)") -
        /// the page showed the raw ids and the English mode words ("Bölgeler şimdi: bar hardware"); a
        /// sentence, so that the report has the mode words in English - and the zones by their ids (ZoneName).
        /// </summary>
        Sentence ZonesNow()
        {
            var parts = new List<Sentence>();
            // a zone and its mode: the bench's own pattern (Sentence.Joined - "{0} ({1})" is the effects' summaries' key in
            // the pack)
            foreach (KeyValuePair<ZoneInfo, string> zm in ZoneModes()) parts.Add(Sentence.Joined("{0} ({1})", new ZoneName(zm.Key), ModeWord(zm.Value)));
            return ListOf(parts, ", ");
        }

        /// <summary>The controller's zones the loop's stats name, each with its mode there.</summary>
        List<KeyValuePair<ZoneInfo, string>> ZoneModes()
        {
            var list = new List<KeyValuePair<ZoneInfo, string>>();
            RenderStats st = _app.Loop.Stats;
            if (st != null)
                foreach (DeviceStats ds in st.Devices)
                    for (int i = 0; i < ds.ZoneIds.Length; i++)
                    {
                        string id = ds.ZoneIds[i];
                        ZoneInfo zone = _zones.Find(z => z.Id == id);
                        if (zone != null) list.Add(new KeyValuePair<ZoneInfo, string>(zone, ds.Modes[i]));
                    }
            return list;
        }

        /// <summary>A zone mode of the loop's stats ("hardware", "software", "off") as the page says it.</summary>
        static Sentence ModeWord(string mode)
        {
            switch (mode)
            {
                case "hardware": return new Sentence("from the memory");
                case "software": return new Sentence("streamed");
                case "off": return new Sentence("off");
                default: return Sentence.Plain(mode);
            }
        }

        async Task RunTable(Test t)
        {
            var prm = new Dictionary<string, object>(); prm["color"] = "#00ff00";
            bool? a = await InMemory("static", prm, false, L.T("Are the lights green now - played from the controller's memory?"), t);
            if (a == null) return;
            t.Data["green"] = a.Value;
            t.Status = a.Value ? Result.Passed : Result.Failed;
            // one text with the zones in it, as the frame test's result (not two sentences joined by hand)
            t.Say(a.Value ? new Sentence("The color table showed green. Zones: {0}.", _zonesNow) : new Sentence("The color table did not show green. Zones: {0}.", _zonesNow));
        }

        async Task RunProgram(Test t)
        {
            bool? a = await InMemory("colorCycle", null, false, L.T("Do the lights cycle through colors by themselves now?"), t);
            if (a == null) return;
            t.Data["cycles"] = a.Value;
            t.Status = a.Value ? Result.Passed : Result.Failed;
            // one text with the zones in it, as the color table's result
            t.Say(a.Value ? new Sentence("The program played in the device. Zones: {0}.", _zonesNow) : new Sentence("The program did not play. Zones: {0}.", _zonesNow));
        }

        async Task RunReactive(Test t)
        {
            bool? a;
            _keysPressed = true;
            try { a = await InMemory("hwReactive", null, true, L.T("Press a few keys: does each one light up when it is pressed?"), t); }
            finally { _keysPressed = false; }
            if (a == null) return;
            t.Data["reacts"] = a.Value;
            t.Status = a.Value ? Result.Passed : Result.Failed;
            t.Say(a.Value ? new Sentence("The keys lit when pressed.") : new Sentence("The keys did not light when pressed."));
        }

        async Task RunRescan(Test t)
        {
            var r = _dev as IRescannable;
            int[] ids = AllIds();
            _app.Loop.TakeDeviceFrameTimes(_key);
            Progress(L.T("Streaming; the driver looks for its controller again after a second…"));
            double[] before = null;
            double rescanMs = -1;
            string error = null;
            await Task.Run(delegate
            {
                var sw = Stopwatch.StartNew();
                int step = 0; bool done = false;
                while (sw.ElapsedMilliseconds < 4000 && !_closing)
                {
                    if (sw.ElapsedMilliseconds >= step * 33) { Picture(ids, Moving(ids.Length, step)); step++; }
                    if (!done && sw.ElapsedMilliseconds >= 1000)
                    {
                        done = true;
                        before = _app.Loop.TakeDeviceFrameTimes(_key);
                        var w = Stopwatch.StartNew();
                        try { r.Rescan(); } catch (Exception ex) { error = ex.Message; }
                        rescanMs = w.Elapsed.TotalMilliseconds;
                    }
                    Thread.Sleep(2);
                }
                Thread.Sleep(150);
            });
            double[] after = _app.Loop.TakeDeviceFrameTimes(_key);   // (while the pictures are on: RunFrames)
            EndPicture();
            if (_closing) return;   // cut off by the page closing: Incomplete (RunTest)
            FrameStats b = FrameStats.Of(before), a = FrameStats.Of(after);
            // the last pictures of the run tell whether the stream went on
            int lastOk = 0, last = Math.Min(10, after.Length);
            for (int i = after.Length - last; i < after.Length; i++) if (after[i] >= 0) lastOk++;
            t.Data["rescanMs"] = Math.Round(rescanMs); t.Data["before"] = b.Sent; t.Data["beforeFailed"] = b.Failed; t.Data["after"] = a.Sent; t.Data["afterFailed"] = a.Failed;
            if (error != null) t.Data["error"] = error;
            t.Status = error == null && last > 0 && lastOk == last ? Result.Passed : Result.Failed;
            // the pictures counted after a label (a count of one read "1 pictures"), and the rescan's
            // error in one text of the pack with the result - it was a sentence joined by a space
            var said = new Sentence("The rescan took {0} ms. Pictures before it: {1} ({2} failed), after it: {3} ({4} failed); of the last {5}, {6} went through.",
                Math.Round(rescanMs), b.Sent, b.Failed, a.Sent, a.Failed, last, lastOk);
            t.Say(error != null ? new Sentence("{0} The rescan failed: {1}", said, error) : said);
        }

        async Task RunSleep(Test t)
        {
            Progress(L.T("Put the laptop to sleep now (Start › Power › Sleep), wake it and come back to this page."));
            bool? a = await Ask(L.T("After the wake: are the lights as they were before?"));
            if (a == null) return;
            t.Data["back"] = a.Value;
            t.Status = a.Value ? Result.Passed : Result.Failed;
            t.Say(a.Value ? new Sentence("The lights came back after the wake.") : new Sentence("The lights did not come back after the wake."));
        }

        Task RunHonesty(Test t)
        {
            LightCaps caps = Caps;
            var lines = new List<Sentence>();
            bool failed = false, open = false;
            foreach (LightCaps c in new[] { LightCaps.Stream, LightCaps.PersistentTable, LightCaps.DevicePrograms, LightCaps.Reactive, LightCaps.StandbyPrograms, LightCaps.RawReports })
            {
                if ((caps & c) == 0) continue;
                List<Test> by = _tests.FindAll(x => (x.Measures & c) != 0 && x != t);
                // the tests that cannot run on this device measure nothing here: they counted as "not run
                // yet", and the honesty test stayed unfinished for good (a driver declaring Reactive on a controller without a
                // keyboard zone) - such a capability is "not measured here", with the tests' reasons
                List<Test> can = by.FindAll(x => x.Unavailable == null);
                // what came of it as a sentence (the page in the app's language, the report in English)
                // and, for the report's data, in English with the tests' ids ("passed: zones, order") - the page's
                // translated sentence went into the data
                Sentence what;
                string data;
                if (by.Count == 0)
                {
                    what = c == LightCaps.StandbyPrograms ? new Sentence("not measured here (it needs the display off)") : new Sentence("not measured here (the raw command console is used by hand)");
                    data = "not measured here";
                }
                else if (can.Count == 0)
                {
                    var why = new List<Sentence>();
                    foreach (Test x in by) if (!why.Exists(s => s.Format == x.Unavailable.Format)) why.Add(x.Unavailable);
                    what = new Sentence("not measured here: {0}", ListOf(why, " "));
                    data = "not measured here";
                }
                else
                {
                    Result state = can.Exists(x => x.Status == Result.Failed) ? Result.Failed : can.Exists(x => x.Status == Result.Passed) ? Result.Passed : Result.NotRun;
                    List<Test> named = state == Result.NotRun ? can : can.FindAll(x => x.Status == state);
                    Sentence names = ListOf(named.ConvertAll(x => x.Title), ", ");
                    if (state == Result.Failed) { failed = true; what = new Sentence("failed: {0}", names); data = "failed: "; }
                    else if (state == Result.Passed) { what = new Sentence("passed: {0}", names); data = "passed: "; }
                    else { open = true; what = new Sentence("not run yet: {0}", names); data = "not run yet: "; }
                    data += string.Join(", ", named.ConvertAll(x => x.Id).ToArray());
                }
                // a capability and what came of it: the bench's own pattern (Sentence.Joined)
                lines.Add(Sentence.Joined("{0}: {1}", c.ToString(), what));
                t.Data[c.ToString()] = data;
            }
            t.Status = failed ? Result.Failed : open ? Result.Incomplete : Result.Passed;
            t.Lines = lines.Count > 0;
            t.Said.Clear();
            if (lines.Count == 0) t.Said.Add(new Sentence("The driver declares no capability."));
            else t.Said.AddRange(lines);
            var done = new TaskCompletionSource<bool>();
            done.SetResult(true);
            return done.Task;
        }

        // ------------------------------------------------------------------ the report

        void FillInfo()
        {
            var sb = new StringBuilder();
            sb.Append(HardwareText.DriverName(_choice)).Append("\r\n").Append(_key);
            if (_dev != null)
            {
                DeviceTiming tm = RgbAppContext.TimingOf(_dev);
                sb.Append("\r\n").Append(L.T("Declares:")).Append(' ').Append(Caps);
                if (tm != null)
                {
                    // one sentence each: a limit of 0 means "not known", a keep-alive of 0 "never" (a MaxFps of 0
                    // read "Up to 0 pictures a second" - the loop takes it for no limit)
                    sb.Append("\r\n").Append(tm.MaxFps > 0 ? L.Count(tm.MaxFps, "Up to 1 picture a second.", "Up to {0} pictures a second.") : L.T("The driver names no limit of pictures a second.")).Append(' ');
                    sb.Append(tm.MaxFrameLeds > 0 ? L.Count(tm.MaxFrameLeds, "1 LED a picture.", "{0} LEDs a picture.") : L.T("The driver names no limit of LEDs a picture.")).Append(' ');
                    sb.Append(tm.FrameKeepAliveSeconds > 0 ? L.F("An unchanged picture is sent again after {0} s.", L.Num(tm.FrameKeepAliveSeconds, "0.#")) : L.T("An unchanged picture is not sent again."));
                }
                sb.Append("\r\n").Append(L.T("Zones:")).Append(' ').Append(ZoneNames());
            }
            else sb.Append("\r\n").Append(L.T("The app does not drive this controller: install its device package first (the LED mapping tool makes one)."));
            _info.Text = sb.ToString();
        }

        string ReportText()
        {
            var sb = new StringBuilder();
            MachineIdentity m = _app.Machine;
            // the app's name from its one constant (Installer.AppName), here and in the JSON report
            sb.AppendLine("Driver test bench - " + Installer.AppName + " " + Installer.Version + ", " + DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
            FoundController c = _choice != null ? _choice.Controller : null;
            sb.AppendLine("Controller: " + (c != null && c.Driver != null ? c.Driver.Name + " " + c.Driver.Version : "?") + " - " + _key);
            if (_choice != null && _choice.Package != null) sb.AppendLine("Device package: " + _choice.Package.Id + " " + _choice.Package.Version);
            if (_dev != null)
            {
                DeviceTiming tm = RgbAppContext.TimingOf(_dev);
                sb.AppendLine("Device: " + RgbAppContext.NameOf(_dev) + "; caps " + Caps + (tm != null ? "; " + (tm.MaxFps > 0 ? tm.MaxFps + " fps" : "no fps limit known") + ", " + (tm.MaxFrameLeds > 0 ? tm.MaxFrameLeds + " LEDs a frame" : "no LED limit a frame known")
                    + ", keep-alive " + (tm.FrameKeepAliveSeconds > 0 ? tm.FrameKeepAliveSeconds.ToString(CultureInfo.InvariantCulture) + " s" : "none") : ""));
                var zs = new List<string>();
                foreach (ZoneInfo z in _zones) zs.Add(z.Id + " (" + z.Leds.Length + " LEDs)");
                sb.AppendLine("Zones: " + string.Join(", ", zs.ToArray()));
            }
            if (m != null) sb.AppendLine("Machine: " + m);
            sb.AppendLine("Tests:");
            foreach (Test t in _tests)
            {
                string said = t.English;   // the report in English, as its headings: the page's words went in
                sb.AppendLine("  [" + t.Status + "] " + t.Id + (said.Length > 0 ? " - " + said.Replace("\r\n", "; ") : ""));
            }
            return sb.ToString().TrimEnd();
        }

        Dictionary<string, object> ReportJson()
        {
            var root = new Dictionary<string, object>();
            root["app"] = Installer.AppName;   // the app's name from its one constant
            root["version"] = Installer.Version;
            root["date"] = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
            FoundController c = _choice != null ? _choice.Controller : null;
            var ctl = new Dictionary<string, object>();
            ctl["key"] = _key;
            ctl["driver"] = c != null ? c.DriverId : "";
            ctl["driverVersion"] = c != null && c.Driver != null ? c.Driver.Version : "";
            ctl["package"] = _choice != null && _choice.Package != null ? _choice.Package.Id + " " + _choice.Package.Version : "";
            ctl["caps"] = Caps.ToString();
            DeviceTiming tm = _dev != null ? RgbAppContext.TimingOf(_dev) : null;
            if (tm != null)
            {
                // what the driver says about its pace, beside what the frame rate test measured
                var tj = new Dictionary<string, object>();
                tj["maxFps"] = tm.MaxFps; tj["maxFrameLeds"] = tm.MaxFrameLeds; tj["keepAliveSeconds"] = tm.FrameKeepAliveSeconds;
                ctl["timing"] = tj;
            }
            var zs = new List<object>();
            foreach (ZoneInfo z in _zones) { var zd = new Dictionary<string, object>(); zd["id"] = z.Id; zd["type"] = z.Type.ToString(); zd["leds"] = z.Leds.Length; zs.Add(zd); }
            ctl["zones"] = zs;
            root["controller"] = ctl;
            MachineIdentity m = _app.Machine;
            if (m != null) { var md = new Dictionary<string, object>(); md["board"] = m.Board; md["product"] = m.Product; md["family"] = m.Family; root["machine"] = md; }
            var tests = new List<object>();
            foreach (Test t in _tests)
            {
                var td = new Dictionary<string, object>();
                td["id"] = t.Id; td["status"] = t.Status.ToString(); td["detail"] = t.English;   // English, as the text report
                if (t.Data.Count > 0) td["data"] = new Dictionary<string, object>(t.Data);
                tests.Add(td);
            }
            root["tests"] = tests;
            return root;
        }

        const string JsonKind = "JSON";   // what the file dialog calls the file: the same in every language

        void SaveReport()
        {
            string file = Dialogs.SaveFile(FindForm(), L.T("Save report"), JsonKind, ".json", "test-bench-" + (_choice != null && _choice.Controller != null ? _choice.Controller.DriverId : "controller") + "-" + DateTime.Now.ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture) + ".json");
            if (file == null) return;
            try
            {
                string said = WriteReport(file, delegate(string text)
                {
                    return Dialogs.Confirm(FindForm(), L.T("Save report"), L.F("A file {0} is there already. Replace it with the report's text version?", Path.GetFileName(text)), L.T("Replace"), L.T("Keep it"), false);
                });
                _app.Store.Log("Test bench: report saved to " + file);
                Dialogs.Message(FindForm(), L.T("Save report"), said);
            }
            catch (Exception ex) { Dialogs.Message(FindForm(), L.T("Save report"), L.T("The report could not be saved:") + " " + L.Why(ex)); }
        }

        /// <summary>
        /// Writes the report as JSON at jsonPath and as text beside it (TextBeside), and says what was written.
        /// A file of the text's name already there is replaced only when replaceText says so (it is asked with the
        /// file's path): the save dialog asked about the JSON alone, and the text beside it was written over unasked - and the
        /// message named the JSON only.
        /// </summary>
        string WriteReport(string jsonPath, Func<string, bool> replaceText)
        {
            File.WriteAllText(jsonPath, PackageJson.Write(ReportJson()), new UTF8Encoding(false));
            string text = TextBeside(jsonPath);
            if (File.Exists(text) && !replaceText(text)) return L.F("The report was saved to\r\n{0}\r\nThe file beside it, {1}, was left as it was.", jsonPath, Path.GetFileName(text));
            File.WriteAllText(text, ReportText().Replace("\r\n", "\n").Replace("\n", "\r\n"), new UTF8Encoding(false));
            return L.F("The report was saved to\r\n{0}\r\nand its text version to\r\n{1}", jsonPath, text);
        }

        /// <summary>
        /// Where the text version of a report saved as jsonPath goes: beside it, with ".txt" in place of its extension -
        /// and never over it. A name typed with ".txt" is kept by the save dialog, and the
        /// text was written over the JSON just saved under it; then it gets a ".txt" of its own.
        /// </summary>
        static string TextBeside(string jsonPath)
        {
            string text = Path.ChangeExtension(jsonPath, ".txt");
            return string.Equals(text, jsonPath, StringComparison.OrdinalIgnoreCase) ? jsonPath + ".txt" : text;
        }

        // ------------------------------------------------------------------ the page

        void RefreshList()
        {
            var items = new List<ListItem>();
            foreach (Test t in _tests)
            {
                var it = new ListItem(t.Name, StatusText(t.Status), t, null);
                it.Muted = t.Unavailable != null;
                items.Add(it);
            }
            int sel = _list.SelectedIndex;
            _list.SetItems(items);
            _list.SetSelectedIndexSilent(sel);
        }

        void ShowTest(Test t)
        {
            _current = t;
            ShowResult(t);
        }

        void ShowResult(Test t)
        {
            RefreshList();
            if (t != _current) return;
            _name.Text = t != null ? t.Name : "";
            _desc.Text = t != null ? t.Description : "";
            _run.Enabled = t != null && t.Unavailable == null && !_running;
            _runAll.Enabled = !_running;
            if (t != null)
            {
                _state.Text = StatusText(t.Status);
                _state.TextColor = t.Status == Result.Passed ? (Color?)Theme.Ok : t.Status == Result.Failed ? (Color?)Theme.Danger : null;
                _detail.Text = t.Detail;
            }
            LayoutAll();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); LayoutAll(); }

        protected override void OnShownDialog() { HideQuestion(); LayoutAll(); }

        void LayoutAll()
        {
            if (_left == null || _bar == null) return;
            int w = ClientSize.Width, h = ClientSize.Height;
            if (w < 200 || h < 200) return;
            int pad = Theme.S(16), gap = Theme.S(8), barH = Theme.S(48), lw = Theme.S(330);
            _bar.SetBounds(0, h - barH, w, barH);
            int bx = pad, cy = barH / 2;
            _runAll.Location = new Point(bx, cy - _runAll.Height / 2);
            _save.Location = new Point(w - pad - _save.Width, cy - _save.Height / 2);
            _copy.Location = new Point(_save.Left - gap - _copy.Width, cy - _copy.Height / 2);
            _left.SetBounds(0, 0, lw, h - barH);
            int iw = lw - pad * 2;
            int ih = UiUtil.MeasureWrap(_info.Text, Theme.Body, iw).Height + Theme.S(4);
            _info.SetBounds(pad, Theme.S(4), iw, ih);
            _list.SetBounds(pad, _info.Bottom + gap, iw, Math.Max(Theme.S(80), _left.Height - _info.Bottom - gap - pad));
            int x = lw + gap, rw = Math.Max(Theme.S(200), w - x - pad), y = Theme.S(4);
            _name.SetBounds(x, y, rw, Theme.S(26)); y += Theme.S(30);
            int dh = UiUtil.MeasureWrap(_desc.Text, Theme.Body, rw).Height + Theme.S(4);
            _desc.SetBounds(x, y, rw, dh); y += dh + gap;
            _run.Location = new Point(x, y);
            _state.SetBounds(_run.Right + Theme.S(14), y + (_run.Height - Theme.S(22)) / 2, Math.Max(40, x + rw - _run.Right - Theme.S(14)), UiUtil.MeasureWrap(_state.Text, Theme.Body, Math.Max(40, x + rw - _run.Right - Theme.S(14))).Height + Theme.S(4));
            y = Math.Max(_run.Bottom, _state.Bottom) + Theme.S(14);
            if (_question.Visible)
            {
                int qh = UiUtil.MeasureWrap(_question.Text, Theme.Font(13, FontStyle.Bold), rw).Height + Theme.S(4);
                _question.SetBounds(x, y, rw, qh); y += qh + gap;
                _yes.Location = new Point(x, y); _no.Location = new Point(_yes.Right + gap, y);
                y += _yes.Height + Theme.S(14);
            }
            int deh = UiUtil.MeasureWrap(_detail.Text, Theme.Body, rw).Height + Theme.S(4);
            _detail.SetBounds(x, y, rw, Math.Max(Theme.S(20), Math.Min(deh, h - barH - y - pad)));
        }

        /// <summary>
        /// While the key reaction test asks for key presses, a key pressed is one of them, not a command: every key without
        /// Ctrl or Alt goes nowhere in the bench while the test waits (the question is answered with the mouse; Alt+F4 and
        /// the like still work, and so does the bench's close button). Esc - a key one presses to see it
        /// light, on the reference keyboard the one with the Fn lock's light - closed the bench and left the test unfinished.
        /// The class: ShowResult disables Run and Run all as the test starts, the focus moves on to
        /// "Copy report", and Space or Enter pressed to see a key light copied the report over the user's clipboard.
        /// </summary>
        protected override bool ProcessCmdKey(Keys keyData)
        {
            if (_keysPressed && (keyData & (Keys.Control | Keys.Alt)) == 0) return true;
            return base.ProcessCmdKey(keyData);
        }

        protected override bool OnClosing()
        {
            // a test in the middle of a run: its pictures and memory designs end with it
            _closing = true;
            TaskCompletionSource<bool?> a = _answer;
            _answer = null;
            if (a != null) a.TrySetResult(null);
            try { EndPicture(); } catch { }
            try { _app.Loop.SetTestDesigns(null); } catch { }
            return true;
        }

        // ------------------------------------------------------------------ UI shots and tests

        /// <summary>UI shots: runs the tests that ask nothing and write no memory (frame rate, rescan, honesty), one after another.</summary>
        public async Task TestRunAutomatic()
        {
            foreach (Test t in _tests)
            {
                if (t.Unavailable != null || t.WritesMemory || t.Optional) continue;
                if (t.Id != "frames" && t.Id != "rescan" && t.Id != "honesty") continue;
                _list.SetSelectedIndexSilent(_tests.IndexOf(t));
                ShowTest(t);
                await RunTest(t);
            }
        }

        /// <summary>UI shots: a line per test ("frames Failed").</summary>
        public string TestResults()
        {
            var parts = new List<string>();
            foreach (Test t in _tests) parts.Add(t.Id + " " + t.Status);
            return string.Join(", ", parts.ToArray());
        }

        /// <summary>UI shots: the report as text.</summary>
        public string TestReport() { return ReportText(); }

        /// <summary>UI shots: selects a test by its id.</summary>
        public void TestSelect(string id)
        {
            int i = _tests.FindIndex(x => x.Id == id);
            if (i < 0) return;
            _list.SetSelectedIndexSilent(i);
            ShowTest(_tests[i]);
        }

        /// <summary>UI shots: clicks a test in the list as a user would (SelectedChanged is raised).</summary>
        public void TestClickList(string id)
        {
            int i = _tests.FindIndex(x => x.Id == id);
            if (i >= 0) _list.SelectedIndex = i;
        }

        /// <summary>UI shots: the id of the test the page shows.</summary>
        public string TestShownId { get { return _current != null ? _current.Id : ""; } }

        /// <summary>UI shots: runs one test as its Run button would, without the question about the memory. null: no such test, or one runs.</summary>
        public Task TestStart(string id)
        {
            Test t = _tests.Find(x => x.Id == id);
            if (t == null || _running || t.Unavailable != null) return null;
            TestSelect(id);
            return RunTest(t);
        }

        /// <summary>UI shots: true while a test asks its question.</summary>
        public bool TestQuestionShown { get { return _answer != null && _question.Visible; } }

        /// <summary>UI shots: answers the question shown (null: as if the page were left - the test ends unfinished).</summary>
        public void TestAnswer(bool? yes)
        {
            TaskCompletionSource<bool?> a = _answer;
            _answer = null;
            HideQuestion();
            if (a != null) a.TrySetResult(yes);
        }
    }
}
