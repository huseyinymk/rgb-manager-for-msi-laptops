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
    /// Generates editor rows from ParamSpec[]: label column (as wide as the widest name, 40 % at most) + editor column. Values are kept in JSON shape
    /// (double / bool / "#rrggbb" / List&lt;object&gt; of hex strings / enum option string / text / a step list: the
    /// List&lt;object&gt; StepListEditor gives).
    /// ParamChanged fires live on every edit that changes a value; ParamCommitted fires when an edit is final (slider
    /// released, picker closed, toggle/dropdown changed, text box left or Enter) and the value differs from the one
    /// committed last; "Reset to defaults" raises ParamsReset once. UI thread only.
    /// </summary>
    public class ParamPanel : Panel
    {
        class Row
        {
            public ParamSpec Spec;
            public Control Label;      // null for the full-width rows: a group's header, an info line, a note, an action
            public Control Editor;     // for those: SectionHeader, DarkLabel, NoteLabel, DarkButton
            public int Height;         // pixels
            public bool FullWidth;
            public bool Variable;      // editor height depends on width (ColorListEditor, StepListEditor, a note)
        }

        ParamSpec[] _specs = new ParamSpec[0];
        Dictionary<string, object> _values = new Dictionary<string, object>();
        /// <summary>
        /// The value of every parameter as it was committed last (as bound, reset or committed):
        /// a commit of the same value again is no edit. The text box committed on every leave and every Enter, changed or
        /// not - a click into Text scroll's text and out made the zone page "Unsaved changes", pushed an undo step that
        /// changed nothing and cleared Redo; Enter and the leave after it were two commits, and the first Ctrl+Z seemed
        /// to do nothing. A color picker closed on its color and a color list's picker did the same.
        /// </summary>
        Dictionary<string, object> _committed = new Dictionary<string, object>();
        bool _layouting, _binding, _rebindQueued;
        readonly List<Row> _rows = new List<Row>();
        DarkButton _reset;
        const int LabelPercent = 40;   // the label column's largest share of a row (the summary's "40 %")

        /// <summary>Live change: (key, JSON-shaped value).</summary>
        public event Action<string, object> ParamChanged;
        /// <summary>Final change (after drag / picker / edit): (key, JSON-shaped value).</summary>
        public event Action<string, object> ParamCommitted;
        /// <summary>"Reset to defaults" put these parameters back to their defaults (key, value; in the order of the specs): one final change for all of them.</summary>
        public event Action<List<KeyValuePair<string, object>>> ParamsReset;
        /// <summary>
        /// A parameter whose signal is blocked here was clicked (its switch is shown dimmed and does not flip; another
        /// row's muted name, a signal's note): the page explains and offers administrator mode.
        /// </summary>
        public event Action<ParamSpec> AdministratorNeeded;

        /// <summary>
        /// The parameter shows a signal that its driver cannot read without administrator rights right now (the
        /// decision rule, Capabilities.OfParam: "dimmed"): a driver's Access says NeedsAdmin, and no driver reads it
        /// here now (once: the parameter marked NeedsAdmin and the app not elevated).
        /// </summary>
        static bool Blocked(ParamSpec spec)
        {
            if (spec == null || spec.Signals == null) return false;
            string why;
            return Capabilities.OfParam(spec, out why) == Availability.Dimmed;
        }

        /// <summary>
        /// (Capabilities.OfParam: "hidden") The parameter shows a signal that no driver can read on this laptop (a
        /// machine without the embedded controller's map, a desktop without a battery): it is not offered at all. A
        /// value a profile from another laptop set stays in the layer's parameters untouched.
        /// </summary>
        static bool Hidden(ParamSpec spec)
        {
            if (spec == null || spec.Signals == null) return false;
            string why;
            return Capabilities.OfParam(spec, out why) == Availability.Hidden;
        }
        /// <summary>The button of a ParamType.Action row was clicked: its key.</summary>
        public event Action<string> ActionRequested;
        /// <summary>The zone whose keys a list of shortcuts is picked on.</summary>
        public ZoneInfo Zone;
        /// <summary>The color themes its color lists offer (null = none).</summary>
        public ColorThemes Themes;

        int _scroll, _contentH;
        bool _dragThumb, _hoverBar;
        int _dragOffset;
        /// <summary>
        /// The rows live in this one panel and scrolling moves IT, as ScrollHost does. Before, every
        /// row's controls were moved one by one at each scroll step - forty window moves per step, each with its own
        /// copy of the pixels on the screen - and fast scrolling left slices of rows behind that no repaint removed
        /// (a section header gone under slices of the note below it).
        /// </summary>
        readonly Panel _content;

        public ParamPanel()
        {
            BackColor = Theme.Panel;
            ForeColor = Theme.Text;
            Font = Theme.Body;
            _content = new Panel();
            _content.BackColor = BackColor;
            _content.Location = new Point(0, 0);
            Controls.Add(_content);
            Size = Theme.SZ(360, 300);
        }

        protected override void OnBackColorChanged(EventArgs e) { base.OnBackColorChanged(e); if (_content != null) _content.BackColor = BackColor; }

        /// <summary>The panel the rows sit in (TestUnavailableLetsGo looks for the switch among its children).</summary>
        Control RowsPanel { get { return _content; } }

        Dictionary<string, object> Values { get { return _values; } }
        public ParamSpec[] Specs { get { return _specs; } }

        /// <summary>Rebuilds all rows. values may be null (defaults are used); missing keys are filled from the defaults.</summary>
        void Bind(ParamSpec[] specs, Dictionary<string, object> values) { Bind(specs, values, false); }

        /// <summary>Like Bind(specs, values); keepScroll = the panel stays where it was scrolled to (the rows of the same layer were rebuilt because a choice added or removed some).</summary>
        public void Bind(ParamSpec[] specs, Dictionary<string, object> values, bool keepScroll)
        {
            int scroll = keepScroll ? _scroll : 0;
            // a turn of the wheel still gliding ends here: it went on placing the NEW rows at the old
            // rows' target, and a layer chosen during the glide showed its settings scrolled down
            if (_wheel != null) _wheel.Stop(scroll);
            _binding = true;
            _content.SuspendLayout();
            try
            {
                Clear();
                _specs = specs ?? new ParamSpec[0];
                _values = EffectParams.WithDefaults(values, _specs);
                _committed = new Dictionary<string, object>(_values);   // what the rows show now is what is committed
                _rebindQueued = false;
                var p = new EffectParams(_values);
                string group = null;
                // Group parameters that share a group name even when the effect lists them apart, so each group header
                // appears once. Groups keep their first-appearance order; parameters keep their order inside a group.
                var groupOrder = new List<string>();
                foreach (ParamSpec s in _specs)
                {
                    if (s == null) continue;
                    string gname = s.Group ?? "";
                    if (!groupOrder.Contains(gname)) groupOrder.Add(gname);
                }
                var ordered = new List<ParamSpec>(_specs.Length);
                foreach (string gname in groupOrder)
                    foreach (ParamSpec s in _specs)
                        if (s != null && (s.Group ?? "") == gname) ordered.Add(s);
                foreach (ParamSpec spec in ordered)
                {
                    if (spec == null) continue;
                    if (Hidden(spec)) continue;   // before its group's header: a group of hidden rows has no header either
                    if (!ParamSpec.Applies(spec, _specs, p)) continue;   // it does nothing with what is chosen above
                    if (!string.IsNullOrEmpty(spec.Group) && spec.Group != group)
                    {
                        group = spec.Group;
                        var hdr = new SectionHeader(L.T(spec.Group));
                        var hr = new Row(); hr.Editor = hdr; hr.FullWidth = true; hr.Height = Theme.S(34);
                        _content.Controls.Add(hdr); _rows.Add(hr);
                    }
                    Row row = MakeRow(spec, p);
                    if (row == null) continue;
                    if (row.Label != null) _content.Controls.Add(row.Label);
                    _content.Controls.Add(row.Editor);
                    _rows.Add(row);
                }
                if (_specs.Length > 0)
                {
                    _reset = new DarkButton(L.T("Reset to defaults"));
                    _reset.Small = true; _reset.AutoSizeToText = true;
                    _reset.Click += delegate { ResetToDefaults(); };
                    Explain.Set(_reset, L.T("Reset to defaults"), L.T("Puts every setting of this effect back to the value it had when it was added."));
                    _content.Controls.Add(_reset);
                }
            }
            finally
            {
                _content.ResumeLayout(false);
                _binding = false;
            }
            _scroll = 0;
            Relayout();
            if (scroll > 0) SetScroll(scroll);
        }

        /// <summary>A number changed somewhere else - the center, moved on the drawing: its slider follows, and nothing is told.</summary>
        public void Follow(string key, double value)
        {
            _values[key] = value; _committed[key] = value;
            foreach (Row r in _rows)
            {
                var s = r.Editor as SliderControl;
                if (s != null && r.Spec != null && r.Spec.Key == key) s.SetValueSilent(value);
            }
        }

        void Clear()
        {
            var old = new List<Control>();
            foreach (Control c in _content.Controls) old.Add(c);
            _content.Controls.Clear();
            // disposed, each row lets go of its hover box and its explanation by itself (UiUtil.SetHoverBox, Explain)
            foreach (Control c in old) { try { c.Dispose(); } catch { } }
            _rows.Clear();
            _reset = null;
        }

        Row MakeRow(ParamSpec spec, EffectParams p)
        {
            var row = new Row();
            row.Spec = spec;
            string key = spec.Key;
            switch (spec.Type)
            {
                case ParamType.Frames:
                    {
                        var info = new DarkLabel();
                        info.Text = L.T("Frame editor") + (string.IsNullOrEmpty(spec.Label) ? "" : " (" + L.T(spec.Label) + ")");
                        info.Dim = true; info.AutoSize = false;
                        row.Editor = info; row.FullWidth = true; row.Height = Theme.S(28);
                        return row;
                    }
                case ParamType.Note:
                    {
                        // a note that belongs to a signal (the effects that read the embedded controller) is only there
                        // while the signal is blocked - no administrator rights -, and a click on it offers the switch, like a
                        // dimmed switch does
                        if (spec.Signals != null && !Blocked(spec)) return null;
                        // the reason the signal's driver gives (Capabilities.OfParam) is in the question a click asks and in the explain mode
                        string why = null;
                        if (spec.Signals != null) Capabilities.OfParam(spec, out why);
                        var note = new NoteLabel(L.T(spec.Label ?? ""));
                        if (spec.Signals != null)
                        {
                            ParamSpec sp = spec;
                            note.Cursor = CursorShape.Hand;
                            note.Click += delegate { Action<ParamSpec> h = AdministratorNeeded; if (h != null) h(sp); };
                        }
                        note.Resize += delegate { if (!_layouting && !_binding) Relayout(); };
                        Explain.Set(note, L.T("Note"), string.IsNullOrEmpty(why) ? note.Text : L.T(why));
                        row.Editor = note; row.FullWidth = true; row.Variable = true; row.Height = Theme.S(24);
                        return row;
                    }
                case ParamType.Action:
                    {
                        var btn = new DarkButton(L.T(spec.Label ?? spec.Key));
                        btn.Small = true; btn.AutoSizeToText = true;
                        btn.Enabled = !spec.Disabled;
                        btn.Click += delegate { Action<string> h = ActionRequested; if (h != null) h(key); };
                        string atip = L.T(spec.Description);
                        btn.HelpText = atip;
                        Explain.Set(btn, btn.Text, atip);
                        row.Editor = btn; row.FullWidth = true; row.Height = Theme.S(34);
                        return row;
                    }
                case ParamType.Shortcuts:
                    {
                        var e = new ShortcutListEditor(Zone);
                        e.SetLists(p.List(key));
                        e.ListsChanged += delegate { Set(key, e.GetLists(), false); };
                        e.ListsCommitted += delegate { Set(key, e.GetLists(), true); };
                        e.Resize += delegate { if (!_layouting && !_binding) Relayout(); };
                        row.Editor = e; row.Variable = true; row.Height = Theme.S(32);
                        break;
                    }
                case ParamType.Steps:
                    {
                        var e = new StepListEditor();
                        e.MaxSteps = spec.Max >= 1 ? (int)spec.Max : DeviceProgram.MaxSteps;
                        e.SetSteps(p.List(key));
                        e.StepsChanged += delegate { Set(key, e.GetSteps(), false); };
                        e.StepsCommitted += delegate { Set(key, e.GetSteps(), true); };
                        e.Resize += delegate { if (!_layouting && !_binding) Relayout(); };
                        row.Editor = e; row.Variable = true; row.Height = Theme.S(32);
                        break;
                    }
                case ParamType.Number:
                case ParamType.Angle:
                    {
                        var s = new SliderControl();
                        double min = spec.Min, max = spec.Max, step = spec.Step;
                        if (spec.Type == ParamType.Angle) { min = 0; max = 360; if (step <= 0) step = 1; }
                        if (max <= min) max = min + 1;
                        s.Minimum = min; s.Maximum = max; s.Step = step;
                        s.Unit = spec.Type == ParamType.Angle ? "°" : (spec.Unit ?? "");
                        s.DefaultValue = ToDouble(spec.Default, min);
                        s.SetValueSilent(p.Num(key, s.DefaultValue));
                        s.ValueChanged += delegate { Set(key, s.Value, false); };
                        s.ValueCommitted += delegate { Set(key, s.Value, true); };
                        row.Editor = s; row.Height = Theme.S(32);
                        break;
                    }
                case ParamType.Bool:
                    {
                        var t = new ToggleSwitch();
                        t.AutoSize = true;
                        t.SetCheckedSilent(p.Bool(key, spec.Default is bool && (bool)spec.Default));
                        t.CheckedChanged += delegate { Set(key, t.Checked, true); };
                        if (Blocked(spec))
                        {
                            // the feature needs rights the app does not have: dimmed, and a click explains instead of flipping
                            ParamSpec sp = spec;
                            t.Unavailable = true;
                            // a switch that was set while the app had the rights can still be switched OFF without them
                            t.UnavailableClick += delegate { if (t.Checked) { t.Checked = false; return; } Action<ParamSpec> h = AdministratorNeeded; if (h != null) h(sp); };
                        }
                        row.Editor = t; row.Height = Theme.S(30);
                        break;
                    }
                case ParamType.Color:
                    {
                        var c = new ColorSwatch();
                        c.SetColorSilent(UiUtil.ToColor(p.Color(key, spec.Default as string ?? "#ffffff")));
                        c.ColorChanged += delegate { Set(key, Theme.ToHex(c.Color), false); };
                        c.ColorCommitted += delegate { Set(key, Theme.ToHex(c.Color), true); };
                        row.Editor = c; row.Height = Theme.S(32);
                        break;
                    }
                case ParamType.ColorList:
                    {
                        var e = new ColorListEditor();
                        e.Themes = Themes;
                        e.MaxColors = spec.Max >= 1 ? (int)spec.Max : ParamSpec.MaxColors;
                        var list = new List<Color>();
                        foreach (int[] rgb in p.Colors(key, spec.Default as string[] ?? new string[] { "#ffffff" })) list.Add(UiUtil.ToColor(rgb));
                        e.Colors = list;
                        e.ColorsChanged += delegate { Set(key, HexObjects(e), false); };
                        e.ColorsCommitted += delegate { Set(key, HexObjects(e), true); };
                        e.Resize += delegate { if (!_layouting && !_binding) Relayout(); };
                        row.Editor = e; row.Variable = true; row.Height = Theme.S(32);
                        break;
                    }
                case ParamType.Enum:
                    {
                        var d = new DropDown();
                        string[] options = spec.Options ?? new string[0];
                        string[] labels = spec.OptionLabels != null && spec.OptionLabels.Length == options.Length ? spec.OptionLabels : options;
                        var shown = new string[labels.Length];
                        for (int li = 0; li < labels.Length; li++) shown[li] = L.T(labels[li]);
                        d.Items = shown;
                        if (spec.OptionHelp != null && spec.OptionHelp.Length == options.Length)
                        {
                            var help = new string[options.Length];
                            for (int hi = 0; hi < help.Length; hi++) help[hi] = L.T(spec.OptionHelp[hi]);
                            d.ItemHelp = help;
                        }
                        string cur = p.Enum(key, spec.Default as string, options);
                        d.SetSelectedIndexSilent(Array.IndexOf(options, cur));
                        d.SelectedIndexChanged += delegate { if (d.SelectedIndex >= 0 && d.SelectedIndex < options.Length) Set(key, options[d.SelectedIndex], true); };
                        row.Editor = d; row.Height = Theme.S(36);
                        break;
                    }
                case ParamType.Text:
                default:
                    {
                        var tb = new DarkTextBox();
                        tb.Text = p.Str(key, spec.Default as string ?? "");
                        // live with every keystroke; final when the box is left or Enter is pressed - Set commits only a
                        // text that differs from the one committed last
                        tb.TextChanged += delegate { Set(key, tb.Text, false); };
                        tb.Leave += delegate { Set(key, tb.Text, true); };
                        tb.KeyDown += delegate(object s, KeyEventArgs ke) { if (ke.KeyCode == Keys.Enter) { Set(key, tb.Text, true); ke.Handled = true; ke.SuppressKeyPress = true; } };
                        row.Editor = tb; row.Height = Theme.S(34);
                        break;
                    }
            }
            if (spec.Disabled) row.Editor.Enabled = false;
            var lbl = new DarkLabel();
            // a row named with the zone's or a driver's words (ParamSpec.LabelArgs: "Mute",
            // a performance mode's name) - the pattern through the language pack, the words as they are
            lbl.Text = spec.LabelArgs != null ? L.F(spec.Label ?? "", spec.LabelArgs) : L.T(spec.Label ?? spec.Key);
            lbl.Dim = true; lbl.AutoSize = false;
            if (spec.Disabled) lbl.Muted = true;
            string tip = L.T(spec.Description);
            if (Blocked(spec))
            {
                if (spec.Type == ParamType.Bool) tip += "\r\n" + L.T("Not available now: the app runs without administrator rights. Click the switch to change that.");
                else
                {
                    // A blocked row that is not a switch - the performance mode's colors - had
                    // only the switch's look-alike tip ("click the switch", and it has none) and looked fully active. Now its
                    // name is muted and a click on it offers administrator mode, as a dimmed switch or a signal's note does;
                    // its editor stays usable, so a value can be chosen before the app has the rights (it only shows then).
                    lbl.Muted = true;
                    lbl.Cursor = CursorShape.Hand;
                    ParamSpec sp = spec;
                    lbl.Click += delegate { Action<ParamSpec> h = AdministratorNeeded; if (h != null) h(sp); };
                    tip += "\r\n" + L.T("Not available now: the app runs without administrator rights. Click its name to change that.");
                }
            }
            lbl.HelpText = tip;
            row.Label = lbl;
            // a screen reader names the editor by its parameter, as the eye reads it from the label
            // beside it, and reads the tip as its description: the editor has no label of its own
            row.Editor.AccessibleName = lbl.Text;
            row.Editor.AccessibleDescription = tip;
            // the explain mode names the parameter above its description (an editor has no label of its own)
            Explain.Set(row.Editor, lbl.Text, tip);
            Explain.Set(lbl, lbl.Text, tip);
            return row;
        }

        /// <summary>UI shots: a switch that needs rights the app does not have and is ON - one click switches it off, the next one offers the rights.</summary>
        internal static string TestUnavailableLetsGo()
        {
            if (Installer.IsElevated) return "not testable here (the app has the rights)";
            using (var p = new ParamPanel())
            {
                // a signal a driver here reads only with the rights (on the reference machine the Fn lock is one: its
                // driver reads the embedded controller); on a machine where it is readable, or read by no driver,
                // nothing is blocked and there is nothing to test
                ParamSpec spec = ParamSpec.Bool("x", "X", true, "x").NeedsSignal(SignalNames.FnLock);
                if (!Blocked(spec)) return NotBlockedHere;
                var values = new Dictionary<string, object>();
                values["x"] = true;
                p.Bind(new ParamSpec[] { spec }, values);
                try
                {
                    foreach (Control c in p.RowsPanel.Controls)
                    {
                        var t = c as ToggleSwitch;
                        if (t == null) continue;
                        bool asked = false;
                        p.AdministratorNeeded += delegate { asked = true; };
                        t.Toggle();
                        object now;
                        bool off = !t.Checked && !asked && p.Values.TryGetValue("x", out now) && now is bool && !(bool)now;
                        t.Toggle();   // off now: this click is the one that offers the rights
                        return (off ? "on: one click switches it off" : "ON: IT CANNOT BE SWITCHED OFF") + ", off: the next click " + (asked && !t.Checked ? "offers the rights" : "DOES NOT OFFER THE RIGHTS");
                    }
                    return "NO SWITCH FOUND";   // the signal is blocked, so its row is there: not finding it is a failure
                }
                finally { p.Bind(new ParamSpec[0], null); }   // (the rows go, and what they registered with them)
            }
        }

        /// <summary>
        /// The answer of the two tests here (TestUnavailableLetsGo above, TestBlockedNonSwitch below) where the signal
        /// they use is not blocked: nothing to test - as where the app has the rights.
        /// </summary>
        const string NotBlockedHere = "not testable here (the Fn lock is not blocked on this machine: readable without the rights, or read by no driver)";

        /// <summary>
        /// UI shots: a row that needs rights the app does not have and is not a switch (the
        /// performance mode's colors) - its name muted, its tip pointing to its name (not to a switch it has not), its
        /// editor still usable, and a click on its name offering the rights.
        /// </summary>
        internal static string TestBlockedNonSwitch()
        {
            if (Installer.IsElevated) return "not testable here (the app has the rights)";
            using (var p = new ParamPanel())
            {
                ParamSpec spec = ParamSpec.Color("x", "X", "#ff0000", "x").NeedsSignal(SignalNames.FnLock);   // as in TestUnavailableLetsGo
                if (!Blocked(spec)) return NotBlockedHere;
                p.Bind(new ParamSpec[] { spec }, null);
                try
                {
                    foreach (Row r in p._rows)
                    {
                        if (!ReferenceEquals(r.Spec, spec)) continue;
                        var lbl = r.Label as DarkLabel;
                        if (lbl == null) return "a row WITHOUT A NAME";
                        string tip = lbl.HelpText ?? "";
                        bool tipOk = tip.Contains(L.T("Not available now: the app runs without administrator rights. Click its name to change that."))
                            && !tip.Contains(L.T("Not available now: the app runs without administrator rights. Click the switch to change that."));
                        bool asked = false;
                        p.AdministratorNeeded += delegate { asked = true; };
                        lbl.TestClick();
                        return (lbl.Muted ? "name muted" : "NAME IS NOT MUTED") + ", " + (tipOk ? "its tip points to its name" : "ITS TIP IS NOT RIGHT") + ", "
                            + (r.Editor.Enabled ? "the color stays editable" : "THE COLOR IS NOT EDITABLE") + ", " + (asked ? "a click on its name offers the rights" : "A CLICK ON ITS NAME DOES NOT OFFER THE RIGHTS");
                    }
                    return "NO ROW FOUND";   // the signal is blocked, so its row is there: not finding it is a failure
                }
                finally { p.Bind(new ParamSpec[0], null); }   // (the rows go, and what they registered with them)
            }
        }

        internal ColorListEditor TestColorList { get { foreach (Row r in _rows) if (r.Editor is ColorListEditor e) return e; return null; } }

        static List<object> HexObjects(ColorListEditor e)
        {
            var l = new List<object>();
            foreach (string h in e.HexList()) l.Add(h);
            return l;
        }

        static double ToDouble(object o, double def)
        {
            if (o == null) return def;
            try { return Convert.ToDouble(o, System.Globalization.CultureInfo.InvariantCulture); } catch { return def; }
        }

        /// <summary>
        /// An editor's value: ParamChanged when it differs from the value the panel holds, then - commit = the edit is
        /// final - ParamCommitted when it differs from the value committed last (both were raised
        /// for every call, changed or not; see _committed). A live edit that ends where it began (a slider dragged and
        /// back, a picker that ends on its color) commits nothing: its live changes have put the value back already.
        /// </summary>
        void Set(string key, object value, bool commit)
        {
            if (_binding) return;
            object now;
            if (!_values.TryGetValue(key, out now) || !Json.ValueEquals(now, value))
            {
                _values[key] = value;
                Action<string, object> changed = ParamChanged;
                if (changed != null) changed(key, value);
            }
            if (!commit) return;
            object last;
            if (_committed.TryGetValue(key, out last) && Json.ValueEquals(last, value)) return;
            _committed[key] = value;
            Action<string, object> committed = ParamCommitted;
            if (committed != null) committed(key, value);
            foreach (ParamSpec s in _specs) if (s != null && s.WhenKey == key) { RebindSoon(key); break; }
        }

        /// <summary>
        /// A choice other settings depend on was made (ParamSpec.When): the rows are built again where the panel
        /// is scrolled to, once the event that made the choice is over, and the choice keeps the focus. An owner that binds
        /// the panel itself in the meantime has done it already (Bind clears _rebindQueued).
        /// </summary>
        void RebindSoon(string key)
        {
            if (_rebindQueued || IsDisposed || !IsHandleCreated) return;
            _rebindQueued = true;
            try
            {
                BeginInvoke((Action)delegate
                {
                    if (!_rebindQueued || IsDisposed) return;
                    bool focused = ContainsFocus;
                    Bind(_specs, _values, true);
                    if (focused) foreach (Row r in _rows) if (r.Spec != null && r.Spec.Key == key) { r.Editor.Focus(); break; }
                });
            }
            catch { _rebindQueued = false; }
        }

        /// <summary>
        /// "Reset to defaults": every parameter that is not at its spec default goes back to it, the editors follow, and the
        /// owner hears of it once - ParamsReset with the keys and values in the order of the specs (nothing when every value
        /// was at its default). The settings that have no row with what is chosen (ParamSpec.When) go back with the others.
        /// A ParamChanged and a ParamCommitted for every spec made one undo step and
        /// one design push each: one Ctrl+Z gave a design that never existed (every parameter reset but the last), and an
        /// effect with many rows pushed older steps out of the undo history. The defaults are fresh copies (EffectParams.Defaults).
        /// </summary>
        void ResetToDefaults()
        {
            Dictionary<string, object> defaults = EffectParams.Defaults(_specs);
            var changed = new List<KeyValuePair<string, object>>();
            foreach (ParamSpec spec in _specs)
            {
                object v, now;
                if (spec == null || !defaults.TryGetValue(spec.Key, out v)) continue;
                if (_values.TryGetValue(spec.Key, out now) && Json.ValueEquals(now, v)) continue;
                _values[spec.Key] = v;
                _committed[spec.Key] = v;   // the reset is the commit (ParamsReset): leaving the box afterwards is none
                UpdateEditor(spec.Key);
                changed.Add(new KeyValuePair<string, object>(spec.Key, v));
            }
            Action<List<KeyValuePair<string, object>>> h = ParamsReset;
            if (changed.Count > 0 && h != null) h(changed);   // (the page binds the rows again: a choice other rows depend on may have changed)
        }

        /// <summary>The editor of a parameter shows its stored value again, without raising events (Reset to defaults).</summary>
        void UpdateEditor(string key)
        {
            foreach (Row r in _rows)
            {
                if (r.Spec == null || r.Spec.Key != key) continue;
                var p = new EffectParams(_values);
                _binding = true;
                try
                {
                    var s = r.Editor as SliderControl; if (s != null) { s.SetValueSilent(p.Num(key, s.DefaultValue)); continue; }
                    var t = r.Editor as ToggleSwitch; if (t != null) { t.SetCheckedSilent(p.Bool(key, false)); continue; }
                    var c = r.Editor as ColorSwatch; if (c != null) { c.SetColorSilent(UiUtil.ToColor(p.Color(key, "#ffffff"))); continue; }
                    var e = r.Editor as ColorListEditor;
                    if (e != null)
                    {
                        var list = new List<Color>();
                        foreach (int[] rgb in p.Colors(key, new string[] { "#ffffff" })) list.Add(UiUtil.ToColor(rgb));
                        e.Colors = list; continue;
                    }
                    var d = r.Editor as DropDown; if (d != null) { d.SetSelectedIndexSilent(Array.IndexOf(r.Spec.Options ?? new string[0], p.Str(key, null))); continue; }
                    var tb = r.Editor as DarkTextBox; if (tb != null) { string txt = p.Str(key, ""); if (tb.Text != txt) tb.Text = txt; continue; }
                    var se = r.Editor as StepListEditor; if (se != null) { se.SetSteps(p.List(key)); continue; }
                    var sl = r.Editor as ShortcutListEditor; if (sl != null) { sl.SetLists(p.List(key)); continue; }
                }
                finally { _binding = false; }
            }
        }

        // ---- layout ----
        protected override void OnResize(EventArgs e) { base.OnResize(e); Relayout(); }

        int MaxScroll { get { return Math.Max(0, _contentH - ClientSize.Height); } }
        bool HasBar { get { return _contentH > ClientSize.Height; } }
        Rectangle BarRect { get { return new Rectangle(ClientSize.Width - Theme.S(8), Theme.S(2), Theme.S(6), ClientSize.Height - Theme.S(4)); } }

        Rectangle ThumbRect
        {
            get
            {
                if (!HasBar) return Rectangle.Empty;
                Rectangle bar = BarRect;
                int th = Math.Max(Theme.S(20), (int)((long)bar.Height * ClientSize.Height / Math.Max(1, _contentH)));
                int ty = bar.Y + (int)((long)(bar.Height - th) * _scroll / Math.Max(1, MaxScroll));
                return new Rectangle(bar.X, ty, bar.Width, th);
            }
        }

        public void ScrollBy(int px) { SetScroll(_scroll + px); }

        /// <summary>
        /// UI shots: a parameter's row as the panel shows it - its name, and " (dimmed)"
        /// when it looks so (a switch shown unavailable, a muted name) -, or null when the panel has no row for it
        /// (hidden). Read from the controls, so a shot reports what the panel shows, not what the rules say it should.
        /// </summary>
        internal string TestRowShown(string key)
        {
            foreach (Row r in _rows)
            {
                if (r.Spec == null || r.Spec.Key != key) continue;
                var lbl = r.Label as DarkLabel;
                var t = r.Editor as ToggleSwitch;
                bool dimmed = (t != null && t.Unavailable) || (lbl != null && lbl.Muted);
                string name = lbl != null ? lbl.Text : (r.Editor != null ? r.Editor.Text : key);
                return name + (dimmed ? " (dimmed)" : "");
            }
            return null;
        }

        /// <summary>UI shots: scrolls the row of a parameter to the top of the panel (as far as the panel scrolls); nothing when there is none.</summary>
        internal void TestScrollToRow(string key)
        {
            foreach (Row r in _rows)
                if (r.Spec != null && r.Spec.Key == key) { SetScroll((r.Label ?? r.Editor).Top - Theme.S(4)); return; }
        }

        WheelGlide _wheel;       // the wheel glides (the same as in ScrollHost and the lists)
        Fade _barFade;           // the thumb's highlight comes and goes

        void SetScroll(int v)
        {
            if (v > MaxScroll) v = MaxScroll;
            if (v < 0) v = 0;
            if (_wheel != null) _wheel.Stop(v);   // every way of scrolling but the wheel is immediate and ends a glide
            Place(v);
        }

        void Place(int v)
        {
            if (v > MaxScroll) v = MaxScroll;
            if (v < 0) v = 0;
            if (v == _scroll) return;
            _scroll = v;
            if (_content.Top != -v) _content.Top = -v;   // one window moves; the rows keep their places inside it
            Invalidate();                                 // the thumb
        }

        void ShowBar()
        {
            bool on = _dragThumb || _hoverBar;
            if (_barFade == null) { if (!on) return; _barFade = new Fade(this, 0.0); }
            _barFade.To(on ? 1.0 : 0.0, on ? Motion.HoverIn : Motion.HoverOut);
            Invalidate();
        }

        /// <summary>Takes the wheel only when the rows scroll: a panel that shows all its rows passes it on to the page around it (see DarkListView.OnMouseWheel).</summary>
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (HasBar)
            {
                e.Handled = true;
                if (_wheel == null) _wheel = new WheelGlide(this, delegate { return _scroll; }, delegate { return MaxScroll; }, ScrollBy, Place);
                _wheel.Wheel(e.Delta, Theme.S(48), Theme.S(48));
            }
            base.OnMouseWheel(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || !HasBar || e.X < BarRect.X - Theme.S(4)) return;
            Rectangle th = ThumbRect;
            if (e.Y >= th.Y && e.Y < th.Bottom) { _dragThumb = true; _dragOffset = e.Y - th.Y; Capture = true; ShowBar(); }
            else ScrollBy(e.Y < th.Y ? -ClientSize.Height : ClientSize.Height);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragThumb)
            {
                Rectangle bar = BarRect; int th = ThumbRect.Height;
                SetScroll((int)((long)(e.Y - bar.Y - _dragOffset) * MaxScroll / Math.Max(1, bar.Height - th)));
                return;
            }
            bool hb = HasBar && e.X >= BarRect.X - Theme.S(4);
            if (hb != _hoverBar) { _hoverBar = hb; ShowBar(); }
        }

        /// <summary>The left button's release ends the thumb drag it began - not another button's.</summary>
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); if (_dragThumb && e.Button == MouseButtons.Left) { _dragThumb = false; Capture = false; ShowBar(); } }
        /// <summary>The capture went away in the middle of a thumb drag (Alt+Tab, a dialog): no mouse-up follows, and the panel would go on scrolling with every mouse move.</summary>
        protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if (_dragThumb && !Capture) { _dragThumb = false; ShowBar(); } }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (_hoverBar) { _hoverBar = false; ShowBar(); } }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (!HasBar) return;
            Graphics g = e.Graphics;
            Rectangle br = BarRect, th = ThumbRect;
            Theme.FillRoundRect(g, br, br.Width / 2f, Theme.WithAlpha(Theme.Panel3, 120));
            Theme.FillRoundRect(g, th, th.Width / 2f, Theme.Mix(Theme.BorderLight, Theme.TextMuted, _barFade != null ? _barFade.Value : 0.0));
        }

        void Relayout()
        {
            if (_layouting || _binding) return;
            _layouting = true;
            try
            {
                int padX = Theme.S(4), padY = Theme.S(4);
                int w = Math.Max(Theme.S(120), ClientSize.Width - 2 * padX - Theme.S(10));
                // the rows are placed inside the content panel, from its top: scrolling moves that panel, not them
                // the names' column is as wide as the widest name needs - 40 % of the row at most: it
                // was 40 % whatever the names said, and at the smallest window the editors' column cut a choice's distinctive
                // end ("Volume and screen brightness (the one th...") beside a names' column half empty
                int widest = 0;
                foreach (Row r in _rows)
                {
                    var name = r.Label as DarkLabel;
                    if (!r.FullWidth && name != null) widest = Math.Max(widest, UiUtil.Measure(name.Text, name.TextFont).Width);
                }
                int lw = Math.Min(w * LabelPercent / 100, Math.Max(Theme.S(60), widest + Theme.S(4)));
                int gap = Theme.S(8);
                int ex = padX + lw + gap;
                int ew = Math.Max(Theme.S(60), w - lw - gap);
                int y = padY;
                foreach (Row r in _rows)
                {
                    if (r.FullWidth)
                    {
                        int h = r.Height;
                        var hdr = r.Editor as SectionHeader;
                        if (hdr != null) { r.Editor.SetBounds(padX, y + Theme.S(6), w, Theme.S(28)); }
                        else if (r.Editor is DarkButton)
                        {
                            // an action row: the button keeps its own size, right-aligned like "Reset to defaults"
                            r.Editor.Location = new Point(padX + w - r.Editor.Width, y + (h - r.Editor.Height) / 2);
                        }
                        else if (r.Variable)
                        {
                            // a note: as tall as its wrapped text
                            h = r.Editor.GetPreferredSize(new Size(w, 0)).Height + Theme.S(6);
                            r.Height = h;
                            r.Editor.SetBounds(padX, y + Theme.S(3), w, h - Theme.S(6));
                        }
                        else r.Editor.SetBounds(padX, y, w, h);
                        y += h;
                        continue;
                    }
                    int eh, inset = 0;
                    if (r.Variable)
                    {
                        // a color list keeps room above its first row for the remove button: it is placed that much higher, so its swatches stay where they were
                        var cle = r.Editor as ColorListEditor;
                        if (cle != null) inset = cle.TopInset;
                        r.Editor.Width = ew;
                        eh = r.Editor.GetPreferredSize(new Size(ew, 0)).Height;
                        r.Height = eh - inset + Theme.S(8);
                    }
                    else if (r.Editor is DarkTextBox) eh = r.Editor.Height;
                    else if (r.Editor is ToggleSwitch) eh = Theme.S(22);
                    else eh = Theme.S(28);
                    int rowH = r.Height;
                    int ey = y + (rowH - eh) / 2;
                    if (r.Variable) ey = y + Theme.S(4) - inset;
                    // a switch keeps its own width; every other editor takes the column (a branch of its
                    // own for a color swatch did what this one does)
                    if (r.Editor is ToggleSwitch) r.Editor.SetBounds(ex, ey, r.Editor.Width, eh);
                    else r.Editor.SetBounds(ex, ey, ew, eh);
                    r.Label.SetBounds(padX, y, lw, r.Variable ? Theme.S(32) : rowH);
                    y += rowH;
                }
                if (_reset != null)
                {
                    y += Theme.S(10);
                    _reset.Location = new Point(padX + w - _reset.Width, y);
                    y += _reset.Height;
                }
                y += padY;
                _contentH = y;
                int max = MaxScroll;
                if (_scroll > max) _scroll = max;   // the content shrank
                // the content panel leaves the scrollbar's strip at the right free (the bar is painted by this panel)
                _content.SetBounds(0, -_scroll, Math.Max(1, ClientSize.Width - Theme.S(10)), Math.Max(1, _contentH));
            }
            finally { _layouting = false; }
            Invalidate();
        }
    }
}
