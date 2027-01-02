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
using RgbManagerForMsiLaptops.Ui;
using RgbManagerForMsiLaptops.Core;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// Editor for hand-painted frame animations ("frames" effect) of any zone - a keyboard, a strip, a matrix or a
    /// single light (the reference machine's light bar and lid logo too; keyboard only before). Paint: pick a
    /// color, click LEDs (right-click erases) or select LEDs and press Apply. Preview plays the frames with the real
    /// FramesEffect so the editor shows exactly what the device will show. OK → Result = JSON-shaped frame list;
    /// Cancel → null.
    /// A dialog page inside the main window (ModalHost) built like the device page it opens from: the same
    /// split (a draggable divider between the settings above and the picture below), the picture exactly where the
    /// page shows its live view, and the page's strip at the bottom (Preview switch, OK / Cancel), so opening the
    /// editor only changes the part above the picture. Dragging the divider here moves the page's divider too, so
    /// the picture is where the user left it on the way back. UI thread only.
    /// </summary>
    public class FrameEditor : DialogPanel
    {
        class EditFrame
        {
            public double DurationMs = 500;
            public bool Fade;
            public Color Bg = Color.Black;
            public readonly Dictionary<int, Color> Map = new Dictionary<int, Color>();

            public EditFrame Clone()
            {
                var f = new EditFrame();
                f.DurationMs = DurationMs; f.Fade = Fade; f.Bg = Bg;
                foreach (KeyValuePair<int, Color> kv in Map) f.Map[kv.Key] = kv.Value;
                return f;
            }
        }

        readonly ZoneInfo _zone;
        readonly List<EditFrame> _frames = new List<EditFrame>();
        int _cur = -1;
        bool _syncing;

        readonly DarkSplitContainer _split;
        readonly LedViewBase _view;
        readonly DarkListView _list;
        readonly Toolbar _frameTools;
        readonly IconButton _add, _dup, _del, _up, _down;
        readonly NumberBox _duration;
        readonly ToggleSwitch _fade;
        readonly ColorSwatch _bg, _paint;
        readonly DarkButton _apply, _erase, _fillAll, _clearFrame, _import;
        readonly ToggleSwitch _preview;
        readonly DarkLabel _durLabel, _total;
        readonly DarkButton _ok, _cancel;
        readonly Panel _bar;                     // the strip at the bottom, like the device page's
        readonly Timer _timer;
        readonly Func<Rectangle> _viewSource;    // where the device page shows its live view (screen coordinates), or null
        readonly Action<Rectangle> _viewMoved;   // told where the picture is after the user dragged the divider, or null
        bool _splitInit;                         // the divider has been put where the page's is; from then on it is the user's

        // preview machinery (reuses the real effect)
        readonly FramesEffect _effect = new FramesEffect();
        readonly RenderContext _ctx = new RenderContext();
        readonly Stopwatch _clock = new Stopwatch();
        readonly byte[] _rgb;
        bool _paramsDirty = true;
        double _lastTick;

        public List<object> Result { get; private set; }

        /// <summary>
        /// The layer's playback speed (its "speed" parameter; 1 = as the frames' durations say), given by the page that opens
        /// the editor: the preview and the loop's length go at it, as the device plays the layer (FramesEffect).
        /// Both went at 1 whatever the layer's speed: a layer at 2 played twice as fast on the device as in the
        /// "exact" preview, and a "2 s loop" was one of 1 s.
        /// </summary>
        public double Speed
        {
            get { return _speed; }
            set { _speed = value > 0 ? value : 1.0; MarkParamsDirty(); }
        }
        double _speed = 1.0;

        /// <summary>
        /// zone = the zone whose LEDs are painted. viewOnScreen = where the page the editor is opened from shows its
        /// live view (screen coordinates), asked when the editor is on screen: the editor's picture goes there. The
        /// page is hidden underneath while the editor is open, but its windows keep their place. viewMoved is told
        /// the picture's new screen rectangle whenever the user drags the divider (null = nobody follows).
        /// </summary>
        public FrameEditor(ZoneInfo zone, List<object> existingFrames, Func<Rectangle> viewOnScreen, Action<Rectangle> viewMoved)
        {
            _zone = zone;
            Title = L.T("Frame animation editor");
            Resizable = true;
            Size = Theme.SZ(1040, 720);
            _viewSource = viewOnScreen;
            _viewMoved = viewMoved;
            bool kb = zone.Type == ZoneType.Keyboard;

            // the device page's split: settings above the divider, the picture and the strip below it
            _split = new DarkSplitContainer();
            _split.Orientation = Orientation.Horizontal;
            _split.Dock = DockStyle.Fill;
            _split.SplitterMoved += delegate { ReportView(); };
            Controls.Add(_split);
            Panel top = _split.Panel1;

            _view = ZoneViews.Create(zone);   // the zone's view, built from its device package
            _view.Interactive = true;
            _view.Dock = DockStyle.Fill;
            _view.BackColor = Theme.Bg;   // the device page's picture background: the picture must not change on the way in
            _view.LedClicked += OnLedClicked;
            // keys on a keyboard, LEDs elsewhere - the words of the zone page the editor opens from
            // ("All LEDs", "Picture to LEDs"); the editor said "lights", so one zone had two words across the two pages.
            // What the keyboard does in the picture is the text's last sentence, {0}: one text, so a
            // language that writes no space between sentences places it as it writes
            Explain.Set(_view, L.T("Painting the frame"), kb
                ? L.F("Click a key to paint it, right-click it to clear it. For several keys, select them and press \"Apply to selection\". {0}", LedViewBase.KeyboardHelp())
                : L.F("Click a LED to paint it, right-click it to clear it. For several LEDs, select them and press \"Apply to selection\". {0}", LedViewBase.KeyboardHelp()));
            _rgb = new byte[_view.Leds.Length * 3];
            _ctx.Leds = _view.Leds; _ctx.Rgb = _rgb; _ctx.Zone = zone.WithLeds(_view.Leds); _ctx.State = new EffectState();

            // the strip at the bottom: the device page's strip, with the editor's own switch and buttons
            _bar = new Panel(); _bar.BackColor = Theme.Panel; _bar.Dock = DockStyle.Bottom; _bar.Height = Theme.S(46);
            _bar.Resize += delegate { LayoutBar(); };
            _split.Panel2.Controls.Add(_bar);
            _split.Panel2.Controls.Add(_view);
            _view.BringToFront();   // the Fill-docked picture takes the space above the strip

            _list = new DarkListView();
            _list.ShowGroups = false;
            _list.SelectedChanged += delegate { if (!_syncing) SelectFrame(_list.SelectedIndex); };
            top.Controls.Add(_list);

            _frameTools = new Toolbar();
            _add = new IconButton(ButtonGlyph.Plus, L.T("Add frame")); _add.Click += delegate { AddFrame(); };
            _dup = new IconButton(ButtonGlyph.Copy, L.T("Duplicate frame")); _dup.Click += delegate { DuplicateFrame(); };
            _del = new IconButton(ButtonGlyph.Trash, L.T("Delete frame")); _del.Click += delegate { DeleteFrame(); };
            _up = new IconButton(ButtonGlyph.Up, L.T("Move frame up")); _up.Click += delegate { MoveFrame(-1); };
            _down = new IconButton(ButtonGlyph.Down, L.T("Move frame down")); _down.Click += delegate { MoveFrame(1); };
            _frameTools.Add(_add); _frameTools.Add(_dup); _frameTools.Add(_del); _frameTools.AddSpacer(6); _frameTools.Add(_up); _frameTools.Add(_down);
            top.Controls.Add(_frameTools);

            _durLabel = new DarkLabel(); _durLabel.Text = L.T("Duration (ms)"); _durLabel.Dim = true; top.Controls.Add(_durLabel);
            _duration = new NumberBox(); _duration.Minimum = FramesEffect.MinFrameMs; _duration.Maximum = FramesEffect.MaxFrameMs; _duration.Step = 50; _duration.Decimals = 0;
            _duration.SnapToStep = true;   // MinFrameMs (the shortest, 17) is off the 50 ms grid: the arrows go 17 -> 50 -> 100, not 17 -> 67
            _duration.Size = Theme.SZ(96, 28);
            _duration.ValueChanged += delegate { if (_syncing || _cur < 0) return; _frames[_cur].DurationMs = _duration.Value; RefreshList(); MarkParamsDirty(); };
            top.Controls.Add(_duration);
            _fade = new ToggleSwitch(L.T("Fade to next"));
            _fade.CheckedChanged += delegate { if (_syncing || _cur < 0) return; _frames[_cur].Fade = _fade.Checked; RefreshList(); MarkParamsDirty(); };
            top.Controls.Add(_fade);
            _bg = new ColorSwatch(); _bg.Label = L.T("Background");
            _bg.ColorChanged += delegate { if (_syncing || _cur < 0) return; _frames[_cur].Bg = _bg.Color; MarkParamsDirty(); ShowCurrent(); };
            top.Controls.Add(_bg);

            // pure red, as the zone pages' paint color: #FF2A2A looked pink on the LEDs
            _paint = new ColorSwatch(); _paint.Label = L.T("Paint color"); _paint.Color = Color.FromArgb(255, 0, 0);
            // the selected LEDs take the color as it is picked; (as the zone
            // pages have it) a pick that ends where it began - Cancel - puts them back as they were (OnPaintColorCommitted)
            _paintPicked = _paint.Color;
            _paint.ColorChanged += delegate { OnPaintColorChanged(); };
            _paint.ColorCommitted += delegate { OnPaintColorCommitted(); };
            top.Controls.Add(_paint);
            _apply = new DarkButton(L.T("Apply to selection")); _apply.Small = true; _apply.AutoSizeToText = true; _apply.Click += delegate { ApplyToSelection(true); };
            top.Controls.Add(_apply);
            _erase = new DarkButton(L.T("Erase selection")); _erase.Small = true; _erase.AutoSizeToText = true; _erase.Click += delegate { EraseSelection(); };
            top.Controls.Add(_erase);
            _fillAll = new DarkButton(kb ? L.T("Fill all keys") : L.T("Fill all LEDs")); _fillAll.Small = true; _fillAll.AutoSizeToText = true; _fillAll.Click += delegate { FillAll(); };
            top.Controls.Add(_fillAll);
            _clearFrame = new DarkButton(L.T("Clear frame")); _clearFrame.Small = true; _clearFrame.AutoSizeToText = true; _clearFrame.Click += delegate { ClearFrame(); };
            top.Controls.Add(_clearFrame);
            _import = new DarkButton(L.T("Import GIF / picture")); _import.Small = true; _import.AutoSizeToText = true; _import.Click += delegate { ImportImage(); };
            // with the most frames an import takes: a longer GIF was cut there without a word
            _import.HelpText = L.F("An animated GIF becomes one frame per picture, {0} at the most; a still picture becomes one frame.", MaxImportFrames);
            top.Controls.Add(_import);
            top.Resize += delegate { LayoutTop(); };

            _preview = new ToggleSwitch(L.T("Preview"));
            _preview.SwitchFirst = true;
            _preview.HelpText = L.T("Plays the frames in the picture above.");
            _preview.CheckedChanged += delegate { SetPreview(_preview.Checked); };
            _bar.Controls.Add(_preview);
            Explain.Set(_duration, L.T("Duration"), L.F("How long this frame stays, {0} ms at the least.", (int)FramesEffect.MinFrameMs));   // the constant's own number
            Explain.Set(_fade, L.T("Fade to next"), L.T("On: the colors melt slowly into the next frame instead of switching at once."));
            Explain.Set(_bg, L.T("Background"), kb ? L.T("The color of every key you have not painted in this frame.") : L.T("The color of every LED you have not painted in this frame."));
            // and what a pick does to the selection, as the zone page's paint color says it
            Explain.Set(_paint, L.T("Paint color"), L.T("The color the next click or \"Apply to selection\" uses."));
            Explain.Set(_list, L.T("Frames"), L.T("The frames in playing order. Click one to edit it."));
            // the painting buttons and the strip's own had nothing to say in the explain mode (nor had
            // the dialog around them): the panel stayed empty over them
            Explain.Set(_apply, L.T("Apply to selection"), kb ? L.T("Gives the keys selected in the picture the paint color, in this frame.") : L.T("Gives the LEDs selected in the picture the paint color, in this frame."));
            Explain.Set(_erase, L.T("Erase selection"), kb ? L.T("Clears the color of the selected keys in this frame.") : L.T("Clears the color of the selected LEDs in this frame."));
            Explain.Set(_fillAll, _fillAll.Text, kb ? L.T("Gives every key the paint color in this frame.") : L.T("Gives every LED the paint color in this frame."));
            Explain.Set(_clearFrame, L.T("Clear frame"), L.T("Clears every color painted in this frame: all of it shows the background."));

            _total = new DarkLabel(); _total.Dim = true; _total.AutoSize = false; _total.TextAlign = ContentAlignment.MiddleLeft; _bar.Controls.Add(_total);

            _ok = new DarkButton(L.T("OK")); _ok.Primary = true; _ok.Click += delegate { Accept(); };
            _cancel = new DarkButton(L.T("Cancel")); _cancel.Click += delegate { Result = null; DialogResult = DialogResult.Cancel; Close(); };
            _bar.Controls.Add(_cancel); _bar.Controls.Add(_ok);   // as they stand, left to right (the tab order)
            Explain.Set(_ok, L.T("OK"), L.T("Takes the frames to the zone's page."));
            Explain.Set(_cancel, L.T("Cancel"), L.T("Leaves the editor without its changes; when frames were changed it asks first."));
            OkButton = null;   // Enter must not close the editor while painting

            _timer = new Timer();
            _timer.Interval = 16;   // the preview plays at the full rate: the frames' cross-fades must look as they do on the device
            _timer.Tick += delegate { PreviewTick(); };

            LoadFrames(existingFrames);
            if (_frames.Count == 0) { var f = new EditFrame(); _frames.Add(f); }
            _opened = ToJson();
            RefreshList();
            SelectFrame(0);
            LayoutSplit(false);
            LayoutTop();
            LayoutBar();
        }

        /// <summary>On screen at last, docked where it will stay: the divider goes where the page's is, measured from the settled geometry.</summary>
        protected override void OnShownDialog() { LayoutSplit(true); }

        /// <summary>
        /// Esc (DialogPanel), Cancel, the page's close button and a move to another page (ModalHost.CancelAll) leave without
        /// a result; the preview stops on the way out. Frames that are not what the editor opened
        /// with are not thrown away unasked: "Discard the changes to the frames?" - keeping them keeps the editor open, and a
        /// move to another page stops there (CancelAll). One Esc - out of habit during a box selection, or a second one after
        /// the first let the selection go - threw away every frame painted by hand, while the zone page asks about its
        /// unsaved changes and the LED mapping tool keeps its work as a draft.
        /// </summary>
        protected override bool OnClosing()
        {
            if (DialogResult != DialogResult.OK)
            {
                if (Changed && !Dialogs.Confirm(this, L.T("Frame animation editor"), L.T("Discard the changes to the frames?"), L.T("Discard"), L.T("Keep editing"), true))
                {
                    DialogResult = DialogResult.None;   // still open: the answer comes from its own buttons later
                    return false;
                }
                Result = null;
            }
            SetPreview(false);
            return true;
        }

        /// <summary>The frames as the editor opened with them (ToJson): Changed compares with it.</summary>
        readonly List<object> _opened;

        /// <summary>The frames differ from what the editor opened with (a frame painted, added, timed, moved or imported).</summary>
        bool Changed { get { return !Json.ValueEquals(_opened, ToJson()); } }

        /// <summary>UI shots: the editor's picture (a view added to a window on the screen - see KeyboardView.TestIndicatorTimerOn).</summary>
        internal LedViewBase TestView { get { return _view; } }

        /// <summary>UI shots: drags the divider by this many pixels (down = positive), as the user would.</summary>
        public void TestMoveSplitter(int deltaPx)
        {
            int dist = _split.SplitterDistance + deltaPx;
            int max = _split.Height - _split.Panel2MinSize - _split.SplitterWidth;
            if (dist > max) dist = max;
            if (dist < _split.Panel1MinSize) dist = _split.Panel1MinSize;
            _split.SplitterDistance = dist;
        }

        // ------------------------------------------------------------------ data

        void LoadFrames(List<object> items)
        {
            _frames.Clear();
            if (items == null) return;
            foreach (FramesEffect.Frame f in FramesEffect.ParseFrames(items))
            {
                var e = new EditFrame();
                e.DurationMs = f.DurationMs;   // within MinFrameMs..MaxFrameMs (ParseFrames), the duration box's range: the box, the list and the device say one value
                e.Fade = f.Fade;
                e.Bg = UiUtil.ToColor(f.Bg);
                foreach (KeyValuePair<int, int[]> kv in f.Map) e.Map[kv.Key] = UiUtil.ToColor(kv.Value);
                _frames.Add(e);
            }
        }

        /// <summary>JSON-shaped frame list: [{duration, fade, bg, map{idHex: hex}}].</summary>
        List<object> ToJson()
        {
            var list = new List<object>();
            foreach (EditFrame f in _frames)
            {
                var d = new Dictionary<string, object>();
                d["duration"] = f.DurationMs;
                d["fade"] = f.Fade;
                d["bg"] = Theme.ToHex(f.Bg);
                var map = new Dictionary<string, object>();
                foreach (KeyValuePair<int, Color> kv in f.Map) map[kv.Key.ToString("x2", CultureInfo.InvariantCulture)] = Theme.ToHex(kv.Value);
                d["map"] = map;
                list.Add(d);
            }
            return list;
        }

        /// <summary>
        /// OK: the frames as the result. The list always holds a frame - the constructor adds one to an
        /// empty list, the last one cannot be deleted, an import that reads nothing changes nothing -: the question "Add at
        /// least one frame." that stood here could never be asked, and went with its text.
        /// </summary>
        void Accept()
        {
            SetPreview(false);
            Result = ToJson();
            DialogResult = DialogResult.OK;
            Close();
        }

        void MarkParamsDirty() { _paramsDirty = true; UpdateTotal(); }

        /// <summary>
        /// "3 frames · 1.5 s loop": the loop as it plays - at the layer's speed, as FramesEffect.CycleSeconds counts it - and
        /// the speed when it is not 1 ("Speed 2×"); each a text with the number in it, so that a language places the unit,
        /// the numbers as it writes them ("3 kare · 1,5 sn'lik döngü"; it was "3 kare · 1.5 s döngü").
        /// </summary>
        void UpdateTotal()
        {
            double ms = 0;
            foreach (EditFrame f in _frames) ms += Math.Max(FramesEffect.MinFrameMs, f.DurationMs);
            _total.Text = L.Count(_frames.Count, "1 frame", "{0} frames") + " · " + L.F("{0} s loop", L.Num(ms / 1000.0 / _speed, "0.##"))
                        + (_speed == 1.0 ? "" : " · " + L.F("Speed {0}×", L.Num(_speed, "0.##")));
        }

        // ------------------------------------------------------------------ frame list

        void RefreshList()
        {
            _syncing = true;
            try
            {
                var items = new List<ListItem>();
                for (int i = 0; i < _frames.Count; i++)
                {
                    EditFrame f = _frames[i];
                    // the count and its word, the frame's number and its length each one text of the
                    // pack ("3 tuş", "Kare 2 (500 ms)"): they were put together by hand around the numbers
                    string sub = ZoneText.LedCount(_zone, f.Map.Count) + (f.Fade ? " · " + L.T("fade") : "");
                    items.Add(new ListItem(L.F("Frame {0} ({1})", i + 1, L.Num((int)f.DurationMs, "0", "ms")), sub, f, null));
                }
                _list.SetItems(items);
                if (_cur >= 0 && _cur < _frames.Count) _list.SetSelectedIndexSilent(_cur);
            }
            finally { _syncing = false; }
            UpdateTotal();
            UpdateButtons();
        }

        void UpdateButtons()
        {
            bool has = _cur >= 0 && _cur < _frames.Count;
            _dup.Enabled = has; _del.Enabled = has && _frames.Count > 1;
            _up.Enabled = has && _cur > 0; _down.Enabled = has && _cur < _frames.Count - 1;
            bool edit = has && !_preview.Checked;
            _duration.Enabled = has; _fade.Enabled = has; _bg.Enabled = edit; _paint.Enabled = edit;
            _apply.Enabled = edit; _erase.Enabled = edit; _fillAll.Enabled = edit; _clearFrame.Enabled = edit;
        }

        void SelectFrame(int idx)
        {
            if (idx < 0 || idx >= _frames.Count) idx = _frames.Count > 0 ? 0 : -1;
            _cur = idx;
            _syncing = true;
            try
            {
                _list.SetSelectedIndexSilent(idx);
                if (idx >= 0)
                {
                    EditFrame f = _frames[idx];
                    _duration.SetValueSilent(f.DurationMs);
                    _fade.SetCheckedSilent(f.Fade);
                    _bg.SetColorSilent(f.Bg);
                }
            }
            finally { _syncing = false; }
            UpdateButtons();
            if (!_preview.Checked) ShowCurrent();
        }

        void AddFrame()
        {
            var f = new EditFrame();
            if (_cur >= 0 && _cur < _frames.Count) { f.DurationMs = _frames[_cur].DurationMs; f.Fade = _frames[_cur].Fade; f.Bg = _frames[_cur].Bg; }
            int at = _cur >= 0 ? _cur + 1 : _frames.Count;
            _frames.Insert(at, f);
            MarkParamsDirty();
            RefreshList();
            SelectFrame(at);
        }

        void DuplicateFrame()
        {
            if (_cur < 0) return;
            _frames.Insert(_cur + 1, _frames[_cur].Clone());
            MarkParamsDirty();
            RefreshList();
            SelectFrame(_cur + 1);
        }

        void DeleteFrame()
        {
            if (_cur < 0 || _frames.Count <= 1) return;
            _frames.RemoveAt(_cur);
            MarkParamsDirty();
            int n = Math.Min(_cur, _frames.Count - 1);
            _cur = -1;
            RefreshList();
            SelectFrame(n);
        }

        void MoveFrame(int dir)
        {
            int to = _cur + dir;
            if (_cur < 0 || to < 0 || to >= _frames.Count) return;
            EditFrame f = _frames[_cur];
            _frames.RemoveAt(_cur);
            _frames.Insert(to, f);
            MarkParamsDirty();
            _cur = to;
            RefreshList();
            SelectFrame(to);
        }

        // ------------------------------------------------------------------ painting

        void OnLedClicked(object sender, LedClickEventArgs e)
        {
            if (_cur < 0 || _preview.Checked) return;
            EditFrame f = _frames[_cur];
            if (e.Button == MouseButtons.Left) f.Map[e.Id] = _paint.Color;
            else if (e.Button == MouseButtons.Right) f.Map.Remove(e.Id);
            else return;
            MarkParamsDirty();
            RefreshList();
            ShowCurrent();
        }

        void ApplyToSelection(bool refreshList)
        {
            if (_cur < 0 || _view.Selected.Count == 0) return;
            EditFrame f = _frames[_cur];
            foreach (int id in _view.Selected) f.Map[id] = _paint.Color;
            MarkParamsDirty();
            if (refreshList) RefreshList();
            ShowCurrent();
        }

        Color _paintPicked;                  // the paint color as the last pick left it: where the next pick begins
        Dictionary<int, Color?> _pickBefore; // ...the selected LEDs as the pick in progress found them in its frame (null: unpainted), or null
        EditFrame _pickFrame;                // ...the frame the pick in progress paints

        /// <summary>The paint color moved (a drag in its picker, or the picker's result): the selected LEDs of the frame take it at once.</summary>
        void OnPaintColorChanged()
        {
            if (_view.Selected.Count == 0 || _cur < 0 || _preview.Checked) return;
            if (_pickBefore == null)
            {
                // the first change of this pick: the LEDs as they were
                _pickFrame = _frames[_cur];
                _pickBefore = new Dictionary<int, Color?>();
                foreach (int id in _view.Selected)
                {
                    Color had;
                    _pickBefore[id] = _pickFrame.Map.TryGetValue(id, out had) ? (Color?)had : null;
                }
            }
            ApplyToSelection(false);
        }

        /// <summary>
        /// (as the zone pages have it - DevicePage.OnPaintColorCommitted) The
        /// picker closed: a new color stays on the LEDs the pick painted; a pick that ends on the color it began with -
        /// Cancel, which puts the swatch back, or the same color chosen again - puts them back as they were before it painted
        /// them live. The picker's cancel moved the color back to its start, and the selected LEDs took that: the paint
        /// color's old value, not their own colors - three LEDs, one blue and two unpainted, stayed red after a drag to green
        /// and Esc. The frame's "N keys" line follows what the pick left.
        /// </summary>
        void OnPaintColorCommitted()
        {
            Dictionary<int, Color?> before = _pickBefore;
            EditFrame frame = _pickFrame;
            _pickBefore = null; _pickFrame = null;
            bool same = _paint.Color.ToArgb() == _paintPicked.ToArgb();
            _paintPicked = _paint.Color;
            if (before == null) return;   // the pick painted nothing
            if (same)
            {
                foreach (KeyValuePair<int, Color?> b in before)
                {
                    if (b.Value.HasValue) frame.Map[b.Key] = b.Value.Value;
                    else frame.Map.Remove(b.Key);
                }
                MarkParamsDirty();
                ShowCurrent();
            }
            RefreshList();
        }

        void EraseSelection()
        {
            if (_cur < 0 || _view.Selected.Count == 0) return;
            EditFrame f = _frames[_cur];
            foreach (int id in _view.Selected) f.Map.Remove(id);
            MarkParamsDirty();
            RefreshList();
            ShowCurrent();
        }

        void FillAll()
        {
            if (_cur < 0) return;
            EditFrame f = _frames[_cur];
            foreach (LedPoint p in _view.Leds) f.Map[p.Id] = _paint.Color;
            MarkParamsDirty();
            RefreshList();
            ShowCurrent();
        }

        void ClearFrame()
        {
            if (_cur < 0) return;
            _frames[_cur].Map.Clear();
            MarkParamsDirty();
            RefreshList();
            ShowCurrent();
        }

        /// <summary>Import GIF / picture: the sampled frames are inserted after the current frame (an only, empty frame is replaced).</summary>
        void ImportImage()
        {
            string path = Dialogs.OpenFile(this, L.T("Import GIF / picture"), L.T("Pictures"), true, "*.gif", "*.png", "*.jpg", "*.jpeg", "*.bmp");
            if (path == null) return;
            List<ImageSampler.SampledFrame> sampled = null;
            int total = 0;
            string failed = null;
            // a long GIF takes a moment on the UI thread: the wait cursor says so
            Application.Waiting = true;
            try { sampled = ImageSampler.FramesFromFile(path, _view.Leds, _zone, MaxImportFrames, out total); }
            catch (ImageSampler.UnreadablePictureException) { failed = ImageSampler.UnreadableText; }   // not "not enough memory"
            catch (Exception ex) { failed = L.T("The picture could not be read:") + " " + L.Why(ex); }
            finally { Application.Waiting = false; }
            if (failed != null) { Dialogs.Message(this, L.T("Import GIF / picture"), failed); return; }
            if (sampled.Count == 0) return;
            SetPreview(false);
            bool replaceOnly = _frames.Count == 1 && _frames[0].Map.Count == 0;
            int at = replaceOnly ? 0 : (_cur >= 0 ? _cur + 1 : _frames.Count);
            if (replaceOnly) _frames.Clear();
            LedPoint[] leds = _view.Leds;
            foreach (ImageSampler.SampledFrame sf in sampled)
            {
                var f = new EditFrame();
                // an image's frame within the editor's range too, the duration box's: a GIF's
                // delay goes up to 655 350 ms, and the box showed 60000 while the list, the loop's length and the device went by
                // the value kept
                f.DurationMs = Math.Max(FramesEffect.MinFrameMs, Math.Min(FramesEffect.MaxFrameMs, sf.DelayMs));
                f.Fade = false;
                f.Bg = Color.Black;
                for (int i = 0; i < leds.Length && i < sf.Colors.Length; i++)
                {
                    Color c = sf.Colors[i];
                    if (c.R + c.G + c.B > 12) f.Map[leds[i].Id] = c;   // near-black pixels stay background
                }
                _frames.Insert(at++, f);
            }
            MarkParamsDirty();
            RefreshList();
            SelectFrame(replaceOnly ? 0 : Math.Min(at - 1, _frames.Count - 1));
            // a GIF longer than the import takes is not cut without a word
            if (total > sampled.Count) Dialogs.Message(this, L.T("Import GIF / picture"), L.F("The GIF has {0} frames: the first {1} were imported.", total, sampled.Count));
        }

        /// <summary>The most frames an import takes from a GIF (ImageSampler.FramesFromFile's maxFrames): the rest is left out, and the editor says so.</summary>
        const int MaxImportFrames = 300;

        /// <summary>Renders the current frame statically into the view.</summary>
        void ShowCurrent()
        {
            if (_cur < 0) { Array.Clear(_rgb, 0, _rgb.Length); _view.SetFrame(_rgb); return; }
            EditFrame f = _frames[_cur];
            LedPoint[] leds = _view.Leds;
            for (int i = 0; i < leds.Length; i++)
            {
                Color c;
                if (!f.Map.TryGetValue(leds[i].Id, out c)) c = f.Bg;
                _rgb[i * 3] = c.R; _rgb[i * 3 + 1] = c.G; _rgb[i * 3 + 2] = c.B;
            }
            _view.SetFrame(_rgb);
        }

        // ------------------------------------------------------------------ preview

        void SetPreview(bool on)
        {
            _preview.SlideTo(on);   // a picture imported, the editor closing: the switch goes off as a click moves it
            if (on)
            {
                _clock.Reset(); _clock.Start();
                _lastTick = 0;
                _paramsDirty = true;
                _timer.Start();
            }
            else
            {
                _timer.Stop();
                _clock.Stop();
                ShowCurrent();
            }
            UpdateButtons();
        }

        void PreviewTick()
        {
            try
            {
                if (_paramsDirty)
                {
                    var d = new Dictionary<string, object>();
                    d["frames"] = ToJson();
                    d["speed"] = _speed;
                    _ctx.Params = new EffectParams(EffectParams.WithDefaults(d, _effect.Params));
                    _ctx.State = new EffectState();
                    _paramsDirty = false;
                }
                double now = _clock.Elapsed.TotalSeconds;
                _ctx.T = now;
                _ctx.Dt = Math.Min(0.25, Math.Max(0, now - _lastTick));
                _lastTick = now;
                _effect.Render(_ctx);
                _view.SetFrame(_rgb);
            }
            catch (Exception ex)
            {
                // the preview ends as its switch says - off, the frame shown again, the painting tools
                // back - and the reason goes into the log. Only its timer stopped: the switch stayed on, the picture stood
                // still and the painting tools stayed shut, without a word
                SetPreview(false);
                Action<string> log = Log;
                if (log != null) log("Frame editor: the preview stopped: " + ex.Message);
            }
        }

        /// <summary>Where the editor writes what went wrong - the app's log, given by the page that opens it -, or null.</summary>
        public Action<string> Log { get; set; }

        // ------------------------------------------------------------------ layout

        /// <summary>
        /// The divider: at the device page's position - the picture below it lands exactly where the page shows
        /// its live view - until the editor is settled on screen (settle = OnShownDialog), after which the split is
        /// the user's. The early layouts run while the dialog page is still docked at the top of the host (it is
        /// brought in front of the banner and docked below it a moment later), so a position taken then would be
        /// 58 px off; it is measured again at the settled moment.
        /// </summary>
        void LayoutSplit(bool settle)
        {
            if (_split == null) return;
            int h = _split.Height;
            if (h < Theme.S(320)) return;
            try
            {
                _split.Panel1MinSize = Theme.S(130);   // the frame list, its toolbar and the two settings rows
                _split.Panel2MinSize = Theme.S(180);   // the strip and a picture worth looking at (the device page's minimum)
                if (_splitInit) return;
                int dist = -1;
                if (_viewSource != null && IsHandleCreated && Parent != null)
                {
                    try { Rectangle target = _viewSource(); if (!target.IsEmpty) dist = _split.PointToClient(target.Location).Y - _split.SplitterWidth; }
                    catch { dist = -1; }
                }
                if (dist < 0) dist = h / 2;
                int max = h - _split.Panel2MinSize - _split.SplitterWidth;
                if (dist > max) dist = max;
                if (dist < _split.Panel1MinSize) dist = _split.Panel1MinSize;
                if (dist != _split.SplitterDistance) _split.SplitterDistance = dist;
                if (settle) _splitInit = true;
            }
            catch (Exception) { }
        }

        /// <summary>The page the editor came from is told where the picture is now (after the user dragged the divider).</summary>
        void ReportView()
        {
            if (_viewMoved == null || !_splitInit || _view == null || !_view.IsHandleCreated) return;
            try { _viewMoved(_view.RectangleToScreen(_view.ClientRectangle)); } catch { }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutSplit(false);
        }

        /// <summary>Above the divider: the frame list with its toolbar on the left, the frame settings and the painting tools on the right.</summary>
        void LayoutTop()
        {
            if (_list == null || _frameTools == null || _import == null) return;
            int pad = Theme.S(12), gap = Theme.S(8);
            int w = _split.Panel1.ClientSize.Width, h = _split.Panel1.ClientSize.Height;
            if (w < 100 || h < 60) return;
            int listW = Theme.S(240);
            _list.SetBounds(pad, pad, listW, Math.Max(Theme.S(60), h - pad - _frameTools.Height - gap - pad));
            _frameTools.Location = new Point(pad, _list.Bottom + gap);

            int x = pad + listW + Theme.S(16), y = pad, right = w - pad;
            _durLabel.Location = new Point(x, y + Theme.S(4));
            _duration.Location = new Point(_durLabel.Right + gap, y);
            // a control that does not fit the rest of its row starts the next one, under the first of the
            // row: the tool row ran past the right edge at the smallest window ("Import GIF / picture" by 2-4 px at 125 %)
            int rowH = _duration.Height;
            Place(_fade, _duration.Right + Theme.S(16), x, right, ref y, ref rowH);
            Place(_bg, _fade.Right + Theme.S(16), x, right, ref y, ref rowH);
            y += rowH + Theme.S(14);
            _paint.Location = new Point(x, y);
            rowH = _paint.Height;
            int tx = _paint.Right + gap;
            foreach (Control c in new Control[] { _apply, _erase, _fillAll, _clearFrame, _import }) { Place(c, tx, x, right, ref y, ref rowH); tx = c.Right + gap; }
        }

        /// <summary>Puts a control of a row of controls at x on the row at y, centred in the row's height - or, when it would pass right, at the row's start on a new row under it (rowH: the height of the row so far).</summary>
        static void Place(Control c, int x, int rowStart, int right, ref int y, ref int rowH)
        {
            if (x + c.Width > right && x > rowStart) { y += rowH + Theme.S(8); rowH = c.Height; x = rowStart; }
            rowH = Math.Max(rowH, c.Height);
            c.Location = new Point(x, y + (rowH - c.Height) / 2);
        }

        /// <summary>
        /// The strip: the Preview switch on the left, the frame count in the middle, Cancel and OK on the right - in the order
        /// and the place of the zone page's Cancel and Save, the strip the editor stands in for while it is open (only the
        /// part above the picture changes). Two orders on purpose: a page's strip (the zone page,
        /// this editor) ends with its highlighted button at the far right; a question card (Dialogs.PlaceRow) puts its
        /// answer first, OK then Cancel, as Windows' own dialogs do.
        /// </summary>
        void LayoutBar()
        {
            if (_preview == null || _ok == null || _cancel == null || _total == null) return;
            int pad = Theme.S(12), gap = Theme.S(8);
            int w = _bar.ClientSize.Width, h = _bar.ClientSize.Height;
            if (w < 100 || h < 20) return;
            _preview.Location = new Point(pad, (h - _preview.Height) / 2);
            _ok.Location = new Point(w - pad - _ok.Width, (h - _ok.Height) / 2);
            _cancel.Location = new Point(_ok.Left - gap - _cancel.Width, (h - _cancel.Height) / 2);
            _total.SetBounds(_preview.Right + pad, 0, Math.Max(50, _cancel.Left - gap - _preview.Right - pad), h);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { try { _timer.Stop(); _timer.Dispose(); } catch { } }
            base.Dispose(disposing);
        }
    }
}
