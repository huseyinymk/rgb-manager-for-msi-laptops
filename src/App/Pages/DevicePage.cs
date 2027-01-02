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
using System.Globalization;
using RgbManagerForMsiLaptops.Ui;
using RgbManagerForMsiLaptops.Core;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// Editor of one lighting zone. Top: three columns — the layers on the left (the effect library opens over that
    /// column through the "+" button), the selected layer's settings in the middle - its options, opacity and blend,
    /// at their end (LayerOptionsUi) -, the device settings on the right. Bottom: live view with the Live Preview / Cancel / Save strip. The page owns a working
    /// copy of the DeviceDesign; every edit is pushed to the engine as the device's EDIT design (shown in the live
    /// view, sent to the hardware only while Live Preview is on). Save applies it and writes the profile; Cancel
    /// discards it. Undo / redo keep snapshots of the working copy (one per committed edit, up to 50). UI thread only.
    /// </summary>
    public class DevicePage : PageBase
    {
        // the "Hardware" heading is gone - the animations the device plays by itself stand among the other
        // effects (heading "Effects"), and a row says with its "H" that the device can play it by itself (BadgesOf).
        // the "Static" heading went the same way - two rows did not make a group
        const string GroupAnimated = "Effects", GroupReactive = "Reactive", GroupSystem = "System", GroupMine = "My animations", GroupTriggers = "Layer groups";
        const int UndoLimit = 50;
        static readonly object TriggerMarker = new object();   // the library row that adds a trigger layer
        static readonly object SequenceMarker = new object();  // …and the one that adds a sequence

        readonly ZoneInfo _zone;     // the zone this page edits (one of the loop's: recognition)
        readonly string _zoneId;
        DeviceDesign _design = new DeviceDesign();
        string _selectedLayerId;
        bool _pushing, _syncing, _splitInit, _dirty, _libOpen;
        List<CustomAnimation> _anims = new List<CustomAnimation>();
        readonly List<DeviceDesign> _undo = new List<DeviceDesign>();
        readonly List<DeviceDesign> _redo = new List<DeviceDesign>();
        DeviceDesign _undoBase;          // the working copy as it was after the last committed edit
        string _previewName;             // a library eye preview is showing (the name in the strip tag), else null

        readonly DarkLabel _stateTag;          // strip: the triggers active now (or what is being previewed)
        readonly Action _triggersHandler;      // App.TriggersChanged: the strip tag follows the triggers

        // layout
        readonly DarkSplitContainer _split;
        int _pendingViewTop = int.MinValue;   // MatchViewTop's wish while the page is hidden
        readonly Panel _left, _mid, _right;
        readonly Panel _layersFace;            // the left column's layers: heading, list, buttons (the effect library takes its place while it is open)
        readonly ScrollHost _rightHost;

        // left: layers
        readonly SectionHeader _layersHeader;
        readonly DarkListView _layers;
        readonly Toolbar _layerTools;
        readonly IconButton _btnAdd, _btnEye, _btnUp, _btnDown, _btnDup, _btnDel, _btnUndo, _btnRedo;

        // left: the effect library (over the layers while it is open)
        readonly Panel _libPanel;
        readonly SectionHeader _libHeader;
        readonly ColumnLine _lineLeft, _lineRight;
        readonly IconButton _libClose;
        readonly DarkTextBox _filter;
        readonly IconButton _filterClear;
        readonly DarkButton _deleteAnim;
        readonly DarkListView _library;
        readonly bool _hasMarks;         // the zone's device can play something by itself: rows can carry the H, and the list's explanation tells of it (LibraryText)

        // the live view's selection is the selected layer's key set: written back on every change
        bool _selectionSync;                                   // the selection is being set FROM the layer: do not write it back
        bool _maskPending;                                     // a mask edit awaits its undo snapshot (cleared by any snapshot / restore)
        readonly Ui.Timer _maskCommit;       // undo snapshot + list refresh a moment after the last change

        // middle
        readonly DarkLabel _effName, _effDesc, _targetLabel;
        readonly DropDown _target, _preset;
        readonly ParamPanel _params;
        readonly TriggerEditor _trigger;       // the middle column while a trigger layer is selected
        readonly DarkLabel _noLayer;

        // the trigger editor's "Test run": the selected trigger plays in the preview as its Run choice says
        readonly Ui.Timer _testTimer;
        int _testPhase;                        // 0 = none, 1 = the run plays, 2 = the run is over: the preview shows the stack without the trigger for a moment, 3 = (designs with entrance / exit animations) the moment before the trigger fires
        bool _testAnimated;                    // the run is shown with the layers' entrance / exit animations, the way it will really happen
        double _testRunSeconds, _testOverlap;  // how long phase 1 lasts; the exits of the trigger's layers (the run lets go that much earlier)
        bool _rebindQueued;                    // the settings panel is rebuilt once the event that asked for it is over
        string _testId;                        // the trigger under test
        int _testPassesLeft;                   // "a number of times": passes still to start
        double _testPassSeconds;

        // right: device
        readonly SectionHeader _deviceHeader;
        readonly SliderControl _brightness;
        readonly ToggleSwitch _enabled, _followMaster, _followScreen;
        readonly DropDown _mode;
        readonly DarkButton _saveAnim, _clear, _frameEd, _imageBtn, _copyBtn;
        bool _copyShown = true;                 // own flag (a control's Visible reads false inside a hidden window)
        // own flags as well, set where the controls are shown or hidden: the layouts read Control.Visible,
        // which reads false while the page is hidden (a page is built, reloaded and laid out off screen - StartPrebuild,
        // a stale page's reload, a change of scale), so a layout made then would leave out the Mode box, the frame
        // editor's button, the target row or the trigger editor. The flags say what the page shows whenever it is laid out.
        readonly bool _oneColor;                         // the lights have one color of their own: see the constructor
        readonly bool _frameEdShown, _imageShown;        // fixed while the app runs (the device's caps are): see the constructor
        bool _triggerShown, _targetShown, _presetShown, _deleteAnimShown;

        // bottom: live view + strip
        readonly LedViewBase _view;
        readonly Panel _bottom;
        readonly ToggleSwitch _livePreview;
        readonly DarkLabel _status;
        readonly DarkButton _cancel, _save;

        static readonly string[] ModeItems = { "Mode: Auto", "Mode: Software (streaming)", "Mode: Hardware (in-device)" };
        // the "nav" group is the keyboard package's (KeyboardLayout.KeyGroup): "Navigation keys", not the
        // reference keyboard's three ("PrtSc Ins Del" - a full-size keyboard's group has nine)
        // "All keys" and "Nothing" went from here: the Apply-to box beside it has them ("All
        // keys", "No key")
        static readonly string[] PresetKeys = { "", "wasd", "arrows", "numpad", "fkeys", "numbers", "letters", "modifiers", "nav", "left", "right", "invert" };
        static readonly string[] PresetLabels = { "Select keys…", "WASD", "Arrows", "Numpad", "F-keys", "Number row", "Letters", "Modifiers (Shift, Ctrl, Alt, Win, Fn)", "Navigation keys", "Left half", "Right half", "Invert selection" };
        readonly string[] _presetKeys;   // the rows of the Select-keys box: PresetKeys this zone's keyboard has keys for (PresetsFor)

        /// <summary>
        /// The key groups the Select-keys box offers on a keyboard of this layout: the first row,
        /// "Invert selection", and every group the layout has keys of (KeyboardLayout.KeyGroup). A group the keyboard does
        /// not have - the numpad of a keyboard without one - selected nothing, and the selected layer, whose keys ARE the
        /// selection, went to no key without a word. Static: the loop self-test asks it for other packages' layouts.
        /// </summary>
        static string[] PresetsFor(KeyboardLayout layout)
        {
            var offered = new List<string>();
            foreach (string key in PresetKeys)
                if (key.Length == 0 || key == "invert" || (layout != null && layout.KeyGroup(key).Count > 0)) offered.Add(key);
            return offered.ToArray();
        }

        public DevicePage(RgbAppContext app, ZoneInfo zone) : base(app)
        {
            _zone = zone;
            _zoneId = zone.Id;
            // The page's texts by the zone and its device. A keyboard's speak of keys, every other
            // zone's of LEDs - a strip, a matrix, a single light have none, and until then the page said "keys" on every
            // zone. And only a device that keeps its memory while the app is closed (LightCaps.PersistentTable: "static
            // colors stay in the device's memory, also while the app is not running") is told to go on without the app:
            // the H and Mode texts said so of every device that plays anything by itself, as the reference machine's
            // controllers do - the device contract does not promise it for in-device programs alone (the texts by what the
            // device can do: ModeText and the others after ZoneCaps). Both are fixed while the app runs, as the device's
            // caps are (LayerMakers).
            bool kb = zone.Type == ZoneType.Keyboard;
            // A light with one color of its own has no layers, no effects and no modes: the page is its Device column and
            // its picture. The rest is made and stays out of sight.
            _oneColor = DevicePackages.FixedColor(zone) != null;

            _split = new DarkSplitContainer();
            _split.Orientation = Orientation.Horizontal;
            _split.Dock = DockStyle.Fill;
            Controls.Add(_split);

            // ---- top: three columns ----
            _left = new Panel(); _left.BackColor = Theme.Bg; _left.Dock = DockStyle.Left; _left.Width = Theme.S(280);
            _right = new Panel(); _right.BackColor = Theme.Bg; _right.Dock = DockStyle.Right; _right.Width = Theme.S(280);
            _mid = new Panel(); _mid.BackColor = Theme.Bg; _mid.Dock = DockStyle.Fill;
            _lineLeft = new ColumnLine(); _lineLeft.Dock = DockStyle.Left;
            _lineRight = new ColumnLine(); _lineRight.Dock = DockStyle.Right;
            _split.Panel1.Controls.Add(_mid);
            _split.Panel1.Controls.Add(_lineLeft);    // docked from the last one on: the columns at the edges, the lines inside them, the middle between
            _split.Panel1.Controls.Add(_lineRight);
            _split.Panel1.Controls.Add(_left);
            _split.Panel1.Controls.Add(_right);
            if (_oneColor) { _left.Visible = _mid.Visible = _lineLeft.Visible = _lineRight.Visible = false; _right.Dock = DockStyle.Fill; }

            // ---- left: the layers - a fixed heading, the list, the fixed buttons under it ----
            // Only the list scrolls - by itself, with the wheel too -: the heading and the
            // buttons stay where they are (LayoutLeft). The whole column scrolled until then, with the layer's opacity and
            // blend ("Layer Options") under the buttons; those are at the end of the layer's settings now (LayerOptionsUi).
            _layersFace = new Panel(); _layersFace.BackColor = Theme.Bg; _layersFace.Dock = DockStyle.Fill; _left.Controls.Add(_layersFace);
            Panel lc = _layersFace;
            _layersHeader = new SectionHeader(L.T("Layers")); lc.Controls.Add(_layersHeader);
            _layers = new DarkListView(); _layers.ShowGroups = false; _layers.WrapTitles = true;   // a trigger's long name on as many lines as it needs
            _layers.EmptyText = L.T("No layers yet: press + below to add one.");   // (an empty list says so)
            _layers.SelectedChanged += delegate
            {
                if (_syncing) return;
                var li = _layers.SelectedItem as LayerListItem;
                // the settings of the layer that is left melt into those of the one chosen - a short melt: layers are clicked often
                PageTransition tr = IsPageVisible ? PageTransition.Begin(_mid, _mid) : null;
                if (tr != null) tr.Quick = true;
                try { SelectLayer(li != null && li.Layer != null ? li.Layer.Id : null, true); }
                finally { if (tr != null) tr.Play(_mid, PageMove.Fade, null, Rectangle.Empty, null, null); }
            };
            _layers.AllowDrag = true;
            _layers.ItemDropped += OnLayerDropped;
            // a click on empty room lets the selected layer go - under the rows of the list
            // and on the bare background of the column: a layer added then goes to the end of the list, not into the
            // trigger that happened to be selected (InsertAboveSelected)
            _layers.ClearOnEmptyClick = true;
            lc.MouseDown += delegate(object o, MouseEventArgs me)   // the column's bare room around the list (the list's own: ClearOnEmptyClick)
            {
                if (me.Button != MouseButtons.Left || _syncing || _layers.SelectedIndex < 0) return;
                _layers.SelectedIndex = -1;
            };
            Explain.Set(_layers, L.T("Layers"),
                L.T("This zone's layers; an upper one covers the ones under it. Click one to edit it, drag it to move it."));
            lc.Controls.Add(_layers);
            _layerTools = new Toolbar();
            _btnAdd = new IconButton(ButtonGlyph.Plus, L.T("Add a layer (choose an effect)")); _btnAdd.Accent = true; _btnAdd.Flat = false;
            _btnAdd.Click += delegate { if (_libOpen) CloseLibrary(); else OpenLibrary(); };
            // where the new layer goes, as InsertAt puts it: under a selected step of a sequence - the step after
            // it -, where the text said "above" for every selected layer. In InsertAt's order: a selected
            // trigger or sequence takes it in first - one that is a step of a sequence too, which the text sent both ways
            Explain.Set(_btnAdd, L.T("Add a layer"), L.T("Opens the effect list; the effect you click becomes a new layer."));
            // a crossed-out eye: the button hides / shows the layer, and an eye alone was read as "look at it"
            _btnEye = new IconButton(ButtonGlyph.EyeOff, L.T("Hide / show layer")); _btnEye.Click += delegate { ToggleLayerEnabled(); };
            Explain.Set(_btnEye, L.T("Hide / show layer"), L.T("Switches the layer off without deleting it."));
            // a step of a sequence moves too (MoveLayer: the list it sits in), and covers nothing - one step
            // shows at a time: it moves in the sequence's order
            _btnUp = new IconButton(ButtonGlyph.Up, L.T("Move layer up")); _btnUp.Click += delegate { MoveLayer(1); };
            Explain.Set(_btnUp, L.T("Move layer up"), L.T("Moves the layer one step up."));
            _btnDown = new IconButton(ButtonGlyph.Down, L.T("Move layer down")); _btnDown.Click += delegate { MoveLayer(-1); };
            Explain.Set(_btnDown, L.T("Move layer down"), L.T("Moves the layer one step down."));
            _btnDup = new IconButton(ButtonGlyph.Copy, L.T("Duplicate layer")); _btnDup.Click += delegate { DuplicateLayer(); };
            Explain.Set(_btnDup, L.T("Duplicate layer"), L.T("Makes a copy of the selected layer, right above it."));
            _btnDel = new IconButton(ButtonGlyph.Trash, L.T("Delete layer")); _btnDel.Click += delegate { DeleteLayer(); };
            Explain.Set(_btnDel, L.T("Delete layer"), L.T("Removes the selected layer."));
            _btnUndo = new IconButton(ButtonGlyph.Undo, L.T("Undo (Ctrl+Z)")); _btnUndo.Click += delegate { Undo(); };
            Explain.Set(_btnUndo, L.T("Undo"), L.T("Takes back the last change (Ctrl+Z)."));
            _btnRedo = new IconButton(ButtonGlyph.Redo, L.T("Redo (Ctrl+Y)")); _btnRedo.Click += delegate { Redo(); };
            Explain.Set(_btnRedo, L.T("Redo"), L.T("Puts back a change you just undid (Ctrl+Y)."));
            // eight buttons and two spacers share the column's width with the gaps between them: LayoutLeft takes the widest
            // gap at which they fit (Toolbar.FitGap)
            _layerTools.Add(_btnAdd); _layerTools.AddSpacer(3);
            _layerTools.Add(_btnEye); _layerTools.Add(_btnUp); _layerTools.Add(_btnDown); _layerTools.Add(_btnDup); _layerTools.Add(_btnDel);
            _layerTools.AddSpacer(6); _layerTools.Add(_btnUndo); _layerTools.Add(_btnRedo);
            lc.Controls.Add(_layerTools);

            // ---- left: the effect library, shown over the layers by "+" ----
            _libPanel = new Panel(); _libPanel.BackColor = Theme.Bg; _libPanel.Dock = DockStyle.Fill; _libPanel.Visible = false;
            _left.Controls.Add(_libPanel);
            _libHeader = new SectionHeader(L.T("Add a layer")); _libPanel.Controls.Add(_libHeader);
            // The close button is a CHILD of the header (the header's rule runs the full width underneath it): a
            // sibling on top of the header shows on screen, but DrawToBitmap (the UI shots) paints overlapping
            // siblings back to front the wrong way round and hid it; a child is always drawn over its parent.
            _libClose = new IconButton(ButtonGlyph.Close, L.T("Close the effect list")); _libClose.Flat = false;
            _libClose.Click += delegate { CloseLibrary(); };
            _libHeader.Controls.Add(_libClose);
            _filter = new DarkTextBox(); _filter.Placeholder = L.T("Filter effects");
            _filter.TextChanged += delegate { _filterClear.Enabled = _filter.Text.Length > 0; RebuildLibrary(); };
            _filter.KeyDown += delegate(object s, KeyEventArgs ke) { if (ke.KeyCode == Keys.Escape) { ke.Handled = true; ke.SuppressKeyPress = true; CloseLibrary(); } };
            Explain.Set(_filter, L.T("Filter effects"), L.T("Type part of a name to show only the effects that match it."));
            _libPanel.Controls.Add(_filter);
            // a trash can, not another "×": the list's close button above it is an × already and the two were mistaken for each other
            _filterClear = new IconButton(ButtonGlyph.Trash, L.T("Clear the filter"));
            _filterClear.Enabled = false; _filterClear.Flat = false;   // a boxed button, the same height as the text box
            _filterClear.Click += delegate { _filter.Text = ""; };
            _libPanel.Controls.Add(_filterClear);
            // a red text button at the bottom of the list, shown only while one of "My animations" is selected
            _deleteAnim = new DarkButton(L.T("Delete animation")); _deleteAnim.Small = true; _deleteAnim.AutoSizeToText = true; _deleteAnim.Danger = true;
            _deleteAnim.HelpText = L.T("Delete the selected custom animation");
            _deleteAnim.Visible = false;
            _deleteAnim.Click += delegate { DeleteSelectedAnimation(); };
            _libPanel.Controls.Add(_deleteAnim);
            _library = new DarkListView(); _library.ShowEye = true;
            _library.ItemClicked += delegate { ApplyLibraryItem(_library.SelectedItem); };
            _library.ItemEyeClicked += delegate(object s, ListItemEventArgs e) { PreviewLibraryItem(e.Item); };
            // grayed for want of rights: a click offers them, as a dimmed switch does
            _library.DisabledClicked += delegate(object s, ListItemEventArgs e)
            {
                MainForm mf = FindForm() as MainForm;
                string why;
                if (mf != null && Capabilities.WantsRights(e.Item.Tag as IEffect, out why)) mf.OfferAdministratorMode(this, L.T(why));
            };
            _library.KeyDown += delegate(object s, KeyEventArgs ke)
            {
                if (ke.KeyCode == Keys.Enter) ApplyLibraryItem(_library.SelectedItem);   // ItemClicked already covers click and double-click once each
                else if (ke.KeyCode == Keys.Delete) DeleteSelectedAnimation();
                else if (ke.KeyCode == Keys.Escape) { ke.Handled = true; CloseLibrary(); }
            };
            _library.SelectedChanged += delegate { UpdateDeleteAnim(); };
            // a device that keeps nothing and plays nothing by itself (it only takes frames) gives no row an H, and
            // the list's explanation leaves the H out there. (no line under the
            // list explains the H: the explain mode tells it)
            _hasMarks = (ZoneCaps & (LightCaps.PersistentTable | LightCaps.DevicePrograms | LightCaps.Reactive)) != 0;
            Explain.Set(_library, L.T("Effect list"), LibraryText(_hasMarks));
            _libPanel.Controls.Add(_library);
            // what the "H" says - one text for the mark itself in the explain mode (pointing at the H showed the
            // whole list's explanation); the layer rows carry the same mark.
            // The line under the list that said it too ("H: the device can play the effect by itself,
            // completely.") went: the explain mode tells it, and the mark's hover box went too
            string hTitle = L.T("Plays in the device (H)");
            string hText = MarkText(ZoneCaps);
            _library.BadgeTitle = hTitle; _library.BadgeText = hText;
            _library.EyeText = L.T("Shows the effect without adding it.");
            _layers.BadgeTitle = hTitle; _layers.BadgeText = hText;

            // ---- middle ----
            _effName = new DarkLabel(); _effName.Bold = true; _effName.FontPx = 15; _effName.AutoSize = false; _mid.Controls.Add(_effName);
            _effDesc = new DarkLabel(); _effDesc.Dim = true; _effDesc.AutoSize = false; _effDesc.Wrap = true; _mid.Controls.Add(_effDesc);
            _targetLabel = new DarkLabel(); _targetLabel.Text = L.T("Apply to:"); _mid.Controls.Add(_targetLabel);
            _target = new DropDown(); _target.Size = Theme.SZ(200, 30);
            _target.Items = TargetItems(kb, 0);
            _target.ItemHelp = kb
                ? new[] { L.T("Every key of the zone is selected: the selected layer lights them all."),
                          L.T("The keys selected in the picture below."),
                          L.T("No key is selected: the selected layer lights none until you choose some.") }
                : new[] { L.T("Every LED of the zone is selected: the selected layer lights them all."),
                          L.T("The LEDs selected in the picture below."),
                          L.T("No LED is selected: the selected layer lights none until you choose some.") };
            _target.SetSelectedIndexSilent(0);
            // keys on a keyboard, LEDs elsewhere.
            // The box's own rows too ("All keys" / "Selected keys (n)" on a keyboard: TargetItems),
            // and "every key selected" is the whole zone, not the device - one device can drive several zones
            _target.HelpText = kb
                ? L.T("The keys this layer lights. Choose them in the picture.")
                : L.T("The LEDs this layer lights. Choose them in the picture.");
            string targetText = kb
                ? L.T("The keys this layer lights. Choose them in the picture.")
                : L.T("The LEDs this layer lights. Choose them in the picture.");
            Explain.Set(_target, L.T("Apply to"), targetText);
            Explain.Set(_targetLabel, L.T("Apply to"), targetText);
            // The box names the selection as it is - every key ("All keys"), some
            // ("Selected keys (n)") or none ("No key": TargetItems, OnViewSelectionChanged) - and a row chosen makes it so:
            // every key selected, or none. For the layer being edited the selection IS its key set, so "No key"
            // leaves it lighting no key until keys are chosen for it again (Layer.PaintsNothing); with no layer selected it
            // is what the next effect takes (none: the whole zone), for a per-LED colors layer what Apply paints. Until then
            // "All keys" dropped the selection where no layer or a per-LED colors layer was selected, and nothing could
            // bring a layer to no key: its keys came back.
            _target.SelectedIndexChanged += delegate
            {
                if (_syncing) return;
                int at = _target.SelectedIndex;
                if (at == 0) _view.SelectAll();
                else if (at == 2) _view.ClearSelection();
                else if (at == 1 && (_view.Selected.Count == 0 || SelectionCoversAll))
                {
                    // no keys of their own to name (none selected, or every one): the box goes back to what is selected, and
                    // the key groups are offered (keyboard) instead of nothing happening
                    _target.SetSelectedIndexSilent(TargetIndex);
                    if (_preset.Visible) BeginInvoke((Action)delegate { if (!IsDisposed && _preset.Visible) _preset.Open(); });
                }
            };
            _mid.Controls.Add(_target);
            _preset = new DropDown(); _preset.Size = Theme.SZ(230, 30);
            _presetKeys = PresetsFor(_zone.Layout);
            var presetLabels = new string[_presetKeys.Length];
            for (int i = 0; i < presetLabels.Length; i++)
            {
                // the group's place in the full table first: the keys ("wasd", "numpad") are ids, not texts - inside the
                // L.T call the language check read them as texts the pack should have
                int at = Array.IndexOf(PresetKeys, _presetKeys[i]);
                presetLabels[i] = L.T(PresetLabels[at]);
            }
            _preset.Items = presetLabels; _preset.SetSelectedIndexSilent(0);
            _preset.HelpText = L.T("Selects a group of keys in the picture.");
            Explain.Set(_preset, L.T("Select keys"), L.T("Selects a group of keys: WASD, the arrows, the F-keys…"));
            _preset.SelectedIndexChanged += delegate { if (_syncing) return; ApplyPreset(_preset.SelectedIndex); };
            _mid.Controls.Add(_preset);
            _params = new ParamPanel(); _params.Zone = _zone; _params.Themes = new ColorThemes(App);
            _params.ParamChanged += OnParamChanged;
            _params.ParamCommitted += OnParamCommitted;
            _params.ParamsReset += OnParamsReset;
            _params.ActionRequested += OnParamAction;
            // a dimmed switch (a feature that needs administrator rights) was clicked: say why and offer the switch to administrator mode.
            // Why is the reason the signal's driver gives now (Capabilities.OfParam), not a sentence of the effect's own
            _params.AdministratorNeeded += delegate(ParamSpec sp)
            {
                MainForm mf = FindForm() as MainForm;
                if (mf == null) return;
                string why;
                Capabilities.OfParam(sp, out why);
                mf.OfferAdministratorMode(this, string.IsNullOrEmpty(why) ? "" : L.T(why));
            };
            Explain.Set(_params, L.T("Effect settings"), L.T("The settings of the selected layer. Every change shows in the picture at once."));
            _mid.Controls.Add(_params);
            // a trigger layer's conditions and run policy take the middle column instead; its edits are
            // live, the undo snapshot and the list refresh follow a moment after the last one (like a mask drag)
            _trigger = new TriggerEditor(delegate(string id) { return ZoneResolve(id); }); _trigger.Visible = false; _trigger.Zone = zone; _trigger.Caps = ZoneCaps;
            _trigger.LayerChanged += delegate { Push(false); MarkPendingEdit(); };
            _trigger.TestRequested += delegate { if (_testPhase != 0) StopTriggerTest(true); else StartTriggerTest(); };
            _trigger.AdministratorNeeded += delegate(string reason) { MainForm mf = FindForm() as MainForm; if (mf != null) mf.OfferAdministratorMode(this, reason); };
            _testTimer = new Ui.Timer();
            _testTimer.Tick += delegate { OnTriggerTestTick(); };
            _mid.Controls.Add(_trigger);
            _noLayer = new DarkLabel(); _noLayer.Dim = true; _noLayer.AutoSize = false; _noLayer.Wrap = true;
            _noLayer.Text = L.T("No layer selected");
            _mid.Controls.Add(_noLayer);

            // ---- right: device ----
            _rightHost = new ScrollHost(); _rightHost.Dock = DockStyle.Fill; _right.Controls.Add(_rightHost);
            Panel rc = _rightHost.Content;
            _deviceHeader = new SectionHeader(L.T("Device")); rc.Controls.Add(_deviceHeader);
            Explain.Set(_deviceHeader, L.T("Device"), L.T("The settings of the whole zone."));
            _enabled = new ToggleSwitch(L.T("Lights on"));
            _enabled.SwitchFirst = true;
            _enabled.CheckedChanged += delegate { if (_syncing) return; _design.Enabled = _enabled.Checked; Push(true); };
            Explain.Set(_enabled, L.T("Lights on"), L.T("Off: this zone stays dark."));
            rc.Controls.Add(_enabled);
            _brightness = new SliderControl(); _brightness.Label = L.T("Brightness"); _brightness.Minimum = 0; _brightness.Maximum = 100; _brightness.Step = 1; _brightness.Unit = "%"; _brightness.DefaultValue = 100;
            _brightness.ValueChanged += delegate { if (_syncing) return; _design.Brightness = _brightness.Value / 100.0; Push(false); };
            _brightness.ValueCommitted += delegate { if (_syncing) return; _design.Brightness = _brightness.Value / 100.0; Push(true); };
            Explain.Set(_brightness, L.T("Brightness"), L.T("This zone's own brightness."));
            rc.Controls.Add(_brightness);
            _followMaster = new ToggleSwitch(L.T("Follow the main brightness"));
            _followMaster.SwitchFirst = true;
            _followMaster.HelpText = L.T("The brightness follows the main brightness.");
            Explain.Set(_followMaster, L.T("Follow the main brightness"), L.T("The brightness follows the main brightness."));
            _followMaster.CheckedChanged += delegate
            {
                if (_syncing) return;
                _design.FollowMaster = _followMaster.Checked;
                if (_design.FollowMaster && _design.FollowScreen) { _design.FollowScreen = false; _followScreen.SlideTo(false); }   // the one or the other, sliding off as a click slides it
                SyncBrightnessSlider();
                Push(true);
            };
            rc.Controls.Add(_followMaster);
            // the zone follows the built-in screen's brightness instead of the main brightness; the two
            // switches exclude each other - switching one on switches the other off -, with both off the zone keeps its own
            _followScreen = new ToggleSwitch(L.T("Follow the screen brightness"));
            _followScreen.SwitchFirst = true;
            _followScreen.HelpText = L.T("The brightness follows the laptop's screen.");
            Explain.Set(_followScreen, L.T("Follow the screen brightness"), L.T("The brightness follows the laptop's screen."));
            _followScreen.CheckedChanged += delegate
            {
                if (_syncing) return;
                _design.FollowScreen = _followScreen.Checked;
                if (_design.FollowScreen && _design.FollowMaster) { _design.FollowMaster = false; _followMaster.SlideTo(false); }   // the one or the other, sliding off as a click slides it
                SyncBrightnessSlider();
                Push(true);
            };
            rc.Controls.Add(_followScreen);
            _mode = new DropDown();
            SyncModeBox();
            _mode.SelectedIndexChanged += delegate
            {
                if (_syncing) return;
                int at = _mode.SelectedIndex;
                _design.Mode = at >= 0 && at < _modeValues.Length ? _modeValues[at] : RenderMode.Auto;
                Push(true);
                RebindSoon();   // the entrance / exit rows are there in Auto and Software only
            };
            Explain.Set(_mode, L.T("Mode"), ModeText(ZoneCaps));
            rc.Controls.Add(_mode);
            _saveAnim = new DarkButton(L.T("Save as my animation")); _saveAnim.Click += delegate { KeepProfile(SaveAsAnimation); }; rc.Controls.Add(_saveAnim);
            Explain.Set(_saveAnim, L.T("Save as my animation"), L.T("Saves these layers under a name; they then stand in the effect list under \"My animations\"."));
            _clear = new DarkButton(L.T("Clear layers")); _clear.Click += delegate { KeepProfile(ClearLayers); }; rc.Controls.Add(_clear);
            Explain.Set(_clear, L.T("Clear layers"), L.T("Removes every layer of this zone."));
            _frameEd = new DarkButton(L.T("Frame animation")); _frameEd.Click += delegate { KeepProfile(delegate { OpenFrameEditor(false); }); }; rc.Controls.Add(_frameEd);
            // LEDs, as this page calls them everywhere else (the frame editor said "lights").
            // It says which layer it opens: the selected frame animation, else a new one
            Explain.Set(_frameEd, L.T("Frame animation"), kb
                ? L.T("Your own pictures, painted key by key and played one after another. GIFs can be imported.")
                : L.T("Your own pictures, painted LED by LED and played one after another. GIFs can be imported."));
            // the picture goes onto a strip's or a matrix's LEDs as well: "Picture to keys" was the button's
            // name on every zone (PictureTitle)
            _imageBtn = new DarkButton(kb ? L.T("Picture to keys") : L.T("Picture to LEDs"));
            _imageBtn.HelpText = kb
                ? L.T("Loads a picture and gives every key the color under it (a layer of its own).")
                : L.T("Loads a picture and gives every LED the color under it (a layer of its own).");
            Explain.Set(_imageBtn, PictureTitle, kb
                ? L.T("Colors the keys from a picture file, as a layer.")
                : L.T("Colors the LEDs from a picture file, as a layer."));
            _imageBtn.Click += delegate { KeepProfile(ImportImage); }; rc.Controls.Add(_imageBtn);
            _copyBtn = new DarkButton(L.T("Copy design")); _copyBtn.HelpText = L.T("Copies this zone's layers to another zone.");
            // "another zone of this laptop": the dialog then lists the zones by their packages' names (ZoneText);
            // "the keyboard, the bar or the logo" were the reference machine's three
            Explain.Set(_copyBtn, L.T("Copy design"), L.T("Copies this zone's layers to another zone."));
            _copyBtn.Click += delegate { KeepProfile(CopyDesignTo); }; rc.Controls.Add(_copyBtn);

            _presetShown = kb; _preset.Visible = kb;   // the Mode dropdown applies to every zone (the reference machine's bar and logo stream too); the frame editor paints every zone
            bool point = _zone.Type == ZoneType.Point;   // a single light: no LEDs to choose
            _targetShown = !point; _target.Visible = !point; _targetLabel.Visible = !point;
            // the two buttons that make a layer follow the effect list's rule (LayerMakers); fixed while the
            // app runs, as the device's caps are
            LayerMakers(_zone, ZoneCaps, out _frameEdShown, out _imageShown);
            if (_oneColor) { _frameEdShown = _imageShown = false; _mode.Visible = _saveAnim.Visible = _clear.Visible = false; }
            _frameEd.Visible = _frameEdShown; _imageBtn.Visible = _imageShown;

            // ---- bottom: live view + strip ----
            _bottom = new Panel(); _bottom.BackColor = Theme.Panel; _bottom.Height = Theme.S(46); _bottom.Dock = DockStyle.Bottom;
            _livePreview = new ToggleSwitch(L.T("Live Preview"));
            _livePreview.SwitchFirst = true;
            // "the device", not "the real keyboard, bar or logo" (the reference machine's three zones);
            // and the memory writes only where the device has a memory (LivePreviewTip / LivePreviewText)
            _livePreview.HelpText = LivePreviewTip(ZoneCaps);
            Explain.Set(_livePreview, L.T("Live Preview"), LivePreviewText(ZoneCaps));
            _livePreview.SetCheckedSilent(App.LivePreview);
            _livePreview.CheckedChanged += delegate { if (_syncing) return; App.SetLivePreview(_livePreview.Checked); };
            _bottom.Controls.Add(_livePreview);
            // centred in the strip: what the picture shows - "Now:" and the triggers active now, or "Preview:" and what
            // is previewed (UpdateStateTag) - away from the Live Preview switch so it is not read as its label
            _stateTag = new DarkLabel(); _stateTag.Bold = true; _stateTag.AutoSize = true; _stateTag.TextAlign = ContentAlignment.MiddleCenter;
            _stateTag.HelpText = L.T("The triggers active now, or the one being previewed.");
            Explain.Set(_stateTag, L.T("Now / Preview"), L.T("What the picture shows: the triggers active now, or the one being previewed."));
            _bottom.Controls.Add(_stateTag);
            _status = new DarkLabel(); _status.Dim = true; _status.AutoSize = false; _status.TextAlign = ContentAlignment.MiddleRight;
            _bottom.Controls.Add(_status);
            _cancel = new DarkButton(L.T("Cancel")); _cancel.HelpText = L.T("Discard every change since the last save");
            Explain.Set(_cancel, L.T("Cancel"), L.T("Drops every change since the last save."));
            _cancel.Click += delegate { Cancel(); };
            _bottom.Controls.Add(_cancel);
            _save = new DarkButton(L.T("Save")); _save.Primary = true; _save.HelpText = SaveTip(ZoneCaps);
            Explain.Set(_save, L.T("Save"), L.T("Keeps the changes (Ctrl+S)."));
            _save.Click += delegate { Save(); };
            _bottom.Controls.Add(_save);
            _bottom.Resize += delegate { LayoutBottom(); };

            _view = ZoneViews.Create(_zone);   // the zone's view, built from its device package
            _view.Interactive = !_oneColor;
            _view.Dock = DockStyle.Fill;
            _view.BackColor = Theme.Bg;
            // a point zone is any single light (not "the lid logo"), and a strip's or a matrix's LEDs are chosen
            // here as a keyboard's keys are. What the keyboard does in the picture is the text's last
            // sentence, {0}: one text, so a language that writes no space between sentences places it as it writes
            Explain.Set(_view, L.T("Live view"), _zone.Type == ZoneType.Point || _oneColor
                ? L.T("A live copy of this zone's light: it shows exactly what the light shows.")
                : kb
                ? L.T("The lights as they are now. Click a key to select it; Ctrl adds one, a drag selects several.")
                : L.T("The lights as they are now. Click a LED to select it; Ctrl adds one, a drag selects several."));
            _view.SelectionChanged += delegate { OnViewSelectionChanged(); };
            _view.CenterMoved += OnCenterMoved;
            _split.Panel2.Controls.Add(_bottom);
            _split.Panel2.Controls.Add(_view);
            _view.BringToFront();   // the Fill-docked view takes the space above the bottom strip

            _left.Resize += delegate { LayoutLeft(); };
            _layersFace.Resize += delegate { LayoutLeft(); };   // (its size follows the column's through its docking)
            _mid.Resize += delegate { LayoutMiddle(); };
            _rightHost.Resize += delegate { LayoutRight(); };
            _maskCommit = new Ui.Timer(); _maskCommit.Interval = 350;
            _maskCommit.Tick += delegate { _maskCommit.Stop(); CommitMaskEdit(); };

            App.AnimationsChanged += OnAnimationsChanged;
            // the triggers change on timer / power threads: the strip tag follows on the UI thread
            _triggersHandler = delegate { UiUtil.Invoke(this, delegate { if (!IsDisposed && IsPageVisible) UpdateStateTag(); }); };
            App.TriggersChanged += _triggersHandler;
            Reload();
            SetDirty(false);
            LoadAnimations();
            RebuildLibrary();
        }

        /// <summary>
        /// The name of the button and the dialogs that turn a picture into a layer: "Picture to keys"
        /// on a keyboard, "Picture to LEDs" on a strip or a matrix (it was "Picture to keys" on every zone).
        /// </summary>
        string PictureTitle { get { return _zone.Type == ZoneType.Keyboard ? L.T("Picture to keys") : L.T("Picture to LEDs"); } }

        /// <summary>The zone this page edits.</summary>
        public ZoneInfo Zone { get { return _zone; } }
        public string ZoneId { get { return _zoneId; } }

        /// <summary>
        /// What the zone's device can do (Capabilities): the page offers only what it can show - the effect list, the H
        /// marks, the mode choices, the entrance / exit rows follow it. Fixed while the app runs.
        /// </summary>
        LightCaps ZoneCaps { get { return App.Loop.CapsOf(_zoneId); } }

        // ------------------------------------------------------------------ texts by what the device can do

        // The page's texts that depend on what the zone's device can do (LightCaps). A device that
        // takes no stream - the device contract allows one (docs/guides/light-drivers.md) - plays everything from its
        // memory (RenderLoop.ZoneMode) and has no Software mode; one without a memory (neither PersistentTable nor
        // DevicePrograms) has no Hardware mode and nothing is written into it; one that reacts to keys by itself but keeps
        // nothing (Reactive alone) shows H marks but has no Hardware mode (Capabilities.OfMode). The texts said "streams",
        // "Hardware mode" and "memory write" of every device. Static, so that the loop self-test reads them for every kind
        // of device (the pages it builds are the reference machine's).

        static bool Streams(LightCaps caps) { return (caps & LightCaps.Stream) != 0; }
        static bool HasMemory(LightCaps caps) { return (caps & (LightCaps.PersistentTable | LightCaps.DevicePrograms)) != 0; }
        static bool KeepsMemory(LightCaps caps) { return (caps & LightCaps.PersistentTable) != 0; }

        /// <summary>
        /// The Mode box's explanation. "They keep playing even when the app is closed" only where the device keeps
        /// its memory; by whether it plays programs: one that keeps colors but plays no
        /// programs (PersistentTable without DevicePrograms) holds only still colors in its memory, and in Hardware mode
        /// anything that moves is streamed all the same (RenderLoop.ZoneMode); "the controller", one: the page is one
        /// zone's, whose device is one controller.
        /// </summary>
        static string ModeText(LightCaps caps)
        {
            bool programs = (caps & LightCaps.DevicePrograms) != 0;
            if (!Streams(caps))
            {
                if (!HasMemory(caps)) return L.T("This device shows only what it plays by itself.");
                return KeepsMemory(caps)
                    ? L.T("This device plays the lighting from its own memory, also while the app is closed.")
                    : L.T("This device plays the lighting from its own memory.");
            }
            if (!HasMemory(caps))
                return L.T("This device shows the lighting only while the app runs.");
            if (KeepsMemory(caps) && programs)
                return L.T("Auto: the device plays what it can by itself, the app streams the rest. Software: the app streams everything. Hardware: the device plays everything, also while the app is closed.");
            if (KeepsMemory(caps))
                return L.T("Auto: the device keeps still colors, the app streams the rest. Software: the app streams everything. Hardware: still colors stay in the device, also while the app is closed.");
            return L.T("Auto: the device plays what it can by itself, the app streams the rest. Software: the app streams everything. Hardware: the device plays everything.");
        }

        /// <summary>
        /// What the H says (the mark in the explain mode, its rows). "It goes on while the app is
        /// closed" only where the device keeps its memory; "what Hardware mode plays" only where there is a Hardware mode;
        /// "played by the app, picture by picture" only where the device takes pictures.
        /// </summary>
        static string MarkText(LightCaps caps)
        {
            if (HasMemory(caps))
                return KeepsMemory(caps)
                    ? L.T("The device can play this effect by itself, also while the app is closed.")
                    : L.T("The device can play this effect by itself.");
            return Streams(caps)
                ? L.T("The device can play this effect by itself.")
                : L.T("The device can play this effect by itself. An effect without the mark does not show on this device.");
        }

        /// <summary>The effect list's explanation: the H is explained only where rows carry it (marks: the device keeps or plays anything by itself).</summary>
        static string LibraryText(bool marks)
        {
            return marks
                ? L.T("Click an effect to add it as a layer; the eye shows it in the picture. An H: the device can play it by itself.")
                : L.T("Click an effect to add it as a layer; the eye shows it in the picture.");
        }

        /// <summary>The Save button's help text: the device's memory only where there is one.</summary>
        static string SaveTip(LightCaps caps)
        {
            return HasMemory(caps) ? L.T("Write the design to the device memory and to the profile (Ctrl+S)") : L.T("Save the design to the profile (Ctrl+S)");
        }

        /// <summary>The Live Preview switch's help text: a memory write per change where the device plays from its memory.</summary>
        static string LivePreviewTip(LightCaps caps)
        {
            if (!HasMemory(caps)) return L.T("Shows every change on the laptop at once.");
            return Streams(caps)
                ? L.T("Every change shows on the laptop at once. In Hardware mode each one is written into the controller's memory.")
                : L.T("Shows every change on the laptop at once; each one is written into the device's memory.");
        }

        /// <summary>The Live Preview switch's explanation, as LivePreviewTip.</summary>
        static string LivePreviewText(LightCaps caps)
        {
            if (!HasMemory(caps)) return L.T("On: the laptop shows every change at once. Off: only the picture, until you save.");
            return Streams(caps)
                ? L.T("Every change shows on the laptop at once. In Hardware mode each one is written into the controller's memory.")
                : L.T("Every change shows on the laptop at once; each one is written into the device's memory.");
        }

        /// <summary>The question when the page is left with unsaved edits (zone: its word in a sentence): the device only where it keeps what is saved.</summary>
        static string UnsavedQuestion(LightCaps caps, string zone)
        {
            return L.Sentence(HasMemory(caps)
                ? L.F("The {0} design has unsaved changes. Save them to the device and the profile?", zone)
                : L.F("The {0} design has unsaved changes. Save them to the profile?", zone));
        }

        /// <summary>
        /// The Apply-to box's rows: keys on a keyboard, as the rest of its page says, LEDs elsewhere.
        /// A third, "No key" / "No LED": nothing selected (TargetIndex).
        /// </summary>
        static string[] TargetItems(bool keyboard, int selected)
        {
            return keyboard
                ? new[] { L.T("All keys"), L.F("Selected keys ({0})", selected), L.T("No key") }
                : new[] { L.T("All LEDs"), L.F("Selected LEDs ({0})", selected), L.T("No LED") };
        }

        /// <summary>The zone's effect lookup (RenderLoop.ResolverOf): an effect the zone cannot show is unknown, as it is to the loop.</summary>
        Func<string, IEffect> ZoneResolve { get { return App.Loop.ResolverOf(_zoneId); } }

        /// <summary>The effect can be shown on this zone (a layer of one that cannot is kept, marked and left out).</summary>
        bool Fits(IEffect e) { return e != null && Capabilities.Fits(e, _zone, ZoneCaps); }

        /// <summary>
        /// Whether the page offers "Frame animation" and "Picture to keys" / "Picture to LEDs" (a
        /// keyboard's / any other zone's name of the button, PictureTitle) on a zone whose device can do caps: the effect
        /// list's rule (Capabilities.OfEffectDevice, RebuildLibrary) for the layer each button makes. Until then the
        /// buttons were on every zone whatever its device takes - on a device that takes no stream the frame editor opened
        /// and gave at once a layer marked "Not supported on this zone". The frame editor makes a frame animation, which
        /// the app plays picture by picture: it needs a device that takes a stream. The picture makes a
        /// layer of its own (PictureEffect) - still colors, which a device shows from a stream or from its memory - and a point, a single light, has nothing to spread a picture over. (The loop self-test reaches
        /// it by reflection.)
        /// </summary>
        static void LayerMakers(ZoneInfo zone, LightCaps caps, out bool frameEditor, out bool picture)
        {
            frameEditor = Capabilities.Fits(EffectRegistry.Get("frames"), zone, caps);
            picture = zone.Type != ZoneType.Point && Capabilities.Fits(EffectRegistry.Get("picture"), zone, caps);
        }

        /// <summary>
        /// The zone's Brightness slider: its own value, movable, while the zone follows neither
        /// brightness; while it follows the main brightness or the screen's, that value - the one the zone is lit at - and
        /// it cannot be moved, as the header's slider shows the screen's while the main brightness follows the screen
        /// (MainForm.SyncBrightness). The loop takes the followed value as it is (RenderLoop.Effective); the zone's own value
        /// waits for both switches to be off. Called when a switch or the design changes, and with every preview frame
        /// while the page shows: the main brightness moves with the header's slider, a hotkey or the tray, the screen's with
        /// its keys. The screen's is read only while the zone follows it (a reading keeps a sampler thread alive).
        /// The value by PageBase.FollowedBrightness, the rule the start page's card says it by too.
        /// </summary>
        void SyncBrightnessSlider()
        {
            bool main = _design.FollowMaster, screen = _design.FollowScreen && !main;
            double v = FollowedBrightness(_design, App.MasterBrightness, ScreenLevel);   // the screen's not known: its own, as the loop takes it
            if (Math.Abs(_brightness.Value - v * 100) >= 0.5) _brightness.SetValueSilent(v * 100);
            bool locked = main || screen;
            if (_brightness.Enabled == locked) _brightness.Enabled = !locked;
        }

        /// <summary>The modes the mode box lists, in its order (SyncModeBox).</summary>
        RenderMode[] _modeValues = new RenderMode[0];

        /// <summary>
        /// The mode box lists what the zone's device leaves to choose (Capabilities.OfMode: Software needs
        /// a stream, Hardware a memory that keeps colors or programs; Auto is always there) - and the design's own mode
        /// when that is not among them (a design made for a device that could), so it can be seen and changed. On the
        /// reference machine's controllers that is the three modes. Selects the design's mode without raising the change.
        /// </summary>
        void SyncModeBox()
        {
            var modes = new List<RenderMode>();
            LightCaps caps = ZoneCaps;
            for (int i = 0; i < ModeItems.Length; i++)
            {
                RenderMode m = (RenderMode)i;
                if (Capabilities.OfMode(m, caps) != Availability.Hidden || (_design != null && _design.Mode == m)) modes.Add(m);
            }
            bool same = modes.Count == _modeValues.Length;
            for (int i = 0; same && i < modes.Count; i++) same = modes[i] == _modeValues[i];
            if (!same)
            {
                _modeValues = modes.ToArray();
                var labels = new string[_modeValues.Length];
                for (int i = 0; i < labels.Length; i++) labels[i] = L.T(ModeItems[(int)_modeValues[i]]);
                _mode.Items = labels;
            }
            int at = _design != null ? Array.IndexOf(_modeValues, _design.Mode) : 0;
            _mode.SetSelectedIndexSilent(at >= 0 ? at : 0);
        }
        /// <summary>The live view: its picture is what travels to and from the start page's card (PageTransition).</summary>
        public LedViewBase LiveView { get { return _view; } }

        /// <summary>UI shots mode only (--ui-shots): the Mode box, whose explanation is pinned in the explain-mode picture.</summary>
        public Control TestModeControl { get { return _mode; } }

        /// <summary>UI shots mode only: the Apply-to box, whose open list's choices explain themselves in the explain-mode picture.</summary>
        public DropDown TestTargetBox { get { return _target; } }

        /// <summary>
        /// UI shots mode only (--ui-shots): the layer toolbar's Add and Move up buttons, whose explanations are pinned in the
        /// explain-mode pictures - their texts say where a new layer goes and how a step of a sequence
        /// moves, and were in no picture.
        /// </summary>
        public Control TestAddButton { get { return _btnAdd; } }
        public Control TestUpButton { get { return _btnUp; } }
        /// <summary>UI shots: where the live view is on screen (the frame editor puts its picture there).</summary>
        public Rectangle TestViewScreenRect { get { return _view.RectangleToScreen(_view.ClientRectangle); } }

        string DeviceName { get { return ZoneText.InSentence(_zone); } }

        // ------------------------------------------------------------------ design sync

        /// <summary>Takes a fresh copy of the zone's stored design from the profile and rebuilds the layer list.</summary>
        void Reload()
        {
            _previewName = null;
            StopTriggerTest(false);
            _design = App.GetDesign(_zoneId);
            AppStore.NormalizeDesign(_design);
            ForgetSteps();
            _undoBase = _design.Clone();
            if (_selectedLayerId != null && _design.FindLayer(_selectedLayerId) == null) _selectedLayerId = null;
            if (_selectedLayerId == null && _design.Layers.Count > 0)
            {
                // start on the topmost top-level effect layer: selecting a layer inside a trigger previews that
                // trigger (the start-up sweep would loop on the device the moment the page opens)
                Layer pick = TopPlainLayer() ?? _design.Layers[_design.Layers.Count - 1];
                _selectedLayerId = pick.Id;
            }
            if (_selectedLayerId == null) LetGoOfKeys();   // a design without layers: no layer's keys stay marked
            _syncing = true;
            try
            {
                _enabled.SetCheckedSilent(_design.Enabled);
                _followMaster.SetCheckedSilent(_design.FollowMaster);
                _followScreen.SetCheckedSilent(_design.FollowScreen && !_design.FollowMaster);
                SyncBrightnessSlider();   // its own value, or (dimmed) the one it follows
                SyncModeBox();
                _livePreview.SetCheckedSilent(App.LivePreview);
            }
            finally { _syncing = false; }
            RefreshLayerList();
            BindSelectedLayer();
            UpdateStateTag();
            SyncEditDesign();
            _stale = false;
        }

        /// <summary>
        /// The controls no longer show the stored design: it changed while the page was away (OnDesignChanged). A
        /// page whose design did NOT change is not rebuilt when it is shown again: rebuilding the layer list
        /// and the settings panel took 35-40 ms between the click on the start page's card and the first frame of
        /// the flight - and the first paint of the rebuilt controls made the page's picture dearer as well.
        /// </summary>
        bool _stale = true;

        /// <summary>The page is shown again and nothing has changed since it was built: what Reload() does apart from rebuilding the controls.</summary>
        void Revisit()
        {
            _previewName = null;
            StopTriggerTest(false);
            ForgetSteps();
            _undoBase = _design.Clone();
            _syncing = true;
            try { _livePreview.SetCheckedSilent(App.LivePreview); }
            finally { _syncing = false; }
            SyncBrightnessSlider();   // the main or the screen's brightness it follows may have moved while the page was away
            UpdateLayerButtons();
            UpdateStateTag();
            SyncEditDesign();
        }

        /// <summary>The triggers the selected layer sits inside (and itself when it is one): previewed as active while it is edited (empty for a top-level effect layer).</summary>
        List<string> ExtraGroups
        {
            get
            {
                var ids = new List<string>();
                Layer l = SelectedLayer;
                if (l == null) return ids;
                List<Layer> path = _design.AncestorsOf(l.Id);
                for (int i = 0; i < path.Count; i++)
                {
                    Layer a = path[i];
                    if (a.IsTrigger) ids.Add(a.Id);
                    else if (a.IsSequence) ids.Add(Layer.PinKey((i + 1 < path.Count ? path[i + 1] : l).Id));   // the step being edited shows, whatever the sequence's clock says
                }
                if (l.IsTrigger && !((_testPhase == 2 || _testPhase == 3) && l.Id == _testId)) ids.Add(l.Id);   // a test run that is over (or about to begin): the trigger has let go
                if (l.IsSequence && _seqTestId == l.Id && _seqTestPin != null) ids.Add(Layer.PinKey(_seqTestPin));   // "Play the steps": the step whose turn it is
                return ids;
            }
        }

        // ------------------------------------------------------------------ trigger test run

        /// <summary>
        /// Plays the selected trigger the way it will run when it fires (the editor's "Test run"): its layers start
        /// from T = 0 and play for one pass / the passes / the seconds of its Run choice as the engine applies it
        /// (TriggerEngine.EffectiveRun: "while" with events alone is one pass; with states 5 s - there is no state to
        /// wait for here); then the preview shows the stack without the trigger for a moment, and the
        /// editing preview (the selected trigger held on) comes back. With Live Preview on the device plays along.
        /// Any edit, another selection or leaving the page ends it.
        /// </summary>
        void StartTriggerTest()
        {
            Layer t = SelectedLayer;
            if (t == null || !t.IsTrigger) return;
            StopTriggerTest(false);
            _testPassSeconds = TriggerEngine.PassSeconds(t, _zone, ZoneResolve);
            string run = TriggerEngine.EffectiveRun(t);
            // entrance / exit animations: the run is shown the way it will really happen. A finite run lets go
            // earlier by its layers' exits (they play inside it, as the engine counts it - TriggerEngine.ExitOverlap, with
            // the zone's lookup: a layer the zone cannot show plays no exit). Only where the zone's
            // device takes a stream, as the engine and the loop have it: elsewhere no entrance or exit plays
            _testAnimated = Compositor.TransitionsApply(_design) && Streams(ZoneCaps) && TransitionUi.Any(_design);
            _testOverlap = _testAnimated ? TriggerEngine.ExitOverlap(t, ZoneResolve) : 0;
            double seconds;
            _testPassesLeft = 0;
            if (run == TriggerRun.Once) seconds = Shortened(_testPassSeconds);
            else if (run == TriggerRun.Times)
            {
                _testPassesLeft = Math.Max(1, (int)Math.Round(t.RunValue)) - 1;
                seconds = _testPassesLeft == 0 ? Shortened(_testPassSeconds) : _testPassSeconds;
            }
            else if (run == TriggerRun.Seconds) seconds = Shortened(TriggerRun.ClampValue(TriggerRun.Seconds, t.RunValue));   // as the engine plays it
            else seconds = 5.0;
            _testId = t.Id;
            _testRunSeconds = seconds;
            _trigger.SetTesting(true);
            _testTimer.Stop();
            if (_testAnimated)
            {
                // first the zone as it is before the trigger fires, for a moment; the tick then lets it fire
                _testPhase = 3;
                App.SetEditDesign(_zoneId, _design, ExtraGroups, FocusLayerIndex);
                _testTimer.Interval = 450;
                _testTimer.Start();
                return;
            }
            _testPhase = 1;
            App.SetEditDesign(_zoneId, _design, ExtraGroups, FocusLayerIndex);
            App.RestartGroups(new[] { t.Id });
            _testTimer.Interval = Math.Max(50, (int)Math.Round(seconds * 1000.0));
            _testTimer.Start();
        }

        /// <summary>A run (or its last pass) that lets go early by the exits of the trigger's layers, as the engine does it.</summary>
        double Shortened(double seconds) { return Math.Max(0.05, seconds - _testOverlap); }

        void OnTriggerTestTick()
        {
            _testTimer.Stop();
            if (_testPhase == 3)
            {
                // the trigger fires: its layers come with their entrances while what they cover plays its exit, from the
                // same frame - the run starts now, as the engine starts it (the page waited for
                // those exits first, as the engine gave a run their length as a head start)
                _testPhase = 1;
                App.SetEditDesign(_zoneId, _design, ExtraGroups, FocusLayerIndex, true);
                _testTimer.Interval = Math.Max(50, (int)Math.Round(_testRunSeconds * 1000.0));
                _testTimer.Start();
                return;
            }
            if (_testPhase == 1 && _testPassesLeft > 0)
            {
                // "a number of times": the next pass starts from the beginning, as the engine does it (the last one lets go early by the exits)
                _testPassesLeft--;
                App.RestartGroups(new[] { _testId });
                _testTimer.Interval = Math.Max(50, (int)Math.Round((_testPassesLeft == 0 ? Shortened(_testPassSeconds) : _testPassSeconds) * 1000.0));
                _testTimer.Start();
                return;
            }
            if (_testPhase == 1)
            {
                // the run is over: what the zone shows once the trigger has let go (the whole stack, the trigger's layers gone)
                List<string> with = ExtraGroups;
                _testPhase = 2;
                List<string> extra = ExtraGroups;
                double after = 0;
                if (_testAnimated)
                {
                    // the trigger's layers leave with their exits while what they covered comes back with its entrance,
                    // from the same frame: the longer of the two, not the two one after the other
                    after = Math.Max(_testOverlap, LongestEntrance(with, extra));
                    App.SetEditDesign(_zoneId, _design, extra, -1, true);
                }
                else if (_dirty || extra.Count > 0) App.SetEditDesign(_zoneId, _design, extra, -1);
                else App.DiscardEdit(_zoneId);
                _testTimer.Interval = 1600 + (int)Math.Round(after * 1000.0);
                _testTimer.Start();
                return;
            }
            StopTriggerTest(true);
        }

        /// <summary>The longest entrance among the layers that show with the second set of active triggers and did not with the first.</summary>
        double LongestEntrance(ICollection<string> before, ICollection<string> after)
        {
            var was = new HashSet<string>();
            foreach (Layer l in Compositor.ShownLayers(_design, before, ZoneResolve, _zone)) was.Add(l.Id);
            double longest = 0;
            foreach (Layer l in Compositor.ShownLayers(_design, after, ZoneResolve, _zone))
                if (!was.Contains(l.Id) && l.Enter != null && l.Enter.IsSet && l.Enter.EffectiveSeconds > longest) longest = l.Enter.EffectiveSeconds;
            return longest;
        }

        // ------------------------------------------------------------------ a sequence's "Play the steps"

        string _seqTestId, _seqTestPin;
        List<string> _seqTestOrder;
        int _seqTestIndex;
        Timer _seqTimer;
        const double SeqTestMaxSeconds = 4.0;   // a test run shows every step for at most this long

        /// <summary>
        /// Plays the selected sequence's steps one after the other in the preview (and on the device with Live
        /// Preview on): each for its length but no longer than four seconds, shown like a real step change - the
        /// layer that leaves plays its exit, the one that comes its entrance. Any edit, another selection or
        /// leaving the page ends it (StopTriggerTest ends both kinds of test run).
        /// </summary>
        void StartSequenceTest()
        {
            Layer s = SelectedLayer;
            if (s == null || !s.IsSequence) return;
            StopTriggerTest(false);
            List<Layer> kids = TriggerEngine.PlayOrder(s);
            if (kids.Count == 0) return;
            _seqTestOrder = new List<string>();
            foreach (Layer k in kids) _seqTestOrder.Add(k.Id);
            _seqTestId = s.Id; _seqTestIndex = 0; _seqTestPin = null;
            if (_seqTimer == null) { _seqTimer = new Timer(); _seqTimer.Tick += delegate { OnSequenceTestTick(); }; }
            ShowSequenceTestStep();
        }

        void ShowSequenceTestStep()
        {
            Layer s = _seqTestId != null ? _design.FindLayer(_seqTestId) : null;
            Layer child = s != null && _seqTestOrder != null && _seqTestIndex < _seqTestOrder.Count ? _design.FindLayer(_seqTestOrder[_seqTestIndex]) : null;
            if (s == null || child == null) { StopTriggerTest(true); return; }
            _seqTestPin = child.Id;
            bool animated = Compositor.TransitionsApply(_design) && Streams(ZoneCaps);   // (as the engine and the loop have it)
            // the step that leaves plays its exit while this one enters, from the same frame: this
            // step shows from now (the page waited for that exit first, as the engine did)
            App.SetEditDesign(_zoneId, _design, ExtraGroups, FocusLayerIndex, animated);
            double show = Math.Min(SeqTestMaxSeconds, TriggerEngine.StepSeconds(s, child, _zone, ZoneResolve));
            _seqTimer.Stop();
            _seqTimer.Interval = Math.Max(50, (int)Math.Round(show * 1000.0));
            _seqTimer.Start();
        }

        void OnSequenceTestTick()
        {
            _seqTimer.Stop();
            if (_seqTestId == null) return;
            _seqTestIndex++;
            if (_seqTestOrder == null || _seqTestIndex >= _seqTestOrder.Count) { StopTriggerTest(true); return; }
            ShowSequenceTestStep();
        }

        /// <summary>UI shots: the step a sequence's test run shows right now (null = no test run).</summary>
        public string TestSequencePin { get { return _seqTestPin; } }

        /// <summary>
        /// UI shots: an example of nested groups - a trigger that holds a sequence that holds two
        /// effects -, a plain effect under it and a second trigger with one effect at the end of the list; the
        /// sequence is selected. Rows, top down: 0 trigger A, 1 sequence, 2 and 3 its steps, 4 the plain effect,
        /// 5 trigger B, 6 its effect.
        /// </summary>
        public void TestAddSequenceDemo()
        {
            _design.Layers.Clear();
            Layer trigB = Layer.NewTrigger(new TriggerCondition(TriggerKinds.MicInUse, "", 0));
            trigB.ChildList.Add(NewLayer(EffectRegistry.Get("breathing")));
            Layer plain = NewLayer(EffectRegistry.Get("rainbowWave"));
            Layer trigA = Layer.NewTrigger(new TriggerCondition(TriggerKinds.KeyHeld, "ctrl", 0));
            Layer seq = Layer.NewSequence();
            Layer s2 = NewLayer(EffectRegistry.Get("comet")), s1 = NewLayer(EffectRegistry.Get("fire"));
            s2.StepSeconds = 4;
            seq.ChildList.Add(s2); seq.ChildList.Add(s1);   // the list shows a stack top down: s1 is the first row and the first step
            trigA.ChildList.Add(seq);
            _design.Layers.Add(trigB); _design.Layers.Add(plain); _design.Layers.Add(trigA);
            _design.Enabled = true;
            _selectedLayerId = seq.Id;
            Push(); RefreshLayerList(); BindSelectedLayer(); UpdateStateTag();
        }

        /// <summary>UI shots: where the row `from` would land when it is dropped at a point of the row `over` - yShare down that row (more than 1 = below it), xLogical px from the list's left edge.</summary>
        public string TestDrop(int from, int over, double yShare, int xLogical)
        {
            Rectangle r = _layers.TestRowRect(over);
            if (r.IsEmpty) return "no such row";
            return _layers.TestDropAt(from, new Point(Theme.S(xLogical), r.Top + (int)Math.Round(r.Height * yShare)));
        }

        /// <summary>UI shots: the trigger editor scrolled to its last rows.</summary>
        public void TestScrollTriggerEditor() { _trigger.TestScrollToEnd(); }
        /// <summary>UI shots: scrolls the settings of the selected layer by so many pixels (a large number = to their end, where the entrance and exit rows are).</summary>
        public void TestScrollParams(int px) { _params.ScrollBy(px); }
        /// <summary>UI shots: the trigger editor with the row of a condition at the top of what is in sight.</summary>
        public void TestScrollTriggerEditorTo(string kind) { _trigger.TestScrollToKind(kind); }

        /// <summary>
        /// UI shots: a trigger with the timer, the battery and the attention conditions switched on, selected
        /// - its editor shows the number with its unit and the program box that may stay empty -, a breathing layer
        /// inside it, and above it, on the top of the stack, a volume and brightness meter (levelMeter with its default
        /// source, the one that changed last) on five LEDs of the first row.
        /// </summary>
        public void TestAddTimerTrigger()
        {
            _design.Layers.Clear();
            _design.Layers.Add(NewLayer(EffectRegistry.Get("static")));
            Layer t = Layer.NewTrigger(new TriggerCondition(TriggerKinds.Every, "min", 10));
            t.Conditions.Add(new TriggerCondition(TriggerKinds.BatteryFull, "", 0));
            t.Conditions.Add(new TriggerCondition(TriggerKinds.Charging, "", 0));
            t.Conditions.Add(new TriggerCondition(TriggerKinds.Attention, "", 0));
            t.Run = TriggerRun.Seconds; t.RunValue = 3;
            t.ChildList.Add(NewLayer(EffectRegistry.Get("breathing")));
            _design.Layers.Add(t);
            Layer meter = NewLayer(EffectRegistry.Get("levelMeter"));
            meter.Mask = new List<int>();
            foreach (LedPoint p in _view.Leds) if (p.Row == 0 && meter.Mask.Count < 5) meter.Mask.Add(p.Id);
            _design.Layers.Add(meter);
            _design.Enabled = true;
            _selectedLayerId = t.Id;
            Push(); RefreshLayerList(); BindSelectedLayer(); UpdateStateTag();
            _trigger.TestScrollToKind(TriggerKinds.ProgramStarted);   // "Program started", "Every" with its unit, then the first states
        }

        /// <summary>
        /// UI shots: a trigger that plays a countdown once - the length of its pass is the countdown's -, and above it
        /// the shortcut guide with two lists of its own. row: 0 = the guide is selected, 1 = the trigger, 2 = the countdown.
        /// </summary>
        public void TestAddCountdown(int row)
        {
            _design.Layers.Clear();
            Layer t = Layer.NewTrigger(new TriggerCondition(TriggerKinds.Unplugged, "", 0)); t.Run = TriggerRun.Once;
            Layer count = NewLayer(EffectRegistry.Get("countdown")); count.Params["hours"] = 1.0; count.Params["minutes"] = 0.0;
            t.ChildList.Add(count); _design.Layers.Add(t);
            Layer guide = NewLayer(EffectRegistry.Get("shortcuts"));
            guide.Params["lists"] = new List<object> { new ShortcutList { Held = ShortcutList.Ctrl, Keys = { 0x04, 0x05 } }.ToObject(), new ShortcutList { Held = ShortcutList.Ctrl | ShortcutList.AltGr | ShortcutList.Shift | ShortcutList.Win, Keys = { 0x06 }, Color = "#ff40c0", Program = "blender.exe" }.ToObject() };
            _design.Layers.Add(guide); _design.Enabled = true;
            _selectedLayerId = (row == 0 ? guide : row == 1 ? t : count).Id;
            Push(); RefreshLayerList(); BindSelectedLayer(); UpdateStateTag();
            if (row == 1) _trigger.TestScrollToKind(null);   // (the top: the pass)
        }

        /// <summary>
        /// UI shots: a trigger of "Between the hours" whose box holds text, a breathing layer inside
        /// it, selected - with a text that is no range ("10pm-7am") its editor says so under the box, which nothing did.
        /// </summary>
        public void TestAddTimeRangeTrigger(string text)
        {
            _design.Layers.Clear();
            _design.Layers.Add(NewLayer(EffectRegistry.Get("static")));
            Layer t = Layer.NewTrigger(new TriggerCondition(TriggerKinds.TimeBetween, text, 0));
            t.ChildList.Add(NewLayer(EffectRegistry.Get("breathing")));
            _design.Layers.Add(t);
            _design.Enabled = true;
            _selectedLayerId = t.Id;
            Push(); RefreshLayerList(); BindSelectedLayer(); UpdateStateTag();
            _trigger.TestScrollToKind(TriggerKinds.TimeBetween);
        }

        public void TestPlaySequence() { StartSequenceTest(); }

        /// <summary>Ends a test run - a trigger's or a sequence's; resync = put the editing preview back (false when the caller pushes a design itself).</summary>
        void StopTriggerTest(bool resync)
        {
            if (_seqTestId != null)
            {
                if (_seqTimer != null) _seqTimer.Stop();
                _seqTestId = null; _seqTestPin = null; _seqTestOrder = null;
                if (_testPhase == 0) { if (resync) SyncEditDesign(); return; }
            }
            if (_testPhase == 0) return;
            _testTimer.Stop();
            _testPhase = 0;
            _testId = null;
            _trigger.SetTesting(false);
            if (resync) SyncEditDesign();
        }

        /// <summary>
        /// Index (flattened stack, bottom = 0) of the selected layer in the working copy, or -1 for none. The loop
        /// leaves the layers above it out of the preview, so the selected layer is seen — and can be edited —
        /// whatever covers it. For a selected trigger: its topmost effect layer, so the whole trigger is seen.
        /// </summary>
        int FocusLayerIndex
        {
            get
            {
                Layer l = SelectedLayer;
                if (l == null) return -1;
                List<Layer> flat = _design.Flatten();
                if (!l.IsGroup) return flat.IndexOf(l);
                int best = -1;
                for (int i = 0; i < flat.Count; i++)
                    foreach (Layer a in _design.AncestorsOf(flat[i].Id)) if (a == l) { best = i; break; }
                return best;
            }
        }

        /// <summary>
        /// true when an enabled layer sits above the selected one (left out of the preview while the selected layer is edited).
        /// Not a layer on no key (Layer.PaintsNothing): it lights nothing, as the compositor counts it,
        /// and the strip said that layers above were hidden where nothing was.
        /// </summary>
        bool LayersAboveSelected()
        {
            int idx = FocusLayerIndex;
            if (idx < 0) return false;
            List<Layer> flat = _design.Flatten();
            for (int i = flat.Count - 1; i > idx; i--)
            {
                Layer x = flat[i];
                if (x != null && x.Enabled && !x.PaintsNothing) return true;
            }
            return false;
        }

        /// <summary>
        /// Keeps the loop's edit design in step with the page: the working copy while it has unsaved edits, while a
        /// layer inside a trigger is selected (so that trigger can be seen) or while a layer with others above it is
        /// selected (so it is seen without them — and, with Live Preview on, shown on the device); nothing
        /// otherwise, so the loop drives and shows the applied design.
        /// </summary>
        void SyncEditDesign()
        {
            if (!IsPageVisible) return;
            List<string> extra = ExtraGroups;
            if (_dirty || !_oneColor && (extra.Count > 0 || LayersAboveSelected())) App.SetEditDesign(_zoneId, _design, extra, FocusLayerIndex);
            else App.DiscardEdit(_zoneId);
        }

        /// <summary>Hands the working copy to the engine as the edit design (clone) and marks the page dirty. committed = the edit is final (undo snapshot).</summary>
        void Push(bool committed)
        {
            _previewName = null;   // a library eye preview ends with the next real edit
            StopTriggerTest(false);   // … and so does a test run (a trigger's, a sequence's)
            _pushing = true;
            // (only the page on screen edits: away from it OnPageHidden hands the working copy over without the layer focus
            // and the trigger preview. The header's "Exclude this zone", the one edit that reached a page away from it,
            // is gone.)
            try { App.SetEditDesign(_zoneId, _design, ExtraGroups, FocusLayerIndex); }
            finally { _pushing = false; }
            SetDirty(true);
            if (committed) Snapshot();
        }

        void Push() { Push(true); }

        // ---- undo / redo ----

        /// <summary>Records the state before this committed edit (the previous committed state) on the undo stack.</summary>
        void Snapshot()
        {
            _maskPending = false;
            if (_undoBase != null)
            {
                _undo.Add(_undoBase);
                if (_undo.Count > UndoLimit) _undo.RemoveAt(0);
            }
            _redo.Clear();
            _undoBase = _design.Clone();
            UpdateLayerButtons();
        }

        /// <summary>No step back or forward, and no change of a moment ago that waits to become one: a selection changed right before a profile change stood as a step of the new design.</summary>
        void ForgetSteps() { _undo.Clear(); _redo.Clear(); _maskPending = false; _maskCommit.Stop(); }

        public void Undo()
        {
            CommitPendingEdit();   // a selection change of a moment ago is a step of its own
            if (_undo.Count == 0) return;
            _redo.Add(_design.Clone());
            DeviceDesign d = _undo[_undo.Count - 1];
            _undo.RemoveAt(_undo.Count - 1);
            Restore(d);
        }

        public void Redo()
        {
            CommitPendingEdit();   // a new edit: nothing is left to redo after it
            if (_redo.Count == 0) return;
            _undo.Add(_design.Clone());
            DeviceDesign d = _redo[_redo.Count - 1];
            _redo.RemoveAt(_redo.Count - 1);
            Restore(d);
        }

        void Restore(DeviceDesign d)
        {
            _maskPending = false; _maskCommit.Stop();
            StopTriggerTest(false);
            _design = d.Clone();
            _undoBase = d.Clone();
            if (_selectedLayerId != null && _design.FindLayer(_selectedLayerId) == null)
            {
                _selectedLayerId = _design.Layers.Count > 0 ? _design.Layers[_design.Layers.Count - 1].Id : null;
                if (_selectedLayerId == null) LetGoOfKeys();
            }
            _syncing = true;
            try
            {
                _enabled.SetCheckedSilent(_design.Enabled);
                _followMaster.SetCheckedSilent(_design.FollowMaster);
                _followScreen.SetCheckedSilent(_design.FollowScreen && !_design.FollowMaster);
                SyncBrightnessSlider();   // its own value, or (dimmed) the one it follows
                SyncModeBox();
            }
            finally { _syncing = false; }
            Push(false);
            RefreshLayerList();
            BindSelectedLayer();
            // back at the saved design there is nothing to save, and nothing to ask about as the page is left
            if (Json.Serialize(_design) == Json.Serialize(App.GetDesign(_zoneId))) { SetDirty(false); SyncEditDesign(); }
        }

        void SetDirty(bool dirty)
        {
            _dirty = dirty;
            _save.Enabled = dirty;
            _cancel.Enabled = dirty;
            _status.Text = dirty ? L.T("Unsaved changes") : "";
            App.SetPageDirty(this, dirty);
        }

        /// <summary>Stores the working copy in the profile, and the loop drives the device with it at once (RgbAppContext.CommitDesign) — Ctrl+S / Save.</summary>
        public void Save()
        {
            if (!_dirty) return;
            App.CommitDesign(_zoneId, _design);
            SetDirty(false);
            _status.Text = L.T("Saved");
            SyncEditDesign();
        }

        void Cancel()
        {
            if (!_dirty) return;
            if (!Dialogs.Confirm(FindForm(), L.T("Discard changes"), L.T("Discard all your changes?"), L.T("Yes"), L.T("No"), true)) return;
            DiscardEdits();
        }

        void DiscardEdits()
        {
            App.DiscardEdit(_zoneId);
            _selectedLayerId = null;
            SetDirty(false);
            Reload();
        }

        public override bool CanLeave()
        {
            if (!_dirty) return true;
            DialogResult r = Dialogs.AskYesNoCancel(FindForm(), L.T("Unsaved changes"), UnsavedQuestion(ZoneCaps, DeviceName), L.T("Save"), L.T("Don't save"));
            // a save that did not happen - a default profile is active and the name for the user's own copy was not
            // given - keeps the page: the answer was "Save", not "leave the edits behind unsaved"
            if (r == DialogResult.Yes) { Save(); return !_dirty; }
            if (r == DialogResult.No) { DiscardEdits(); return true; }
            return false;
        }

        /// <summary>
        /// The window went to the tray with this page open: like leaving the page, the layer focus and the trigger
        /// preview are lifted (nobody is looking at the page, so the device must show the triggers really active only);
        /// unsaved edits keep driving the device without them.
        /// </summary>
        public override void WindowHidden()
        {
            _previewName = null;
            StopTriggerTest(false);   // a test run must not go on playing (on the device too, with Live Preview) behind a closed window
            if (_dirty) App.SetEditDesign(_zoneId, _design);
            else App.DiscardEdit(_zoneId);
        }

        /// <summary>The window is back: the selected layer's focus and trigger preview return (SyncEditDesign) and the strip tag is refreshed.</summary>
        public override void WindowShown()
        {
            if (!IsPageVisible) return;
            SyncEditDesign();
            UpdateStateTag();
        }

        public override void OnProfileChanged()
        {
            _selectedLayerId = null; SetDirty(false);
            // A page that is not on screen is rebuilt later - in a quiet moment (MainForm.PrebuildTick) or when it is
            // shown, whichever comes first. Until then every profile change rebuilt all three zone pages on
            // the spot, 35-40 ms each on the UI thread - an app rule that switches the profile when a game starts did
            // that with the window in the tray, for pages nobody was looking at.
            if (IsPageVisible) Reload(); else _stale = true;
        }

        /// <summary>The controls do not show the stored design (it changed while the page was away) and nothing unsaved stands in the way of reading it again.</summary>
        public bool IsStale { get { return _stale && !_dirty && !IsPageVisible; } }

        /// <summary>Reads the stored design again while the page is away, so that the visit that follows finds it ready (MainForm.PrebuildTick).</summary>
        public void ReloadIfStale() { if (IsStale) Reload(); }

        /// <summary>A page that is not on screen reloads when it is shown (OnPageShown): reloading it here as well cost a profile change 30-60 ms per hidden page for nothing - and every zone's page exists from the start (StartPrebuild).</summary>
        public override void OnDesignChanged(string zoneId)
        {
            if (zoneId != _zoneId || _pushing) return;
            if (!IsPageVisible) { _stale = true; return; }
            if (!_dirty) Reload();
        }
        /// <summary>Another zone showed up after the start (e.g. the reference machine's bar + logo controller at boot): "Copy design" has somewhere to copy to now.</summary>
        public override void OnDeviceStatusChanged() { if (_copyShown != OtherZonesPresent()) LayoutRight(); }

        /// <summary>The other zones of this laptop that are there (their devices have shown up) and take layers, in the loop's order.</summary>
        List<ZoneInfo> OtherZones()
        {
            var list = new List<ZoneInfo>();
            if (!_oneColor) foreach (ZoneInfo z in App.Loop.Zones) if (z.Id != _zoneId && App.ZonePresent(z.Id) && DevicePackages.FixedColor(z) == null) list.Add(z);
            return list;
        }

        bool OtherZonesPresent() { return OtherZones().Count > 0; }
        void OnAnimationsChanged() { LoadAnimations(); RebuildLibrary(); }

        protected override void OnPageShown()
        {
            if (!_dirty) { if (_stale) Reload(); else Revisit(); }
            else
            {
                _syncing = true; try { _livePreview.SetCheckedSilent(App.LivePreview); } finally { _syncing = false; }
                SyncEditDesign();
                UpdateStateTag();
            }
        }

        protected override void OnPageHidden()
        {
            // a running eye preview must not stay in the loop as the edit design, and the layer focus and the
            // trigger preview are lifted: away from the page the whole working copy is shown under the triggers really active
            _previewName = null;
            StopTriggerTest(false);
            if (_dirty) App.SetEditDesign(_zoneId, _design);
            // a trigger or a layer focus previewed through a non-dirty edit design (see SyncEditDesign) is dropped when the page goes away
            else App.DiscardEdit(_zoneId);
        }

        public override void UpdatePreview()
        {
            PreviewFrame f = App.Loop.GetPreview(_zoneId);
            if (f != null && f.Rgb != null) _view.SetFrame(f.Rgb);
            SyncBrightnessSlider();   // a zone that follows the main or the screen's brightness shows it as it moves
        }

        // ------------------------------------------------------------------ library

        static string GroupOf(IEffect e)
        {
            if (e is IReactiveEffect) return GroupReactive;   // the key-press mode of the device's own memory is a reactive effect like the others (no "Hardware" heading any more)
            switch (e.Category)
            {
                case "Reactive": return GroupReactive;
                case "System": return GroupSystem;
                default: return GroupAnimated;
            }
        }

        /// <summary>
        /// The badges of an effect's row (ListItem.Badges): "H" = the device can play it by itself, completely and
        /// exactly as shown - still colors (also the ones the app keeps up to date: the battery gauge, the daylight)
        /// and the animations of the device's own memory. Everything else has none: every effect can be
        /// played by the app, so an "S" on every row said nothing, and the ring for "the device can play a simpler
        /// version of it" marked effects the device can NOT play as they are - both are gone.
        /// </summary>
        static string BadgesOf(IEffect e, LightCaps caps)
        {
            // only where the zone's device has what it takes: programs, a key reaction, a memory for colors
            // (Capabilities.ShowsHardwareMark) - on the reference machine's controllers the H, on a stream-only device none
            return Capabilities.ShowsHardwareMark(e, caps) ? "H" : null;
        }

        /// <summary>The order of the effect list's headings.</summary>
        static int GroupRank(string group)
        {
            switch (group)
            {
                case GroupAnimated: return 0;
                case GroupReactive: return 1;
                case GroupSystem: return 2;
                default: return 3;
            }
        }

        /// <summary>
        /// Effect rows in the order they are shown: heading by heading, inside a heading by the name the row SHOWS
        /// (the registry sorts by the English names, which left the Turkish list in no order at all), the
        /// frame animation last among the effects as before (it is made in a window of its own). Two effects with
        /// one name would stand the plain one first - the app has none ("Breathing" and "Color cycle"
        /// were two each and are one now; a self-test keeps it that way).
        /// </summary>
        static int CompareLibraryRows(ListItem a, ListItem b)
        {
            int ga = GroupRank(a.Group), gb = GroupRank(b.Group);
            if (ga != gb) return ga.CompareTo(gb);
            IEffect ea = a.Tag as IEffect, eb = b.Tag as IEffect;
            int la = ea != null && ea.Category == "Custom" ? 1 : 0, lb = eb != null && eb.Category == "Custom" ? 1 : 0;
            if (la != lb) return la.CompareTo(lb);
            int n = L.Compare(a.Text, b.Text);
            if (n != 0) return n;
            n = (a.Badges ?? "").Length.CompareTo((b.Badges ?? "").Length);
            if (n != 0) return n;
            return string.Compare(ea != null ? ea.Id : "", eb != null ? eb.Id : "", StringComparison.Ordinal);
        }

        /// <summary>
        /// The effect list's filter: text holds what was typed (folded), small and capital letters alike
        /// and Turkish İ and ı as i - TypedText.Fold, the engine's rule for typed texts. The filter compared ordinally, which
        /// knows no Turkish letter pair: "iki" did not find "İkili sayaç", "ışık" not "Işık motorları", and a filter typed
        /// in capitals missed nearly every Turkish name with an ı or an i.
        /// </summary>
        static bool Matches(string text, string folded) { return TypedText.Fold(text).IndexOf(folded, StringComparison.Ordinal) >= 0; }

        void RebuildLibrary()
        {
            string filter = (_filter.Text ?? "").Trim(), folded = TypedText.Fold(filter);   // compared folded: Matches
            var items = new List<ListItem>();
            // the trigger first: a layer that holds other layers and shows them only when its conditions are met
            string trigName = L.T("Trigger");
            if (filter.Length == 0 || Matches(trigName, folded) || Matches("trigger", folded))
                items.Add(NoEye(new ListItem(trigName, L.T("Layers that play on a condition"), TriggerMarker, L.T(GroupTriggers)) { Help = TriggerEditor.WhatItIs }));
            string seqName = L.T("Sequence");
            // a sequence changes the picture every few seconds, which only a stream can do (a device that keeps
            // what it gets in its memory would write it at every step): offered where the entrances and exits are
            bool frames = Capabilities.OfTransitions(ZoneCaps) != Availability.Hidden;
            if (frames && (filter.Length == 0 || Matches(seqName, folded) || Matches("sequence", folded)))
                items.Add(NoEye(new ListItem(seqName, L.T("Layers that play one after the other"), SequenceMarker, L.T(GroupTriggers)) { Help = SequenceUi.WhatItIs }));
            var rows = new List<ListItem>();
            LightCaps caps = ZoneCaps;
            foreach (IEffect e in EffectRegistry.For(_zone.Type))
            {
                // (Capabilities) what cannot work here is not offered: the zone's shape and device (a stream-only
                // device has no in-device reaction, a strip no rows), or the readings the effect shows (no driver reads
                // them on this laptop). What is only blocked - a reading that needs administrator rights - is grayed out with
                // the reason under its name, and a click on it offers the rights (it could be chosen, and
                // showed nothing but its background)
                // an effect drawn key by key on a keyboard whose keys light in zones stays in the list,
                // grayed out and not to be chosen, with the reason under its name (not hidden, and not
                // played as far as the zones allow)
                if (e is PictureEffect) continue;   // made from a file, with the picture button
                string why;
                bool zoned = Capabilities.GrayedOut(e, _zone, caps);
                Availability offered = zoned ? Availability.Hidden : Capabilities.OfEffect(e, _zone, caps, out why);
                if (!zoned && offered == Availability.Hidden) continue;
                bool grayed = offered != Availability.Usable;
                string name = L.T(e.Name), badges = grayed ? null : BadgesOf(e, caps);
                // the names no longer say "(hardware)": the word still finds the effects that carry the H
                bool byMark = badges != null && filter.Length >= 3 && (Matches("hardware", folded) || Matches(L.T("Hardware"), folded));
                if (filter.Length > 0 && !byMark && !Matches(name, folded) && !Matches(e.Name, folded) && !Matches(e.Id, folded)) continue;
                var row = new ListItem(name, zoned ? L.T("Needs per-key RGB") : grayed ? L.T("Needs administrator rights") : null, e, GroupOf(e));   // the heading's own name until the rows are in order
                row.Badges = badges;
                row.Help = L.T(e.Description);
                row.NoEye = grayed || !CanPreview(e);   // made by hand, empty in a new layer: nothing to preview
                row.Disabled = grayed;
                rows.Add(row);
            }
            rows.Sort(CompareLibraryRows);
            foreach (ListItem row in rows) { row.Group = L.T(row.Group); items.Add(row); }
            foreach (CustomAnimation a in _anims)
            {
                if (filter.Length > 0 && !Matches(a.Name, folded)) continue;
                int n = a.Layers != null ? a.Layers.Count : 0;
                items.Add(new ListItem(a.Name, L.Count(n, "1 layer", "{0} layers"), a, L.T(GroupMine)));
            }
            _library.SetItems(items);
            UpdateDeleteAnim();
        }

        /// <summary>
        /// UI shots: selects the first row, clicks the empty room under the rows the way the mouse does and applies an
        /// effect. Says what happened: "let go, new layer is the last row" is the right answer.
        /// </summary>
        internal string TestEmptyClickThenAdd()
        {
            if (_layers.Items.Count == 0) return "no rows";
            _layers.SelectedIndex = 0;
            string before = _selectedLayerId;
            if (!_layers.TestClickEmpty()) return "no empty room under the rows";
            if (_selectedLayerId != null || _layers.SelectedIndex >= 0) return "STILL SELECTED (" + before + ")";
            bool noLayerNote = _noLayer.Visible;
            int keysLeft = _zone.Type == ZoneType.Point ? 0 : _view.Selected.Count;
            ApplyEffect(EffectRegistry.Get("static"));
            var last = _layers.Items[_layers.Items.Count - 1] as LayerListItem;
            bool isLast = last != null && last.Layer != null && last.Layer.Id == _selectedLayerId && _design.Layers.Count > 0 && _design.Layers[0].Id == _selectedLayerId;
            return "let go" + (noLayerNote ? "" : " (NO 'no layer' NOTE)") + (keysLeft == 0 ? ", its keys too" : ", " + keysLeft + " KEYS STILL MARKED")
                + ", new layer is " + (isLast ? "the last row" : "NOT THE LAST ROW") + (last != null && last.Layer != null && last.Layer.CoversAll ? ", on all LEDs" : ", ON SOME KEYS ONLY");
        }

        /// <summary>UI shots: Ctrl+click on a key of the live view twice in quick succession (LedViewBase.TestCtrlClickTwice).</summary>
        internal string TestCtrlClickTwice() { return _view.TestCtrlClickTwice(); }

        /// <summary>A row of the effect list without an eye: a trigger or a sequence shows nothing by itself, so there is nothing to preview (the eye was there and did nothing).</summary>
        static ListItem NoEye(ListItem row) { row.NoEye = true; return row; }

        /// <summary>
        /// The effect has something to show before anyone makes it. Not one whose content is made by hand in an editor
        /// - painted keys (a key map, edited through the live view), frames (the frame editor): in a new layer it is
        /// empty, and its preview showed nothing (the frame animation's eye did nothing at all, the one of the per-key
        /// colors turned the zone dark). The list row and the preview ask this one
        /// rule, so that a row never again has an eye that does nothing - the same kind of fault as the trigger's and
        /// the sequence's eye. By the parameter types, not by effect ids: a new effect made by hand is covered too.
        /// </summary>
        static bool CanPreview(IEffect e)
        {
            if (e == null) return false;
            ParamSpec[] ps = e.Params;
            if (ps != null)
                foreach (ParamSpec p in ps)
                    if (p != null && (p.Type == ParamType.KeyMap || p.Type == ParamType.Frames)) return false;
            return true;
        }

        void UpdateDeleteAnim()
        {
            bool custom = _library.SelectedItem != null && _library.SelectedItem.Tag is CustomAnimation;
            // the page's own flag: Visible reads false while the page is hidden, so a layout made when the
            // animations changed off screen would leave the button no room (see _triggerShown)
            if (_deleteAnimShown != custom) { _deleteAnimShown = custom; _deleteAnim.Visible = custom; LayoutLeft(); }
        }

        /// <summary>"+": the effect list takes the place of the layers until an effect is added or the list is closed.</summary>
        void OpenLibrary()
        {
            if (_libOpen) return;
            PageTransition tr = IsPageVisible ? PageTransition.Begin(_left, _left) : null;   // the list comes up over the layers from below
            _libOpen = true;   // own flag: inside a hidden page _libPanel.Visible reads false whatever it was set to
            _libPanel.Visible = true;
            _libPanel.BringToFront();
            _layersFace.Visible = false;
            _btnAdd.Active = true;
            LayoutLeft();
            try { _filter.Focus(); } catch { }
            if (tr != null) tr.Play(_left, PageMove.FromBottom, null, Rectangle.Empty, null, null);
        }

        void CloseLibrary()
        {
            if (!_libOpen) return;
            EndEffectPreview();
            PageTransition tr = IsPageVisible ? PageTransition.Begin(_left, _left) : null;   // ...and leaves the way it came
            _libOpen = false;
            _libPanel.Visible = false;
            _layersFace.Visible = true;
            _layersFace.BringToFront();
            _btnAdd.Active = false;
            LayoutLeft();
            if (tr != null) tr.Play(_left, PageMove.ToBottom, null, Rectangle.Empty, null, null);
        }

        /// <summary>UI shots mode: shows the effect list as "+" does.</summary>
        public void TestOpenLibrary() { OpenLibrary(); }
        /// <summary>UI shots: the effect list row by row - heading, name, marks, eye, effect id - as the list holds them.</summary>
        public string TestLibraryDump()
        {
            var sb = new System.Text.StringBuilder();
            foreach (ListItem it in _library.Items)
            {
                var fx = it.Tag as IEffect;
                sb.Append(it.Group).Append(" | ").Append(it.Text).Append(" | ").Append(it.Badges ?? "-").Append(" | ").Append(_library.TestHasEye(it) ? "eye" : "no eye").Append(" | ").Append(fx != null ? fx.Id : "");
                if (it.Disabled) sb.Append(" | grayed: ").Append(it.Subtitle);   // shown, not to be chosen
                sb.Append("\r\n");
            }
            return sb.ToString();
        }
        /// <summary>UI shots: scrolls the effect list until the first row with an H is in the picture.</summary>
        public void TestScrollLibraryToMark() { _library.TestBadgePoint(); }
        /// <summary>UI shots: scrolls the effect list until its last grayed-out effect is in the picture (the key reactions'); false when it has none.</summary>
        public bool TestScrollLibraryToGrayed() { return _library.TestScrollToDisabled(); }
        /// <summary>UI shots, explain mode on: the title of what the mode shows with the pointer on the first H of the effect list - or, onBadge false, on the text of that row (null: nothing).</summary>
        public string TestExplainLibraryBadge(bool onBadge)
        {
            Point p = _library.TestBadgePoint();
            if (p.IsEmpty) return null;
            return Explain.TestPinAt(_library, onBadge ? p : new Point(Theme.S(24), p.Y));
        }
        public void TestCloseLibrary() { CloseLibrary(); }
        /// <summary>UI shots: the hover box a row of the layer list shows under the pointer (null: none, its text fits).</summary>
        public string TestLayerRowTip(int row) { return _layers.TestRowTip(row); }
        /// <summary>UI shots: the texts of the layer list's rows, the top row first.</summary>
        public string TestLayerRows
        {
            get
            {
                var sb = new System.Text.StringBuilder();
                foreach (ListItem it in _layers.Items) { if (sb.Length > 0) sb.Append(" | "); sb.Append(it.Text); }
                return sb.ToString();
            }
        }
        /// <summary>UI shots mode: selects a row of the layer list (0 = the top layer) as a click does.</summary>
        public void TestSelectLayerRow(int row) { if (row >= 0 && row < _layers.Items.Count) _layers.SelectedIndex = row; }

        void ApplyLibraryItem(ListItem item)
        {
            if (item == null) return;
            if (ReferenceEquals(item.Tag, TriggerMarker)) { AddTrigger(); CloseLibrary(); return; }
            if (ReferenceEquals(item.Tag, SequenceMarker)) { AddSequence(); CloseLibrary(); return; }
            var e = item.Tag as IEffect;
            if (e != null) { ApplyEffect(e); CloseLibrary(); return; }
            var a = item.Tag as CustomAnimation;
            if (a != null) { ApplyAnimation(a); CloseLibrary(); }
        }

        /// <summary>
        /// The eye of a library row: the effect (or animation) is shown on the view — and, with Live Preview, on the
        /// device — as it would look once added, without touching the working copy. Ends with the next real edit,
        /// another eye, or the list closing.
        /// </summary>
        void PreviewLibraryItem(ListItem item)
        {
            if (item == null || ReferenceEquals(item.Tag, TriggerMarker) || ReferenceEquals(item.Tag, SequenceMarker)) return;   // a trigger or a sequence shows nothing by itself
            DeviceDesign tmp = _design.Clone();
            tmp.Enabled = true;
            string name;
            int top = -1;
            var e = item.Tag as IEffect;
            var a = item.Tag as CustomAnimation;
            if (e != null)
            {
                if (!CanPreview(e)) return;   // made by hand (frames, painted keys): nothing to show yet - its row has no eye either
                Layer l = NewLayer(e);
                if (TargetIsSelection) l.Mask = SelectionMask();
                if (e is IOverlayEffect) l.Blend = BlendMode.Add;
                InsertAboveSelected(tmp, l);
                top = tmp.Flatten().IndexOf(l);   // the previewed layer is seen whatever sits above it
                name = L.T(e.Name);
            }
            else if (a != null) { ApplyAnimationTo(tmp, a); name = a.Name; }
            else return;
            StopTriggerTest(false);
            _previewName = name;
            App.SetEditDesign(_zoneId, tmp, ExtraGroups, top);
            UpdateStateTag();
        }

        void EndEffectPreview()
        {
            if (_previewName == null) return;
            _previewName = null;
            SyncEditDesign();
            UpdateStateTag();
        }

        void DeleteSelectedAnimation()
        {
            ListItem it = _library.SelectedItem;
            var a = it != null ? it.Tag as CustomAnimation : null;
            if (a == null) return;
            if (!Dialogs.Confirm(FindForm(), L.T("Delete animation"), L.F("Delete \"{0}\"? This cannot be undone.", a.Name), L.T("Delete"), true)) return;
            // a delete that did not happen is said: the question was answered, and nothing happened
            string error;
            if (!App.DeleteAnimation(a.Id, out error))
                Dialogs.Message(FindForm(), L.T("Delete animation"), error != null ? L.F("\"{0}\" could not be deleted: {1}", a.Name, error) : L.F("\"{0}\" could not be deleted.", a.Name));
        }

        bool TargetIsSelection { get { return _zone.Type != ZoneType.Point && _target.SelectedIndex == 1 && _view.Selected.Count > 0 && !SelectionCoversAll; } }

        /// <summary>The Apply-to box's row for the selection as it is (TargetItems): 0 = every LED, 1 = some, 2 = none.</summary>
        int TargetIndex { get { return _view.Selected.Count == 0 ? 2 : SelectionCoversAll ? 0 : 1; } }

        /// <summary>true when every LED of the device is selected (then "selected" means "all").</summary>
        bool SelectionCoversAll
        {
            get
            {
                LedPoint[] leds = _view.Leds;
                if (leds.Length == 0 || _view.Selected.Count < leds.Length) return false;
                foreach (LedPoint p in leds) if (!_view.Selected.Contains(p.Id)) return false;
                return true;
            }
        }

        /// <summary>true when the layer paints every LED: no mask, or a mask listing the whole layout (e.g. after "select all").</summary>
        bool LayerCoversAll(Layer l)
        {
            if (l == null) return false;
            if (l.CoversAll) return true;
            LedPoint[] leds = _view.Leds;
            if (l.Mask.Count < leds.Length) return false;
            foreach (LedPoint p in leds) if (!l.Mask.Contains(p.Id)) return false;
            return true;
        }

        List<int> SelectionMask()
        {
            var m = new List<int>();
            foreach (int id in _view.Selected) m.Add(id);
            m.Sort();
            return m;
        }

        Layer NewLayer(IEffect e)
        {
            var l = new Layer();
            l.EffectId = e.Id;
            l.Params = EffectParams.Defaults(e.Params);
            // as the zone's own rows begin (IZoneParams: a wave across a keyboard's few keys): the panel's Reset
            // went there, a new layer did not
            foreach (KeyValuePair<string, object> kv in EffectParams.Defaults(EffectRegistry.ParamsFor(e, _zone, L.Code))) if (l.Params.ContainsKey(kv.Key)) l.Params[kv.Key] = kv.Value;
            return l;
        }

        /// <summary>Reads the custom animations from disk (constructor / AnimationsChanged only; RebuildLibrary filters the cache).</summary>
        void LoadAnimations()
        {
            try { _anims = App.ListAnimations(_zone.Type); }
            catch (Exception ex) { App.Store.Log("Animations: " + ex.Message); _anims = new List<CustomAnimation>(); }
        }

        /// <summary>The topmost top-level effect layer (not a trigger, not inside one), or null.</summary>
        Layer TopPlainLayer()
        {
            for (int i = _design.Layers.Count - 1; i >= 0; i--) if (_design.Layers[i] != null && !_design.Layers[i].IsGroup) return _design.Layers[i];
            return null;
        }

        /// <summary>
        /// Library click: always ADDS a layer, where InsertAboveSelected puts it — into the selected trigger or sequence
        /// (one that is a step of a sequence too), else right above the selected layer (so an overlay above it stays on
        /// top; among a sequence's steps under the selected one: the step after it), or as the last row (the bottom of
        /// the stack) when nothing is selected — and never removes or replaces anything; the user deletes what is
        /// no longer wanted. A selection in the live view becomes the new layer's key set — a static color on selected
        /// keys is a static layer with a mask.
        /// </summary>
        void ApplyEffect(IEffect e)
        {
            if (e == null) return;
            if (e.Id == "frames") { KeepProfile(delegate { OpenFrameEditor(true); }); return; }   // a new, empty one: see OpenFrameEditor
            _design.Enabled = true; _enabled.SlideTo(true);   // applying an effect always lights the device
            bool overlay = e is IOverlayEffect;
            Layer target = NewLayer(e);
            if (TargetIsSelection) target.Mask = SelectionMask();
            if (overlay) target.Blend = BlendMode.Add;
            InsertAboveSelected(_design, target);
            _selectedLayerId = target.Id;
            Push();
            RefreshLayerList();
            BindSelectedLayer();
        }

        /// <summary>
        /// The library's "Trigger" row: adds an empty trigger (no conditions yet: the middle column offers them) where
        /// InsertAboveSelected puts a new layer - into the selected trigger or sequence, else above the selected layer
        /// (under it among a sequence's steps), or at the bottom of the stack with nothing selected.
        /// </summary>
        void AddTrigger()
        {
            Layer t = Layer.NewTrigger(null);
            _design.Enabled = true; _enabled.SlideTo(true);
            InsertAboveSelected(_design, t);
            _selectedLayerId = t.Id;
            Push();
            RefreshLayerList();
            BindSelectedLayer();
            UpdateStateTag();
        }

        /// <summary>
        /// The library's "Sequence" row: adds an empty sequence where InsertAboveSelected puts a new layer -
        /// into the selected trigger or sequence, else above the selected layer (under it among a sequence's steps), or
        /// at the bottom of the stack with nothing selected.
        /// </summary>
        void AddSequence()
        {
            Layer s = Layer.NewSequence();
            _design.Enabled = true; _enabled.SlideTo(true);
            InsertAboveSelected(_design, s);
            _selectedLayerId = s.Id;
            Push();
            RefreshLayerList();
            BindSelectedLayer();
            UpdateStateTag();
        }

        /// <summary>Adds a layer to d where a new layer goes with the page's selection (InsertAt).</summary>
        void InsertAboveSelected(DeviceDesign d, Layer layer) { InsertAt(d, _selectedLayerId, layer); }

        /// <summary>
        /// Adds a layer to d INTO the selected trigger or sequence (selectedId) when one is selected - one that is a step of
        /// a sequence too - on top of a trigger's layers, at the END of a sequence's steps (the bottom of its rows, the last
        /// in its order); else right above the selected layer in the same list (a top-level layer or a trigger's layers;
        /// among a sequence's steps right UNDER the selected step: the step after it). With nothing selected it becomes the
        /// LAST ROW of the list - the bottom of the stack (the selection can be let go by a click
        /// on empty room, and what is added then goes to the end of the list; until then the case only arose in an empty
        /// design, where top and bottom are one). Static, with the selection given: the loop self-test holds
        /// these places, which the Add button's "?" text names in this order - that text said "above" for a step of a
        /// sequence too, and sent a trigger that is a step of a sequence both ways.
        /// </summary>
        static void InsertAt(DeviceDesign d, string selectedId, Layer layer)
        {
            Layer sel = selectedId != null ? d.FindLayer(selectedId) : null;
            if (sel != null && sel.IsSequence) { sel.ChildList.Insert(0, layer); return; }
            if (sel != null && sel.IsTrigger) { sel.ChildList.Add(layer); return; }
            List<Layer> list = sel != null ? d.ListOf(sel.Id) : null;
            if (list == null) { d.Layers.Insert(0, layer); return; }
            Layer holder = d.ParentOf(sel.Id);
            if (holder != null && holder.IsSequence) { list.Insert(Math.Max(0, list.IndexOf(sel)), layer); return; }   // inside a sequence: the row under the selected one - the step after it
            list.Insert(Math.Min(list.IndexOf(sel) + 1, list.Count), layer);
        }

        /// <summary>
        /// A row of the layer list was dragged somewhere else: before or after another row (in that row's list) or onto
        /// a group (Into: ChildList.Add - a trigger gets it on top of its layers; a sequence as its first step, the top
        /// row, while the library's "+" makes a new step the last one: InsertAboveSelected). A group cannot be dropped
        /// into itself or into what it holds.
        /// </summary>
        void OnLayerDropped(object sender, ItemDropEventArgs e)
        {
            if (e.From < 0 || e.From >= _layers.Items.Count || e.Target < 0 || e.Target >= _layers.Items.Count) return;
            var from = _layers.Items[e.From] as LayerListItem;
            var to = _layers.Items[e.Target] as LayerListItem;
            if (from == null || to == null || from.Layer == null || to.Layer == null) return;
            Layer moved = from.Layer, target = to.Layer;
            if (moved == target) return;
            foreach (Layer a in _design.AncestorsOf(target.Id)) if (a == moved) return;
            if (!_design.RemoveLayer(moved.Id)) return;
            if (e.Place == DropPlace.Into && target.IsGroup) target.ChildList.Add(moved);   // on top of what it holds: the row right under the group's
            else
            {
                List<Layer> list = _design.ListOf(target.Id);
                if (list == null) _design.Layers.Add(moved);
                else
                {
                    // the list shows the stack top → bottom: "before" a row = above it in the stack = the higher index
                    int idx = list.IndexOf(target);
                    list.Insert(e.Place == DropPlace.Before ? idx + 1 : idx, moved);
                }
            }
            _selectedLayerId = moved.Id;
            Push(); RefreshLayerList(); BindSelectedLayer(); UpdateStateTag();
        }

        void ApplyAnimation(CustomAnimation a)
        {
            if (a == null || a.Layers == null) return;
            _design.Enabled = true; _enabled.SlideTo(true);
            _selectedLayerId = ApplyAnimationTo(_design, a);
            Push();
            RefreshLayerList();
            BindSelectedLayer();
        }

        /// <summary>
        /// Puts a saved animation into d: one saved with triggers is a complete stack and replaces everything; one
        /// without them only replaces the top-level effect layers, so the triggers of the design (start-up, idle…)
        /// survive. Returns the id of the layer to select afterwards (null for an empty result).
        /// </summary>
        static string ApplyAnimationTo(DeviceDesign d, CustomAnimation a)
        {
            if (a == null || a.Layers == null) return null;
            bool complete = false;
            foreach (Layer l in a.Layers) if (l != null && l.IsTrigger) { complete = true; break; }
            if (complete) d.Layers.Clear();
            else for (int i = d.Layers.Count - 1; i >= 0; i--) if (!d.Layers[i].IsTrigger) d.Layers.RemoveAt(i);   // a top-level sequence is part of the normal lighting: replaced like an effect layer
            int at = 0;
            foreach (Layer l in a.Layers)
            {
                if (l == null) continue;
                Layer c = l.CloneFresh();
                AppStore.NormalizeLayer(c);
                if (complete) d.Layers.Add(c); else d.Layers.Insert(at++, c);
            }
            return d.Layers.Count > 0 ? d.Layers[complete ? d.Layers.Count - 1 : Math.Max(0, at - 1)].Id : null;
        }

        // ------------------------------------------------------------------ the selected layer, the picture

        Layer SelectedLayer { get { return _selectedLayerId == null ? null : _design.FindLayer(_selectedLayerId); } }

        /// <summary>Picture to keys / to LEDs…: every LED (or every selected one) takes the color of the picture under it.</summary>
        void ImportImage()
        {
            string path = Dialogs.OpenFile(this, PictureTitle, L.T("Pictures"), true, "*.png", "*.jpg", "*.jpeg", "*.bmp", "*.gif");   // the zone's word, as the button's
            if (path == null) return;
            List<ImageSampler.SampledFrame> frames = null;
            int total;
            string failed = null;
            Application.Waiting = true;   // a large picture takes a moment on the UI thread
            try { frames = ImageSampler.FramesFromFile(path, _view.Leds, _zone, 1, out total); }
            catch (ImageSampler.UnreadablePictureException) { failed = ImageSampler.UnreadableText; }   // not "not enough memory"
            catch (Exception ex) { failed = L.T("The picture could not be read:") + " " + L.Why(ex); }
            finally { Application.Waiting = false; }
            if (failed != null) { Dialogs.Message(FindForm(), PictureTitle, failed); return; }
            if (frames.Count == 0) return;
            // the whole zone's picture, whatever the layer covers of it: keys chosen for the layer later have their part of it
            var map = new Dictionary<string, object>();
            for (int i = 0; i < _view.Leds.Length; i++) map[_view.Leds[i].Id.ToString("x2", CultureInfo.InvariantCulture)] = Theme.ToHex(frames[0].Colors[i]);
            Layer l = SelectedLayer;
            if (l == null || l.EffectId != "picture")
            {
                l = NewLayer(EffectRegistry.Get("picture"));
                if (TargetIsSelection) l.Mask = SelectionMask();
                _design.Enabled = true; _enabled.SlideTo(true);
                InsertAboveSelected(_design, l);
                _selectedLayerId = l.Id;
            }
            l.Params["map"] = map;
            Push();
            RefreshLayerList();
            BindSelectedLayer();
        }

        /// <summary>Copy design: replaces another zone's design with this stack (unsupported effects left out).</summary>
        void CopyDesignTo()
        {
            List<ZoneInfo> kinds = OtherZones();   // only zones this laptop has
            var names = new List<string>();
            foreach (ZoneInfo z in kinds) names.Add(ZoneText.Label(z));
            if (kinds.Count == 0) return;
            int idx = AskCopyTarget(FindForm(), names.ToArray());
            if (idx < 0) return;
            ZoneInfo target = kinds[idx];
            int copied, skipped;
            DeviceDesign copy = CopyFor(App, _zone, _design, target, out copied, out skipped);
            if (copied == 0) { Dialogs.Message(FindForm(), L.T("Copy design"), L.T("None of these layers can be shown on that zone.")); return; }
            App.CommitDesign(target.Id, copy);
            // the zone's word inside a sentence ("copied to the lid logo"): the list's row label put a
            // capital in the middle of it ("copied to the Lid logo")
            // each count with its word (L.Count: "1 layer", not "1 layer(s)"), and the result one
            // text of the pack - the sentence of the layers left out was joined to it with a space by hand
            string layers = L.Count(copied, "1 layer", "{0} layers");
            Dialogs.Message(FindForm(), L.T("Copy design"), skipped > 0
                ? L.F("{0} copied to the {1}; {2} left out because that zone cannot show them.", layers, ZoneText.InSentence(target), L.Count(skipped, "1 layer", "{0} layers"))
                : L.F("{0} copied to the {1}.", layers, ZoneText.InSentence(target)));
        }

        /// <summary>Two keyboard zones with the same keys (the same zone of the same device package): a key mask means the same keys on both.</summary>
        static bool SameKeys(ZoneInfo a, ZoneInfo b)
        {
            return a.Layout != null && b.Layout != null && a.Layout.PackageId == b.Layout.PackageId && a.Layout.ZoneId == b.Layout.ZoneId;
        }

        /// <summary>A zone's design made for another zone, with what that one can show (the terminal's "keyboard copy bar" too): how many layers it has, and how many were left out.</summary>
        internal static DeviceDesign CopyFor(RgbAppContext app, ZoneInfo from, DeviceDesign design, ZoneInfo target, out int copied, out int skipped)
        {
            // what the target zone can show: its shape, and what the device that drives it can do
            LightCaps targetCaps = app.Loop.CapsOf(target.Id);
            var allowed = new HashSet<string>();
            if (DevicePackages.FixedColor(target) == null) foreach (IEffect e in EffectRegistry.For(target.Type)) if (Capabilities.Fits(e, target, targetCaps)) allowed.Add(e.Id);
            var copy = new DeviceDesign();
            copy.Enabled = design.Enabled; copy.Brightness = design.Brightness; copy.FollowMaster = design.FollowMaster; copy.FollowScreen = design.FollowScreen;
            // every zone of the reference machine has the three modes (its bar and logo stream too); a
            // device that lacks this one (no stream, or no memory) gets Auto, which takes the one way it has
            copy.Mode = Capabilities.OfMode(design.Mode, targetCaps) != Availability.Hidden ? design.Mode : RenderMode.Auto;
            skipped = 0;
            CopyLayers(from, design.Layers, copy.Layers, allowed, target, ref skipped);
            copied = copy.Flatten().Count;
            return copy;
        }

        /// <summary>Copies a layer list for another zone: triggers with everything inside them, effect layers the zone can show (fresh ids).</summary>
        static void CopyLayers(ZoneInfo from, List<Layer> src, List<Layer> dst, HashSet<string> allowed, ZoneInfo target, ref int skipped)
        {
            foreach (Layer l in src)
            {
                if (l == null) continue;
                if (l.IsGroup)
                {
                    Layer t = l.Clone();
                    t.Id = Guid.NewGuid().ToString("N");
                    t.Children = new List<Layer>();
                    CopyLayers(from, l.ChildList, t.Children, allowed, target, ref skipped);
                    dst.Add(t);
                    continue;
                }
                // per-LED layers (a picture, frames) name THIS zone's LEDs: on another zone the ids would land on
                // unrelated lights, so they are left out like an effect the zone cannot show
                if (!allowed.Contains(l.EffectId) || l.EffectId == "picture" || l.EffectId == "frames") { skipped++; continue; }
                // a layer on no key cannot be shown by a single light, nor made to: the point's page has
                // no Apply-to box (it has no LED to choose), and a copied "No LED" layer there lit nothing and could only be
                // deleted. It is left out as a layer that zone cannot show
                if (l.PaintsNothing && target.Type == ZoneType.Point) { skipped++; continue; }
                Layer c = l.Clone();
                c.Id = Guid.NewGuid().ToString("N");
                // key masks mean nothing on another zone (a second keyboard of the same layout keeps them); no key is no key anywhere
                if (!c.PaintsNothing && (target.Type != ZoneType.Keyboard || from.Type != ZoneType.Keyboard || !SameKeys(target, from))) c.Mask = null;
                dst.Add(c);
            }
        }

        // ------------------------------------------------------------------ selection / target

        void OnViewSelectionChanged()
        {
            int n = _view.Selected.Count;
            _syncing = true;
            try
            {
                _target.Items = TargetItems(_zone.Type == ZoneType.Keyboard, n);
                _target.SetSelectedIndexSilent(TargetIndex);
            }
            finally { _syncing = false; }
            if (!_selectionSync) ApplySelectionToLayer();
        }

        /// <summary>
        /// The live view's selection IS the selected layer's key set: every change of the selection
        /// rewrites the layer's mask at once (every key selected = the whole zone: no mask) and is pushed live; the undo
        /// snapshot and the list refresh follow a moment after the last change, so a drag makes one undo step.
        /// No key selected - a click on the empty room of the picture, "No key", Esc, the
        /// last key taken away - is a layer on no key (an empty mask: Layer.PaintsNothing), lighting nothing until keys are
        /// chosen for it again. Until then its keys came back, and a layer could not be brought to no key at all. A
        /// single light has nothing to mask.
        /// </summary>
        void ApplySelectionToLayer()
        {
            Layer l = SelectedLayer;
            if (l == null || l.IsGroup || _zone.Type == ZoneType.Point) return;
            List<int> mask = SelectionCoversAll ? null : SelectionMask();   // (nothing selected: an empty mask, no key)
            if (SameMask(l.Mask, mask)) return;
            l.Mask = mask;
            Push(false);
            MarkPendingEdit();
        }

        /// <summary>
        /// A live edit - the selection written into the layer, a trigger's settings - takes its undo snapshot a moment after
        /// its last change (CommitMaskEdit), so that a drag is one step. Undo takes it back before
        /// that moment too (CommitPendingEdit): its button is enabled for it at once.
        /// </summary>
        void MarkPendingEdit()
        {
            bool first = !_maskPending;
            _maskPending = true;
            _maskCommit.Stop(); _maskCommit.Start();
            if (first) UpdateLayerButtons();
        }

        /// <summary>
        /// The undo snapshot of a live edit still waiting for its moment is taken now: Undo and Redo
        /// call it before they look at the stacks. Without it Ctrl+Z within 350 ms of a selection change took back the edit
        /// before it as well (the top of the stack was the state before THAT one), and the selection change fell out of the
        /// history altogether - Restore dropped the waiting snapshot, and Redo skipped it. A redo right after such an edit
        /// finds nothing to redo, as after any new edit.
        /// </summary>
        void CommitPendingEdit()
        {
            if (!_maskPending) return;
            _maskCommit.Stop();
            CommitMaskEdit();
        }

        static bool SameMask(List<int> a, List<int> b)
        {
            if (a == null || b == null) return a == null && b == null;   // every LED (null) is not none (an empty mask)
            if (a.Count != b.Count) return false;
            var set = new HashSet<int>(a);
            foreach (int id in b) if (!set.Contains(id)) return false;
            return true;
        }

        void CommitMaskEdit()
        {
            if (IsDisposed || !_maskPending) return;   // a param edit or an undo in between already took (or replaced) the snapshot
            Snapshot();
            RefreshLayerList();
            UpdateStateTag();
        }

        /// <summary>
        /// Shows a layer's key set as the live view's selection without writing it back: a layer over the whole
        /// zone shows every key selected (so a Ctrl+click takes one away and the layer becomes "all but that
        /// key").
        /// </summary>
        void SyncSelectionFromLayer(Layer l)
        {
            if (l == null || l.IsGroup) return;
            _selectionSync = true;
            try
            {
                if (l.CoversAll) { if (_zone.Type == ZoneType.Point) _view.ClearSelection(); else _view.SelectAll(); }
                else
                {
                    // every id a device package may give (0..MaxLedId): a byte was one controller's range only - the LEDs of
                    // another controller above 0xFF showed unselected, and the next selection edit wrote them out of the mask
                    var ids = new List<int>();
                    foreach (int m in l.Mask) if (m >= 0 && m <= PackageValidator.MaxLedId) ids.Add(m);
                    _view.SetSelection(ids);
                }
            }
            finally { _selectionSync = false; }
        }

        /// <summary>Key-group presets of the selection box (keyboard only): the row's keys selected (SelectPreset), the focus on the picture.</summary>
        void ApplyPreset(int idx)
        {
            if (!SelectPreset(idx)) return;
            _view.Focus();
        }

        /// <summary>
        /// What a row of the Select-keys box selects (the box goes back to its first row): its group's keys, or the keys not
        /// selected for "Invert selection". false for the first row or none. Apart from the focus
        /// ApplyPreset gives the picture: the UI shots' check of the rows (GroupsSelectSome) runs it in a window that is
        /// never activated, which a Focus() call would do.
        /// </summary>
        bool SelectPreset(int idx)
        {
            if (idx <= 0 || idx >= _presetKeys.Length) return false;
            string key = _presetKeys[idx];
            _syncing = true;
            try { _preset.SetSelectedIndexSilent(0); }
            finally { _syncing = false; }
            var ids = new List<int>();
            if (key == "invert") { foreach (LedPoint p in _view.Leds) if (!_view.Selected.Contains(p.Id)) ids.Add(p.Id); }
            else if (_zone.Layout != null) ids.AddRange(_zone.Layout.KeyGroup(key));
            _view.SetSelection(ids);
            return true;
        }

        // ------------------------------------------------------------------ layers

        string MaskText(Layer l)
        {
            if (LayerCoversAll(l)) return _zone.Type == ZoneType.Keyboard ? L.T("All keys") : L.T("All LEDs");   // beside "n keys" below
            if (l.PaintsNothing) return _zone.Type == ZoneType.Keyboard ? L.T("No key") : L.T("No LED");   // its keys all let go: as the Apply-to box says it
            return ZoneText.LedCount(_zone, l.Mask.Count);
        }

        void RefreshLayerList()
        {
            _syncing = true;
            try
            {
                var items = new List<ListItem>();
                AddLayerRows(_design.Layers, null, 0, items);
                _layers.SetItems(items);
                Layer sel = SelectedLayer;
                _layers.SelectByTag(sel, false);
            }
            finally { _syncing = false; }
            UpdateLayerButtons();
            // what the strip says the zone shows follows every change of the rows. Some changes asked for it
            // themselves, others did not: an effect applied to an empty design, the only layer hidden, deleted or
            // cleared away left "Now: No layer is shown" - or its opposite - standing (seen in a picture of the tour)
            UpdateStateTag();
        }

        /// <summary>The rows of one list, top of the stack first; a trigger's rows are followed by its layers, indented one step more.</summary>
        void AddLayerRows(List<Layer> list, Layer owner, int depth, List<ListItem> items)
        {
            for (int i = list.Count - 1; i >= 0; i--)
            {
                Layer l = list[i];
                if (l == null) continue;
                string text = RowText(l), badges = null;
                bool unsupported = false;
                if (!l.IsGroup)
                {
                    IEffect fx = EffectRegistry.Get(l.EffectId);
                    badges = BadgesOf(fx, ZoneCaps);
                    // (Capabilities) a layer this zone's device cannot show - from a profile of another laptop,
                    // or copied from another zone - is not deleted: it stays in its place, marked, and the loop
                    // neither draws it nor sends it to the device (RenderLoop.ResolverOf).
                    // "on this zone" (LayerSubText): the reason is the zone's shape as often as its device (Capabilities.OfEffectDevice:
                    // "needs the keys of a keyboard" on the bar), and one device can drive several zones
                    if (fx != null && !Fits(fx)) { unsupported = true; badges = null; }
                }
                string sub = LayerSubText(l, owner, l.IsTrigger || l.IsSequence ? null : MaskText(l), unsupported);
                var item = new LayerListItem(l, text, sub);
                item.Badges = badges;
                item.Help = HelpOf(l);
                item.Muted = unsupported;
                item.NoEye = unsupported;   // nothing of it is drawn: nothing to preview
                item.Depth = depth;
                item.CanContain = l.IsGroup;
                items.Add(item);
                if (l.IsGroup) AddLayerRows(l.ChildList, l, depth + 1, items);
            }
        }

        /// <summary>What a layer of this kind is: its effect's description, a trigger's or a sequence's.</summary>
        static string HelpOf(Layer l)
        {
            if (l.IsTrigger) return TriggerEditor.WhatItIs;
            if (l.IsSequence) return SequenceUi.WhatItIs;
            IEffect fx = EffectRegistry.Get(l.EffectId);
            return fx != null ? L.T(fx.Description) : L.T("This effect is not in this version of the app. The layer is skipped.");
        }

        /// <summary>The first line of a layer's row: a trigger's label, a sequence's, an effect layer's summary (its color among it) - "(off)" after a switched-off one.</summary>
        static string RowText(Layer l)
        {
            string text = l.IsTrigger ? L.T("Trigger") + ": " + HomePage.TriggerText(l) : l.IsSequence ? SequenceUi.Label(l) : EffectRegistry.Summarize(l);
            return l.Enabled ? text : text + "  (" + L.T("off") + ")";
        }

        /// <summary>
        /// A live change of the selected layer's color - its picker dragged: only its row's first
        /// line follows (RowText: the summary names the color), the list is not made anew; the commit at the drag's end does
        /// that, and the strip with it (OnParamCommitted). Every live event made the whole list again and the strip's tag with
        /// it (RefreshLayerList, UpdateStateTag), whose text cloned every zone's design for each active trigger.
        /// </summary>
        void RefreshRowText(Layer l)
        {
            foreach (ListItem it in _layers.Items)
            {
                var row = it as LayerListItem;
                if (row == null || !ReferenceEquals(row.Layer, l)) continue;
                string text = RowText(l);
                if (row.Text != text) { row.Text = text; _layers.Invalidate(); }
                return;
            }
        }

        /// <summary>
        /// The second line of a layer's row: a trigger's run and its layers ("3× · 2 layers"), a sequence's step length, its
        /// steps and how it plays, an effect layer's LEDs (mask: MaskText), name, opacity and blend - "Not supported on this
        /// zone" first when the zone cannot show it (its shape or its device) -, and a step's own length inside a sequence. Its
        /// numbers as the language writes them: "%50", "adım başına 2,5 sn", "3 katman" in Turkish
        /// (they were "50 %", "2.5 s" and a count with a word put beside it by hand). Static: the loop self-test reads it in
        /// English and Turkish.
        /// </summary>
        static string LayerSubText(Layer l, Layer owner, string mask, bool unsupported)
        {
            string sub;
            if (l.IsTrigger) sub = RunText(l) + " · " + L.Count(l.ChildList.Count, "1 layer", "{0} layers");
            else if (l.IsSequence)
            {
                sub = SequenceUi.StepText(l) + " · " + L.Count(l.ChildList.Count, "1 step", "{0} steps");
                if (l.Shuffle) sub += " · " + L.T("random");
                if (l.PlayOnce) sub += " · " + L.T("once");
                if (!string.IsNullOrEmpty(l.Name)) sub += " · " + L.T("Sequence");
            }
            else
            {
                sub = mask ?? "";
                if (!string.IsNullOrEmpty(l.Name)) sub += " · " + l.Name;
                if (l.Opacity < 0.999) sub += " · " + L.Num(Math.Round(l.Opacity * 100), "0", "%");
                if (l.Blend == BlendMode.Add) sub += " · " + L.T("add");
                if (unsupported) sub = L.T("Not supported on this zone") + " · " + sub;
            }
            if (owner != null && owner.IsSequence && l.StepSeconds > 0) sub += " · " + TriggerEditor.Duration(l.StepSeconds, "0.#");   // a step with a length of its own (minutes from a minute on)
            return sub;
        }

        /// <summary>"while the conditions hold" / "once" / "3×" / "2.5 s" — a trigger's run policy for its row (a number of passes or seconds as the language writes it: TriggerEditor.RunAmount).</summary>
        static string RunText(Layer t)
        {
            switch (t.Run)
            {
                case TriggerRun.Once: return L.T("once");
                case TriggerRun.Times: case TriggerRun.Seconds: return TriggerEditor.RunAmount(t);
                default: return L.T("while the conditions hold");
            }
        }

        void UpdateLayerButtons()
        {
            Layer l = SelectedLayer;
            List<Layer> list = l != null ? _design.ListOf(l.Id) : null;
            int idx = list == null ? -1 : list.IndexOf(l);
            bool has = idx >= 0;
            _btnEye.Enabled = has; _btnEye.Active = has && !l.Enabled;
            _btnUp.Enabled = has && idx < list.Count - 1;
            _btnDown.Enabled = has && idx > 0;
            _btnDup.Enabled = has; _btnDel.Enabled = has;
            _btnUndo.Enabled = _undo.Count > 0 || _maskPending; _btnRedo.Enabled = _redo.Count > 0 && !_maskPending;   // a waiting live edit is a step already (CommitPendingEdit)
            _saveAnim.Enabled = _design.Layers.Count > 0;
            _clear.Enabled = _design.Layers.Count > 0;
            _copyBtn.Enabled = _design.Layers.Count > 0;
        }

        void SelectLayer(string id, bool syncView)
        {
            StopTriggerTest(false);
            _selectedLayerId = id;
            Layer l = SelectedLayer;
            if (syncView && l != null) SyncSelectionFromLayer(l);
            // let go: the keys marked in the picture were the layer's - they are let go with it, so what is
            // added next is not quietly cut down to the keys of the layer that happened to be selected before
            else if (syncView && id == null && _zone.Type != ZoneType.Point && _view.Selected.Count > 0) _view.ClearSelection();
            UpdateLayerButtons();
            BindSelectedLayer();
            SyncEditDesign();     // a layer inside a trigger is previewed while it is selected
            UpdateStateTag();
        }

        void BindSelectedLayer() { BindSelectedLayer(false); }

        /// <summary>keepScroll = the settings panel stays where it is scrolled to (the same layer, rebuilt because rows came or went).</summary>
        void BindSelectedLayer(bool keepScroll)
        {
            BindLayer(keepScroll);
            ShowCenter();
        }

        void BindLayer(bool keepScroll)
        {
            Layer l = SelectedLayer;
            bool has = l != null, seq = has && l.IsSequence, trig = has && l.IsTrigger, group = trig || seq;
            IEffect e = has && !group ? EffectRegistry.Get(l.EffectId) : null;
            _triggerShown = trig; _trigger.Visible = trig;
            _params.Visible = has && !trig; _effName.Visible = has && !trig; _effDesc.Visible = has && !trig; _noLayer.Visible = !has && _design.Layers.Count > 0;   // (an empty list says what to do by itself)
            bool point = _zone.Type == ZoneType.Point;
            _targetShown = !point && !group; _target.Visible = _targetShown; _targetLabel.Visible = _targetShown;
            _presetShown = _zone.Type == ZoneType.Keyboard && !group; _preset.Visible = _presetShown;
            if (!has) { LayoutMiddle(); return; }
            if (trig)
            {
                _trigger.Bind(l);
                if (!point && _view.Selected.Count > 0) { _selectionSync = true; try { _view.ClearSelection(); } finally { _selectionSync = false; } }
                LayoutMiddle();
                return;
            }
            Layer holder = _design.ParentOf(l.Id);
            bool inSequence = holder != null && holder.IsSequence;
            if (seq)
            {
                // a sequence: its settings are rows of the same panel an effect's settings use
                if (!point && _view.Selected.Count > 0) { _selectionSync = true; try { _view.ClearSelection(); } finally { _selectionSync = false; } }
                _effName.Text = L.T("Sequence");
                _effDesc.Text = "";
                Explain.Set(_effName, _effName.Text, SequenceUi.WhatItIs);
                var sspecs = new List<ParamSpec>(SequenceUi.Specs(l, _zone, ZoneResolve, Compositor.TransitionsApply(_design) || !_design.Enabled, ZoneCaps));
                var svalues = new Dictionary<string, object>();
                SequenceUi.FillValues(l, svalues);
                if (inSequence) { sspecs.AddRange(SequenceUi.StepSpecs(l, holder, _zone, ZoneResolve)); SequenceUi.FillStepValues(l, svalues); }
                _params.Bind(sspecs.ToArray(), svalues, keepScroll);
                LayoutMiddle();
                return;
            }
            SyncSelectionFromLayer(l);   // the view always shows the keys of the layer being edited
            // one text with the id in it, as EffectRegistry.Summarize writes it
            _effName.Text = e != null ? L.T(e.Name) : L.F("Unknown effect ({0})", l.EffectId);
            // an id no effect of this app has: a profile made by another version of the app, or an
            // effect that was removed - the app loads no effect plug-ins, so the text no longer sends the user to look for one
            // what an effect is, its picture shows; its description is in the explain mode. Text here is a notice
            _effDesc.Text = e == null ? HelpOf(l) : "";
            Explain.Set(_effName, _effName.Text, HelpOf(l));
            string unfit = "";
            bool fits = e == null || Capabilities.OfEffectDevice(e, _zone, ZoneCaps, out unfit) != Availability.Hidden;
            if (!fits)
            {
                // the layer's row says "Not supported on this zone"; here is why, and what happens to it
                _effDesc.Text = L.F("Not shown on this zone: {0}.", L.T(unfit));
            }
            else if (e != null && (e.Caps & EffectCaps.Hardware) != 0 && (e is IHardwareEffect || e is IReactiveEffect) && !Capabilities.ShowsHardwareMark(e, ZoneCaps))
            {
                // the descriptions of the effects a device plays by itself say "where it has in-device programs":
                // where this zone's device cannot, a sentence says who plays it here
                Explain.Set(_effName, _effName.Text, L.F("{0} On this device the app plays it, while it runs.", HelpOf(l)));
            }
            // the effect's own settings, then how the layer comes and goes: the entrance / exit rows are
            // ordinary rows of the same panel, kept apart from the effect's parameters by their "@" keys
            // the rows this zone offers: an effect may leave out what the zone has no key for and
            // name a row with the zone's words (EffectRegistry.ParamsFor; the lock-key effect: "Mute" from the package)
            var specs = new List<ParamSpec>(e != null ? EffectRegistry.ParamsFor(e, _zone, L.Code) : new ParamSpec[0]);
            var values = new Dictionary<string, object>();
            if (l.Params != null) foreach (KeyValuePair<string, object> kv in l.Params) values[kv.Key] = kv.Value;
            if (e != null)
            {
                if (inSequence) { specs.InsertRange(0, SequenceUi.StepSpecs(l, holder, _zone, ZoneResolve)); SequenceUi.FillStepValues(l, values); }   // first: what makes this layer a step is what one looks for here
                // an entrance or an exit is played picture by picture: a device that takes no stream has none,
                // and a layer the device cannot show has nothing to bring in or take away
                if (fits && Capabilities.OfTransitions(ZoneCaps) != Availability.Hidden)
                {
                    specs.AddRange(TransitionUi.Specs(l, _zone.Type, _design.Mode != RenderMode.Hardware, ZoneCaps, Capabilities.ShowsHardwareMark(e, ZoneCaps)));
                    TransitionUi.FillValues(l, _zone.Type, values);
                }
                // the layer's opacity and blend, at the very end - they stood in the left column
                specs.AddRange(LayerOptionsUi.Specs(e));
                LayerOptionsUi.FillValues(l, values);
            }
            // the center's numbers, and above them a button that takes the place from the drawing
            int at = specs.FindIndex(s => s != null && IsCenter(s));
            if (at >= 0)
            {
                ParamSpec pick = ParamSpec.Action(PickCenterKey, L.T("Pick on the drawing"), L.T("Click the place on the drawing. The ring there can be dragged as well."));
                pick.Group = specs[at].Group; pick.WhenAs(specs[at]);
                specs.Insert(at, pick);
            }
            _params.Bind(specs.ToArray(), values, keepScroll);
            LayoutMiddle();
        }

        const string PickCenterKey = "@pickCenter";

        /// <summary>The settings that are an effect's center, across and down.</summary>
        static bool IsCenter(ParamSpec s) { return s.Key == "centerX" || s.Key == "centerY" || s.Key == "originX" || s.Key == "originY"; }

        /// <summary>The effect's one center, "Center X", is a place down the drawing (WaveRows.RunsDown): the marker of a touch pad's wave could not be moved, and "Pick on the drawing" did nothing.</summary>
        bool _centerRunsDown;

        /// <summary>The marker on the drawing: at the center of the selected layer's effect, where the panel shows one.</summary>
        void ShowCenter()
        {
            Layer l = SelectedLayer;
            ParamSpec x = null, y = null;
            if (l != null && !l.IsGroup)
            {
                var p = new EffectParams(l.Params);
                foreach (ParamSpec s in _params.Specs)
                    if (s != null && IsCenter(s) && ParamSpec.Applies(s, _params.Specs, p))
                    {
                        if (s.Key.EndsWith("X", StringComparison.Ordinal)) x = s; else y = s;
                    }
                if (x != null || y != null)
                {
                    _centerRunsDown = y == null && WaveRows.RunsDown(_zone);
                    if (_centerRunsDown) { y = x; x = null; }
                    _view.SetCenter(new PointF(x != null ? (float)p.Num(x.Key, (double)x.Default) : 0.5f, y != null ? (float)p.Num(y.Key, (double)y.Default) : 0.5f), x != null, y != null);
                    return;
                }
            }
            _view.SetCenter(null, false, false);
        }

        /// <summary>The marker was moved: the settings follow, as when their sliders move.</summary>
        void OnCenterMoved(PointF at, bool done)
        {
            Layer l = SelectedLayer;
            if (l == null || l.IsGroup) return;
            var p = new EffectParams(l.Params);
            foreach (ParamSpec s in _params.Specs)
            {
                if (s == null || !IsCenter(s) || !ParamSpec.Applies(s, _params.Specs, p)) continue;   // (a wave along the width alone leaves the height as it is)
                double v = Math.Round(s.Key.EndsWith("X", StringComparison.Ordinal) && !_centerRunsDown ? at.X : at.Y, 2);
                l.Params[s.Key] = v;
                _params.Follow(s.Key, v);
            }
            Push(done);
        }

        /// <summary>Rebuilds the settings panel of the selected layer where it is scrolled to, once the event that asked for it is over (a choice added or removed rows).</summary>
        void RebindSoon()
        {
            if (_rebindQueued || IsDisposed || !IsHandleCreated) return;
            _rebindQueued = true;
            try { BeginInvoke((Action)delegate { _rebindQueued = false; if (!IsDisposed) BindSelectedLayer(true); }); }
            catch { _rebindQueued = false; }
        }

        void OnParamChanged(string key, object value)
        {
            Layer l = SelectedLayer;
            if (l == null) return;
            if (SequenceUi.IsKey(key))
            {
                // only the sliders change "live"; the lists arrive through OnParamCommitted
                if (key != SequenceUi.StepSecs && key != SequenceUi.OwnSecs) return;
                SequenceUi.Apply(l, key, value);
                Push(false);
                return;
            }
            if (TransitionUi.IsKey(key))
            {
                // only the duration sliders change "live"; the lists arrive through OnParamCommitted
                if (key != TransitionUi.EnterSeconds && key != TransitionUi.ExitSeconds) return;
                TransitionUi.Apply(l, _zone.Type, key, value);
                Push(false);
                return;
            }
            if (LayerOptionsUi.IsKey(key))
            {
                // the opacity slider changes the layer while it moves; the blend arrives through OnParamCommitted
                if (key != LayerOptionsUi.Opacity) return;
                LayerOptionsUi.Apply(l, key, value);
                Push(false);
                return;
            }
            l.Params[key] = value;
            Push(false);
            ShowCenter();
            if (key == "color" || key == "colors") RefreshRowText(l);   // the row's text alone while it is dragged
        }

        void OnParamCommitted(string key, object value)
        {
            Layer l = SelectedLayer;
            if (l == null) return;
            if (SequenceUi.IsKey(key))
            {
                SequenceUi.Apply(l, key, value);
                Push(true);
                RefreshLayerList();
                RebindSoon();   // the rows and the note that names the round's length follow the new value
                return;
            }
            if (TransitionUi.IsKey(key))
            {
                bool rows = TransitionUi.Apply(l, _zone.Type, key, value);
                Push(true);
                bool exit;
                if (TransitionUi.IsPreviewed(key, out exit)) PlayTransition(exit);   // what was just chosen is played once
                if (rows) RebindSoon();
                return;
            }
            if (LayerOptionsUi.IsKey(key))
            {
                LayerOptionsUi.Apply(l, key, value);
                Push(true);
                RefreshLayerList();   // the row says the opacity and the blend
                return;
            }
            l.Params[key] = value;
            Push(true);
            ShowCenter();
            RefreshLayerList();
        }

        /// <summary>
        /// "Reset to defaults" (ParamPanel.ParamsReset): every value goes into the layer - the step, transition and
        /// layer option rows as their own commits store them -, then one push and one undo step for all of them
        /// (one each, per parameter). No entrance or exit is played for it; the rows follow the values (a step's own length
        /// may have gone).
        /// </summary>
        void OnParamsReset(List<KeyValuePair<string, object>> values)
        {
            Layer l = SelectedLayer;
            if (l == null) return;
            foreach (KeyValuePair<string, object> kv in values)
            {
                if (SequenceUi.IsKey(kv.Key)) SequenceUi.Apply(l, kv.Key, kv.Value);
                else if (TransitionUi.IsKey(kv.Key)) TransitionUi.Apply(l, _zone.Type, kv.Key, kv.Value);
                else if (LayerOptionsUi.IsKey(kv.Key)) LayerOptionsUi.Apply(l, kv.Key, kv.Value);
                else l.Params[kv.Key] = kv.Value;
            }
            Push(true);
            RefreshLayerList();
            RebindSoon();
        }

        /// <summary>The "Play the entrance" / "Play the exit" buttons of the settings panel.</summary>
        void OnParamAction(string key)
        {
            bool exit;
            if (key == PickCenterKey) { _view.PickCenter(); return; }
            if (key == SequenceUi.Play) { StartSequenceTest(); return; }
            if (TransitionUi.IsPlay(key, out exit)) PlayTransition(exit);
        }

        /// <summary>Plays the selected layer's entrance or exit once in the picture (and on the device with Live Preview on); the layer comes back after an exit.</summary>
        void PlayTransition(bool exit)
        {
            Layer l = SelectedLayer;
            if (l == null || l.IsGroup || !Compositor.TransitionsApply(_design)) return;
            StopTriggerTest(true);
            App.PlayTransition(_zoneId, l.Id, exit);
        }

        void ToggleLayerEnabled()
        {
            Layer l = SelectedLayer; if (l == null) return;
            l.Enabled = !l.Enabled;
            Push(); RefreshLayerList();
        }

        /// <summary>Up / down within the list the layer sits in (the top-level stack, a trigger's layers or a sequence's steps - there up is one place earlier in its order: TriggerEngine.PlayOrder plays the topmost row first).</summary>
        void MoveLayer(int dir)
        {
            Layer l = SelectedLayer; if (l == null) return;
            List<Layer> list = _design.ListOf(l.Id); if (list == null) return;
            int idx = list.IndexOf(l), to = idx + dir;
            if (idx < 0 || to < 0 || to >= list.Count) return;
            list.RemoveAt(idx);
            list.Insert(to, l);
            Push(); RefreshLayerList(); UpdateStateTag();
        }

        void DuplicateLayer()
        {
            Layer l = SelectedLayer; if (l == null) return;
            List<Layer> list = _design.ListOf(l.Id); if (list == null) return;
            Layer c = l.CloneFresh();   // a trigger is copied with everything inside it
            list.Insert(list.IndexOf(l) + 1, c);
            _selectedLayerId = c.Id;
            Push(); RefreshLayerList(); BindSelectedLayer();
        }

        void DeleteLayer()
        {
            Layer l = SelectedLayer; if (l == null) return;
            List<Layer> list = _design.ListOf(l.Id); if (list == null) return;
            Layer parent = _design.ParentOf(l.Id);
            int idx = list.IndexOf(l);
            list.Remove(l);
            if (list.Count > 0) _selectedLayerId = list[Math.Min(idx, list.Count - 1)].Id;
            else if (parent != null) _selectedLayerId = parent.Id;   // the last layer of a trigger: the trigger itself
            else { _selectedLayerId = null; LetGoOfKeys(); }
            Push(); RefreshLayerList(); BindSelectedLayer();
        }

        void ClearLayers()
        {
            if (_design.Layers.Count == 0) return;
            DeviceDesign asked = _design;
            // this zone's layers, as the button's explanation says: one device can drive several zones
            if (!Dialogs.Confirm(FindForm(), L.T("Clear layers"), L.T("Remove every layer of this zone? Its lights go dark until you apply an effect."), L.T("Clear"), true)) return;
            if (_design != asked) return;   // another profile's layers by now: the answer was about the ones of before
            _design.Layers.Clear();
            _selectedLayerId = null; LetGoOfKeys();
            Push(); RefreshLayerList(); BindSelectedLayer();
        }

        /// <summary>
        /// No layer is left to be selected (the last one deleted, the stack cleared, an undo or a reload that brought none):
        /// the keys marked in the picture were the gone layer's and are let go with it, as a click on empty room lets them go
        /// (SelectLayer). They stayed: the page said "No layer selected" while every key of a removed
        /// "All LEDs" layer kept its thick selection outline, and the next effect added took them for its keys.
        /// </summary>
        void LetGoOfKeys()
        {
            if (_view.Selected.Count == 0) return;
            _selectionSync = true;
            try { _view.ClearSelection(); }
            finally { _selectionSync = false; }
        }

        /// <summary>UI shots mode: scrolls the open effect list by one of its own heights; false when it was at its end already.</summary>
        public bool TestPageLibrary()
        {
            int before = _library.TestScroll;
            _library.ScrollBy(Math.Max(20, _library.Height - Theme.S(40)));
            return _library.TestScroll != before;
        }

        /// <summary>UI shots: the first color list of the effect shown, and Undo.</summary>
        internal ColorListEditor TestColorList { get { return _params.TestColorList; } }
        internal void TestUndo() { Undo(); }

        /// <summary>UI shots mode: adds the effect as a new layer the way a click in the effect list does.</summary>
        public void TestApplyEffect(string id) { IEffect e = EffectRegistry.Get(id); if (e != null) ApplyEffect(e); }

        /// <summary>
        /// UI shots: "Follow the screen brightness" switched on as a click switches it, and
        /// then "Follow the main brightness" back, with the window's movements on (Motion.TestForce: the shots instance
        /// shows none otherwise): each time the switch that goes off must slide as the clicked one slides - it jumped off
        /// while the clicked one slid on. Right after the click both knobs are still where they were (a slide has just
        /// begun), a while later both are where they go. "WRONG" otherwise. Ends as the zone started on the tour
        /// (following the main brightness).
        /// </summary>
        public string TestFollowSwitchesSlide()
        {
            bool force = Motion.TestForce;
            Motion.TestForce = true;
            try
            {
                Action settle = delegate { var sw = System.Diagnostics.Stopwatch.StartNew(); while (sw.ElapsedMilliseconds < 700) { Application.DoEvents(); System.Threading.Thread.Sleep(10); } };
                if (!_followMaster.Checked) { _followMaster.Checked = true; settle(); }
                _followScreen.Checked = true;   // the click
                double on1 = _followScreen.TestKnob, off1 = _followMaster.TestKnob;
                settle();
                bool end1 = _followScreen.TestKnob > 0.99 && _followMaster.TestKnob < 0.01 && !_design.FollowMaster && _design.FollowScreen;
                _followMaster.Checked = true;   // and back
                double on2 = _followMaster.TestKnob, off2 = _followScreen.TestKnob;
                settle();
                bool end2 = _followMaster.TestKnob > 0.99 && _followScreen.TestKnob < 0.01 && _design.FollowMaster && !_design.FollowScreen;
                bool slide1 = on1 < 0.5 && off1 > 0.5, slide2 = on2 < 0.5 && off2 > 0.5;
                // (the knobs in hundredths, whole numbers: a report of the tour writes no number of its own with a dot - tools\lang-check.ps1, rule 4c)
                Func<double, int> at = delegate(double k) { return (int)Math.Round(k * 100); };
                return (slide1 && slide2 ? "the switch that goes off slides as the clicked one slides"
                        : "WRONG: right after the clicks the clicked knobs stood at " + at(on1) + " / " + at(on2) + " of 100 (0 = sliding), the others at " + at(off1) + " / " + at(off2) + " (100 = sliding, 0 = jumped)")
                    + (end1 && end2 ? "; both end where they should" : "; WRONG ends");
            }
            finally { Motion.TestForce = force; }
        }

        /// <summary>
        /// UI shots: the zone's Brightness slider while the zone follows nothing (its own 80 %,
        /// movable), the main brightness (57 %, then 33 % as the header moves: shown, not movable) and the screen's (its
        /// reading - its own 80 % while the screen's is not known -, not movable), and following nothing again (80 %,
        /// movable). "WRONG" when a state differs. The zone and the main brightness are put back afterwards.
        /// </summary>
        public string TestBrightnessLock()
        {
            double main0 = App.MasterBrightness;
            Func<string> state = delegate { return (_brightness.Enabled ? "movable " : "locked ") + (int)Math.Round(_brightness.Value); };
            try
            {
                if (_followMaster.Checked) _followMaster.Checked = false;
                if (_followScreen.Checked) _followScreen.Checked = false;
                _design.Brightness = 0.8; SyncBrightnessSlider();
                string own = state();
                App.SetMasterBrightness(0.57, false);
                _followMaster.Checked = true;
                string main = state();
                App.SetMasterBrightness(0.33, false);
                UpdatePreview();   // the page follows the header's slider with its preview frames
                string moved = state();
                _followScreen.Checked = true;
                double screen = SystemLevels.ScreenBrightnessRounded;
                string byScreen = state(), wantScreen = "locked " + (int)Math.Round((screen >= 0 ? screen : 0.8) * 100);
                _followScreen.Checked = false;
                string back = state();
                bool ok = own == "movable 80" && main == "locked 57" && moved == "locked 33" && byScreen == wantScreen && back == "movable 80";
                return (ok ? "ok" : "WRONG") + " - its own: " + own + "; following the main brightness: " + main + ", moved: " + moved + "; following the screen: " + byScreen
                       + " (want " + wantScreen + "); following nothing again: " + back;
            }
            finally
            {
                _design.Brightness = 1.0;
                if (!_followMaster.Checked) _followMaster.Checked = true;
                App.SetMasterBrightness(main0, false);
                SyncBrightnessSlider();
            }
        }

        /// <summary>
        /// UI shots: a new layer on one key, then one plain click on the empty room of the
        /// picture, as the mouse gives it: the selection goes, the layer is on no key (its mask empty, its row "No key"), the
        /// Apply-to box says "No key"; "All keys" chosen in the box brings every key back. And the key groups have neither
        /// "All keys" nor "Nothing" any more. "WRONG" when a step differs. The layer goes afterwards.
        /// </summary>
        public string TestEmptyRoomClick()
        {
            TestApplyEffect("static");   // a new layer, selected, on every key
            Layer l = SelectedLayer;
            if (l == null || _view.Leds.Length == 0) return "WRONG: no layer";
            try
            {
                _view.SetSelection(new[] { _view.Leds[0].Id });
                bool one = l.Mask != null && l.Mask.Count == 1;
                string where = _view.TestClickEmpty();
                bool none = _view.Selected.Count == 0 && l.PaintsNothing && _target.SelectedIndex == 2 && MaskText(l) == _target.SelectedItem;
                string box = _target.SelectedItem;
                _target.SelectedIndex = 0;   // "All keys", as a click on the row
                bool all = l.CoversAll && SelectionCoversAll && _target.SelectedIndex == 0;
                string groups = GroupsSelectSome();
                _target.SelectedIndex = 0;   // every key again, as the step before left it
                return (one && none && all && groups == null ? "ok" : "WRONG") + " - one key: " + (one ? "yes" : "NO") + "; a click on the empty room (" + where + "): " + (none ? "no key, the box says \"" + box + "\"" : "NOT NO KEY (" + _view.Selected.Count + " selected, the box says \"" + box + "\")")
                       + "; \"All keys\": " + (all ? "every key" : "NOT EVERY KEY") + "; the key groups " + (groups == null ? "each select some keys - none is \"All keys\" or \"Nothing\"" : "WITH " + groups);
            }
            finally { DeleteLayer(); }
        }

        /// <summary>
        /// TestEmptyRoomClick's look at the Select-keys box as the user works it: from one key
        /// selected, each of its rows after the first is chosen as a click chooses it (SelectPreset) and must select some of
        /// the keys - neither every key ("All keys") nor none ("Nothing": the two rows that went to the Apply-to
        /// box) - and no row may carry a text of the Apply-to box. null when every row does, else the rows that do
        /// not, with what they selected. The check looked at the constant table and at the box's count of rows, which is
        /// built from the same list - always true. The selection is the selected layer's (the test's layer).
        /// </summary>
        string GroupsSelectSome()
        {
            var wrong = new List<string>();
            int keys = _view.Leds.Length;
            string[] rows = _preset.Items;
            string[] target = _target.Items;
            for (int i = 1; i < rows.Length; i++)
            {
                _view.SetSelection(new[] { _view.Leds[0].Id });
                SelectPreset(i);
                int n = _view.Selected.Count;
                if (n == 0 || n >= keys || Array.IndexOf(target, rows[i]) >= 0) wrong.Add("\"" + rows[i] + "\" (" + n + " of " + keys + " keys)");
            }
            return rows.Length < 2 ? "NO ROWS" : wrong.Count == 0 ? null : string.Join(", ", wrong.ToArray());
        }

        /// <summary>UI shots: the right column's content and its room, in logical px, and whether it scrolls.</summary>
        public string TestRightColumn
        {
            get
            {
                int content = _rightHost.Content.Height, room = _rightHost.ClientSize.Height;
                return "content " + Math.Round(content / Theme.Scale) + " of " + Math.Round(room / Theme.Scale) + " (" + (content > room ? "SCROLLS" : "fits") + ")";
            }
        }

        /// <summary>The shots instance only (--ui-shots: the tour, the recording and the screen checks): empties the stack without the confirmation so the empty state can be captured.</summary>
        public void TestClearLayers()
        {
            _design.Layers.Clear();
            _selectedLayerId = null; LetGoOfKeys();
            Push(); RefreshLayerList(); BindSelectedLayer(); UpdateStateTag();
        }

        /// <summary>
        /// UI shots mode: adds an example on top of the stack - a trigger "Charger unplugged + Battery below
        /// 20 %" that plays a yellow strobe 2 times - and selects it (its settings show in the middle column).
        /// </summary>
        public void TestAddTrigger()
        {
            Layer t = Layer.NewTrigger(new TriggerCondition(TriggerKinds.Unplugged, "", 0));
            t.Conditions.Add(new TriggerCondition(TriggerKinds.BatteryBelow, "", 20));
            t.Run = TriggerRun.Times; t.RunValue = 2;
            Layer strobe = NewLayer(EffectRegistry.GetOrDefault("strobe"));
            strobe.Params["colors"] = new List<object> { "#ffdd00" };
            t.Children.Add(strobe);
            _design.Layers.Add(t);
            _selectedLayerId = t.Id;
            Push(); RefreshLayerList(); BindSelectedLayer(); UpdateStateTag();
        }

        /// <summary>
        /// UI shots: adds on top of the stack a layer of the first effect this zone cannot show (on a
        /// matrix: one that needs the keys of a keyboard) and selects it, as a profile from another laptop would bring
        /// it. Says what the page and the loop make of it: "marked, left out" is the right answer.
        /// </summary>
        public string TestAddUnsupportedLayer()
        {
            IEffect unfit = null;
            foreach (IEffect e in EffectRegistry.All) if (e.Id != "frames" && !Fits(e)) { unfit = e; break; }
            if (unfit == null) return "every effect fits this zone";
            Layer l = NewLayer(unfit);
            _design.Layers.Add(l);
            _selectedLayerId = l.Id;
            Push(); RefreshLayerList(); BindSelectedLayer(); UpdateStateTag();
            var row = _layers.Items.Count > 0 ? _layers.Items[0] as LayerListItem : null;
            bool marked = row != null && ReferenceEquals(row.Layer, l) && row.Muted && (row.Subtitle ?? "").StartsWith(L.T("Not supported on this zone"), StringComparison.Ordinal);
            bool left = ZoneResolve(l.EffectId) == null;
            return unfit.Id + ": " + (marked ? "marked" : "NOT MARKED") + ", " + (left ? "left out" : "RESOLVED (it would be drawn)");
        }

        /// <summary>UI shots mode: presses the selected trigger's "Test run" button.</summary>
        public void TestTriggerRun() { if (_testPhase == 0) StartTriggerTest(); }
        /// <summary>UI shots mode: 0 = no test run, 3 = the moment before it fires (the stack without the trigger), 1 = it plays, 2 = it is over and the stack shows without the trigger.</summary>
        public int TestTriggerPhase { get { return _testPhase; } }

        /// <summary>
        /// UI shots mode: adds a "Key indicators" layer on top and selects it - its Fn lock switch shows dimmed, since
        /// the shots instance runs without administrator rights. Returns the rows the panel
        /// shows as it names them ("Mute" from the zone's package; a performance mode's color by its driver's name),
        /// each dimmed one marked "(dimmed)".
        /// </summary>
        public string TestAddLockKeys()
        {
            Layer l = NewLayer(EffectRegistry.GetOrDefault("lockKeys"));
            _design.Layers.Add(l);
            _selectedLayerId = l.Id;
            Push(); RefreshLayerList(); BindSelectedLayer(); UpdateStateTag();
            // the Fn lock row and the performance mode's rows under it into the picture: scrolling to the end
            // showed the entrance / exit rows, which have come after the effect's own
            _params.TestScrollToRow("fnLock");
            // the rows as the panel shows them - read from its controls: the rules' "dimmed" said so of
            // the performance mode's color rows while the panel showed them fully active
            var rows = new List<string>();
            foreach (ParamSpec p in _params.Specs)
            {
                if (p == null || TransitionUi.IsKey(p.Key) || SequenceUi.IsKey(p.Key) || LayerOptionsUi.IsKey(p.Key)) continue;
                string shown = _params.TestRowShown(p.Key);
                if (shown != null) rows.Add(shown);
            }
            return string.Join(", ", rows.ToArray());
        }

        /// <summary>
        /// UI shots: a candle layer with a wave entrance and a fade-out, its settings panel scrolled to the
        /// entrance / exit rows. step 0 = add it, 1 = play the entrance (the shot is taken part-way through the wave),
        /// 2 = the same rows with the zone in Hardware mode (dimmed, with the note that says why), 3 = back to Auto.
        /// Returns what steps 0 and 2 have in sight (ScrollParamsToEntrance), for the log.
        /// </summary>
        public string TestTransitions(int step)
        {
            if (step == 0)
            {
                Layer l = NewLayer(EffectRegistry.GetOrDefault("candle"));
                l.Enter = new LayerTransition(TransitionKinds.Wave, 1.6, "");
                l.Exit = new LayerTransition(TransitionKinds.Fade, 1.0, "");
                _design.Layers.Add(l);
                _design.Mode = RenderMode.Auto;   // the starter profile's keyboard is in Hardware mode, where the rows are dimmed (step 2 shows that)
                _syncing = true;
                try { SyncModeBox(); } finally { _syncing = false; }
                _selectedLayerId = l.Id;
                Push(); RefreshLayerList(); BindSelectedLayer(); UpdateStateTag();
                return ScrollParamsToEntrance();
            }
            if (step == 1) { PlayTransition(false); return ""; }
            _design.Mode = step == 2 ? RenderMode.Hardware : RenderMode.Auto;
            _syncing = true;
            try { SyncModeBox(); } finally { _syncing = false; }
            Push(); BindSelectedLayer(true);
            return step == 2 ? ScrollParamsToEntrance() : "";
        }

        /// <summary>
        /// UI shots: the settings panel scrolled so that the entrance rows' heading is at the top of
        /// what is in sight - the rows the shots 02m and 02o are taken for, with the note under the heading (in Hardware mode
        /// the one that says why the rows are dimmed). TestTransitions scrolled to the end, where the layer
        /// options are: those pictures showed them and the end of the exit rows, the note and the entrance rows not at all.
        /// Says whether the heading and the first row under it are in sight.
        /// </summary>
        string ScrollParamsToEntrance()
        {
            ParamSpec first = null;
            foreach (ParamSpec p in _params.Specs) if (p != null && TransitionUi.IsKey(p.Key)) { first = p; break; }
            if (first == null) return "WRONG: no entrance rows";
            string group = first.Group;
            _params.TestScrollToRow(first.Key);
            _params.ScrollBy(-Theme.S(40));   // the heading above the row (a group's heading row is 34 logical px)
            Control heading = null;
            var look = new List<Control> { _params };
            for (int i = 0; i < look.Count && heading == null; i++)
                foreach (Control c in look[i].Controls) { if (c is SectionHeader && c.Text == group) { heading = c; break; } look.Add(c); }
            if (heading == null || !heading.IsHandleCreated || !_params.IsHandleCreated) return "WRONG: the heading is not there";
            int y = _params.PointToClient(heading.PointToScreen(Point.Empty)).Y;
            bool inSight = y >= 0 && y + heading.Height + Theme.S(30) <= _params.ClientSize.Height;
            return (inSight ? "the entrance rows' heading and the first row under it (" + first.Key + ") are in sight"
                            : "WRONG: the entrance rows' heading is at y " + y + " of " + _params.ClientSize.Height);
        }

        void SaveAsAnimation()
        {
            if (_design.Layers.Count == 0) return;
            string name = AskAnimationName(FindForm());
            if (name == null) return;
            // a save that did not happen is said: the library just did not show the new animation
            string error;
            if (App.SaveAnimation(_zone.Type, name, _design.Layers, out error) == null)
                Dialogs.Message(FindForm(), L.T("Save as my animation"), error != null ? L.F("The animation could not be saved: {0}", error) : L.T("The animation could not be saved."));
        }

        // The page's questions as they are asked - and the UI tour shows them from here, so its pictures
        // and its text check see the real sentences in every language (it showed made-up English ones)

        /// <summary>"Save as my animation": the animation's name, or null when cancelled.</summary>
        internal static string AskAnimationName(Control owner)
        {
            return Dialogs.Prompt(owner, L.T("Save as my animation"), L.T("Name of the animation (it appears in the effect list under \"My animations\"):"), L.T("My animation"));
        }

        /// <summary>"Copy design": the index of the zone chosen among names, or -1.</summary>
        internal static int AskCopyTarget(Control owner, string[] names)
        {
            return Dialogs.Pick(owner, L.T("Copy design"), L.T("Which zone should receive a copy of this design? Its current design is replaced."), names, null);
        }

        /// <summary>
        /// Runs something that asks with a dialog and then works on this page's design. No other profile comes under
        /// the open dialog: for a hotkey, an app rule, the schedule and the shuffle it counts as unsaved edits, and they
        /// stand back as they do for those. They looked at the page alone, which is clean while its frame editor is open: the frames
        /// painted for one profile went into another one's design with OK, or nowhere.
        /// </summary>
        void KeepProfile(Action ask)
        {
            var open = new object();
            App.SetPageDirty(open, true);
            try { ask(); }
            finally { App.SetPageDirty(open, false); }
        }

        /// <summary>
        /// The frame animation editor. addNew: the effect list's "Frame animation" row - a new,
        /// empty frame animation layer, added where a library click adds a layer (InsertAboveSelected), as every row of the
        /// list adds one (ApplyEffect); else the right column's "Frame animation" button - the selected frame animation
        /// layer, or a new one when the selected layer is no frame animation. Both opened the selected frame layer, else the
        /// topmost of the design wherever it sat (one inside a start-up trigger too): a click on the list's row meant to add
        /// an animation, and OK painted over another layer's frames.
        /// </summary>
        void OpenFrameEditor(bool addNew)
        {
            Layer chosen = SelectedLayer;
            Layer existing = !addNew && chosen != null && chosen.EffectId == "frames" ? chosen : null;
            List<object> frames = null;
            if (existing != null)
            {
                object v;
                if (existing.Params.TryGetValue("frames", out v)) frames = new EffectParams(existing.Params).List("frames");
            }
            List<object> result;
            // the editor puts its picture where this page shows the live view, and this page follows the editor's split on the way back
            using (var ed = new FrameEditor(_zone, frames, delegate { return _view.RectangleToScreen(_view.ClientRectangle); }, delegate(Rectangle r) { MatchViewTop(r.Top); }))
            {
                // the preview plays at the layer's speed, as the device will (a new layer's is the default)
                IEffect framesFx = EffectRegistry.GetOrDefault("frames");
                ed.Speed = new EffectParams(EffectParams.WithDefaults(existing != null ? existing.Params : null, framesFx.Params)).Num("speed", 1.0);
                ed.Log = App.Store.Log;   // a preview that stops says why there
                ModalHost.Run(FindForm(), ed);
                result = ed.Result;
            }
            if (result == null) return;
            // The design may have been read again while the editor was open (a profile the schedule or an app rule switched
            // on): the layer is looked for in the one shown now, and frames whose layer is gone come as a new layer. They
            // went into the design of before, which nothing shows or stores any more.
            if (existing != null) existing = _design.FindLayer(existing.Id);
            if (existing != null && existing.EffectId == "frames") existing.Params["frames"] = result;
            else
            {
                existing = NewLayer(EffectRegistry.GetOrDefault("frames"));
                existing.Params["frames"] = result;
                InsertAboveSelected(_design, existing);   // like any library click: added, nothing replaced
                // and like every row of the list, a new layer lights the zone
                // (ApplyEffect: "applying an effect always lights the device"): with "Lights on" off, the frames painted
                // and OK'd left the zone dark. The edit of a frame layer that is there changes nothing else, as the
                // Gradient's and the picture's edit of theirs (PaintLayerForWrite)
                _design.Enabled = true; _enabled.SlideTo(true);
            }
            _selectedLayerId = existing.Id;
            Push(); RefreshLayerList(); BindSelectedLayer();
        }

        // ------------------------------------------------------------------ layout

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            InitSplit();
            ApplyPendingSplit();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (!Visible) return;
            ApplyPendingSplit();
            // The columns place their parts by which of them are shown - and inside a hidden page EVERY control reads
            // as not shown. A layout that ran while the page was hidden (a controller showing up or going away - the
            // reference machine's bar + logo controller - lays the right column out on every page) left the Mode box
            // where it was and put the buttons over it; the page came back like that (found by the shots' layout check).
            // Whatever ran while the page was away is put right here, the moment it is visible again.
            LayoutLeft(); LayoutMiddle(); LayoutRight(); LayoutBottom();
        }

        void InitSplit()
        {
            if (_splitInit || ClientSize.Height < 100) return;
            try
            {
                _split.Panel1MinSize = Theme.S(180);
                _split.Panel2MinSize = Theme.S(180);
                _split.SplitterDistance = Math.Max(_split.Panel1MinSize, ClientSize.Height / 2);
                _splitInit = true;
            }
            catch (Exception) { }
        }

        /// <summary>
        /// Moves the split so that the live view starts at this screen y: the frame editor reports where the user
        /// dragged ITS split, so the picture is still in the same place when this page comes back. The
        /// page is hidden while the editor is open, so the wish is kept and applied once the page shows again.
        /// </summary>
        public void MatchViewTop(int screenTop)
        {
            _pendingViewTop = screenTop;
            if (Visible && IsHandleCreated) ApplyPendingSplit();
        }

        void ApplyPendingSplit()
        {
            if (_pendingViewTop == int.MinValue || !Visible || !IsHandleCreated || !_splitInit) return;
            int top = _pendingViewTop;
            _pendingViewTop = int.MinValue;
            try
            {
                int dist = _split.PointToClient(new Point(0, top)).Y - _split.SplitterWidth;
                int max = _split.Height - _split.Panel2MinSize - _split.SplitterWidth;
                if (dist > max) dist = max;
                if (dist < _split.Panel1MinSize) dist = _split.Panel1MinSize;
                if (dist != _split.SplitterDistance) _split.SplitterDistance = dist;
            }
            catch (Exception) { }
        }

        public override void Relayout()
        {
            _left.Width = Theme.S(280);
            _right.Width = Theme.S(280);
            _lineLeft.Width = _lineRight.Width = Theme.S(1);
            _split.SplitterWidth = Math.Max(1, Theme.S(6));
            _target.Size = Theme.SZ(200, 30);
            _preset.Size = Theme.SZ(230, 30);
            _brightness.Size = Theme.SZ(240, 28);
            _mode.Size = Theme.SZ(240, 32);
            _filter.Font = Theme.Body;   // a text box keeps the font it was given: the filter's text stayed at the old scale
            _bottom.Height = Theme.S(46);
            foreach (DarkButton b in new DarkButton[] { _saveAnim, _clear, _frameEd, _imageBtn, _copyBtn, _cancel, _save }) b.Height = Theme.S(32);
            _livePreview.Refit();   // its size follows the new scale (was the unexplained "Label = Label")
            _stateTag.Bold = true;   // re-fits the label to the new scale
            _splitInit = false;
            InitSplit();
            BindSelectedLayer();                               // re-binds the ParamPanel rows at the new scale
            LayoutLeft(); LayoutMiddle(); LayoutRight(); LayoutBottom();
            base.Relayout();
        }

        /// <summary>Where the columns' headings begin: their rules stand where a plain heading's under the columns' 10 px would.</summary>
        static int HeadTop { get { return Theme.S(10 - SectionHeader.Rise); } }

        /// <summary>
        /// Both faces of the left column: the layers, and the effect library over them. The
        /// layers' face keeps its heading at the top and its buttons at the bottom, fixed, and gives the list every pixel
        /// between them - only the list scrolls. The list had a height of its own (3/5 of the column, 160 to 420 logical
        /// px) with the layer options under the buttons, and the whole column scrolled.
        /// </summary>
        void LayoutLeft()
        {
            int pad = Theme.S(10), gap = Theme.S(8);
            // ---- layers ----
            int w = _layersFace.ClientSize.Width - pad * 2, h = _layersFace.ClientSize.Height;
            if (w >= 40 && h >= 60)
            {
                _layersHeader.SetBounds(pad, HeadTop, w, Theme.S(SectionHeader.Tall));
                // as wide as the list above it at most: a fixed gap of 3 overran the column by 2-5 px at
                // 100, 125 and 200 % (the sum in its comment counted neither the spacers' gaps nor the column's scroll bar lane)
                _layerTools.FitGap(w, 3);
                _layerTools.Location = new Point(pad, h - pad - _layerTools.Height);
                int top = _layersHeader.Bottom + Theme.S(4);
                _layers.SetBounds(pad, top, w, Math.Max(Theme.S(40), _layerTools.Top - gap - top));
            }
            // ---- effect library ----
            int lw = _libPanel.ClientSize.Width - pad * 2, lh = _libPanel.ClientSize.Height;
            if (lw >= 40 && lh >= 60)
            {
                int fgap = Theme.S(6);
                // the header's rule runs the full width; the close button stands above it, right-aligned with the filter's trash can
                _libHeader.SetBounds(pad, HeadTop, lw, Theme.S(SectionHeader.Tall));
                _libHeader.PlaceButton(_libClose);
                int y = _libHeader.Bottom + Theme.S(6);
                // [filter box][trash]: the button is a square of the text box's own height (a single-line DarkTextBox
                // sizes its height itself and ignores the one it is given)
                _filter.SetBounds(pad, y, lw, Theme.S(28));
                int fh = _filter.Height;
                _filterClear.Size = new Size(fh, fh);
                _filter.Width = Math.Max(40, lw - (fh + fgap));
                _filterClear.Location = new Point(_filter.Right + fgap, y);
                y = _filter.Bottom + fgap;
                // bottom: the red "Delete animation" button on the right while one of "My animations" is selected (the hint moved to the explain mode)
                int bottomH = _deleteAnimShown ? _deleteAnim.Height + Theme.S(6) : 0;
                _library.SetBounds(pad, y, lw, Math.Max(20, lh - y - pad - bottomH));
                _deleteAnim.Location = new Point(pad + lw - _deleteAnim.Width, _library.Bottom + Theme.S(6));
            }
        }

        void LayoutMiddle()
        {
            int pad = Theme.S(10), gap = Theme.S(6);
            int w = _mid.ClientSize.Width - pad * 2, h = _mid.ClientSize.Height;
            if (w < 40 || h < 40) return;
            // the page's own flags, not Control.Visible (it reads false while the page is hidden; see _triggerShown)
            int top = Theme.S(8);   // the name's line in the middle of the headings' beside it
            if (_triggerShown) { _trigger.SetBounds(pad, top, w, Math.Max(20, h - pad - top)); return; }   // a trigger: its editor takes the column
            int y = top;
            // "No layer selected..." stands in the place of the effect's name and description, and the rows below start
            // under whichever of the two is shown: the hint is as high as its wrapped text needs (in Turkish it takes
            // two lines in a narrow window, and the "Apply to" row used to lie over the second one - found by the
            // shots' layout check)
            int nh = Math.Max(Theme.S(22), UiUtil.MeasureWrap(_noLayer.Text ?? "", Theme.Body, w).Height + Theme.S(4));
            _noLayer.SetBounds(pad, y, w, nh);
            _effName.SetBounds(pad, y, w, Theme.S(22));
            string desc = _effDesc.Text ?? "";
            // as tall as its wrapped text: it was cut at four lines (three before), and a description
            // with the line a device that cannot play the effect by itself adds (Reactive typing, Color cycle) needs five in a
            // narrow window; the settings below take the rest of the column and scroll
            int dh = desc.Length == 0 ? 0 : UiUtil.MeasureWrap(desc, Theme.Body, w).Height + Theme.S(2);
            _effDesc.SetBounds(pad, _effName.Bottom + Theme.S(2), w, dh);
            y = (SelectedLayer == null ? _design.Layers.Count > 0 ? _noLayer.Bottom : y - Theme.S(8) : dh > 0 ? _effDesc.Bottom : _effName.Bottom) + Theme.S(8);
            if (_targetShown)
            {
                _targetLabel.Location = new Point(pad, y + (_target.Height - _targetLabel.Height) / 2);
                _target.Location = new Point(_targetLabel.Right + gap, y);
                if (_presetShown)
                {
                    // the preset box sits beside the target box when there is room, else on the next row
                    if (_target.Right + gap + _preset.Width <= pad + w) _preset.Location = new Point(_target.Right + gap, y);
                    else { y = _target.Bottom + gap; _preset.Location = new Point(pad, y); }
                }
                y = Math.Max(_target.Bottom, _presetShown ? _preset.Bottom : 0) + Theme.S(8);
            }
            _params.SetBounds(pad, y, w, Math.Max(20, h - y - pad));
        }

        /// <summary>
        /// The right column, the zone's settings: a stack of rows with gaps between them.
        /// Where the stack is a little taller than the column's room, its gaps shrink evenly - each down to 4 logical px at
        /// the least - until it fits, so that a few pixels too many show no scroll bar; a stack that does not fit even so
        /// keeps its gaps and scrolls. The user's window at 250 % had 416 logical px for 424 - of which 8 were the gap left
        /// after the last button, which the stack no longer ends with -, and the column scrolled by those 8. It is all in
        /// logical px times Windows' scale (Theme.S), so what fits goes by the window's size in logical px - a screen's
        /// pixels divided by its scale: 3840 x 2400 at 250 % and 1920 x 1080 at 125 % are both 1536 wide, 960 and 864 high.
        /// </summary>
        void LayoutRight()
        {
            int pad = Theme.S(10), gap = Theme.S(8), minGap = Theme.S(4);
            Panel rc = _rightHost.Content;
            int w = _rightHost.ContentWidth - pad * 2;
            if (_oneColor) w = Math.Min(w, Theme.S(420));   // (the column is as wide as the page)
            if (w < 40) return;
            // a laptop with one zone has no other zone to copy to (the button comes with another zone's controller -
            // e.g. the reference machine's bar + logo controller next to its keyboard)
            bool copyShown = OtherZonesPresent();
            if (_copyShown != copyShown) { _copyShown = copyShown; _copyBtn.Visible = copyShown; }
            // the rows: a control, its height (0 = its own: a switch keeps the size of its label) and the gap before it.
            // The Mode box is on every zone: Auto is always one of its choices (SyncModeBox). It was laid out
            // "if (_mode.Visible)", which reads false in a layout made while the page is hidden - the buttons would move up
            // into its place. The buttons follow the page's own flags for the same reason.
            var rows = new List<Control>(); var heights = new List<int>(); var gaps = new List<int>();
            Action<Control, int, int> row = delegate(Control c, int h, int before) { rows.Add(c); heights.Add(h); gaps.Add(before); };
            row(_deviceHeader, Theme.S(SectionHeader.Tall), 0);
            row(_enabled, 0, Theme.S(6));
            row(_brightness, Theme.S(28), gap);
            row(_followMaster, 0, gap);
            row(_followScreen, 0, gap);
            if (!_oneColor)
            {
                row(_mode, Theme.S(32), gap);
                row(_saveAnim, Theme.S(32), gap + Theme.S(4));   // a little more room between the settings and the buttons
                row(_clear, Theme.S(32), gap);
            }
            if (_frameEdShown) row(_frameEd, Theme.S(32), gap);
            if (_imageShown) row(_imageBtn, Theme.S(32), gap);
            if (copyShown) row(_copyBtn, Theme.S(32), gap);
            int natural = HeadTop + pad, spare = 0;
            for (int i = 0; i < rows.Count; i++) { natural += (heights[i] > 0 ? heights[i] : rows[i].Height) + gaps[i]; spare += Math.Max(0, gaps[i] - minGap); }
            int over = natural - _rightHost.ClientSize.Height;
            if (over > 0 && over <= spare)
            {
                // every gap gives the same share of what it can give; the pixels the shares leave over come from the first ones
                int given = 0;
                for (int i = 0; i < gaps.Count; i++)
                {
                    int can = Math.Max(0, gaps[i] - minGap), take = (int)((long)over * can / spare);
                    gaps[i] -= take; given += take;
                }
                for (int i = 0; i < gaps.Count && given < over; i++) if (gaps[i] > minGap) { gaps[i]--; given++; }
            }
            int y = HeadTop;
            for (int i = 0; i < rows.Count; i++)
            {
                y += gaps[i];
                if (heights[i] > 0) rows[i].SetBounds(pad, y, w, heights[i]);
                else rows[i].Location = new Point(pad, y);
                y = rows[i].Bottom;
            }
            rc.Height = y + pad;
            _rightHost.UpdateScroll();
        }

        /// <summary>
        /// The strip under the picture: Live Preview on the left, what the picture shows in the middle, the status, Cancel and
        /// Save on the right - Save, the highlighted button, at the far right, as the frame editor's OK in the strip it puts
        /// in this one's place. A question card orders its buttons the other way, its answer first
        /// (Dialogs.PlaceRow, as Windows' dialogs): the two orders are a page's strip and a question's, on purpose.
        /// </summary>
        void LayoutBottom()
        {
            int pad = Theme.S(12), gap = Theme.S(8);
            int w = _bottom.ClientSize.Width, h = _bottom.ClientSize.Height;
            if (w < 100 || h < 20) return;
            _livePreview.Location = new Point(pad, (h - _livePreview.Height) / 2);
            _save.Location = new Point(w - pad - _save.Width, (h - _save.Height) / 2);
            _cancel.Location = new Point(_save.Left - gap - _cancel.Width, (h - _cancel.Height) / 2);
            // The tag sits in the middle of the strip; in a narrow window it yields to the switch on the left and to
            // the status text + buttons on the right. The status ("Unsaved changes") always gets the room its text
            // needs - it is short and it matters; the tag is the long one and ends in "..." when the strip is too
            // narrow for both (before, the status had a fixed 120 px and was cut off in Turkish at the smallest
            // window; found by the shots' text check).
            int widest = Math.Max(UiUtil.Measure(L.T("Unsaved changes"), Theme.Body).Width, UiUtil.Measure(L.T("Saved"), Theme.Body).Width);
            int statusW = Math.Max(Theme.S(120), widest + Theme.S(8));
            int lo = _livePreview.Right + pad;
            int room = _cancel.Left - gap - statusW - pad - lo;          // what the tag may take
            Size want = _stateTag.GetPreferredSize(Size.Empty);
            if (_stateTag.AutoSize) _stateTag.AutoSize = false;
            _stateTag.Size = new Size(Math.Max(Theme.S(40), Math.Min(want.Width, room)), want.Height);
            int tx = (w - _stateTag.Width) / 2;
            if (tx > lo + room - _stateTag.Width) tx = lo + room - _stateTag.Width;
            if (tx < lo) tx = lo;
            _stateTag.Location = new Point(tx, (h - _stateTag.Height) / 2);
            int sx = _stateTag.Right + pad;
            _status.SetBounds(sx, 0, Math.Max(20, _cancel.Left - gap - sx), h);
        }

        /// <summary>
        /// Whether the zone shows something: an enabled layer that paints a LED and that the zone can draw plays right now
        /// (HomePage.PlaysNow, the start page's cards' rule: its triggers active or previewed, its turn in a sequence -
        /// groups: the active set with the page's previewed triggers and pinned steps). over: none plays because a sequence
        /// has played once and is over. The strip asked the triggers alone ("a sequence always
        /// has one of its steps showing"): over a zone a sequence that had played once left dark it said "Now: Normal
        /// lighting". Static: the loop self-test asks it with the engine's active set.
        /// </summary>
        static bool ShownNow(DeviceDesign design, ICollection<string> groups, Func<string, IEffect> drawn, out bool over)
        {
            over = false;
            foreach (Layer x in design.Flatten())
            {
                if (x == null || !x.Enabled || x.PaintsNothing || drawn(x.EffectId) == null) continue;
                bool done;
                if (HomePage.PlaysNow(design, x, groups, out done)) return true;
                if (done) over = true;
            }
            return false;
        }

        /// <summary>
        /// Text and color of the strip's tag: the triggers active right now ("Now: On battery"), the trigger being
        /// previewed because a layer inside it is selected while it is not active ("Preview: App start"), or the
        /// library effect being previewed through its eye. When layers sit above the selected one the tag says
        /// they are hidden — the preview (and, with Live Preview, the device) shows the selected layer without them.
        /// </summary>
        void UpdateStateTag()
        {
            if (_stateTag == null) return;
            if (_oneColor) { _stateTag.Visible = false; return; }   // (no trigger changes it)
            ICollection<string> now = App.ActiveGroups;
            Layer l = SelectedLayer;
            List<string> extra = ExtraGroups;
            // what the zone shows: nothing while it is switched off, or while no enabled layer's triggers are all
            // active (an empty stack, or only layers inside triggers that have not fired)
            // (a layer the zone cannot show - or whose effect is missing - is not drawn, so it shows nothing either; nor does a
            // layer on no key, Layer.PaintsNothing, as the compositor has it: the strip said "Normal lighting" over a dark zone)
            // nor one whose turn in a sequence it is not, or whose sequence has played once (over)
            var groups = new HashSet<string>(now, StringComparer.Ordinal);
            groups.UnionWith(extra);
            bool over = false;
            bool shown = _design.Enabled && ShownNow(_design, groups, ZoneResolve, out over);
            string hidden = l != null && LayersAboveSelected() ? " · " + L.T("the layers above the selected one are hidden") : "";
            string previewOf = null;
            foreach (string id in extra)
            {
                if (now.Contains(id)) continue;
                string pinned;
                if (Layer.TryPinned(id, out pinned))
                {
                    // a step of a sequence shown because it is being edited (or a test run plays it)
                    Layer step = _design.FindLayer(pinned);
                    if (previewOf == null) previewOf = L.T("Step") + ": " + (step == null ? "?" : step.IsTrigger ? HomePage.TriggerText(step) : step.IsSequence ? SequenceUi.Label(step) : EffectRegistry.Summarize(step));
                    continue;
                }
                Layer t = _design.FindLayer(id); previewOf = t != null ? HomePage.TriggerText(t) : L.T("Trigger"); break;
            }
            if (_previewName != null)
            {
                _stateTag.Text = L.T("Preview:") + " " + _previewName;
                _stateTag.TextColor = Theme.Warn;
            }
            else if (!_design.Enabled)
            {
                _stateTag.Text = L.T("Now:") + " " + L.T("Disabled");
                _stateTag.TextColor = Theme.TextDim;
            }
            else if (!shown)
            {
                _stateTag.Text = L.T("Now:") + " " + (over ? L.T("No layer is shown (a sequence that has played once)") : L.T("No layer is shown"));
                _stateTag.TextColor = Theme.TextDim;
            }
            else if (previewOf != null)
            {
                _stateTag.Text = L.T("Preview:") + " " + previewOf + hidden;
                _stateTag.TextColor = Theme.Warn;
            }
            else
            {
                _stateTag.Text = L.T("Now:") + " " + TrayIcon.TriggerText(App) + hidden;
                _stateTag.TextColor = hidden.Length > 0 ? Theme.Warn : Theme.Accent;
            }
            _stateTag.Dim = false;
            _stateTag.Visible = true;
            LayoutBottom();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { _maskCommit.Stop(); _maskCommit.Dispose(); } catch { }
                try { _testTimer.Stop(); _testTimer.Dispose(); } catch { }
                // the sequence test's timer (made by the first "Play the steps"): a running one would go on handing the
                // loop edit designs for a page that is gone
                try { if (_seqTimer != null) { _seqTimer.Stop(); _seqTimer.Dispose(); } } catch { }
                App.SetPageDirty(this, false);
                App.AnimationsChanged -= OnAnimationsChanged;
                if (_triggersHandler != null) App.TriggersChanged -= _triggersHandler;
            }
            base.Dispose(disposing);
        }
    }
}
