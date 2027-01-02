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
using System.Text;
using System.Threading;
using RgbManagerForMsiLaptops.Ui;
using RgbManagerForMsiLaptops.Core;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// Lights LEDs of one controller by their ids for the LED mapping tool - in volatile frames only: nothing is
    /// written into the controller's memory by the tool. A controller the loop drives gets the pictures through the
    /// loop (RenderLoop.SetDeviceFrame: its zones go dark and stream meanwhile, and get their designs back when the
    /// picture ends). One without a device package - the loop does not drive it - is opened by its driver
    /// (RgbAppContext.OpenController) and gets its frames from a thread of the lighter, again every 50 ms while they
    /// last, since a program the controller plays by itself may draw over a frame. Off ends the picture with one black
    /// frame for its LEDs. UI thread (the sender thread is the lighter's own).
    /// </summary>
    sealed class LedLighter : IDisposable
    {
        /// <summary>
        /// The devices the tool opened itself, by controller key. The driver contract has no Close - a device lives as
        /// long as the app -, so a controller is opened once and its device serves every later opening of the tool
        /// (a driver that opens a HID handle per device would otherwise leave one behind at each visit).
        /// </summary>
        static readonly Dictionary<string, ILightingDevice> _opened = new Dictionary<string, ILightingDevice>(StringComparer.Ordinal);
        /// <summary>
        /// Frames to the tool's own devices go one at a time: the sender of a closed visit may still be sending its black
        /// frame when the next visit's sender starts, and a device expects one sender (the engine's render thread).
        /// </summary>
        static readonly object _sendLock = new object();

        readonly RgbAppContext _app;
        readonly string _key;
        readonly ILightingDevice _loopDevice, _own;
        readonly object _lock = new object();
        // closed when the sender ends (Run) - or by Dispose when no sender ever started: it was left
        // to the finalizer, a kernel handle per visit of the tool. Set only through Wake, which knows it closed
        readonly AutoResetEvent _wake = new AutoResetEvent(false);
        DeviceFrame _frame;        // under _lock: the own device's picture, null = none
        int[] _lastIds;            // under _lock: the LEDs of the last frame sent to the own device
        bool _stop;                // under _lock
        bool _closed;              // under _lock: _wake is closed
        Thread _thread;
        bool _lit;

        public LedLighter(RgbAppContext app, FoundController controller)
        {
            _app = app;
            _key = controller != null ? controller.Key : "";
            _loopDevice = app.DeviceOfKey(_key);
            if (_loopDevice == null)
            {
                ILightingDevice dev;
                if (_key.Length > 0 && _opened.TryGetValue(_key, out dev)) _own = dev;
                else
                {
                    Sentence err;
                    _own = app.OpenController(controller, out err);
                    Error = err;
                    if (_own != null && _key.Length > 0) _opened[_key] = _own;
                }
            }
            // the tool's pictures are volatile frames: a controller that takes none (MSI's one-color keyboards may
            // keep every color) stays as it is - until then the tool said its LED was lit, and nothing was
            ILightingDevice d = Device;
            _takesFrames = d != null && (RgbAppContext.CapsOf(d) & LightCaps.Stream) != 0;
            if (d != null && !_takesFrames) Error = new Sentence("it takes no pictures from the app. Start from its general layout, or type the LED ids in.");
        }

        readonly bool _takesFrames;

        /// <summary>The controller is there and shows the tool's pictures.</summary>
        public bool CanLight { get { return _takesFrames; } }

        /// <summary>Why nothing can be lit (the controller could not be opened, or takes no pictures), or null - shown through L.T.</summary>
        public Sentence Error { get; private set; }

        /// <summary>The device the pictures go to, or null.</summary>
        ILightingDevice Device { get { return _loopDevice ?? _own; } }

        /// <summary>The most LEDs a frame of the device carries (DeviceTiming.MaxFrameLeds), 0 = not known.</summary>
        public int MaxFrameLeds
        {
            get
            {
                ILightingDevice d = Device;
                DeviceTiming tm = d != null ? RgbAppContext.TimingOf(d) : null;   // (none given, or thrown: not known)
                return tm != null ? Math.Max(0, tm.MaxFrameLeds) : 0;
            }
        }

        /// <summary>The controller answers now.</summary>
        public bool Connected
        {
            get { ILightingDevice d = Device; return d != null && RgbAppContext.StatusOf(d) == DeviceStatus.Connected; }
        }

        /// <summary>Shows a picture: these LEDs in these colors (R G B per LED); the controller's other LEDs as the frame leaves them.</summary>
        public void Show(int[] ids, byte[] rgb)
        {
            if (ids == null) { Off(); return; }
            if (!_takesFrames) return;
            _lit = true;
            if (_loopDevice != null) { _app.Loop.SetDeviceFrame(_key, ids, rgb); return; }
            if (_own == null) return;
            var f = new DeviceFrame((int[])ids.Clone());
            if (rgb != null) Buffer.BlockCopy(rgb, 0, f.Rgb, 0, Math.Min(rgb.Length, f.Rgb.Length));
            lock (_lock)
            {
                if (_stop) return;   // disposed: the sender has ended or is ending
                _frame = f;
            }
            if (_thread == null)
            {
                _thread = new Thread(Run);
                _thread.IsBackground = true;
                _thread.Name = "LedMapping";
                _thread.Start();
            }
            Wake();
        }

        /// <summary>Ends the picture: its LEDs get one black frame (the loop's zones then show their designs again).</summary>
        public void Off()
        {
            if (!_lit) return;
            _lit = false;
            if (_loopDevice != null) { _app.Loop.SetDeviceFrame(_key, null, null); return; }
            lock (_lock) _frame = null;
            Wake();
        }

        /// <summary>Wakes the sender - unless it has ended and closed its event.</summary>
        void Wake()
        {
            lock (_lock) { if (!_closed) _wake.Set(); }
        }

        /// <summary>The sender of a controller the loop does not drive: the picture every 50 ms, one black frame after it.</summary>
        void Run()
        {
            while (true)
            {
                _wake.WaitOne(50);
                DeviceFrame f; int[] last; bool stop;
                lock (_lock) { f = _frame; last = _lastIds; stop = _stop; }
                // the black frame is tried once, whatever the send does: a device that throws must not keep the sender
                // alive (it would try again every 50 ms until the app closes)
                if (f != null) { Send(f); lock (_lock) _lastIds = f.LedIds; }
                else if (last != null) { Send(new DeviceFrame(last)); lock (_lock) _lastIds = null; }
                // the sender ends with its event closed, under the lock Wake sets it under
                if (stop && f == null) { lock (_lock) { if (_lastIds == null) { _closed = true; _wake.Close(); return; } } }
            }
        }

        /// <summary>One frame to the tool's own device (Run's thread); what the device throws is dropped.</summary>
        void Send(DeviceFrame f)
        {
            try { lock (_sendLock) _own.SendFrame(f); }
            catch (Exception) { }
        }

        public void Dispose()
        {
            Off();
            lock (_lock)
            {
                _stop = true;
                // no sender ever started (the loop drives the controller, or nothing was lit): the event is closed here
                if (_thread == null && !_closed) { _closed = true; _wake.Close(); }
            }
            Wake();
        }
    }

    /// <summary>
    /// The LED mapping tool (docs/guides/device-packages.md section 2; Settings › Developers): a full-page editor that
    /// makes a device package for one controller of this laptop. Its zones are listed on the left - a keyboard (from
    /// the generic full-size template or the controller's own package), a straight strip of N LEDs, a matrix, a point -
    /// and the one chosen is drawn in the middle. The finder lights the driver's candidate LED ids one by one on the
    /// controller (volatile frames only, LedLighter): the user clicks the light that came on, or says it was not seen;
    /// the light the map already gives that id is marked, and Enter keeps it. A keyboard's keys are dragged into place
    /// and resized; a strip gets its ids in a row and is checked by lighting its first and last LED. Every change can
    /// be undone. The package names this laptop's board code and product by itself; it is checked with the package
    /// rules and installed into the data folder's packages (used after a restart, chosen for this controller) or saved
    /// as a .rgbpkg file. What was mapped stays until the app closes, when the page is left. UI thread only.
    /// </summary>
    public sealed class LedMappingTool : DialogPanel
    {
        /// <summary>What the tool keeps of a controller's mapping while the app runs (the page can be left and opened again).</summary>
        /// <remarks>Source is the Start from box's entry by its package's id ("" = nothing): the box is filled anew at each opening, and a package installed meanwhile moves the entries.</remarks>
        /// <remarks>Changed: the mapping has work of its own since it was started from its source (HasWork when the page was left).</remarks>
        sealed class Draft { public LedMap Map; public int Zone; public int Pos = -1; public string From = "", To = ""; public string Id = "", Name = "", BaseDescription = ""; public string Source; public bool Changed; }
        static readonly Dictionary<string, Draft> _drafts = new Dictionary<string, Draft>(StringComparer.Ordinal);

        /// <summary>One undo step: the map and the finder as they were before a change.</summary>
        sealed class Step { public LedMap Map; public int Zone; public int Pos; public int Selected; }

        static readonly int[] White = { 255, 255, 255 };
        static readonly ZoneType[] AddTypes = { ZoneType.Keyboard, ZoneType.Strip, ZoneType.Matrix, ZoneType.Point };

        readonly RgbAppContext _app;
        readonly PackageChoice _choice;
        readonly LedLighter _lighter;
        LedMap _map;
        int _zoneIndex = -1;
        readonly List<Step> _undo = new List<Step>();
        // the mapping kept from an earlier visit has work of its own (Draft.Changed): this visit's undo steps do not show it
        bool _keptChanges;
        List<int> _candidates = new List<int>();
        int _pos = -1;             // the finder's place in _candidates (-1 = not started, Count = done)
        bool _finding;             // the finder lights the candidate at _pos
        readonly List<int> _recent = new List<int>();   // the LEDs lit lately, newest first: the next frames keep them dark
        bool _learning;            // the next key press gives the selected key its code
        bool _syncing;
        readonly Ui.Timer _run;   // "Run along": one LED after another
        int _runIndex = -1;
        MapZone _runZone;          // the zone the run goes along (null: no run)
        string _flash;             // a short message in the finder's line (a key press it could not use...)

        // the left column (it scrolls when the window is short)
        readonly ScrollHost _leftHost;
        readonly Panel _left;
        readonly DarkLabel _controllerName, _machineNote, _zonesHead, _zoneIdLabel, _zoneNameLabel, _toolsHead;
        readonly DarkListView _zoneList;
        readonly DropDown _addType;
        readonly DarkButton _addZone, _startFrom;
        readonly DarkLabel _sourceLabel;
        readonly DropDown _source;
        readonly List<Package> _sources = new List<Package>();   // what the mapping can start from (null = nothing)
        string _baseDescription = "";                            // the description of the package it started from
        readonly IconButton _removeZone;
        readonly DarkTextBox _zoneId, _zoneName;
        // keyboard tools
        readonly DarkButton _addKey, _deleteKey, _learn;
        readonly DarkLabel _keyLabelLabel, _keyCodeLabel, _slotLedLabel, _keyRowLabel;
        readonly DarkTextBox _keyLabel, _keyCode, _slotLed;
        readonly NumberBox _keyRow;
        // strip / matrix tools
        readonly DarkLabel _countLabel, _colsLabel, _rowsLabel, _fillLabel, _lightZonesLabel;
        readonly NumberBox _count, _cols, _rows, _lightZones;
        readonly DarkTextBox _fillFrom;
        readonly DropDown _fillStep;
        readonly DarkButton _fill, _lightFirst, _lightLast, _lightAll, _runAlong, _reverse, _removeLight;
        // the finder
        readonly DarkLabel _status, _progress, _rangeLabel, _rangeTo, _hint;
        readonly DarkButton _startBtn, _notSeen, _itsMarked;
        readonly IconButton _undoBtn;
        readonly DarkTextBox _from, _to;
        readonly MappingCanvas _canvas;
        // the package
        readonly Panel _bar;
        readonly DarkLabel _pkgIdLabel, _pkgNameLabel;
        readonly DarkTextBox _pkgId, _pkgName;
        readonly DarkButton _check, _saveFile, _install;

        public LedMappingTool(RgbAppContext app, PackageChoice choice)
        {
            _app = app;
            _choice = choice;
            Title = L.T("LED mapping tool");
            Resizable = true;
            Size = Theme.SZ(1100, 700);
            OkButton = null;   // Enter belongs to the finder ("the marked one")
            _lighter = new LedLighter(app, choice != null ? choice.Controller : null);
            _run = new Ui.Timer();
            _run.Interval = 140;
            _run.Tick += delegate { RunStep(); };

            // ---- the left column: the controller, the zones, the zone's tools ----
            _leftHost = new ScrollHost();
            Controls.Add(_leftHost);
            _left = _leftHost.Content;
            _controllerName = Label(""); _controllerName.Bold = true; _controllerName.AutoSize = false; _controllerName.Wrap = true;
            _machineNote = Label(""); _machineNote.Dim = true; _machineNote.AutoSize = false; _machineNote.Wrap = true;
            _zonesHead = Label(L.T("Zones")); _zonesHead.Dim = true;
            _zoneList = new DarkListView(); _zoneList.ShowGroups = false;
            _zoneList.SelectedChanged += delegate { if (!_syncing) SelectZone(_zoneList.SelectedIndex); };
            Explain.Set(_zoneList, L.T("Zones"), L.T("The parts of the laptop this controller lights. Click one to show it in the middle."));
            _addType = new DropDown();
            _addType.Items = new[] { L.T("Keyboard"), L.T("Strip"), L.T("Matrix"), L.T("Point") };
            _addType.SetSelectedIndexSilent(0);
            Explain.Set(_addType, L.T("Kind of zone"), L.T("Keyboard, strip (a row of LEDs), matrix (a grid) or point (one LED)."));
            _addZone = Btn(L.T("Add zone"), delegate { AddZone(); });
            Explain.Set(_addZone, L.T("Add zone"), L.T("Adds a zone of the kind chosen beside it."));
            _removeZone = new IconButton(ButtonGlyph.Trash, L.T("Remove zone")); _removeZone.Click += delegate { RemoveZone(); };
            Explain.Set(_removeZone, L.T("Remove zone"), L.T("Removes the zone shown, with its lights."));
            _zoneIdLabel = Label(L.T("Zone id")); _zoneNameLabel = Label(L.T("Name"));
            _zoneId = Box(""); _zoneName = Box("");
            Explain.Set(_zoneId, L.T("Zone id"), L.T("How the profiles know the zone: keyboard, bar and logo are the usual ones."));
            Explain.Set(_zoneName, L.T("Name"), L.T("The zone's name in the package (English)."));
            Commit(_zoneId, delegate { SetZoneText(true); });
            Commit(_zoneName, delegate { SetZoneText(false); });
            _toolsHead = Label(""); _toolsHead.Dim = true;

            _addKey = Btn(L.T("Add key"), delegate { AddKey(); });
            Explain.Set(_addKey, L.T("Add key"), L.T("Adds a key at the right. Drag it into place."));
            _deleteKey = Btn(L.T("Delete key"), delegate { DeleteKey(); });
            Explain.Set(_deleteKey, L.T("Delete key"), L.T("Deletes the selected key (Del)."));
            _keyLabelLabel = Label(L.T("Legend")); _keyCodeLabel = Label(L.T("Key code")); _slotLedLabel = Label(L.T("LED id")); _keyRowLabel = Label(L.T("Row"));
            _keyLabel = Box(""); _keyCode = Box(""); _slotLed = Box("");
            _keyCode.Font = Theme.Mono(12); _slotLed.Font = Theme.Mono(12);
            Commit(_keyLabel, delegate { SetSlotText(0); });
            Commit(_keyCode, delegate { SetSlotText(1); });
            Commit(_slotLed, delegate { SetSlotText(2); });
            Explain.Set(_keyLabel, L.T("Legend"), L.T("What stands on the key, for the keys that type nothing (Esc, F1, Shift)."));
            Explain.Set(_keyCode, L.T("Key code"), L.T("The key's HID usage code (0x04 = A). \"Press the key\" reads it."));
            Explain.Set(_slotLed, L.T("LED id"), L.T("The controller's id of this LED, in hex or decimal."));
            _learn = Btn(L.T("Press the key"), delegate { _learning = !_learning; _flash = null; Sync(); });
            Explain.Set(_learn, L.T("Press the key"), L.T("The next key you press gives the selected key its code."));
            // the package rules' rows: 0 .. MaxKeyboardHeight - 1 (the box took 16-20, refused only at Check)
            _keyRow = new NumberBox(); _keyRow.Minimum = 0; _keyRow.Maximum = PackageValidator.MaxKeyboardHeight - 1; _keyRow.Decimals = 0; _keyRow.Size = Theme.SZ(72, 28);
            _keyRow.ValueCommitted += delegate { SetKeyRow(); };
            Explain.Set(_keyRow, L.T("Row"), L.T("The key's row for the effects that go row by row (0 = the top row)."));

            // how the keyboard lights: 0 = every key its own LED, else the zones whose keys share one
            _lightZonesLabel = Label(L.T("Light zones"));
            _lightZones = Number(0, PackageValidator.MaxLightZones); _lightZones.ValueCommitted += delegate { SetLightZones(); };
            Explain.Set(_lightZones, L.T("Light zones"), L.T("In how many zones the keyboard lights; 0 = every key has a LED of its own."));
            _countLabel = Label(L.T("Lights")); _colsLabel = Label(L.T("Columns")); _rowsLabel = Label(L.T("Rows")); _fillLabel = Label(L.T("Ids from"));
            _count = Number(0, LedMap.MaxLights); _count.ValueCommitted += delegate { SetStripSize(); };
            // the package rules' grid limits (the rows box stopped at 64, so a package's matrix
            // of more rows showed 64, and editing its columns then cut the grid to 64 rows)
            _cols = Number(1, PackageValidator.MaxGridSide); _cols.ValueCommitted += delegate { SetStripSize(); };
            _rows = Number(1, PackageValidator.MaxGridSide); _rows.ValueCommitted += delegate { SetStripSize(); };
            Explain.Set(_cols, L.T("Columns"), L.F("Cells in a row (1..{0}).", PackageValidator.MaxGridSide));
            Explain.Set(_rows, L.T("Rows"), L.F("Rows of the matrix (1..{0}).", PackageValidator.MaxGridSide));
            Explain.Set(_count, L.T("Lights"), L.T("How many LEDs the strip has, from its left end."));
            _fillFrom = Box("0x00"); _fillFrom.Font = Theme.Mono(12);
            _fillStep = new DropDown(); _fillStep.Items = new[] { "+1", "-1" }; _fillStep.SetSelectedIndexSilent(0);
            Explain.Set(_fillFrom, L.T("Ids from"), L.T("The first LED id Fill gives: the one of the first light, in hex (0x29) or decimal."));
            Explain.Set(_fillStep, L.T("+1 / -1"), L.T("Whether each light gets one id more than the one before, or one less."));
            _fill = Btn(L.T("Fill"), delegate { FillIds(); });
            Explain.Set(_fill, L.T("Fill"), L.T("Numbers the lights from the left end; a matrix row by row."));
            _lightFirst = Btn(L.T("Light the first"), delegate { LightEnd(true); });
            _lightLast = Btn(L.T("Light the last"), delegate { LightEnd(false); });
            _lightAll = Btn(L.T("Light all"), delegate { LightAll(); });
            _runAlong = Btn(L.T("Run along"), delegate { RunAlong(); });
            // the order of a matrix too: row by row from the top left (the buttons show for both)
            Explain.Set(_lightFirst, L.T("Light the first"), L.T("Lights the first light: a strip's left end, a matrix's top left."));
            Explain.Set(_lightLast, L.T("Light the last"), L.T("Lights the last light: a strip's right end, a matrix's bottom right."));
            Explain.Set(_lightAll, L.T("Light all"), L.T("Lights every LED of the zone: one that stays dark has a wrong id."));
            Explain.Set(_runAlong, L.T("Run along"), L.T("Runs a light through the zone in its order."));
            _reverse = Btn(L.T("Reverse order"), delegate { ReverseStrip(); });
            Explain.Set(_reverse, L.T("Reverse order"), L.T("Turns the strip's order around."));
            _removeLight = Btn(L.T("Remove light"), delegate { RemoveStripLight(); });
            Explain.Set(_removeLight, L.T("Remove light"), L.T("Takes the selected light out (Del)."));
            _sourceLabel = Label(L.T("Start from")); _sourceLabel.Dim = true;
            _source = new DropDown();
            Explain.Set(_source, L.T("Start from"), L.T("What to start from: the one this controller uses, a drawing nobody has mapped yet, or nothing."));
            _startFrom = Btn(L.T("Start"), delegate { StartFromSource(); });
            Explain.Set(_startFrom, L.T("Start"), L.T("Forgets this mapping and starts from what is chosen beside it."));

            // ---- the finder and the picture ----
            _status = Label(""); _status.Bold = true; _status.FontPx = 15; _status.AutoSize = false;
            _progress = Label(""); _progress.Dim = true; _progress.AutoSize = false; _progress.Wrap = true;   // a second line rather than a cut (LayoutAll)
            _startBtn = Btn(L.T("Start finding"), delegate { if (_finding) PauseFinder(); else StartFinder(); });
            _startBtn.Primary = true;
            // what reaches the memory: the loop's zones stream for the picture, and a zone that
            // played from the memory gets the dark table a stream needs (RenderLoop) - "nothing is written" was not so
            Explain.Set(_startBtn, L.T("Start finding"), L.T("Lights the LEDs one by one: click the light that comes on, or press \"Not seen\"."));
            _notSeen = Btn(L.T("Not seen"), delegate { NotSeen(); });
            Explain.Set(_notSeen, L.T("Not seen"), L.T("Nothing lit (Space): the finder goes on."));
            _itsMarked = Btn(L.T("The marked one"), delegate { PrimaryAction(); });
            Explain.Set(_itsMarked, L.T("The marked one"), L.T("Enter takes the light the map expects and goes on."));
            _undoBtn = new IconButton(ButtonGlyph.Undo, L.T("Undo")); _undoBtn.Click += delegate { Undo(); };
            Explain.Set(_undoBtn, L.T("Undo"), L.T("Takes back the last change (Ctrl+Z)."));
            // the two boxes are a range: a dash between them in every language - the word "to" alone
            // took the pack's "ile" ("and / with": "Kimlikler 0x00 ile 0xFF"), and a word needs the rest of its sentence
            _rangeLabel = Label(L.T("Ids")); _rangeLabel.Dim = true; _rangeTo = Label("–"); _rangeTo.Dim = true;
            _from = Box(""); _to = Box(""); _from.Font = Theme.Mono(12); _to.Font = Theme.Mono(12);
            // the fallback the tool itself uses (FinderRange), not one driver's range as an
            // example for every controller - with its limit by name: "too many to try" said no
            // number
            Explain.Set(_from, L.T("Ids"), L.F("The LED ids the finder tries; {0} at the most.", LedFinder.MaxRangeIds));
            Explain.Set(_to, L.T("Last id"), L.T("The last LED id the finder tries: it goes from the first id of the range to this one."));
            Commit(_from, delegate { RangeChanged(); });
            Commit(_to, delegate { RangeChanged(); });
            _canvas = new MappingCanvas();
            _canvas.EmptyText = L.T("Add a zone: choose its kind on the left and press \"Add zone\".");
            _canvas.SlotClicked += OnSlotClicked;
            _canvas.Changing += delegate { PushUndo(); };
            _canvas.Changed += delegate { Sync(); };
            _canvas.Reordered += delegate(object s, MapReorderEventArgs e) { MoveStripLight(e.From, e.To); };
            Explain.Set(_canvas, L.T("The zone"), L.T("Click a light to select it, drag it to move it, drag its corner to resize it."));
            _hint = Label(""); _hint.Dim = true; _hint.AutoSize = false; _hint.Wrap = true;
            Controls.Add(_canvas);

            // ---- the package: the strip at the bottom ----
            _bar = new Panel(); _bar.BackColor = Theme.Panel;
            Controls.Add(_bar);
            _pkgIdLabel = new DarkLabel(); _pkgIdLabel.Text = L.T("Package id"); _pkgIdLabel.Dim = true; _bar.Controls.Add(_pkgIdLabel);
            _pkgNameLabel = new DarkLabel(); _pkgNameLabel.Text = L.T("Name"); _pkgNameLabel.Dim = true; _bar.Controls.Add(_pkgNameLabel);
            _pkgId = new DarkTextBox(); _bar.Controls.Add(_pkgId);
            _pkgName = new DarkTextBox(); _bar.Controls.Add(_pkgName);
            // with its length, as the zone id's explanation
            // both ways the box is filled: it said "made from the zones and the board code", while the
            // usual start - the controller's package or a design - keeps that package's own id, and the package mapped then
            // takes the built-in one's place on this laptop as its next version
            Explain.Set(_pkgId, L.T("Package id"), L.F("Its short name: small letters, digits and dashes, at most {0} characters.", PackageValidator.MaxIdLength));
            Explain.Set(_pkgName, L.T("Name"), L.T("The package's name, as the app shows it."));
            _check = new DarkButton(L.T("Check")); _check.AutoSizeToText = true; _check.Click += delegate { CheckPackage(); }; _bar.Controls.Add(_check);
            Explain.Set(_check, L.T("Check"), L.T("Checks the package with the rules every package keeps and says what is still missing."));
            _saveFile = new DarkButton(L.T("Save as file")); _saveFile.AutoSizeToText = true; _saveFile.Click += delegate { SaveFile(); }; _bar.Controls.Add(_saveFile);
            Explain.Set(_saveFile, L.T("Save as file"), L.T("Saves it as a .rgbpkg file."));
            _install = new DarkButton(L.T("Install on this laptop")); _install.AutoSizeToText = true; _install.Primary = true; _install.Click += delegate { Install(); }; _bar.Controls.Add(_install);
            Explain.Set(_install, L.T("Install on this laptop"), L.T("Installs it on this laptop; it is used from the next start."));
            _bar.Resize += delegate { LayoutBar(); };

            // the controls the helpers made go to their places: the finder's beside the picture, the rest into the left column
            var finder = new Control[] { _status, _progress, _rangeLabel, _rangeTo, _hint, _startBtn, _notSeen, _itsMarked, _from, _to };
            foreach (Control c in _leftControls)
            {
                if (Array.IndexOf(finder, c) >= 0) Controls.Add(c);
                else _left.Controls.Add(c);
            }
            _left.Controls.Add(_zoneList); _left.Controls.Add(_addType); _left.Controls.Add(_removeZone); _left.Controls.Add(_fillStep); _left.Controls.Add(_keyRow); _left.Controls.Add(_source);
            FillSources();
            Controls.Add(_undoBtn);

            LoadDraftOrSource();
            FillControllerText();
            SyncZoneList();
            SelectZone(_zoneIndex >= 0 ? _zoneIndex : (_map.Zones.Count > 0 ? 0 : -1));
            Sync();
        }

        // ------------------------------------------------------------------ small builders

        DarkLabel Label(string text)
        {
            var l = new DarkLabel(); l.Text = text;
            _leftControls.Add(l);
            return l;
        }

        readonly List<Control> _leftControls = new List<Control>();

        DarkButton Btn(string text, EventHandler click)
        {
            var b = new DarkButton(text); b.Small = true; b.AutoSizeToText = true; b.Click += click;
            _leftControls.Add(b);
            return b;
        }

        DarkTextBox Box(string text)
        {
            var t = new DarkTextBox(); t.Text = text;
            _leftControls.Add(t);
            return t;
        }

        NumberBox Number(int min, int max)
        {
            var n = new NumberBox(); n.Minimum = min; n.Maximum = max; n.Decimals = 0; n.Size = Theme.SZ(80, 28);
            _leftControls.Add(n);
            return n;
        }

        /// <summary>A text box's edit counts when it is done: Enter, or leaving the box. The box then shows the value as the map has it.</summary>
        void Commit(DarkTextBox box, Action done)
        {
            Action run = delegate
            {
                _forceBoxes = true;
                try { done(); }
                finally { _forceBoxes = false; }
            };
            box.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.Handled = true; e.SuppressKeyPress = true; run(); } };
            box.Leave += delegate { run(); };
        }

        bool _forceBoxes;   // a box's own edit is done: it shows the map's value although it has the focus

        /// <summary>A field follows the map - unless the user is typing in it (the Run along timer refreshes the page meanwhile).</summary>
        void SetBox(DarkTextBox b, string v)
        {
            if ((_forceBoxes || !b.Focused) && b.Text != v) b.Text = v;
        }

        void SetNumber(NumberBox n, double v)
        {
            if (_forceBoxes || !n.ContainsFocus) n.SetValueSilent(v);
        }

        // ------------------------------------------------------------------ the map it starts from

        void LoadDraftOrSource()
        {
            Draft d;
            string key = _choice != null && _choice.Controller != null ? _choice.Controller.Key : "";
            if (_drafts.TryGetValue(key, out d) && d.Map != null)
            {
                _map = d.Map;
                _zoneIndex = d.Zone;
                _pos = d.Pos;
                _keptChanges = d.Changed;
                _from.Text = d.From; _to.Text = d.To;
                _pkgId.Text = d.Id; _pkgName.Text = d.Name;
                _baseDescription = d.BaseDescription ?? "";
                int si = SourceIndex(d.Source);
                if (si >= 0) _source.SetSelectedIndexSilent(si);
            }
            else LoadSource(_choice != null ? _choice.Package : null);
            if (_from.Text.Trim().Length == 0 || _to.Text.Trim().Length == 0) DefaultRange();
            ReadRange();
            if (_pkgId.Text.Trim().Length == 0) _pkgId.Text = _map.SuggestId(_app.Machine);
            if (_pkgName.Text.Trim().Length == 0) _pkgName.Text = _map.SuggestName(_app.Machine);
        }

        /// <summary>
        /// What the mapping can start from: the controller's own device package, every design only (Package.IsDesign: a
        /// keyboard whose LEDs nobody has mapped yet), nothing. The one the map starts from is chosen
        /// (LoadDraftOrSource): the controller's package, else nothing.
        /// </summary>
        void FillSources()
        {
            _sources.Clear();
            var names = new List<string>();
            if (_choice != null && _choice.Package != null) { _sources.Add(_choice.Package); names.Add(L.F("This controller's package: {0}", HardwareText.PackageName(_choice.Package))); }
            // a zone keyboard's design says so in its entry: one LED lights many keys, so it is mapped
            // zone by zone (FillControllerText says how)
            foreach (Package p in _app.Packages.OfType(PackageTypes.Device))
                if (p.IsDesign)
                {
                    int lightZones = LedMap.LightZonesOf(p);
                    _sources.Add(p);
                    names.Add(lightZones > 0 ? L.F("{0} (design, {1} light zones)", HardwareText.PackageName(p), lightZones) : L.F("{0} (design)", HardwareText.PackageName(p)));
                }
            _sources.Add(null); names.Add(L.T("Nothing - add the zones yourself"));
            _source.Items = names.ToArray();
            // the entry the map starts from: for a controller without a package the first design stood here over
            // an empty map, and the tool said it had started from that design (FillControllerText reads this box)
            _source.SetSelectedIndexSilent(_choice != null && _choice.Package != null ? 0 : _sources.Count - 1);
        }

        /// <summary>The Start from entry of a package id ("" = nothing), the first one that has it; -1 when there is none now.</summary>
        int SourceIndex(string id)
        {
            if (id == null) return -1;
            for (int i = 0; i < _sources.Count; i++)
                if ((_sources[i] != null ? _sources[i].Id : "") == id) return i;
            return -1;
        }

        /// <summary>
        /// The map of a package - its zones, LED ids and places; a design's keys without LEDs - or an empty one. A package or a
        /// design keeps its id and name: what is mapped becomes its next version (a design's next minor version, 1.0.0 ->
        /// the first with LEDs; another package's next patch version), for the controller's driver.
        /// </summary>
        void LoadSource(Package p)
        {
            _map = p != null ? LedMap.FromPackage(p) : new LedMap();
            _map.DriverId = _choice != null && _choice.Controller != null ? _choice.Controller.DriverId : "";
            _map.Status = "";   // the tool makes packages to use: a design is finished by its mapping
            _zoneIndex = _map.Zones.Count > 0 ? 0 : -1;
            _pos = -1;
            _baseDescription = p != null ? p.Description : "";
            if (p != null)
            {
                _map.Version = NextVersion(p.Version, p.IsDesign);
                _pkgId.Text = p.Id; _pkgName.Text = p.Name;
            }
            else { _pkgId.Text = ""; _pkgName.Text = ""; }
        }

        /// <summary>The version after v: the next minor one for a design being finished, else the next patch one.</summary>
        static string NextVersion(string v, bool design)
        {
            var n = new int[3];
            string[] parts = (v ?? "").Split('.');
            for (int i = 0; i < 3 && i < parts.Length; i++) int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out n[i]);
            if (design) { n[1]++; n[2] = 0; } else n[2]++;
            return n[0] + "." + n[1] + "." + n[2];
        }

        /// <summary>The range boxes start with the finder's range for the controller's driver (FinderRange).</summary>
        void DefaultRange()
        {
            int min, max;
            FinderRange(_choice != null && _choice.Controller != null ? _choice.Controller.Driver : null, out min, out max);
            _from.Text = LedMap.Hex(min); _to.Text = LedMap.Hex(max);
        }

        /// <summary>
        /// The ids the finder tries first for a driver: its package's "candidateLeds" (PackageValidator.LedRange), or
        /// 0x00-0xFF where the package names none - LedRange then gives every id a package may use, 0..MaxLedId - or
        /// more than the finder tries (LedFinder.MaxRangeIds). A range that ENDS at 0xFFFF was
        /// taken for "none" as well: a driver of "0xFF00-0xFFFF" got the finder trying 0x00-0xFF - ids it cannot
        /// address - instead of its own range. That test stood for "no field"; a missing field is known by its size
        /// already (0..MaxLedId is more than the finder tries), so the size alone decides.
        /// </summary>
        static void FinderRange(Package driver, out int min, out int max)
        {
            string text;
            PackageValidator.LedRange(driver, out min, out max, out text);
            if (max - min + 1 > LedFinder.MaxRangeIds) { min = 0; max = 0xFF; }
        }

        bool ReadRange()
        {
            int a, b;
            List<int> list = null;
            if (PackageJson.TryInt(_from.Text.Trim(), out a) && PackageJson.TryInt(_to.Text.Trim(), out b)) list = LedFinder.Range(a, b);
            if (list == null) { _flash = L.F("The ids are a range like 0x00 to 0xFF (at most {0} ids).", LedFinder.MaxRangeIds); return false; }
            _candidates = list;
            return true;
        }

        void RangeChanged()
        {
            string was = string.Join(",", _candidates.ConvertAll(i => i.ToString(CultureInfo.InvariantCulture)).ToArray());
            if (!ReadRange()) { Sync(); return; }
            string now = string.Join(",", _candidates.ConvertAll(i => i.ToString(CultureInfo.InvariantCulture)).ToArray());
            if (was == now) return;
            // the finder starts again at the range's beginning
            bool on = _finding;
            _pos = -1;
            if (on) StartFinder(); else Sync();
        }

        void FillControllerText()
        {
            FoundController c = _choice != null ? _choice.Controller : null;
            string driver = HardwareText.DriverName(_choice);
            _controllerName.Text = driver;
            MachineIdentity m = _app.Machine;
            var sb = new StringBuilder();
            sb.Append(c != null ? c.Key : "");
            // what the mapping started from (the Start from box): a package, a design only, or nothing
            int si = _source.SelectedIndex;
            Package from = si >= 0 && si < _sources.Count ? _sources[si] : null;
            if (from != null)
            {
                sb.Append("\r\n").Append(L.F("Started from {0}.", HardwareText.PackageName(from) + (from.IsDesign ? " " + L.T("(a design only)") : "")));
                // a zone keyboard says how it is mapped - zone by zone, every key of a zone
                // getting its LED (until then the guide's way: a list of the zones' keys sent in an issue)
                int lightZones = LedMap.LightZonesOf(from);
                if (lightZones > 0 && _lighter.CanLight) sb.Append("\r\n").Append(ZoneKeyboardText(lightZones));
            }
            else if (_choice != null && _choice.Package == null) sb.Append("\r\n").Append(L.T("No device package yet: add its zones."));
            else sb.Append("\r\n").Append(L.T("Started from nothing: add the zones."));
            if (m != null && (m.Board.Length > 0 || m.Product.Length > 0))
                sb.Append("\r\n").Append(L.F("The package names this laptop: board {0}, product {1}.", m.Board.Length > 0 ? m.Board : "-", m.Product.Length > 0 ? m.Product : "-"));
            else sb.Append("\r\n").Append(L.T("The system names no board or product here: the package will name no laptop (choose it by hand in Settings › Hardware)."));
            if (_lighter.Error != null) sb.Append("\r\n").Append(L.T("The controller cannot be lit:")).Append(' ').Append(L.T(_lighter.Error));
            _machineNote.Text = sb.ToString();
        }

        // ------------------------------------------------------------------ zones

        MapZone Zone { get { return _zoneIndex >= 0 && _zoneIndex < _map.Zones.Count ? _map.Zones[_zoneIndex] : null; } }

        static string TypeText(ZoneType t)
        {
            switch (t)
            {
                case ZoneType.Keyboard: return L.T("Keyboard");
                case ZoneType.Strip: return L.T("Strip");
                case ZoneType.Matrix: return L.T("Matrix");
                default: return L.T("Point");
            }
        }

        static string DefaultName(ZoneType t)
        {
            switch (t)
            {
                case ZoneType.Keyboard: return "Per-key keyboard";
                case ZoneType.Strip: return "Light bar";
                case ZoneType.Matrix: return "Light matrix";
                default: return "Logo";
            }
        }

        void SyncZoneList()
        {
            _syncing = true;
            try
            {
                var items = new List<ListItem>();
                foreach (MapZone z in _map.Zones)
                {
                    // a zone keyboard counts the zones found: its keys share their zone's LED
                    string sub = TypeText(z.Type) + " · " + (z.LightZones > 0 ? ZonesFound(z) : L.Count(z.LedCount, "1 LED", "{0} LEDs"));
                    items.Add(new ListItem(z.Id + (z.Name.Length > 0 ? " - " + z.Name : ""), sub, z, null));
                }
                _zoneList.SetItems(items);
                _zoneList.SetSelectedIndexSilent(_zoneIndex);
            }
            finally { _syncing = false; }
        }

        void SelectZone(int index)
        {
            if (index < -1 || index >= _map.Zones.Count) index = _map.Zones.Count > 0 ? 0 : -1;
            _zoneIndex = index;
            _canvas.Zone = Zone;
            _canvas.Selected = null;
            _syncing = true;
            try { _zoneList.SetSelectedIndexSilent(index); }
            finally { _syncing = false; }
            if (!_finding) LightSelection();
            Sync();
        }

        void AddZone()
        {
            int ti = _addType.SelectedIndex;
            if (ti < 0 || ti >= AddTypes.Length) return;
            ZoneType t = AddTypes[ti];
            PushUndo();
            string id = _map.FreeZoneId(t);
            MapZone z = null;
            if (t == ZoneType.Keyboard)
            {
                // a generic keyboard (keys, legends, key codes, rows) without its LED ids - the controller's driver's when
                // it has one (a package "generic": true), else any
                string driver = _choice != null && _choice.Controller != null ? _choice.Controller.DriverId : _map.DriverId;
                Package tpl = DevicePackages.GenericKeyboard(_app.Packages, driver);
                if (tpl != null) z = LedMap.KeyboardFrom(tpl, DevicePackages.KeyboardZoneId(tpl), false);
                if (z == null) z = LedMap.NewZone(ZoneType.Keyboard, id, "", 0, 0, 0);
                z.Id = id;
                z.Name = DefaultName(t);
            }
            else z = LedMap.NewZone(t, id, DefaultName(t), 0, 10, 4);
            _map.Zones.Add(z);
            AfterZonesChanged();
            SelectZone(_map.Zones.Count - 1);
        }

        void RemoveZone()
        {
            MapZone z = Zone;
            if (z == null) return;
            // the zone's id in quotes, as every text of the tool writes it (the Turkish question began
            // with the bare small-letter id); a zone of one LED (a logo) asked "with its 1 LED ids?"
            string quoted = "'" + z.Id + "'";
            string question = z.LedCount == 1 ? L.F("Remove the zone {0} with its LED id?", quoted) : L.F("Remove the zone {0} with its {1} LED ids?", quoted, z.LedCount);
            if (z.LedCount > 0 && !Dialogs.Confirm(FindForm(), L.T("Remove zone"), question, L.T("Remove"), L.T("Cancel"), true)) return;
            PushUndo();
            _map.Zones.RemoveAt(_zoneIndex);
            AfterZonesChanged();
            SelectZone(Math.Min(_zoneIndex, _map.Zones.Count - 1));
        }

        /// <summary>The zone id or name box is done: the zone takes it (an id that breaks the rules stays as it was).</summary>
        void SetZoneText(bool id)
        {
            MapZone z = Zone;
            if (z == null || _syncing) return;
            string v = (id ? _zoneId.Text : _zoneName.Text).Trim();
            if (id)
            {
                if (v == z.Id) return;
                // the package rules' own test, and the limit said: an id past 40 characters was refused
                // with a sentence that named only the letters
                if (!PackageValidator.IsZoneId(v) || (_map.Zone(v) != null)) { _flash = L.F("A zone id has only small letters, digits and dashes, at most {0} characters, and every zone has its own.", PackageValidator.MaxZoneIdLength); _zoneId.Text = z.Id; Sync(); return; }
                PushUndo();
                // the check LEDs name the zone: they follow it
                for (int i = 0; i < _map.Check.Count; i++) if (_map.Check[i].StartsWith(z.Id + ":", StringComparison.Ordinal)) _map.Check[i] = v + _map.Check[i].Substring(z.Id.Length);
                z.Id = v;
            }
            else
            {
                if (v == z.Name) return;
                PushUndo();
                z.Name = v;
            }
            AfterZonesChanged();
        }

        void AfterZonesChanged()
        {
            SyncZoneList();
            _canvas.Zone = Zone;
            Sync();
        }

        // ------------------------------------------------------------------ undo

        void PushUndo()
        {
            _flash = null;   // a change answers the last message
            var s = new Step();
            s.Map = _map.Clone();
            s.Zone = _zoneIndex;
            s.Pos = _pos;
            MapZone z = Zone;
            s.Selected = z != null && _canvas.Selected != null ? z.Slots.IndexOf(_canvas.Selected) : -1;
            _undo.Add(s);
            if (_undo.Count > 400) _undo.RemoveAt(0);
        }

        void Undo()
        {
            if (_undo.Count == 0) return;
            Step s = _undo[_undo.Count - 1];
            _undo.RemoveAt(_undo.Count - 1);
            _map = s.Map;
            _zoneIndex = s.Zone;
            _pos = s.Pos;
            SyncZoneList();
            _canvas.Zone = Zone;
            MapZone z = Zone;
            _canvas.Selected = z != null && s.Selected >= 0 && s.Selected < z.Slots.Count ? z.Slots[s.Selected] : null;
            _syncing = true;
            try { _zoneList.SetSelectedIndexSilent(_zoneIndex); }
            finally { _syncing = false; }
            if (_finding)
            {
                if (_pos >= 0 && _pos < _candidates.Count) LightCandidate();
                else { _finding = false; LightSelection(); }
            }
            else LightSelection();
            Sync();
        }

        // ------------------------------------------------------------------ the finder

        /// <summary>The LED id lit by the finder now, or -1.</summary>
        int LitLed { get { return _finding && _pos >= 0 && _pos < _candidates.Count ? _candidates[_pos] : -1; } }

        void StartFinder()
        {
            StopRun();
            _learning = false;
            if (!ReadRange()) { Sync(); return; }
            if (_pos < 0 || _pos >= _candidates.Count) _pos = 0;
            _finding = true;
            _flash = null;
            LightCandidate();
            Sync();
        }

        void PauseFinder()
        {
            _finding = false;
            _canvas.MarkedLed = -1;
            LightSelection();
            Sync();
        }

        void LightCandidate()
        {
            int id = LitLed;
            if (id < 0) { LightOff(); return; }
            Light(new[] { id });
            _canvas.MarkedLed = id;
            // the zone that has the id now comes up by itself (a logo while the bar was shown)
            MapZone owner = _map.ZoneWithLed(id);
            if (owner != null && owner != Zone) SelectZone(_map.Zones.IndexOf(owner));
        }

        /// <summary>Lights these LEDs white, the ones lit before and the candidates around them dark (LedFinder.Frame).</summary>
        void Light(IList<int> ids)
        {
            byte[] rgb;
            int[] frame = LedFinder.Frame(ids, _recent, _candidates, _lighter.MaxFrameLeds, White, out rgb);
            _lighter.Show(frame, rgb);
            foreach (int id in ids) { _recent.Remove(id); _recent.Insert(0, id); }
            if (_recent.Count > 32) _recent.RemoveRange(32, _recent.Count - 32);
        }

        void LightOff()
        {
            _lighter.Off();
            _canvas.MarkedLed = -1;
        }

        /// <summary>Not finding: the selected light's LED is lit (a look at what the map says), else nothing.</summary>
        void LightSelection()
        {
            MapSlot s = _canvas.Selected;
            if (s != null && s.HasLed) { Light(new[] { s.Led }); _canvas.MarkedLed = -1; }
            else LightOff();
        }

        void Advance()
        {
            _pos++;
            if (_pos >= _candidates.Count)
            {
                _pos = _candidates.Count;
                _finding = false;
                LightOff();
            }
            else LightCandidate();
            SyncZoneList();
            Sync();
        }

        /// <summary>A zone keyboard (MapZone.LightZones): its keys are found zone by zone, every key that lit with a click.</summary>
        static bool ZoneKeyboard(MapZone z) { return z != null && z.LightZones > 0; }

        /// <summary>How many of the keyboard's light zones have their LED.</summary>
        static string ZonesFound(MapZone z)
        {
            return z.LightZones == 1 ? (z.DistinctLedCount > 0 ? L.T("one light for all keys") : L.T("one light for all keys, not found yet"))
                                     : L.F("{0} of {1} light zones", z.DistinctLedCount, z.LightZones);
        }

        /// <summary>How the finder works on a keyboard of this many light zones.</summary>
        static string ZoneKeyboardText(int zones)
        {
            return zones == 1 ? L.T("A keyboard of one color: one LED colors every key. Press \"Start finding\": when the keyboard lights up, click any key, then press Enter; when nothing lit, \"Not seen\" (Space).")
                 : L.F("A zone keyboard ({0} light zones). Press \"Start finding\"; click every key that lights up, then press Enter; when nothing lit, Space.", zones);
        }

        void OnSlotClicked(object sender, MapSlotEventArgs e)
        {
            if (_finding && e.Button == MouseButtons.Left && e.Slot != null)
            {
                int id = LitLed;
                PushUndo();
                MapZone z = Zone;
                if (ZoneKeyboard(z))
                {
                    // a zone keyboard: every key that lit gets the zone's id, a click each - a second click
                    // takes it back -, and Enter goes on to the next zone (PrimaryAction)
                    if (e.Slot.Led == id) e.Slot.Led = -1;
                    else _map.GiveLed(z, e.Slot, id);
                    _canvas.Selected = e.Slot;
                    SyncZoneList();
                    Sync();
                    return;
                }
                // the light that came on: it gets the lit id
                _map.ClearLed(id);
                e.Slot.Led = id;
                _canvas.Selected = e.Slot;
                Advance();
                return;
            }
            _canvas.Selected = e.Slot;
            _learning = false;
            if (!_finding) LightSelection();
            Sync();
        }

        void NotSeen()
        {
            int id = LitLed;
            if (id < 0) return;
            PushUndo();
            _map.ClearLed(id);
            Advance();
        }

        /// <summary>What the finder's main button (and Enter) does with the lit LED now (PrimaryAction).</summary>
        enum Primary { None, Keep, AddToStrip, GiveToPoint }

        Primary PrimaryNow
        {
            get
            {
                int id = LitLed;
                if (id < 0) return Primary.None;
                if (_map.ZoneWithLed(id) != null) return Primary.Keep;   // the map has it: the marked light keeps it
                MapZone z = Zone;
                if (z == null) return Primary.None;
                if (z.Type == ZoneType.Strip) return Primary.AddToStrip;
                if (z.Type == ZoneType.Point && z.Slots.Count > 0) return Primary.GiveToPoint;
                return Primary.None;
            }
        }

        /// <summary>
        /// The finder's main button and Enter: the light that has the lit id keeps it (the blue frame was right) - on a
        /// zone keyboard the keys clicked for the zone keep it, and the finder goes on to the next zone;
        /// without one, a strip gets the lit LED at its right end - a strip is found this way, one LED after another,
        /// without its length being known - and a point takes it. Then the finder goes on.
        /// </summary>
        void PrimaryAction()
        {
            int id = LitLed;
            if (id < 0) return;
            switch (PrimaryNow)
            {
                case Primary.Keep:
                    PushUndo();
                    Advance();
                    return;
                case Primary.AddToStrip:
                    {
                        MapZone z = Zone;
                        if (z.Slots.Count >= LedMap.MaxLights)
                        {
                            // a zone has at most MaxLights lights: the strip is full, nothing is added
                            _flash = L.F("A zone has at most {0} lights.", LedMap.MaxLights);
                            Sync();
                            return;
                        }
                        PushUndo();
                        _map.ClearLed(id);
                        _canvas.Selected = z.AppendLight(id);
                        _canvas.Zone = z;   // the strip is longer: the picture fits it again
                        Advance();
                        return;
                    }
                case Primary.GiveToPoint:
                    PushUndo();
                    _map.ClearLed(id);
                    Zone.Slots[0].Led = id;
                    Advance();
                    return;
                default:
                    _flash = ZoneKeyboard(Zone) ? L.T("No key has this zone yet: click every key that lit, or press \"Not seen\".")
                                                : L.T("No light has this id yet: click the one that came on, or press \"Not seen\".");
                    Sync();
                    return;
            }
        }

        /// <summary>A strip light dragged along the strip: its id goes to the light the marker showed.</summary>
        void MoveStripLight(int from, int to)
        {
            MapZone z = Zone;
            if (z == null || z.Type != ZoneType.Strip) return;
            PushUndo();
            z.MoveId(from, to);
            _canvas.Selected = to >= 0 && to < z.Slots.Count ? z.Slots[to] : null;
            if (!_finding) LightSelection();
            Sync();
        }

        void ReverseStrip()
        {
            MapZone z = Zone;
            if (z == null || z.Type != ZoneType.Strip || z.Slots.Count < 2) return;
            PushUndo();
            int sel = _canvas.Selected != null ? z.Slots.IndexOf(_canvas.Selected) : -1;
            z.ReverseIds();
            // the selected LED stays selected: it is now at the mirrored place
            _canvas.Selected = sel >= 0 ? z.Slots[z.Slots.Count - 1 - sel] : null;
            if (!_finding) LightSelection();
            Sync();
        }

        void RemoveStripLight()
        {
            MapZone z = Zone;
            MapSlot s = _canvas.Selected;
            if (z == null || z.Type != ZoneType.Strip || s == null) return;
            int i = z.Slots.IndexOf(s);
            if (i < 0) return;
            PushUndo();
            z.RemoveLight(i);
            _canvas.Selected = null;
            _canvas.Zone = z;
            if (!_finding) LightSelection();
            SyncZoneList();
            Sync();
        }

        // ------------------------------------------------------------------ keys and lights

        void AddKey()
        {
            MapZone z = Zone;
            if (z == null || z.Type != ZoneType.Keyboard) return;
            PushUndo();
            double right = 0;
            foreach (MapSlot s in z.Slots) right = Math.Max(right, s.X + s.W);
            // at the top, right of the keyboard (a "top" kept at 0 stood for that)
            var k = new MapSlot();
            k.X = MappingCanvas.SnapOf(right + 0.25); k.Y = 0; k.W = 1; k.H = 1; k.Row = 0; k.Group = "main";
            k.Label = "?";
            int id = LitLed;
            if (id >= 0)
            {
                _map.TakeLed(z, id);
                k.Led = id;
                // a LED id is the key's usage code only where the driver's package says so ("ledIds": "usage"); another
                // controller's id says nothing about the key - its code stays empty, and the package check asks for it
                // ("Press the key" reads it)
                if (LedIdIsUsage && id >= 1 && id <= 255) k.Usage = id;
            }
            z.Slots.Add(k);
            _canvas.Selected = k;
            if (id >= 0 && !ZoneKeyboard(z)) Advance();   // (a zone keyboard's zone may have more keys: Enter goes on)
            else if (id >= 0) { SyncZoneList(); Sync(); }
            else { LightSelection(); SyncZoneList(); Sync(); }
        }

        /// <summary>
        /// The controller's LED ids are its keys' HID usage codes: its driver's package says so ("ledIds": "usage" -
        /// e.g. the built-in SteelSeries keyboard controller's). At first the tool knew that driver by its id.
        /// </summary>
        bool LedIdIsUsage
        {
            get
            {
                string driver = _choice != null && _choice.Controller != null ? _choice.Controller.DriverId : _map.DriverId;
                Package d = string.IsNullOrEmpty(driver) ? null : _app.Packages.Find(driver);
                return d != null && PackageJson.GetString(d.Manifest, "ledIds") == "usage";
            }
        }

        void DeleteKey()
        {
            MapZone z = Zone;
            MapSlot s = _canvas.Selected;
            if (z == null || z.Type != ZoneType.Keyboard || s == null) return;
            PushUndo();
            z.Slots.Remove(s);
            _canvas.Selected = null;
            if (!_finding) LightSelection();
            SyncZoneList();
            Sync();
        }

        /// <summary>The light the fields edit: the selected one, a point's one light without a selection.</summary>
        MapSlot EditedSlot
        {
            get
            {
                MapZone z = Zone;
                if (_canvas.Selected != null) return _canvas.Selected;
                return z != null && z.Type == ZoneType.Point && z.Slots.Count > 0 ? z.Slots[0] : null;
            }
        }

        /// <summary>A field of the selected light is done: 0 = the legend, 1 = the key code, 2 = the LED id.</summary>
        void SetSlotText(int field)
        {
            MapSlot s = EditedSlot;
            if (s == null || _syncing) return;
            if (field == 0)
            {
                string v = _keyLabel.Text.Trim();
                if (v == s.Label) return;
                PushUndo();
                s.Label = v;
            }
            else if (field == 1)
            {
                string t = _keyCode.Text.Trim();
                int code;
                if (t.Length == 0) code = 0;
                else if (!PackageJson.TryInt(t, out code) || code < 1 || code > 255) { _flash = L.T("A key code is 0x01..0xFF (the key's HID usage code)."); SyncSlotFields(); Sync(); return; }
                if (code == s.Usage) return;
                PushUndo();
                s.Usage = code;
            }
            else
            {
                string t = _slotLed.Text.Trim();
                int id;
                if (t.Length == 0) id = -1;
                else if (!PackageJson.TryInt(t, out id) || id < 0 || id > PackageValidator.MaxLedId) { _flash = L.F("A LED id is 0x00..{0}.", LedMap.Hex(PackageValidator.MaxLedId)); SyncSlotFields(); Sync(); return; }
                if (id == s.Led) return;
                PushUndo();
                if (id >= 0) _map.GiveLed(Zone, s, id);   // the selected light is the shown zone's (EditedSlot)
                else s.Led = -1;
                if (!_finding) LightSelection();
                SyncZoneList();
            }
            Sync();
        }

        void SetKeyRow()
        {
            MapSlot s = _canvas.Selected;
            if (s == null || _syncing) return;
            int row = (int)Math.Round(_keyRow.Value);
            if (row == s.Row) return;
            PushUndo();
            s.Row = row;
            Sync();
        }

        /// <summary>The zones a keyboard lights in changed: the finder works by them from now on, and its line says how.</summary>
        void SetLightZones()
        {
            MapZone z = Zone;
            int n = (int)Math.Round(_lightZones.Value);
            if (z == null || _syncing || z.Type != ZoneType.Keyboard || n == z.LightZones) return;
            PushUndo();
            z.LightZones = n;
            if (n > 0 && _lighter.CanLight) _flash = ZoneKeyboardText(n);
            SyncZoneList();
            Sync();
        }

        /// <summary>A strip's length or a matrix's grid changed.</summary>
        void SetStripSize()
        {
            MapZone z = Zone;
            if (z == null || _syncing) return;
            if (z.Type == ZoneType.Strip)
            {
                int n = (int)Math.Round(_count.Value);
                if (n == z.Slots.Count) return;
                PushUndo();
                z.SetStrip(n);
            }
            else if (z.Type == ZoneType.Matrix)
            {
                int c = (int)Math.Round(_cols.Value), r = (int)Math.Round(_rows.Value);
                if (c == z.Columns && r == z.Rows) return;
                PushUndo();
                z.SetGrid(c, r);
            }
            else return;
            _canvas.Selected = null;
            _canvas.Zone = z;
            SyncZoneList();
            Sync();
        }

        void FillIds()
        {
            MapZone z = Zone;
            if (z == null) return;
            int first;
            if (!PackageJson.TryInt(_fillFrom.Text.Trim(), out first) || first < 0 || first > PackageValidator.MaxLedId) { _flash = L.T("The first id is a number like 0x01."); Sync(); return; }
            int step = _fillStep.SelectedIndex == 1 ? -1 : 1;
            PushUndo();
            // the ids the fill gives leave the other lights that had them
            var given = new HashSet<int>();
            int id = first;
            foreach (MapSlot s in z.Slots) { if (id < 0 || id > PackageValidator.MaxLedId) break; given.Add(id); id += step; }
            foreach (MapZone other in _map.Zones) foreach (MapSlot s in other.Slots) if (given.Contains(s.Led)) s.Led = -1;
            z.FillIds(first, step);
            SyncZoneList();
            if (!_finding) LightSelection();
            Sync();
        }

        void LightEnd(bool first)
        {
            MapZone z = Zone;
            if (z == null) return;
            PauseQuietly();
            List<int> ids = z.LedIds();
            if (ids.Count == 0) { _flash = L.T("The zone has no LED id yet."); Sync(); return; }
            MapSlot s = null;
            foreach (MapSlot x in z.Slots) if (x.HasLed) { s = x; if (first) break; }
            _canvas.Selected = s;
            Light(new[] { s.Led });
            Sync();
        }

        void LightAll()
        {
            MapZone z = Zone;
            if (z == null) return;
            PauseQuietly();
            List<int> ids = z.LedIds();
            if (ids.Count == 0) { _flash = L.T("The zone has no LED id yet."); Sync(); return; }
            int max = _lighter.MaxFrameLeds > 0 ? _lighter.MaxFrameLeds : LedFinder.DefaultFrameLeds;
            if (ids.Count > max) { _flash = L.Count(max, "A frame of this controller carries one LED: the first is lit.", "A frame of this controller carries {0} LEDs: the first {0} are lit."); ids = ids.GetRange(0, max); }   // (a frame of one LED)
            _canvas.Selected = null;
            Light(ids);
            Sync();
        }

        void RunAlong()
        {
            MapZone z = Zone;
            if (z == null) return;
            PauseQuietly();
            if (z.LedCount == 0) { _flash = L.T("The zone has no LED id yet."); Sync(); return; }
            _runIndex = 0;
            _runZone = z;
            _run.Start();
            RunStep();
        }

        void RunStep()
        {
            MapZone z = Zone;
            // another zone shown (chosen in the list, removed, an undo): the run was along the one before - it ends
            if (z == null || _runIndex < 0 || z != _runZone) { StopRun(); return; }
            while (_runIndex < z.Slots.Count && !z.Slots[_runIndex].HasLed) _runIndex++;
            if (_runIndex >= z.Slots.Count) { StopRun(); LightSelection(); Sync(); return; }
            MapSlot s = z.Slots[_runIndex++];
            _canvas.Selected = s;
            Light(new[] { s.Led });
            Sync();
        }

        void StopRun()
        {
            _run.Stop();
            _runIndex = -1;
            _runZone = null;
        }

        /// <summary>The strip tools take the lights over: the finder waits where it was.</summary>
        void PauseQuietly()
        {
            StopRun();
            _learning = false;
            _flash = null;
            if (_finding) { _finding = false; _canvas.MarkedLed = -1; }
        }

        /// <summary>
        /// The mapping has work that "Start" would throw away: a change of this visit, or one of an earlier visit.
        /// Only the first counted: the undo steps belong to a visit, and a mapping kept from an
        /// earlier one - a hundred keys given their LEDs, the page left and opened again - was forgotten without the question.
        /// </summary>
        bool HasWork { get { return _undo.Count > 0 || _keptChanges; } }

        /// <summary>"Start": the mapping starts again from what the Start from box names (after a question when there is something to lose).</summary>
        void StartFromSource()
        {
            int i = _source.SelectedIndex;
            if (i < 0 || i >= _sources.Count) return;
            Package p = _sources[i];
            string what = p != null ? HardwareText.PackageName(p) : L.T("nothing");
            if (HasWork && !Dialogs.Confirm(FindForm(), L.T("Start from"), L.F("Forget this mapping and start from {0}?", what), L.T("Start"), L.T("Cancel"), true)) return;
            StopRun();
            _finding = false;
            _learning = false;
            LightOff();
            _undo.Clear();
            _keptChanges = false;
            _recent.Clear();
            LoadSource(p);
            DefaultRange();
            ReadRange();
            if (_pkgId.Text.Trim().Length == 0) _pkgId.Text = _map.SuggestId(_app.Machine);
            if (_pkgName.Text.Trim().Length == 0) _pkgName.Text = _map.SuggestName(_app.Machine);
            FillControllerText();
            SyncZoneList();
            SelectZone(_map.Zones.Count > 0 ? 0 : -1);
        }

        // ------------------------------------------------------------------ keys: learning a code, the finder's shortcuts, nudging

        protected override bool ProcessCmdKey(Keys keyData)
        {
            Form window = FindForm();
            if (_learning && window != null)
            {
                LearnKey(window.KeyUsage);   // which key of the keyboard it is, whatever it types
                return true;
            }
            if (!TypingInBox())
            {
                Keys key = keyData & Keys.KeyCode;
                bool ctrl = (keyData & Keys.Control) != 0, shift = (keyData & Keys.Shift) != 0;
                if (ctrl && key == Keys.Z) { Undo(); return true; }
                if (_finding && keyData == Keys.Space) { NotSeen(); return true; }
                if (_finding && keyData == Keys.Enter) { PrimaryAction(); return true; }
                if (_finding && keyData == Keys.Back) { Undo(); return true; }
                if (keyData == Keys.Delete && Zone != null && Zone.Type == ZoneType.Keyboard && _canvas.Selected != null) { DeleteKey(); return true; }
                if (keyData == Keys.Delete && Zone != null && Zone.Type == ZoneType.Strip && _canvas.Selected != null) { RemoveStripLight(); return true; }
                // the arrows of a list or a drop-down move its own selection: the key is nudged only when neither has the focus
                if (!ctrl && (key == Keys.Left || key == Keys.Right || key == Keys.Up || key == Keys.Down) && !FocusTakesArrows() && Nudge(key, shift)) return true;
            }
            return base.ProcessCmdKey(keyData);
        }

        /// <summary>The control that has the keyboard focus inside the page (a text box's own inner box included), or null.</summary>
        Control FocusedControl()
        {
            Control c = ActiveControl;
            while (c is ContainerControl && ((ContainerControl)c).ActiveControl != null) c = ((ContainerControl)c).ActiveControl;
            if (c != null) foreach (Control k in c.Controls) if (k.Focused) c = k;
            return c != null && c.Focused ? c : null;
        }

        bool TypingInBox() { return FocusedControl() is TextBox; }

        /// <summary>The focused control uses the arrow keys itself: the zone list, a drop-down (Kind of zone, +1 / -1, Start from).</summary>
        bool FocusTakesArrows()
        {
            Control c = FocusedControl();
            return c is DarkListView || c is DropDown;
        }

        void LearnKey(int usage)
        {
            _learning = false;
            MapSlot s = _canvas.Selected;
            if (usage < 1 || usage > 255) { _flash = L.T("That key has no code the app knows: type its code in."); Sync(); return; }
            if (s == null || Zone == null || Zone.Type != ZoneType.Keyboard) { Sync(); return; }
            if (s.Usage != usage)
            {
                PushUndo();
                s.Usage = usage;
                if (s.Label.Length == 0 || s.Label == "?") s.Label = LedMap.Hex(usage);
            }
            _flash = L.F("Key code {0}.", LedMap.Hex(usage));
            Sync();
        }

        /// <summary>The arrow keys move the selected key by a step (with Shift they resize it).</summary>
        bool Nudge(Keys key, bool resize)
        {
            MapZone z = Zone;
            MapSlot s = _canvas.Selected;
            if (z == null || z.Type != ZoneType.Keyboard || s == null) return false;
            double dx = key == Keys.Left ? -MappingCanvas.Snap : key == Keys.Right ? MappingCanvas.Snap : 0;
            double dy = key == Keys.Up ? -MappingCanvas.Snap : key == Keys.Down ? MappingCanvas.Snap : 0;
            PushUndo();
            // by one step from where it is (MappingCanvas.StepFrom): the axis the arrow does not
            // move stays as it is - it went onto the grid of steps, and a key of the reference keyboard (placed to
            // thousandths) moved sideways dropped a little into the row below
            if (resize)
            {
                s.W = Math.Max(MappingCanvas.MinKey, MappingCanvas.StepFrom(s.W, dx));
                s.H = Math.Max(MappingCanvas.MinKey, MappingCanvas.StepFrom(s.H, dy));
            }
            else
            {
                s.X = MappingCanvas.StepFrom(s.X, dx);
                s.Y = MappingCanvas.StepFrom(s.Y, dy);
            }
            _canvas.Invalidate();
            Sync();
            return true;
        }

        // ------------------------------------------------------------------ the package

        /// <summary>The map as it will be saved: the boxes' id and name, the driver, this laptop's board and product, a description.</summary>
        bool PrepareOutput(out List<string> errors, out List<string> notes)
        {
            _map.PackageId = _pkgId.Text.Trim();
            _map.Name = _pkgName.Text.Trim();
            FoundController c = _choice != null ? _choice.Controller : null;
            _map.DriverId = c != null ? c.DriverId : "";
            _map.DriverMinVersion = c != null && c.Driver != null && c.Driver.Version.Length > 0 ? c.Driver.Version : "1.0.0";
            if (c != null && c.Hid != null) _map.MadeOn(c.Hid.Vid, c.Hid.Pid);
            // the machines the package names: the ones of the package it started from (a design names the laptops its
            // keyboard is in), and this laptop - its board code, and its product unless a product pattern covers it
            MachineIdentity m = _app.Machine;
            if (m != null && m.Board.Trim().Length > 0 && !_map.Boards.Contains(m.Board.Trim())) _map.Boards.Add(m.Board.Trim());
            if (m != null && m.Product.Trim().Length > 0 && !Covers(_map.Products, m.Product.Trim())) _map.Products.Add(m.Product.Trim());
            var d = new StringBuilder();
            d.Append("Mapped with the LED mapping tool of ").Append(Installer.AppName).Append(' ').Append(Installer.Version);   // the app's name from its one constant
            if (m != null && (m.Product.Length > 0 || m.Board.Length > 0)) d.Append(" on ").Append(m.Product.Length > 0 ? m.Product : m.Board).Append(m.Board.Length > 0 && m.Product.Length > 0 ? " (" + m.Board + ")" : "");
            d.Append(", ").Append(DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Append(": ");
            var parts = new List<string>();
            foreach (MapZone z in _map.Zones) parts.Add(z.Id + " (" + z.LedCount + (z.LedCount == 1 ? " LED)" : " LEDs)"));
            d.Append(string.Join(", ", parts.ToArray())).Append('.');
            // the description of the package it started from stays, without a design's "Design only:" part and without the
            // sentence this tool wrote for an earlier version (both no longer true: its LED counts are the old ones, and
            // each new version would add one more)
            string basis = _baseDescription ?? "";
            foreach (string part in new[] { " Design only:", "Mapped with the LED mapping tool of " })
            {
                int cut = basis.IndexOf(part, StringComparison.Ordinal);
                if (cut >= 0) basis = basis.Substring(0, cut);
            }
            _map.Description = basis.Trim().Length > 0 ? basis.Trim() + " " + d : d.ToString();
            // the map's problems and notes in the user's language; the package rules' sentences after
            // them stay English (the validator's, as the EC dump tool keeps them)
            List<Sentence> problems, found;
            problems = _map.Problems(out found, KeyName);   // the keys named as the picture draws them
            errors = InLanguage(problems);
            notes = InLanguage(found);
            if (errors.Count == 0) errors = _map.Validate(_app.Packages);
            return errors.Count == 0;
        }

        /// <summary>Sentences in the language in use (L.T).</summary>
        static List<string> InLanguage(List<Sentence> sentences)
        {
            var list = new List<string>();
            foreach (Sentence s in sentences) list.Add(L.T(s));
            return list;
        }

        /// <summary>A product is named already: in the list, or matched by a pattern of it ("Prima 16*" covers "Prima 16 HX 1ABC").</summary>
        static bool Covers(List<string> patterns, string product)
        {
            // recognition's own test (this one knew a star at the end only - "Prima*HX" did not count)
            foreach (string p in patterns) if (Recognition.ProductMatches(p, product)) return true;
            return false;
        }

        void ShowProblems(string title, List<string> errors, List<string> notes)
        {
            string text = L.T("The package cannot be saved yet:") + L.Bullets(errors, 8);
            if (notes.Count > 0) text += "\r\n\r\n" + L.T("Good to know:") + L.Bullets(notes, 4);
            Dialogs.Message(FindForm(), title, text);
        }

        void CheckPackage()
        {
            List<string> errors, notes;
            if (!PrepareOutput(out errors, out notes)) { ShowProblems(L.T("Check"), errors, notes); return; }
            int leds = 0;
            foreach (MapZone z in _map.Zones) leds += z.DistinctLedCount;   // a zone keyboard's keys share their zones' LEDs
            // the counts with their words (L.Count): "1 zone(s), 1 LEDs" for a logo's package
            string text = L.F("{0} is ready: {1}, {2}.", _map.Name, L.Count(_map.Zones.Count, "1 zone", "{0} zones"), L.Count(leds, "1 LED", "{0} LEDs"));
            text += "\r\n" + NamesText();
            if (notes.Count > 0) text += "\r\n\r\n" + L.T("Good to know:") + L.Bullets(notes, 6);
            Dialogs.Message(FindForm(), L.T("Check"), text);
        }

        /// <summary>
        /// Which laptop the package names, for "Check": this one's own board and product (PrepareOutput adds them). It
        /// was the first board and product of the lists: another laptop's, where the mapping started from a package of several.
        /// </summary>
        string NamesText()
        {
            MachineIdentity m = _app.Machine;
            string board = m != null ? m.Board.Trim() : "", product = m != null ? m.Product.Trim() : "";
            if (board.Length == 0 && product.Length == 0) return L.T("It names no laptop: choose it by hand in Settings › Hardware.");
            return L.F("It names this laptop: board {0}, product {1}.", board.Length > 0 ? board : "-", product.Length > 0 ? product : "-");
        }

        /// <summary>The id of the package this visit installed, or null.</summary>
        public string Installed { get; private set; }

        void Install()
        {
            List<string> errors, notes;
            string title = L.T("Install on this laptop");
            if (!PrepareOutput(out errors, out notes)) { ShowProblems(title, errors, notes); return; }
            PackageImport r = PackageImport.FromFiles(_map.Files(), _app.Packages);
            string name = _map.Name;
            if (!HardwareFlows.Install(FindForm(), _app, title, r, name, L.T("The package cannot be installed:"))) return;
            if (_choice != null && _choice.Controller != null) _app.RememberChoice(_choice.Controller.Key, _map.PackageId);
            Installed = _map.PackageId;
            _app.Store.Log("Mapping tool: " + _map.PackageId + " " + _map.Version + " installed for " + (_choice != null && _choice.Controller != null ? _choice.Controller.Key : "?"));
            string text = L.F("{0} was installed and chosen for this controller: the app uses it from the next start. Restart the app now? Unsaved edits are saved first.", name);
            if (notes.Count > 0) text += "\r\n\r\n" + L.T("Good to know:") + L.Bullets(notes, 4);
            HardwareFlows.OfferRestart(this, title, text, delegate { DialogResult = DialogResult.OK; Close(); });
        }

        void SaveFile()
        {
            List<string> errors, notes;
            string title = L.T("Save as file");
            if (!PrepareOutput(out errors, out notes)) { ShowProblems(title, errors, notes); return; }
            Package p;
            try { p = _map.ToPackage(); }
            catch (Exception ex) { Dialogs.Message(FindForm(), title, L.T("The package could not be exported:") + " " + L.Why(ex)); return; }
            HardwareFlows.Export(FindForm(), _app, p, title, p.Name, "Mapping tool");
        }

        // ------------------------------------------------------------------ the page's state

        /// <summary>Everything the page shows follows the map and the finder.</summary>
        void Sync()
        {
            MapZone z = Zone;
            ZoneType t = z != null ? z.Type : ZoneType.Keyboard;
            bool kb = z != null && t == ZoneType.Keyboard, line = z != null && (t == ZoneType.Strip || t == ZoneType.Matrix);
            MapSlot sel = _canvas.Selected;
            _syncing = true;
            try
            {
                SetBox(_zoneId, z != null ? z.Id : ""); SetBox(_zoneName, z != null ? z.Name : "");
                _zoneId.Enabled = z != null; _zoneName.Enabled = z != null; _removeZone.Enabled = z != null;
                _toolsHead.Text = z == null ? "" : kb ? L.T("Keys") : line ? (t == ZoneType.Strip ? L.T("The strip") : L.T("The matrix")) : L.T("The point");
                if (kb) SetNumber(_lightZones, z.LightZones);
                if (z != null && t == ZoneType.Strip) SetNumber(_count, z.Slots.Count);
                if (z != null && t == ZoneType.Matrix) { SetNumber(_cols, z.Columns); SetNumber(_rows, z.Rows); }
                SyncSlotFields();
            }
            finally { _syncing = false; }

            SetVisible(kb, _addKey, _deleteKey, _keyLabelLabel, _keyLabel, _keyCodeLabel, _keyCode, _learn, _keyRowLabel, _keyRow, _lightZonesLabel, _lightZones);
            SetVisible(z != null, _slotLedLabel, _slotLed, _toolsHead);
            SetVisible(z != null && t == ZoneType.Strip, _countLabel, _count);
            SetVisible(z != null && t == ZoneType.Matrix, _colsLabel, _cols, _rowsLabel, _rows);
            SetVisible(line, _fillLabel, _fillFrom, _fillStep, _fill, _lightFirst, _lightLast, _lightAll, _runAlong);
            SetVisible(z != null && t == ZoneType.Strip, _reverse, _removeLight);
            _deleteKey.Enabled = kb && sel != null;
            bool slotFields = sel != null;
            _keyLabel.Enabled = kb && slotFields; _keyCode.Enabled = kb && slotFields; _learn.Enabled = kb && slotFields; _keyRow.Enabled = kb && slotFields;
            _slotLed.Enabled = slotFields || (z != null && t == ZoneType.Point);
            _learn.Text = _learning ? L.T("Press a key now…") : L.T("Press the key");
            _learn.Primary = _learning;

            // the finder's line
            bool canLight = _lighter.CanLight;
            _startBtn.Text = _finding ? L.T("Pause") : (_pos > 0 && _pos < _candidates.Count ? L.T("Go on") : L.T("Start finding"));
            _startBtn.Enabled = canLight && _map.Zones.Count > 0 && _candidates.Count > 0;
            _notSeen.Enabled = _finding;
            // the main button says what Enter does with the lit LED now (on a zone keyboard: the zone's keys are marked, on to the next)
            Primary primary = PrimaryNow;
            bool zoneKb = ZoneKeyboard(z);
            _itsMarked.Text = primary == Primary.AddToStrip ? L.T("Add to the strip") : primary == Primary.GiveToPoint ? L.T("Give it to the point") : zoneKb ? L.T("Next zone") : L.T("The marked one");
            _itsMarked.Enabled = _finding && primary != Primary.None;
            _undoBtn.Enabled = _undo.Count > 0;
            bool strip = z != null && t == ZoneType.Strip;
            _canvas.EmptyText = z == null ? L.T("Add a zone: choose its kind on the left and press \"Add zone\".")
                              : strip ? L.T("The strip is empty. Press \"Start finding\": whenever a LED of the strip lights up, press \"Add to the strip\" (Enter); for any other LED, \"Not seen\" (Space). The strip gets as many lights as are found.")
                              : "";
            _reverse.Enabled = strip && z.Slots.Count > 1;
            _removeLight.Enabled = strip && sel != null;
            int found = 0;
            foreach (MapZone mz in _map.Zones) found += ZoneKeyboard(mz) ? mz.DistinctLedCount : mz.LedCount;   // (a zone's LED is one, not one for each of its keys)
            string status;
            if (!canLight) status = L.T("The controller cannot be lit.");
            else if (_map.Zones.Count == 0) status = L.T("Add a zone first.");
            else if (_finding)
            {
                int id = LitLed;
                MapZone owner = _map.ZoneWithLed(id);
                MapSlot os = owner != null ? owner.SlotWithLed(id) : null;
                int marked = 0;
                if (zoneKb && owner == z) foreach (MapSlot s in z.Slots) if (s.Led == id) marked++;
                // a zone keyboard: how many of the zone's keys are marked so far (the hint line says the rest)
                string next = zoneKb ? (marked > 0 ? L.Count(marked, "1 key of the zone is marked (blue frame).", "{0} keys of the zone are marked (blue frames).")
                                                   : L.T("Click every key that lit."))
                            : os != null ? L.F("The map has it on {0} (blue frame).", SlotText(owner, os))
                            : primary == Primary.AddToStrip ? L.T("On the strip? Press Enter.")
                            : primary == Primary.GiveToPoint ? L.T("Is it the point? Press Enter.")
                            : L.T("Click the light that came on.");
                status = L.F("LED {0} is lit.", LedMap.Hex(id)) + " " + next;
            }
            else if (_pos >= _candidates.Count && _candidates.Count > 0) status = L.F("Every id from {0} to {1} was tried.", LedMap.Hex(_candidates[0]), LedMap.Hex(_candidates[_candidates.Count - 1]));
            else if (_pos > 0) status = L.F("Paused at LED {0}.", LedMap.Hex(_candidates[Math.Min(_pos, _candidates.Count - 1)]));
            else status = L.T("Press \"Start finding\": the controller's LEDs light up one by one.");
            _status.Text = status;
            int shown = _pos < 0 ? 0 : Math.Min(_pos + (_finding ? 1 : 0), _candidates.Count);
            // each count in a text of its own that says one in the singular: "1 LEDs found"
            string ofIds = _candidates.Count == 1 ? L.F("{0} of 1 id", shown) : L.F("{0} of {1} ids", shown, _candidates.Count);
            _progress.Text = (_candidates.Count > 0 ? ofIds + " · " : "") + L.Count(found, "1 LED found", "{0} LEDs found")
                             + (canLight && !_lighter.Connected ? " · " + L.T("the controller is not answering") : "");
            // keys that cover each other: the picture marks them (MappingCanvas.DrawOverlaps), the hint
            // names them and says why it matters - after a message of the moment and the key-code prompt (both last a
            // moment), before the usual help. A warning, not a stop: the keys can still be moved; Check and the saving
            // give the package rules' sentence while it is so
            string overlap = kb && !_learning ? OverlapWarning(z) : null;
            _hint.Text = _flash ?? (_learning ? L.T("Press the key on the keyboard whose code the selected key should get.")
                         : overlap != null ? overlap
                         : _finding && strip ? L.T("On the strip: Enter adds the lit LED at its right end (or keeps it where the map has it) · Space: not seen · Backspace: back · drag a light along the strip to move it")
                         : _finding && zoneKb ? L.T("Click every key that lit (a second click takes it back) · Enter: next zone · Space: not seen · Backspace: back")
                         : _finding ? L.T("Click the light that came on · Enter: the marked one · Space: not seen · Backspace: back")
                         : kb ? L.T("Click a key to select it and light its LED · drag to move · the corner handle resizes · arrows: 0.05 key (Shift: resize) · Del: delete")
                         : strip ? L.T("Click a light to select it and light its LED · drag it along the strip to move it · Del: remove it")
                         : L.T("Click a light to select it and light its LED."));
            _hint.TextColor = _flash != null || overlap != null ? (Color?)Theme.Warn : null;
            _canvas.Invalidate();
            LayoutAll();
        }

        /// <summary>
        /// The hint's warning about a keyboard zone's keys that cover each other (the pairs of
        /// MapZone.OverlappingKeys, the package rules' test), naming the first three pairs - four when there are four -
        /// and counting the rest; null when none do. (the rest was " …", which the sentence followed
        /// with its full stop: "'e' and 'f' …. Move them apart".)
        /// </summary>
        static string OverlapWarning(MapZone z)
        {
            List<MapSlot[]> pairs = z.OverlappingKeys();
            if (pairs.Count == 0) return null;
            int shown = pairs.Count <= 4 ? pairs.Count : 3;   // "and 1 more pair" would take the room of the pair itself
            var names = new List<string>();
            for (int i = 0; i < shown; i++) names.Add(L.F("{0} and {1}", SlotText(z, pairs[i][0]), SlotText(z, pairs[i][1])));
            string list = string.Join(", ", names.ToArray());
            if (pairs.Count > shown) list += " " + L.F("(and {0} more pairs)", pairs.Count - shown);
            return L.F("Keys that cover each other are marked in orange: {0}. Move them apart - a package whose keys overlap cannot be saved.", list);
        }

        static void SetVisible(bool on, params Control[] cs) { foreach (Control c in cs) if (c.Visible != on) c.Visible = on; }

        /// <summary>
        /// A light as the tool's live texts name it (the finder's line, the overlap warning): the one naming of the map's
        /// problems too (LedMap.SlotName - this held a copy of it), without the LED - the texts that
        /// name a key here say the LED themselves, or are about the key's place.
        /// </summary>
        static string SlotText(MapZone z, MapSlot s) { return L.T(LedMap.SlotName(z, s, z.Slots.IndexOf(s) + 1, KeyName, false)); }

        /// <summary>
        /// A key's legend as the picture draws it (MappingCanvas.KeyText: the character of the zone's print or of the layout
        /// chosen) - not the package's English label, which a Turkish layout's picture does not
        /// show ('[' for the key drawn as Ğ). The zone that has the key is the one shown (LightCandidate).
        /// </summary>
        static string KeyName(MapZone z, MapSlot s) { return MappingCanvas.KeyText(s, z.Print, KeyLabels.CurrentLayout()); }

        void SyncSlotFields()
        {
            MapSlot s = EditedSlot;
            SetBox(_keyLabel, s != null ? s.Label : "");
            SetBox(_keyCode, s != null && s.Usage > 0 ? LedMap.Hex(s.Usage) : "");
            SetBox(_slotLed, s != null && s.HasLed ? LedMap.Hex(s.Led) : "");
            SetNumber(_keyRow, s != null ? s.Row : 0);
        }

        // ------------------------------------------------------------------ layout

        protected override void OnResize(EventArgs e) { base.OnResize(e); LayoutAll(); }

        /// <summary>
        /// Windows' input language changed (Win+Space): the hint's key names (SlotText) follow at once,
        /// as the picture does (MappingCanvas repaints itself).
        /// </summary>
        protected override void OnInputLanguageChanged(EventArgs e) { base.OnInputLanguageChanged(e); Sync(); }

        int LeftWidth { get { return Theme.S(330); } }
        int BarHeight { get { return Theme.S(48); } }

        void LayoutAll()
        {
            if (_leftHost == null || _bar == null || _canvas == null) return;
            int w = ClientSize.Width, h = ClientSize.Height;
            if (w < 200 || h < 200) return;
            int pad = Theme.S(16), gap = Theme.S(8);
            _bar.SetBounds(0, h - BarHeight, w, BarHeight);
            _leftHost.SetBounds(0, 0, LeftWidth, h - BarHeight);
            LayoutLeft();
            // the finder's lines above the picture, the hint below it
            int x = LeftWidth + gap, rw = Math.Max(100, w - x - pad);
            int y = Theme.S(4);
            int rangeW = Theme.S(80);
            _to.SetBounds(x + rw - rangeW, y, rangeW, _to.Height);
            _rangeTo.Location = new Point(_to.Left - gap - _rangeTo.Width, y + (_to.Height - _rangeTo.Height) / 2);
            _from.SetBounds(_rangeTo.Left - gap - rangeW, y, rangeW, _from.Height);
            _rangeLabel.Location = new Point(_from.Left - gap - _rangeLabel.Width, _rangeTo.Top);
            _status.SetBounds(x, y, Math.Max(60, _rangeLabel.Left - gap - x), Theme.S(28));
            y += Theme.S(34);
            _startBtn.Location = new Point(x, y);
            _notSeen.Location = new Point(_startBtn.Right + gap, y);
            _itsMarked.Location = new Point(_notSeen.Right + gap, y);
            _undoBtn.Location = new Point(_itsMarked.Right + gap, y + (_itsMarked.Height - _undoBtn.Height) / 2);
            // the progress line wraps onto a second line where the room beside the buttons is too narrow:
            // cut to one line, it lost its end - " · the controller is not answering", the only part that says why nothing
            // lights - at the smallest window (e.g. 454 px for the 508 its Turkish text needs at 125 %)
            int pgx = _undoBtn.Right + Theme.S(14), pgw = Math.Max(Theme.S(40), x + rw - pgx);
            int pgh = UiUtil.MeasureWrap(_progress.Text, _progress.TextFont, pgw).Height + Theme.S(2);
            _progress.SetBounds(pgx, y + Math.Max(0, (_startBtn.Height - pgh) / 2), pgw, pgh);
            y = Math.Max(_startBtn.Bottom, _progress.Bottom) + gap;
            int hintH = Theme.S(40);
            _canvas.SetBounds(x, y, rw, Math.Max(60, h - BarHeight - y - hintH - gap));
            _hint.SetBounds(x, _canvas.Bottom + Theme.S(4), rw, hintH);
            LayoutBar();
        }

        void LayoutLeft()
        {
            int pad = Theme.S(16), gap = Theme.S(8);
            // the fields start after the widest label of the column, at least 84 px in: a fixed 84 px, and
            // the Turkish "Bölge kimliği" ran 4 px into its box at 125 % - the labels of every kind of zone count, so the fields
            // stand in the same place whatever the zone
            int lw = Theme.S(84);
            foreach (DarkLabel l in new[] { _zoneIdLabel, _zoneNameLabel, _keyLabelLabel, _keyCodeLabel, _countLabel, _colsLabel, _rowsLabel, _fillLabel, _slotLedLabel, _keyRowLabel, _lightZonesLabel })
                lw = Math.Max(lw, UiUtil.Measure(l.Text, l.TextFont).Width + gap);
            int w = _leftHost.ContentWidth - pad - Theme.S(6);   // the scroll bar has its own room at the right
            int x = pad, y = Theme.S(4);
            int nameH = UiUtil.MeasureWrap(_controllerName.Text, Theme.Font(13, FontStyle.Bold), w).Height + Theme.S(2);
            _controllerName.SetBounds(x, y, w, nameH); y += nameH + Theme.S(2);
            int noteH = UiUtil.MeasureWrap(_machineNote.Text, Theme.Body, w).Height + Theme.S(2);
            _machineNote.SetBounds(x, y, w, noteH); y += noteH + Theme.S(10);
            _zonesHead.Location = new Point(x, y); y += _zonesHead.Height + Theme.S(4);
            _zoneList.SetBounds(x, y, w, Theme.S(118)); y += _zoneList.Height + gap;
            _addType.SetBounds(x, y, Theme.S(118), Theme.S(28));
            _addZone.Location = new Point(_addType.Right + gap, y + (Theme.S(28) - _addZone.Height) / 2);
            _removeZone.Location = new Point(x + w - _removeZone.Width, y);
            y += Theme.S(28) + Theme.S(12);
            Row(_zoneIdLabel, _zoneId, x, ref y, lw, w);
            Row(_zoneNameLabel, _zoneName, x, ref y, lw, w);
            if (_lightZonesLabel.Visible) { _lightZonesLabel.Location = new Point(x, y + (_lightZones.Height - _lightZonesLabel.Height) / 2); _lightZones.Location = new Point(x + lw, y); y += _lightZones.Height + gap; }
            y += Theme.S(6);
            if (_toolsHead.Visible) { _toolsHead.Location = new Point(x, y); y += _toolsHead.Height + Theme.S(6); }
            if (_addKey.Visible)
            {
                _addKey.Location = new Point(x, y);
                y = After(_addKey, _deleteKey, x, x + w) + Theme.S(2);
                Row(_keyLabelLabel, _keyLabel, x, ref y, lw, w);
                _keyCodeLabel.Location = new Point(x, y + (_keyCode.Height - _keyCodeLabel.Height) / 2);
                _keyCode.SetBounds(x + lw, y, Theme.S(76), _keyCode.Height);
                y = After(_keyCode, _learn, x, x + w);
            }
            if (_countLabel.Visible) { _countLabel.Location = new Point(x, y + (_count.Height - _countLabel.Height) / 2); _count.Location = new Point(x + lw, y); y += _count.Height + gap; }
            if (_colsLabel.Visible)
            {
                _colsLabel.Location = new Point(x, y + (_cols.Height - _colsLabel.Height) / 2); _cols.Location = new Point(x + lw, y); y += _cols.Height + gap;
                _rowsLabel.Location = new Point(x, y + (_rows.Height - _rowsLabel.Height) / 2); _rows.Location = new Point(x + lw, y); y += _rows.Height + gap;
            }
            if (_fillLabel.Visible)
            {
                _fillLabel.Location = new Point(x, y + (_fillFrom.Height - _fillLabel.Height) / 2);
                _fillFrom.SetBounds(x + lw, y, Theme.S(70), _fillFrom.Height);
                _fillStep.SetBounds(_fillFrom.Right + gap, y, Theme.S(54), _fillFrom.Height);
                y = After(_fillStep, _fill, x, x + w);
                _lightFirst.Location = new Point(x, y); y = After(_lightFirst, _lightLast, x, x + w);
                _lightAll.Location = new Point(x, y); y = After(_lightAll, _runAlong, x, x + w);
                if (_reverse.Visible) { _reverse.Location = new Point(x, y); y = After(_reverse, _removeLight, x, x + w); }
                y += Theme.S(2);
            }
            if (_slotLedLabel.Visible)
            {
                _slotLedLabel.Location = new Point(x, y + (_slotLed.Height - _slotLedLabel.Height) / 2);
                _slotLed.SetBounds(x + lw, y, Theme.S(76), _slotLed.Height);
                y += _slotLed.Height + gap;
            }
            if (_keyRowLabel.Visible) { _keyRowLabel.Location = new Point(x, y + (_keyRow.Height - _keyRowLabel.Height) / 2); _keyRow.Location = new Point(x + lw, y); y += _keyRow.Height + gap; }
            // "Start from" at the bottom of the column, or below the rest when the window is short (the column scrolls then)
            int boxH = Theme.S(28);
            int sy = Math.Max(y + Theme.S(10), _leftHost.ClientSize.Height - _sourceLabel.Height - Theme.S(4) - boxH - Theme.S(10));
            _sourceLabel.Location = new Point(x, sy);
            _source.SetBounds(x, _sourceLabel.Bottom + Theme.S(4), Math.Max(Theme.S(80), w - _startFrom.Width - gap), boxH);
            _startFrom.Location = new Point(_source.Right + gap, _source.Top + (boxH - _startFrom.Height) / 2);
            int contentH = _source.Bottom + Theme.S(10);
            if (_left.Height != contentH) _left.Height = contentH;
            _leftHost.UpdateScroll();
        }

        /// <summary>
        /// Puts a button behind what stands before it, or at the start of a line of its own (x) where the column
        /// ends (right) before the button does: "Fill" and "Press the key" ran out of it in six languages. Returns the next line's top.
        /// </summary>
        static int After(Control before, Control button, int x, int right)
        {
            int gap = Theme.S(8);
            bool fits = before.Right + gap + button.Width <= right;
            button.Location = fits ? new Point(before.Right + gap, before.Top + (before.Height - button.Height) / 2) : new Point(x, before.Bottom + gap);
            return Math.Max(before.Bottom, button.Bottom) + gap;
        }

        static void Row(DarkLabel label, Control field, int x, ref int y, int lw, int w)
        {
            label.Location = new Point(x, y + (field.Height - label.Height) / 2);
            field.SetBounds(x + lw, y, w - lw, field.Height);
            y += field.Height + Theme.S(8);
        }

        void LayoutBar()
        {
            if (_bar == null || _install == null) return;
            int w = _bar.ClientSize.Width, h = _bar.ClientSize.Height;
            int pad = Theme.S(16), gap = Theme.S(8);
            int cy = h / 2;
            _install.Location = new Point(w - pad - _install.Width, cy - _install.Height / 2);
            _saveFile.Location = new Point(_install.Left - gap - _saveFile.Width, cy - _saveFile.Height / 2);
            _check.Location = new Point(_saveFile.Left - gap - _check.Width, cy - _check.Height / 2);
            _pkgIdLabel.Location = new Point(pad, cy - _pkgIdLabel.Height / 2);
            int idW = Theme.S(210);
            _pkgId.SetBounds(_pkgIdLabel.Right + gap, cy - _pkgId.Height / 2, idW, _pkgId.Height);
            _pkgNameLabel.Location = new Point(_pkgId.Right + Theme.S(14), cy - _pkgNameLabel.Height / 2);
            int nx = _pkgNameLabel.Right + gap;
            _pkgName.SetBounds(nx, cy - _pkgName.Height / 2, Math.Max(Theme.S(80), _check.Left - Theme.S(14) - nx), _pkgName.Height);
        }

        protected override void OnShownDialog()
        {
            if (_lighter.Error != null) _flash = L.T("The controller cannot be lit:") + " " + L.T(_lighter.Error);
            LayoutAll();
            Sync();
        }

        // ------------------------------------------------------------------ leaving

        protected override bool OnClosing()
        {
            StopRun();
            _finding = false;
            _learning = false;
            try { _lighter.Dispose(); } catch { }
            // the mapping stays for the next visit while the app runs
            if (_choice != null && _choice.Controller != null)
            {
                var d = new Draft();
                d.Map = _map; d.Zone = _zoneIndex; d.Pos = _pos; d.From = _from.Text; d.To = _to.Text; d.Id = _pkgId.Text; d.Name = _pkgName.Text; d.BaseDescription = _baseDescription;
                d.Changed = HasWork;
                int si = _source.SelectedIndex;
                d.Source = si >= 0 && si < _sources.Count ? (_sources[si] != null ? _sources[si].Id : "") : null;
                _drafts[_choice.Controller.Key] = d;
            }
            return true;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { try { _run.Stop(); _run.Dispose(); } catch { } try { _lighter.Dispose(); } catch { } }
            base.Dispose(disposing);
        }

        // ------------------------------------------------------------------ UI shots and tests

        /// <summary>UI shots: the finder at a LED id (as if it had got there), the zone that has it shown.</summary>
        public void TestFind(int ledId)
        {
            int i = _candidates.IndexOf(ledId);
            if (i < 0) return;
            _pos = i;
            _finding = true;
            LightCandidate();
            Sync();
        }

        /// <summary>UI shots: a zone chosen, a light of it selected (-1 = none).</summary>
        public void TestSelect(int zone, int slot)
        {
            PauseQuietly();
            SelectZone(zone);
            MapZone z = Zone;
            _canvas.Selected = z != null && slot >= 0 && slot < z.Slots.Count ? z.Slots[slot] : null;
            LightSelection();
            Sync();
        }

        /// <summary>Tests: a click on a light of the zone shown (as the user's).</summary>
        public void TestClick(int slot)
        {
            MapZone z = Zone;
            if (z == null || slot < 0 || slot >= z.Slots.Count) return;
            OnSlotClicked(_canvas, new MapSlotEventArgs(z.Slots[slot], MouseButtons.Left));
        }

        /// <summary>Tests: the Undo button.</summary>
        public void TestUndo() { Undo(); }

        /// <summary>UI shots: an arrow key on the selected key - a step each, Shift (resize) makes it bigger.</summary>
        public bool TestNudge(Keys key, bool resize) { return Nudge(key, resize); }

        /// <summary>UI shots: the hint line under the picture, as it reads now.</summary>
        public string TestHint { get { return _hint.Text; } }

        /// <summary>Tests: "Add zone" with a kind (the new zone is shown).</summary>
        public void TestAddZone(ZoneType type)
        {
            int i = Array.IndexOf(AddTypes, type);
            if (i < 0) return;
            _addType.SetSelectedIndexSilent(i);
            AddZone();
        }

        /// <summary>Tests: the finder's main button (Enter) - keep, add to the strip, give it to the point.</summary>
        public void TestPrimary() { PrimaryAction(); }

        /// <summary>Tests: what the main button reads now.</summary>
        public string TestPrimaryText { get { return _itsMarked.Text; } }

        /// <summary>Tests: "Reverse order" on the strip shown.</summary>
        public void TestReverse() { ReverseStrip(); }

        /// <summary>Tests: a strip light dragged from one place to another.</summary>
        public void TestMoveLight(int from, int to) { MoveStripLight(from, to); }

        /// <summary>UI shots: what the Start from box offers (its names).</summary>
        public string[] TestSources { get { return _source.Items; } }

        /// <summary>UI shots: "Start" with the n-th entry of the Start from box (without the question: the shots' mapping is theirs).</summary>
        public bool TestStartFrom(int n)
        {
            if (n < 0 || n >= _sources.Count) return false;
            _undo.Clear();
            _keptChanges = false;
            _source.SetSelectedIndexSilent(n);
            StartFromSource();
            return true;
        }

        /// <summary>UI shots: the n-th entry of the Start from box is a design only.</summary>
        public bool TestSourceIsDesign(int n) { return n >= 0 && n < _sources.Count && _sources[n] != null && _sources[n].IsDesign; }

        /// <summary>Tests: the first candidate id no light of the map has, or -1.</summary>
        public int TestFirstFreeCandidate()
        {
            foreach (int id in _candidates) if (_map.ZoneWithLed(id) == null) return id;
            return -1;
        }

        /// <summary>Tests: the map as it is now.</summary>
        public LedMap TestMap { get { return _map; } }

        /// <summary>Tests: the LED id the finder lights now, -1 = none.</summary>
        public int TestLit { get { return LitLed; } }

        /// <summary>Tests: the package's problems and the validator's sentences (empty = it could be saved).</summary>
        public List<string> TestProblems()
        {
            List<string> errors, notes;
            PrepareOutput(out errors, out notes);
            return errors;
        }

        /// <summary>Tests: forgets every kept mapping (a test starts from the controller's package).</summary>
        public static void TestForgetDrafts() { _drafts.Clear(); }

        /// <summary>Tests: "Start" would ask before it forgets the mapping (there is work to lose).</summary>
        public bool TestStartAsks { get { return HasWork; } }
    }
}
