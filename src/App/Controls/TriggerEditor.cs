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
using System.Drawing;
using RgbManagerForMsiLaptops.Ui;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// The settings of a trigger layer, shown in the device page's middle column instead of the effect
    /// settings: an optional name, the run policy (while the conditions hold / once / N times / N seconds), and
    /// the conditions - the events ("happens when any of these…") and the states ("…while all of these hold"),
    /// each a switch with its parameter next to it (a percentage, minutes, a program name, a time range, the
    /// screen-off "also on battery" flag). Edits go straight into the bound Layer; LayerChanged tells the page to
    /// push the design. Scrolls when the column is short. UI thread only.
    /// </summary>
    public class TriggerEditor : Panel
    {
        sealed class Row
        {
            public string Kind;
            public ToggleSwitch Switch;
            public Control Editor;     // NumberBox / DarkTextBox / ToggleSwitch, or null
            // the unit of a number box, before and after it as the language places it (L.UnitAround: English writes the
            // percent sign after the box, Turkish before it), or null where the language writes nothing on that side
            public DarkLabel UnitBefore, Unit;
            public DropDown UnitChoice; // the unit of an "every…" condition: seconds / minutes / hours
            public DarkLabel Note;      // the time range's row: what is wrong with the text typed, under the box ("" = nothing)
        }

        /// <summary>What a trigger is, in a sentence (the explain mode: the editor's title, a trigger's row).</summary>
        public static string WhatItIs { get { return L.T("Shows the layers inside it while its conditions are met."); } }

        /// <summary>What a run policy is (TriggerRun), for the explain mode with the pointer on it in the open list. Every one ends when a state condition stops holding (TriggerEngine.Step).</summary>
        static string RunSays(string run)
        {
            switch (run)
            {
                case TriggerRun.Once: return L.T("One pass of the longest animation inside it - at most 30 seconds, or the whole of what you made yourself (a timer, a message, your frames). It ends sooner when a condition stops holding.");
                case TriggerRun.Times: return L.T("That many passes of the longest animation inside it, each started afresh. It ends sooner when a condition stops holding.");
                case TriggerRun.Seconds: return L.T("For that many seconds. It ends sooner when a condition stops holding.");
                default: return L.T("As long as every condition holds; a trigger of events alone plays once.");
            }
        }

        readonly ScrollHost _host;
        readonly DarkLabel _title, _nameLabel, _runLabel, _passInfo;
        readonly DarkTextBox _name;
        readonly DropDown _run;
        readonly NumberBox _runValue;
        readonly DarkButton _test;
        bool _testing;
        readonly SectionHeader _eventsHeader, _statesHeader;
        readonly List<Row> _rows = new List<Row>();
        Layer _layer;
        bool _syncing;
        /// <summary>
        /// The Theme.Scale the boxes, lists and fonts were sized at: Relayout sizes them again when
        /// it changed (Rescale). They were sized in the constructor only - after Windows' scaling changed, or the window
        /// went to a screen of another DPI, the number boxes, the lists and the text boxes kept the old size and font
        /// (88 x 28 px at 250 %) until the app restarted, while the page around them followed.
        /// </summary>
        double _sizedAt;

        /// <summary>The bound trigger changed (live: every edit).</summary>
        public event Action LayerChanged;

        /// <summary>The test button was pressed: the page plays the trigger as it will run (or stops the test that is playing).</summary>
        public event Action TestRequested;

        /// <summary>A condition that needs administrator rights was clicked while the app runs without them (its switch is dimmed and does not flip): the page explains (the reason of the condition's signal driver, translated; "" when it gave none) and offers the switch.</summary>
        public event Action<string> AdministratorNeeded;

        /// <summary>The zone the page edits: a pass can take another time on one zone than on another (e.g. the reference machine's keyboard and bar).</summary>
        public ZoneInfo Zone { get; set; }

        /// <summary>
        /// The zone's effect lookup (RenderLoop.ResolverOf), which the engine counts the passes with:
        /// a layer the zone cannot show ("not supported on this device", a profile of another laptop) has no pass there.
        /// With the unfiltered registry the editor said "17.5 s (set by "Pixel icons")" where the engine timed 5 s.
        /// </summary>
        readonly Func<string, IEffect> _resolve;

        /// <summary>
        /// What the zone's device can do; all of it until the page says otherwise. A condition that changes
        /// often (a key held down, a timer) needs a stream: every change is a new picture, and a device that keeps what it
        /// gets in its memory would write it at each one (TriggerKinds.IsFrequent).
        /// </summary>
        public LightCaps Caps = LightCaps.Stream | LightCaps.PersistentTable | LightCaps.DevicePrograms | LightCaps.Reactive | LightCaps.StandbyPrograms | LightCaps.RawReports;

        /// <summary>
        /// (Capabilities.OfCondition) The condition can work here: a driver reads its signal on this laptop (or would,
        /// with administrator rights: then it is dimmed), and it changes no more often than the device
        /// takes.
        /// A condition the bound trigger already uses is shown anyway (Offered), so it can be seen and switched off.
        /// </summary>
        bool Works(string kind)
        {
            string why;
            if (Capabilities.OfCondition(kind, out why) == Availability.Hidden) return false;
            if (TriggerKinds.IsFrequent(kind) && (Caps & LightCaps.Stream) == 0) return false;
            return true;
        }

        /// <summary>The condition's row is shown: it works here, or the bound trigger has it (from a profile of another laptop).</summary>
        bool Offered(Row r) { return Works(r.Kind) || (_layer != null && _layer.Condition(r.Kind) != null); }

        /// <param name="resolve">the zone's effect lookup (see _resolve)</param>
        public TriggerEditor(Func<string, IEffect> resolve)
        {
            _resolve = resolve;
            BackColor = Theme.Bg;
            _host = new ScrollHost(); _host.Dock = DockStyle.Fill; Controls.Add(_host);
            Panel c = _host.Content;

            _title = new DarkLabel(); _title.Bold = true; _title.FontPx = 15; _title.AutoSize = false; _title.Text = L.T("Trigger"); c.Controls.Add(_title);
            Explain.Set(_title, L.T("Trigger"), WhatItIs);

            _nameLabel = new DarkLabel(); _nameLabel.Text = L.T("Name (optional)"); _nameLabel.Dim = true; c.Controls.Add(_nameLabel);
            _name = new DarkTextBox();
            _name.TextChanged += delegate { if (_syncing || _layer == null) return; _layer.Name = (_name.Text ?? "").Trim(); Raise(); };
            Explain.Set(_name, L.T("Name"), L.T("Your own name for this trigger."));
            c.Controls.Add(_name);

            _runLabel = new DarkLabel(); _runLabel.Text = L.T("Run"); _runLabel.Dim = true; c.Controls.Add(_runLabel);
            _run = new DropDown();
            var runNames = new string[TriggerRun.All.Length];
            for (int i = 0; i < runNames.Length; i++) runNames[i] = L.T(TriggerRun.Name(TriggerRun.All[i]));
            _run.Items = runNames; _run.SetSelectedIndexSilent(0);
            _run.ItemHelp = new string[TriggerRun.All.Length];
            for (int i = 0; i < runNames.Length; i++) _run.ItemHelp[i] = RunSays(TriggerRun.All[i]);
            _run.SelectedIndexChanged += delegate
            {
                if (_syncing || _layer == null) return;
                int i = _run.SelectedIndex; if (i < 0 || i >= TriggerRun.All.Length) return;
                _layer.Run = TriggerRun.All[i];
                // the value within the new policy's range, in the design as in the box (1800
                // seconds became "1000 times" in the box while the design kept 1800 - the engine played 1800 passes)
                _layer.RunValue = TriggerRun.ClampValue(_layer.Run, _layer.RunValue);
                UpdateRunValue();
                Raise();
                Relayout();
            };
            // a pass counts up to TriggerEngine.EndlessPassSeconds, the number from there: it
            // said "5 seconds for effects without a natural pass", and a pass of any length counted whole. A longer pass
            // counts that long, the upper limit (it was taken for endless at first, and Ocean's 31.4 s beside
            // Rainbow wave's 4 s played 4 s); an effect without a pass counts as endless and sets the pass only when
            // nothing else inside does (TriggerEngine.PassSeconds)
            string endless = L.Num(TriggerEngine.EndlessPassSeconds, "0");
            Explain.Set(_run, L.T("Run"), L.F("How long the layers inside play once the trigger fires. Once: one pass, {0} seconds at the most.", endless));
            c.Controls.Add(_run);
            _runValue = new NumberBox(); _runValue.Minimum = 1; _runValue.Maximum = 3600; _runValue.Step = 1; _runValue.Decimals = 0; _runValue.Size = Theme.SZ(96, 28);
            _runValue.ValueChanged += delegate { if (_syncing || _layer == null) return; _layer.RunValue = _runValue.Value; UpdatePassInfo(); Raise(); Relayout(); };
            Explain.Set(_runValue, L.T("Run"), L.T("The number of passes, or the seconds, of the run."));
            c.Controls.Add(_runValue);
            _passInfo = new DarkLabel(); _passInfo.AutoSize = false; _passInfo.Wrap = true; _passInfo.Dim = true;
            c.Controls.Add(_passInfo);
            _test = new DarkButton(L.T("Test run")); _test.Small = true; _test.AutoSizeToText = true;
            _test.Click += delegate { Action h = TestRequested; if (h != null && _layer != null) h(); };
            // "while" with events alone is one pass (TriggerEngine.EffectiveRun, as DevicePage's
            // test run plays it): 30 s for a layer without a pass - "5 seconds here" held only while
            // the passless pass was 5 s as well
            Explain.Set(_test, L.T("Test run"), L.T("Plays the trigger as it will run. With Live Preview on, on the laptop too."));
            c.Controls.Add(_test);

            _eventsHeader = new SectionHeader(L.T("Happens when any of these…")); c.Controls.Add(_eventsHeader);
            Explain.Set(_eventsHeader, L.T("Events"), L.T("Any of these fires the trigger."));
            _statesHeader = new SectionHeader(L.T("…while all of these hold")); c.Controls.Add(_statesHeader);
            Explain.Set(_statesHeader, L.T("States"), L.T("All of the chosen ones must hold."));

            foreach (string kind in TriggerKinds.Offered()) c.Controls.Add(MakeRow(kind).Switch);
            _sizedAt = Theme.Scale;
            c.Resize += delegate { Relayout(); };
        }

        /// <summary>
        /// Sizes what the constructor sized - the boxes, the lists, the text boxes' font, the switches,
        /// the labels and the button that fit themselves - at the scale of now (see _sizedAt). The page's Relayout after a
        /// change of DPI binds the editor again, and Bind lays it out: Relayout calls this first.
        /// </summary>
        void Rescale()
        {
            _sizedAt = Theme.Scale;
            Font body = Theme.Body;
            _name.Font = body;
            _runValue.Font = body; _runValue.Size = Theme.SZ(96, 28);
            _nameLabel.FontPx = _nameLabel.FontPx; _runLabel.FontPx = _runLabel.FontPx;   // an auto-sized label fits its text again
            _test.Small = true;                                                            // the button fits its text again
            foreach (Row r in _rows)
            {
                r.Switch.Refit();
                if (r.UnitBefore != null) r.UnitBefore.FontPx = r.UnitBefore.FontPx;
                if (r.Unit != null) r.Unit.FontPx = r.Unit.FontPx;
                if (r.UnitChoice != null) r.UnitChoice.Size = Theme.SZ(130, 28);
                var nb = r.Editor as NumberBox; if (nb != null) { nb.Font = body; nb.Size = Theme.SZ(88, 28); }
                var tb = r.Editor as DarkTextBox; if (tb != null) tb.Font = body;
                var dd = r.Editor as DropDown; if (dd != null) dd.Size = Theme.SZ(200, 28);
                var sw = r.Editor as ToggleSwitch; if (sw != null) sw.Refit();
            }
        }

        /// <summary>
        /// The text of a condition's row, which its box (and the box's unit) follows: the
        /// condition's name (TriggerKinds.Name), or - for a condition with a number - a phrase of the editor's own that
        /// reads right with the number after it in every language. The name alone was the phrase of the summaries
        /// without its number ("CPU load above {0}"), and a language that puts the number inside the phrase read wrong
        /// beside the box: Turkish "İşlemci yükü şunun üstünde %[80]" ("the CPU load above that one's"), where the
        /// summary read "İşlemci yükü %80 üstünde". The editor says what the condition holds - at or above, at or
        /// below, at least - so that "at least" / "at most" carries it in Turkish ("İşlemci yükü en az %[80]"); the
        /// summaries say it the same way ("CPU load at or above {0}", "İşlemci yükü en az {0}").
        /// "Every" reads right with its number and its unit after it in both ("Every [10] [minutes]", "Her [10]
        /// [dakika]"): its name stays. The loop self-test asks every kind with a number (TriggerParam.Number) for a row
        /// text of its own.
        /// </summary>
        static string RowLabel(string kind)
        {
            switch (kind)
            {
                case TriggerKinds.BatteryBelow: return L.T("Battery at or below");
                case TriggerKinds.BatteryAbove: return L.T("Battery at or above");
                case TriggerKinds.Idle: return L.T("No input for at least");
                case TriggerKinds.CpuAbove: return L.T("CPU load at or above");
                case TriggerKinds.GpuAbove: return L.T("GPU load at or above");
                case TriggerKinds.CpuTempAbove: return L.T("CPU temperature at or above");
                case TriggerKinds.GpuTempAbove: return L.T("GPU temperature at or above");
                case TriggerKinds.FanAbove: return L.T("Fan speed at or above");
                default:
                    // a package's reading: the form's words around the name its package gives it ("{0} at or above")
                    string form, id = TriggerKinds.ReadingOf(kind, out form);
                    return id != null ? L.F(TriggerKinds.ReadingPattern(form, true), TriggerKinds.ReadingName(id, L.Code)) : L.T(TriggerKinds.Name(kind));
            }
        }

        Row MakeRow(string kind)
        {
            var r = new Row();
            r.Kind = kind;
            string label = RowLabel(kind);
            r.Switch = new ToggleSwitch(label);
            r.Switch.SwitchFirst = true;
            r.Switch.CheckedChanged += delegate { if (_syncing || _layer == null) return; SetCondition(r, r.Switch.Checked); UpdatePassInfo(); Raise(); Relayout(); };
            Explain.Set(r.Switch, label, L.T(TriggerKinds.Description(kind)));
            string blocked;
            if (Capabilities.OfCondition(kind, out blocked) == Availability.Dimmed)
            {
                // a signal whose driver cannot read it without administrator rights: dimmed, and a click explains instead
                // of flipping
                r.Switch.Unavailable = true;
                r.Switch.UnavailableClick += delegate
                {
                    // chosen while the app had the rights (or in a profile from such a copy): it can still be let go without them -
                    // else the one way to take it off again was to give the app the rights it is asking for
                    if (r.Switch.Checked) { r.Switch.Checked = false; return; }
                    // the explanation is the reason the signal's driver gives now (Capabilities.OfCondition); it
                    // was a fixed sentence about the laptop's embedded controller, whichever driver the condition reads
                    string why;
                    Capabilities.OfCondition(kind, out why);
                    Action<string> h = AdministratorNeeded; if (h != null) h(string.IsNullOrEmpty(why) ? "" : L.T(why));
                };
            }
            Panel c = _host.Content;
            switch (TriggerKinds.ParamOf(kind))
            {
                case TriggerParam.Number:
                    {
                        double min, max, step; int dec;
                        TriggerKinds.NumberRange(kind, out min, out max, out step, out dec);
                        var nb = new NumberBox(); nb.Minimum = min; nb.Maximum = max; nb.Step = step; nb.Decimals = dec; nb.Size = Theme.SZ(88, 28);
                        nb.ValueChanged += delegate { if (_syncing || _layer == null) return; TriggerCondition tc = _layer.Condition(kind); if (tc != null) { tc.Value = nb.Value; Raise(); } };
                        r.Editor = nb;
                        // the unit as the language writes it, on its side of the box: "min" stood untranslated
                        // after every box, and a Turkish percentage reads "%20"
                        string before, after;
                        L.UnitAround(TriggerKinds.NumberUnit(kind), out before, out after);
                        if (before.Length > 0) { r.UnitBefore = new DarkLabel(); r.UnitBefore.Text = before; r.UnitBefore.Dim = true; c.Controls.Add(r.UnitBefore); }
                        if (after.Length > 0) { r.Unit = new DarkLabel(); r.Unit.Text = after; r.Unit.Dim = true; c.Controls.Add(r.Unit); }
                        break;
                    }
                case TriggerParam.Program:
                    {
                        var tb = new DarkTextBox(); tb.Placeholder = kind == TriggerKinds.Attention ? L.T("any program") : "game.exe";
                        tb.TextChanged += delegate { if (_syncing || _layer == null) return; TriggerCondition tc = _layer.Condition(kind); if (tc != null) { tc.Text = (tb.Text ?? "").Trim(); Raise(); } };
                        r.Editor = tb;
                        break;
                    }
                case TriggerParam.TimeRange:
                    {
                        var tb = new DarkTextBox(); tb.Placeholder = "22:00-07:00";
                        r.Note = new DarkLabel(); r.Note.AutoSize = false; r.Note.Wrap = true; r.Note.TextColor = Theme.Warn; r.Note.Text = ""; c.Controls.Add(r.Note);
                        tb.TextChanged += delegate
                        {
                            if (_syncing || _layer == null) return;
                            TriggerCondition tc = _layer.Condition(kind);
                            if (tc == null) return;
                            tc.Text = (tb.Text ?? "").Trim();
                            NoteTimeRange(r, tc.Text);
                            Raise();
                            Relayout();   // the note under the box comes or goes
                        };
                        r.Editor = tb;
                        break;
                    }
                case TriggerParam.Choice:
                    {
                        // a signal's condition (the scenario) offers the values its driver declares, named as the
                        // driver's package names them in this language (ChoiceText)
                        string[] values = TriggerKinds.Choices(kind);
                        var labels = new string[values.Length];
                        for (int i = 0; i < values.Length; i++) labels[i] = ChoiceText(kind, values[i]);
                        var dd = new DropDown(); dd.Items = labels; dd.Size = Theme.SZ(200, 28);
                        dd.SetSelectedIndexSilent(0);
                        dd.SelectedIndexChanged += delegate
                        {
                            if (_syncing || _layer == null) return;
                            TriggerCondition tc = _layer.Condition(kind);
                            int i = dd.SelectedIndex;
                            if (tc != null && i >= 0 && i < values.Length) { tc.Text = values[i]; Raise(); }
                        };
                        r.Editor = dd;
                        break;
                    }
                case TriggerParam.Interval:
                    {
                        // a number and its unit: TriggerCondition.Value counts, TriggerCondition.Text says what
                        double min, max, step; int dec;
                        TriggerKinds.NumberRange(kind, out min, out max, out step, out dec);
                        var nb = new NumberBox(); nb.Minimum = min; nb.Maximum = max; nb.Step = step; nb.Decimals = dec; nb.Size = Theme.SZ(88, 28);
                        nb.ValueChanged += delegate { if (_syncing || _layer == null) return; TriggerCondition tc = _layer.Condition(kind); if (tc != null) { tc.Value = nb.Value; Raise(); } };
                        r.Editor = nb;
                        string[] units = TriggerKinds.IntervalUnits;
                        var labels = new string[units.Length];
                        for (int i = 0; i < units.Length; i++) labels[i] = L.T(TriggerKinds.IntervalUnitLabel(units[i]));
                        var dd = new DropDown(); dd.Items = labels; dd.Size = Theme.SZ(130, 28);
                        dd.SetSelectedIndexSilent(1);
                        dd.SelectedIndexChanged += delegate
                        {
                            if (_syncing || _layer == null) return;
                            TriggerCondition tc = _layer.Condition(kind);
                            int i = dd.SelectedIndex;
                            if (tc != null && i >= 0 && i < units.Length) { tc.Text = units[i]; Raise(); }
                        };
                        r.UnitChoice = dd;
                        c.Controls.Add(dd);
                        break;
                    }
                case TriggerParam.Flag:
                    {
                        var sw = new ToggleSwitch(L.T("also on battery")); sw.SwitchFirst = true;
                        sw.CheckedChanged += delegate { if (_syncing || _layer == null) return; TriggerCondition tc = _layer.Condition(kind); if (tc != null) { tc.Value = sw.Checked ? 1 : 0; Raise(); } };
                        Explain.Set(sw, L.T("Screen off: also on battery"), L.T("The laptop stays awake on battery too while these layers show. Uses charge."));
                        r.Editor = sw;
                        break;
                    }
            }
            if (r.Editor != null) c.Controls.Add(r.Editor);
            _rows.Add(r);
            return r;
        }

        void SetCondition(Row r, bool on)
        {
            if (_layer.Conditions == null) _layer.Conditions = new List<TriggerCondition>();
            TriggerCondition existing = _layer.Condition(r.Kind);
            if (on && existing == null)
            {
                var tc = new TriggerCondition(r.Kind, TriggerKinds.DefaultText(r.Kind), TriggerKinds.DefaultValue(r.Kind));
                _layer.Conditions.Add(tc);
                _syncing = true;
                try { ShowParam(r, tc); } finally { _syncing = false; }
            }
            else if (!on && existing != null) _layer.Conditions.Remove(existing);
            if (r.Editor != null) r.Editor.Enabled = on;
            if (r.UnitBefore != null) r.UnitBefore.Enabled = on;
            if (r.Unit != null) r.Unit.Enabled = on;
            if (r.UnitChoice != null) r.UnitChoice.Enabled = on;
        }

        void ShowParam(Row r, TriggerCondition tc)
        {
            var nb = r.Editor as NumberBox;
            var tb = r.Editor as DarkTextBox;
            var sw = r.Editor as ToggleSwitch;
            var dd = r.Editor as DropDown;
            if (dd != null)
            {
                string value = tc != null && !string.IsNullOrEmpty(tc.Text) ? tc.Text : TriggerKinds.DefaultText(r.Kind);
                int idx = Array.IndexOf(TriggerKinds.Choices(r.Kind), value);
                // a signal's value that no driver here declares (a profile of another laptop, whose
                // driver names its modes otherwise): nothing is selected, so that the box shows the value as it is saved
                // (the placeholder below, painted only while nothing is selected). Math.Max(0, …) selected the driver's
                // first value instead - the box said "Extreme Performance" while the condition kept waiting for the saved
                // id, and choosing the first value changed nothing, since it was selected already. With nothing selected,
                // any value picked - the first one too - is a change and replaces the saved id. The engine's own choices
                // (the modifier keys) are always known: they keep the first as the fallback.
                dd.SetSelectedIndexSilent(TriggerKinds.ChoiceSignal(r.Kind) != null ? idx : Math.Max(0, idx));
                dd.Placeholder = ChoiceText(r.Kind, value);
            }
            if (nb != null) nb.SetValueSilent(tc != null && (tc.Value > 0 || r.UnitChoice == null) ? tc.Value : TriggerKinds.DefaultValue(r.Kind));
            if (r.UnitChoice != null)
            {
                string unit = tc != null && !string.IsNullOrEmpty(tc.Text) ? tc.Text : TriggerKinds.DefaultText(r.Kind);
                r.UnitChoice.SetSelectedIndexSilent(Math.Max(0, Array.IndexOf(TriggerKinds.IntervalUnits, unit)));
            }
            if (tb != null) tb.Text = tc != null ? (tc.Text ?? "") : TriggerKinds.DefaultText(r.Kind);
            if (r.Note != null) NoteTimeRange(r, tb != null ? tb.Text : "");
            if (sw != null) sw.SetCheckedSilent(tc != null && tc.Value >= 0.5);
        }

        /// <summary>
        /// The note under the time range's box: a text the engine cannot read as a range never holds
        /// (TriggerKinds.ParseTimeRange - "22.00-07.00" reads since this day, "10pm-7am" does not), and the row said nothing,
        /// so the trigger never fired and nothing showed why; two equal times are an empty range, which never holds either.
        /// An empty box is the default range, as the engine and the summary take it. The row's layout places the note
        /// (Relayout).
        /// </summary>
        static void NoteTimeRange(Row r, string text)
        {
            int from, to;
            bool read = TriggerKinds.ParseTimeRange(string.IsNullOrEmpty(text) ? TriggerKinds.DefaultText(r.Kind) : text, out from, out to);
            r.Note.Text = !read ? L.T("This is not a time range: write it as 22:00-07:00.")
                        : from == to ? L.T("The two times are the same: the condition never holds.") : "";
        }

        void Raise() { Action h = LayerChanged; if (h != null) h(); }

        /// <summary>
        /// A choice of a condition as the user reads it: a signal's value (the scenario's) by the name its
        /// driver's package gives it in the language in use - the saved id when no driver here knows it -, any other
        /// choice by the app's translation. The trigger labels of the home page use it too.
        /// </summary>
        internal static string ChoiceText(string kind, string value)
        {
            string signal = TriggerKinds.ChoiceSignal(kind);
            if (signal == null) return L.T(TriggerKinds.ChoiceLabel(kind, value));
            SignalValue v = SignalValue.Find(SignalBus.ValuesOf(signal), value);
            return v != null ? v.NameIn(L.Code) : (value ?? "");
        }

        /// <summary>
        /// A trigger's run when it is a number - "3×" passes, "2.5 s" ("2,5 sn" in Turkish), "30 min"
        /// from a minute on (Duration) - as the language writes it (L.Num), "" for the other runs: the zone page's layer row
        /// (DevicePage.RunText) and the home page's card (TriggersSummary) each wrote it by hand, with a dot and an
        /// untranslated "s".
        /// </summary>
        internal static string RunAmount(Layer t)
        {
            if (t.Run == TriggerRun.Times) return L.Num(Math.Round(t.RunValue), "0", "×");
            if (t.Run == TriggerRun.Seconds) return Duration(t.RunValue, "0.#");
            return "";
        }

        /// <summary>
        /// A length of time as the language writes it: below a minute in seconds with format's
        /// decimals ("4 s", "31.4 s"; Turkish "31,4 sn"), from a minute on in whole hours, minutes and seconds, the parts that
        /// are not 0 ("30 min 8 s", "1 h 2 min"; "30 dk 8 sn"). The pass of the layers inside a trigger, a run of seconds, a
        /// sequence's round and step said a Focus timer's pass as "1808 s" and its three passes as "5424 s".
        /// The unit by the value as format writes it: the seconds rounded to format's decimals first - a
        /// round of 59.96 s with "0.#" is 60 written, so it is "1 min". The minute was told by two decimals whatever the
        /// format, and 59.96 s read "60 s" ("60 sn") where 60 s read "1 min".
        /// </summary>
        internal static string Duration(double seconds, string format)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds)) return L.Num(seconds, format, "s");
            double shown;
            if (!double.TryParse(seconds.ToString(format, System.Globalization.CultureInfo.InvariantCulture), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out shown)) shown = seconds;
            if (shown < 60) return L.Num(seconds, format, "s");
            long total = (long)Math.Round(seconds, MidpointRounding.AwayFromZero);
            long h = total / 3600, m = total % 3600 / 60, s = total % 60;
            var parts = new List<string>();
            if (h > 0) parts.Add(L.Num(h, "0", "h"));
            if (m > 0) parts.Add(L.Num(m, "0", "min"));
            if (s > 0) parts.Add(L.Num(s, "0", "s"));
            return string.Join(" ", parts.ToArray());
        }

        /// <summary>
        /// UI shots: a scenario condition saved with a value the driver here does not declare (a
        /// profile of another laptop) shows that value with nothing selected, and picking the first listed value replaces
        /// it; a declared value is selected as saved.
        /// </summary>
        internal static string TestUnknownChoice()
        {
            string[] ids = TriggerKinds.Choices(TriggerKinds.Scenario);
            if (ids.Length == 0) return "not testable here (no driver declares the scenario's values)";
            const string unknown = "noSuchMode";
            using (var e = new TriggerEditor(delegate(string id) { return null; }))   // (no layers inside: no effect to look up)
            {
                Layer t = Layer.NewTrigger(new TriggerCondition(TriggerKinds.Scenario, unknown, 0));
                e.Bind(t);
                foreach (Row r in e._rows)
                {
                    if (r.Kind != TriggerKinds.Scenario) continue;
                    var dd = r.Editor as DropDown;
                    if (dd == null) return "the scenario row has no drop-down";
                    bool shown = dd.SelectedIndex == -1 && dd.Placeholder == unknown;
                    dd.SelectedIndex = 0;   // what a click on the first value in the list does
                    TriggerCondition tc = t.Condition(TriggerKinds.Scenario);
                    bool replaced = tc != null && tc.Text == ids[0];
                    if (tc != null) tc.Text = ids[ids.Length - 1];
                    e.Bind(t);
                    bool known = dd.SelectedIndex == ids.Length - 1;
                    return "an undeclared saved value " + (shown ? "shows as saved, nothing selected" : "IS NOT SHOWN AS SAVED (selected " + dd.SelectedIndex + ")")
                        + "; picking the first value " + (replaced ? "replaces it" : "DOES NOT REPLACE IT")
                        + "; a declared value " + (known ? "is selected" : "IS NOT SELECTED");
                }
                return "no scenario row";
            }
        }

        /// <summary>UI shots: the last rows in sight (the conditions added last).</summary>
        internal void TestScrollToEnd() { _host.ScrollTo(1000000); }
        /// <summary>UI shots: the row of a condition at the top of what is in sight.</summary>
        internal void TestScrollToKind(string kind) { if (kind == null) _host.ScrollTo(0); foreach (Row r in _rows) if (r.Kind == kind) { _host.ScrollTo(Math.Max(0, r.Switch.Top - Theme.S(6))); return; } }

        /// <summary>
        /// A row for each condition the trigger has that no row is for: one on a reading of a package that is not
        /// here (a profile of another laptop) - shown with the reading's id, so that it can be seen and switched off, as every
        /// other condition that does not work here is (Offered).
        /// </summary>
        void AddMissingRows(Layer trigger)
        {
            if (trigger == null || trigger.Conditions == null) return;
            foreach (TriggerCondition tc in trigger.Conditions)
            {
                string form;
                if (tc != null && TriggerKinds.ReadingOf(tc.Kind, out form) != null && !_rows.Exists(r => r.Kind == tc.Kind)) _host.Content.Controls.Add(MakeRow(tc.Kind).Switch);
            }
        }

        /// <summary>Shows a trigger layer's settings (null = nothing).</summary>
        public void Bind(Layer trigger)
        {
            AddMissingRows(trigger);
            _layer = trigger;
            _syncing = true;
            try
            {
                bool has = trigger != null;
                _name.Text = has ? (trigger.Name ?? "") : "";
                int ri = has ? Array.IndexOf(TriggerRun.All, trigger.Run) : 0;
                _run.SetSelectedIndexSilent(Math.Max(0, ri));
                foreach (Row r in _rows)
                {
                    TriggerCondition tc = has ? trigger.Condition(r.Kind) : null;
                    r.Switch.SetCheckedSilent(tc != null);
                    ShowParam(r, tc);
                    if (r.Editor != null) r.Editor.Enabled = tc != null;
                    if (r.UnitBefore != null) r.UnitBefore.Enabled = tc != null;
                    if (r.Unit != null) r.Unit.Enabled = tc != null;
                    if (r.UnitChoice != null) r.UnitChoice.Enabled = tc != null;
                }
                UpdateRunValue();
            }
            finally { _syncing = false; }
            Relayout();
        }

        /// <summary>The test button shows "Stop" while the page plays the test run.</summary>
        public void SetTesting(bool on)
        {
            if (_testing == on) return;
            _testing = on;
            _test.Text = on ? L.T("Stop") : L.T("Test run");
            Relayout();
        }

        /// <summary>
        /// Says what the Run choice comes to for the layers inside right now: how long it plays, where that is a number of passes -
        /// and in the explain mode the length of one pass and what sets it
        /// (TriggerEngine.PassSeconds with the zone's lookup - the engine's own count): an effect, a sequence's round,
        /// nothing, passes too quick to count, or a pass longer than
        /// TriggerEngine.EndlessPassSeconds, which counts that long, the upper limit - and what the policy in force does.
        /// </summary>
        void UpdatePassInfo()
        {
            if (_layer == null) { _passInfo.Text = ""; return; }
            TriggerEngine.PassOrigin origin;
            double pass = TriggerEngine.PassSeconds(_layer, Zone, _resolve, out origin);
            // the language's decimal mark, like the sliders' values (it was a dot in every language -
            // "bir turu burada 2.08 sn sürer"); a minute and more in minutes and seconds (Duration)
            string secs = Duration(pass, "0.##");
            string text;
            if (origin.Sequence != null) text = L.F("One pass of the layers inside takes {0} here: every step of \"{1}\" once.", secs, SequenceUi.Label(origin.Sequence));
            else if (origin.Long) text = L.F("One pass of the layers inside takes {0} here (\"{1}\" repeats every {2} - a pass counts {3} at the most).", secs, L.T(origin.Effect.Name), Duration(origin.EffectSeconds, "0.#"), Duration(TriggerEngine.EndlessPassSeconds, "0"));
            else if (origin.Fast) text = L.F("One pass of the layers inside takes {0} here (\"{1}\" repeats every {2}, too quickly to count its passes).", secs, L.T(origin.Effect.Name), Duration(origin.EffectSeconds, "0.###"));
            else if (origin.Effect != null) text = L.F("One pass of the layers inside takes {0} here (set by \"{1}\").", secs, L.T(origin.Effect.Name));
            else text = L.F("One pass of the layers inside takes {0} here (none of them has a pass of its own).", secs);
            string run = TriggerEngine.EffectiveRun(_layer);
            if (run == TriggerRun.Once)
                text += " " + (_layer.Run == TriggerRun.Once
                    ? L.T("The trigger plays that one pass each time it fires and then ends; with states alone it fires again once they have let go and come back.")
                    : L.T("Only events are chosen and an event cannot hold, so the trigger plays one pass and ends."));
            else if (run == TriggerRun.Times)
            {
                int n = Math.Max(1, (int)Math.Round(_layer.RunValue));
                // one pass is a text of its own: a run of "A number of times" = 1 read "1 passes"
                text += " " + (n == 1 ? L.F("1 pass, from the start: {1} in all.", n, Duration(pass, "0.##"))
                                      : L.F("{0} passes, each from the start: {1} in all.", n, Duration(pass * n, "0.##")));
            }
            else if (run == TriggerRun.While)
                text += " " + L.T("The trigger stays on for as long as every chosen state holds.");
            // the page has the number alone; where it comes from is told by the explain mode
            int times = run == TriggerRun.Times ? Math.Max(1, (int)Math.Round(_layer.RunValue)) : 1;
            Explain.Set(_passInfo, L.T("Run"), text);
            _passInfo.Text = run != TriggerRun.Once && run != TriggerRun.Times ? "" : times > 1 ? L.F("{0} passes: {1} (some effects set their own length)", times, Duration(pass * times, "0.##")) : L.F("One pass: {0} (some effects set their own length)", secs);
        }

        void UpdateRunValue()
        {
            UpdatePassInfo();
            if (_layer == null) { _runValue.Visible = false; return; }
            bool timed = _layer.Run == TriggerRun.Times || _layer.Run == TriggerRun.Seconds;
            _runValue.Visible = timed;
            if (timed)
            {
                _syncing = true;
                try
                {
                    if (_layer.Run == TriggerRun.Times) { _runValue.Minimum = 1; _runValue.Maximum = TriggerRun.MaxTimes; _runValue.Step = 1; _runValue.Decimals = 0; }
                    else { _runValue.Minimum = TriggerRun.MinSeconds; _runValue.Maximum = TriggerRun.MaxSeconds; _runValue.Step = 0.5; _runValue.Decimals = 1; }
                    _runValue.SetValueSilent(_layer.RunValue);
                }
                finally { _syncing = false; }
            }
        }

        /// <summary>The room a row's unit before its box takes left of the value column (0 without one).</summary>
        static int BeforeWidth(Row r) { return r.UnitBefore != null ? r.UnitBefore.Width + Theme.S(6) : 0; }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Relayout(); }
        /// <summary>The rows are placed by which of them are shown, and inside a hidden page every control reads as not shown: what was laid out while the editor was hidden is put right when it shows.</summary>
        protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); if (Visible) Relayout(); }

        void Relayout()
        {
            if (_host == null || _rows.Count == 0) return;
            if (_sizedAt != Theme.Scale) Rescale();
            Panel c = _host.Content;
            int pad = Theme.S(4), gap = Theme.S(8);
            int w = _host.ContentWidth - pad * 2;
            // the smallest sizes in logical px, as every other size here: 60, 80 and 120 were
            // device px, a fifth of what they meant at 250 %
            if (w < Theme.S(60)) return;
            int y = 0;
            _title.SetBounds(pad, y, w, Theme.S(22)); y = _title.Bottom + gap;
            _nameLabel.Location = new Point(pad, y + Theme.S(5)); _name.SetBounds(pad + Theme.S(120), y, Math.Max(Theme.S(80), w - Theme.S(120)), Theme.S(28)); y = Math.Max(_name.Bottom, _nameLabel.Bottom) + gap;
            _runLabel.Location = new Point(pad, y + Theme.S(7));
            int runW = Math.Min(Theme.S(260), w - Theme.S(120) - (_runValue.Visible ? _runValue.Width + gap : 0));
            _run.SetBounds(pad + Theme.S(120), y, Math.Max(Theme.S(120), runW), Theme.S(32));
            _runValue.Location = new Point(_run.Right + gap, y + (_run.Height - _runValue.Height) / 2);
            // the test button: on the run row when it fits next to the controls, else on a row of its own
            int runRight = _runValue.Visible ? _runValue.Right : _run.Right;
            if (runRight + gap + _test.Width <= pad + w) { _test.Location = new Point(runRight + gap, y + (_run.Height - _test.Height) / 2); y = _run.Bottom + Theme.S(4); }
            else { _test.Location = new Point(pad + Theme.S(120), _run.Bottom + Theme.S(6)); y = _test.Bottom + Theme.S(4); }
            int passH = _passInfo.Text.Length > 0 ? UiUtil.MeasureWrap(_passInfo.Text, Theme.Body, w - Theme.S(120)).Height + Theme.S(2) : 0;
            _passInfo.SetBounds(pad + Theme.S(120), y, w - Theme.S(120), passH); y = _passInfo.Bottom + gap;
            _eventsHeader.SetBounds(pad, y, w, Theme.S(28)); y = _eventsHeader.Bottom + Theme.S(4);
            // the value boxes stand in one column: right of the widest name of the rows shown that have
            // one, at least 210 px in - as far as the widest box, its unit included, still fits the width; a name wider than
            // that column gets its box under it, in the column. Each box stood right of its own name, and the Turkish names
            // wider than 210 px set their boxes and units in a zigzag down the column. A unit the language
            // writes before the number (Turkish "%20") stands right before the column, so the boxes stay in it: the column
            // keeps room for it after the widest name.
            int col = Theme.S(210), room = 0;
            foreach (Row r in _rows)
            {
                if (r.Editor == null || !Offered(r)) continue;
                col = Math.Max(col, r.Switch.Width + gap + BeforeWidth(r));
                int need = r.Editor is NumberBox || r.Editor is ToggleSwitch ? r.Editor.Width : Theme.S(80);   // a list or a text box narrows down to 80
                if (r.Unit != null) need += Theme.S(6) + r.Unit.Width;
                if (r.UnitChoice != null) need += Theme.S(6) + r.UnitChoice.Width;
                room = Math.Max(room, need);
            }
            col = Math.Max(Theme.S(210), Math.Min(col, w - room));
            bool statesStarted = false;
            foreach (Row r in _rows)
            {
                bool shown = Offered(r);
                r.Switch.Visible = shown;
                if (r.Editor != null) r.Editor.Visible = shown;
                if (r.UnitBefore != null) r.UnitBefore.Visible = shown;
                if (r.Unit != null) r.Unit.Visible = shown;
                if (r.UnitChoice != null) r.UnitChoice.Visible = shown;
                // the time range's note while its condition is on and the text says something is wrong (a local
                // flag: inside a hidden page Visible reads false)
                bool noted = r.Note != null && shown && r.Note.Text.Length > 0 && r.Switch.Checked;
                if (r.Note != null) r.Note.Visible = noted;
                if (!shown) continue;   // not offered on this laptop: no row, no room
                if (!statesStarted && !TriggerKinds.IsEvent(r.Kind))
                {
                    statesStarted = true;
                    y += Theme.S(6);
                    _statesHeader.SetBounds(pad, y, w, Theme.S(28)); y = _statesHeader.Bottom + Theme.S(4);
                }
                int rowH = Theme.S(30);
                r.Switch.Location = new Point(pad, y + (rowH - r.Switch.Height) / 2);
                if (r.Editor != null)
                {
                    if (r.Switch.Width + gap + BeforeWidth(r) > col) y += rowH;   // the name runs into the column: the box goes on the line under it
                    int ex = pad + col;
                    if (r.UnitBefore != null) r.UnitBefore.Location = new Point(ex - Theme.S(6) - r.UnitBefore.Width, y + (rowH - r.UnitBefore.Height) / 2);
                    int ew = r.Editor is NumberBox ? r.Editor.Width : Math.Max(Theme.S(80), Math.Min(Theme.S(220), w - (ex - pad)));   // (80 logical px: it was 80 device px)
                    if (r.Editor is ToggleSwitch) ew = r.Editor.Width;
                    r.Editor.SetBounds(ex, y + (rowH - r.Editor.Height) / 2, ew, r.Editor.Height);
                    if (r.Unit != null) r.Unit.Location = new Point(r.Editor.Right + Theme.S(6), y + (rowH - r.Unit.Height) / 2);
                    if (r.UnitChoice != null) r.UnitChoice.Location = new Point(r.Editor.Right + Theme.S(6), y + (rowH - r.UnitChoice.Height) / 2);
                    if (noted)
                    {
                        // under the box, in its column, as wide as the rest of the row
                        int nw = Math.Max(Theme.S(80), w - col);
                        int nh = UiUtil.MeasureWrap(r.Note.Text, Theme.Body, nw).Height + Theme.S(2);
                        r.Note.SetBounds(ex, y + rowH, nw, nh);
                        y += nh;
                    }
                }
                y += rowH + Theme.S(2);
            }
            c.Height = y + Theme.S(8);
            _host.UpdateScroll();
        }
    }
}
