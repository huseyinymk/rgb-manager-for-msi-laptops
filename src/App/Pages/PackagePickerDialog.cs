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
using RgbManagerForMsiLaptops.Core;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// "Choose another" of a controller, on Settings › Hardware and on the setup page (HardwareFlows opens it; the
    /// gallery): every device package made for a controller's driver, the best fit for this laptop first, each with its
    /// name, why it fits - or which laptop it was made for - and the pictures of its zones (lit with a rainbow across
    /// them, so the shape shows). A click chooses a card; "Use this one" returns it. A dialog panel (ModalHost),
    /// filling the page area. UI thread only.
    /// </summary>
    public class PackagePickerDialog : DialogPanel
    {
        readonly ScrollHost _host;
        readonly List<PackageCard> _cards = new List<PackageCard>();
        readonly DarkButton _use, _cancel;
        PackageCard _selected;

        /// <summary>The package chosen (after OK), or null.</summary>
        public Package Chosen { get { return DialogResult == DialogResult.OK && _selected != null ? _selected.Package : null; } }

        public PackagePickerDialog(RgbAppContext app, PackageChoice choice)
        {
            Title = L.T("Which one is yours?");
            Resizable = true;
            Size = Theme.SZ(900, 640);

            _host = new ScrollHost();
            Controls.Add(_host);

            string remembered = null;
            if (choice.Controller != null && app.Settings.DeviceChoices != null) app.Settings.DeviceChoices.TryGetValue(choice.Controller.Key, out remembered);
            foreach (Package p in choice.Candidates)
            {
                var card = new PackageCard(p, app.Machine, choice.Controller, Why(p, app.Machine, remembered, choice.Package));
                // a card, its texts and pictures (they borrow the card's entry), had nothing to say in the explain mode
                Explain.Set(card, HardwareText.PackageName(p), L.T("One that can be used for this controller. Double-click uses it."));
                card.Chosen += delegate(object s, EventArgs e) { Select((PackageCard)s); };
                card.DoubleChosen += delegate(object s, EventArgs e) { Select((PackageCard)s); Accept(); };
                _cards.Add(card);
                _host.Content.Controls.Add(card);
            }

            _use = new DarkButton(L.T("Use this one")); _use.Primary = true; _use.AutoSizeToText = true;
            _use.Click += delegate { Accept(); };
            Explain.Set(_use, L.T("Use this one"), L.T("Uses it for this controller after a restart."));
            _cancel = new DarkButton(L.T("Cancel")); _cancel.AutoSizeToText = true;
            _cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Explain.Set(_cancel, L.T("Cancel"), L.T("Closes it; nothing changes."));
            Controls.Add(_use); Controls.Add(_cancel);
            OkButton = _use;

            // the package in use is chosen at first (else the best fit)
            PackageCard first = null;
            foreach (PackageCard c in _cards) if (choice.Package != null && c.Package.Id == choice.Package.Id) first = c;
            if (first == null && _cards.Count > 0) first = _cards[0];
            Select(first);
            LayoutControls();
        }

        /// <summary>That the user chose a package, or which laptop it was made for, and whether it is the one in use; "" = nothing of it.</summary>
        internal static string Why(Package p, MachineIdentity m, string remembered, Package inUse)
        {
            // (that it names this laptop stands beside its name, PackageCard)
            string why = p.Id == remembered ? HardwareText.ChosenOrNamed(ChoiceReason.Remembered) : "";
            if (why.Length == 0 && Recognition.Score(p, m) == 0)
            {
                if (p.IsGeneric)   // the package's own reading of "generic"
                    why = L.T("general layout");
                else
                {
                    var made = new List<string>();
                    bool more = false;
                    foreach (string field in new[] { "products", "boards", "families" })
                    {
                        List<object> l = PackageJson.GetArray(p.Manifest, field);
                        if (l != null) foreach (object o in l) { string s = o as string; if (string.IsNullOrEmpty(s)) continue; if (made.Count < 4) made.Add(s.Replace("*", "…")); else more = true; }
                        if (made.Count > 0) break;
                    }
                    why = made.Count == 0 ? L.T("made for another laptop") : more ? L.F("made for {0} and other laptops", string.Join(", ", made.ToArray())) : L.F("made for {0}", HardwareText.Join(made));   // a keyboard of ten laptops: four names and "and other laptops"
                }
            }
            if (inUse != null && inUse.Id == p.Id) why += (why.Length > 0 ? " · " : "") + L.T("in use now");
            return L.Sentence(why);
        }

        void Select(PackageCard card)
        {
            _selected = card;
            foreach (PackageCard c in _cards) c.Selected = ReferenceEquals(c, card);
            if (_use != null) _use.Enabled = card != null;
        }

        void Accept()
        {
            if (_selected == null) return;
            DialogResult = DialogResult.OK;
            Close();
        }

        /// <summary>
        /// The keyboard chooses a card: Up and Down the one above or below the chosen one, Home and
        /// End the first and the last, wherever the focus is in the gallery, the card brought into sight; Enter uses it
        /// (OkButton). The cards took the mouse alone - Tab walked "Use this one" and Cancel - and the keyboard could
        /// accept only the card chosen at the start.
        /// </summary>
        protected override bool ProcessDialogKey(Keys keyData)
        {
            int at = _cards.IndexOf(_selected), to = -1;
            switch (keyData)
            {
                case Keys.Up: to = Math.Max(0, at - 1); break;
                case Keys.Down: to = Math.Min(_cards.Count - 1, at + 1); break;
                case Keys.Home: to = 0; break;
                case Keys.End: to = _cards.Count - 1; break;
            }
            if (to < 0 || _cards.Count == 0) return base.ProcessDialogKey(keyData);
            Select(_cards[to]);
            _host.BringIntoSight(_cards[to]);
            return true;
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); LayoutControls(); }

        void LayoutControls()
        {
            if (_host == null || _use == null) return;
            int pad = Theme.S(12), gap = Theme.S(8);
            int w = ClientSize.Width, h = ClientSize.Height;
            if (w < 160 || h < 160) return;
            int by = h - pad - _use.Height;
            _cancel.Location = new Point(w - pad - _cancel.Width, by);
            _use.Location = new Point(_cancel.Left - gap - _use.Width, by);
            int top = gap;
            _host.SetBounds(pad, top, w - pad * 2, Math.Max(40, by - gap - top));
            int cw = _host.ContentWidth - Theme.S(4), y = 0;
            foreach (PackageCard c in _cards)
            {
                c.Width = cw;   // a card lays itself out for its width and takes the height it needs
                c.Location = new Point(0, y);
                y = c.Bottom + gap;
            }
            _host.Content.Height = Math.Max(1, y - gap);
            _host.UpdateScroll();
        }
    }

    /// <summary>One device package in the gallery: its name and version, why it fits, the pictures of its zones. Clicking it chooses it.</summary>
    sealed class PackageCard : Panel
    {
        public readonly Package Package;
        readonly DarkLabel _name, _fits, _why;
        readonly List<LedViewBase> _views = new List<LedViewBase>();
        readonly List<ZoneInfo> _zones = new List<ZoneInfo>();
        bool _selected, _hover;
        int _laidOutWidth = -1;
        // the previous left click on the card (Ticks.Now, card coordinates): a double-click on a label (Hook)
        bool _clickArmed;
        long _clickTick;
        Point _clickAt;

        public event EventHandler Chosen, DoubleChosen;

        /// <summary>That a package may be this laptop's, or "": no more than "may", the list of laptops is the makers' and can be wrong.</summary>
        internal static string Fits(Package p, MachineIdentity machine, bool likely)
        {
            return Recognition.Score(p, machine) == 0 && !likely ? "" : HardwareText.HasKeyboard(p) ? L.T("This keyboard may be compatible with your laptop") : L.T("These lights may be compatible with your laptop");
        }

        /// <summary>machine, controller: the laptop, and the controller the package is for (null: none is known). likely: it goes by the controller, though it names no laptop.</summary>
        public PackageCard(Package p, MachineIdentity machine, FoundController controller, string why, bool likely = false)
        {
            Package = p;
            BackColor = Theme.Panel;
            Cursor = CursorShape.Hand;
            _name = new DarkLabel(); _name.Bold = true; _name.AutoSize = false; _name.Text = p.DisplayName(L.Code);
            _fits = new DarkLabel(); _fits.AutoSize = false; _fits.Dim = true;
            string fits = Fits(p, machine, likely);
            _fits.Text = fits.Length > 0 ? "(" + fits + ")" : "";
            _why = new DarkLabel(); _why.AutoSize = false; _why.Wrap = true; _why.Muted = true; _why.Text = why;
            Controls.Add(_name); Controls.Add(_fits); Controls.Add(_why);
            List<object> zs = PackageJson.GetArray(p.Manifest, "zones");
            if (zs != null)
                foreach (object o in zs)
                {
                    var zd = o as Dictionary<string, object>;
                    string zid = zd != null ? PackageJson.GetString(zd, "id") : null;
                    if (zid == null) continue;
                    // a logo that other laptops of the package have stood under this one's keyboard, a green ball that meant nothing
                    if (!DeviceManager.IsHere(zd, machine, controller)) continue;
                    string err;
                    ZoneInfo z = DevicePackages.Zone(p, zid, null, out err);
                    if (z == null) continue;
                    LedViewBase v = ZoneViews.Create(z);
                    v.Interactive = false;   // a picture here (and no tab stop: LedViewBase.Interactive)
                    v.BackColor = Theme.Panel;
                    // a rainbow across the zone by each LED's place: the shape of the lights shows at a glance
                    // - or in the one color it has
                    var rgb = new byte[z.Leds.Length * 3];
                    int[] own = DevicePackages.FixedColor(z);
                    for (int i = 0; i < z.Leds.Length; i++)
                        if (own != null) for (int c = 0; c < 3; c++) rgb[i * 3 + c] = (byte)own[c];
                        else ColorMath.HsvToRgb(z.Leds[i].X * 300.0, 1.0, 1.0 - z.Leds[i].PY * 0.45, rgb, i * 3);
                    v.SetFrame(rgb);
                    _views.Add(v); _zones.Add(z);
                    Controls.Add(v);
                }
            // a click anywhere on the card - its texts and pictures too - chooses it
            foreach (Control c in Controls) { c.Cursor = CursorShape.Hand; Hook(c); }
            Hook(this);
        }

        void Hook(Control c)
        {
            c.MouseClick += delegate(object s, MouseEventArgs e)
            {
                EventHandler h = Chosen; if (h != null) h(this, EventArgs.Empty);
                if (e.Button != MouseButtons.Left) return;
                // A double-click on the name or the text accepts the package as one on the pictures does.
                // The labels are DarkControls, which switch the standard double-click off so that
                // every press counts: the second press of a fast pair reaches them as a second CLICK, and their
                // MouseDoubleClick never came - a double-click on the card's name only chose it. So a second click close
                // to the first in time and place is taken as the double-click Windows would have reported. (The card
                // and the pictures keep the standard style: their second press arrives below, never here.)
                Point at = ReferenceEquals(c, this) ? e.Location : new Point(c.Left + e.X, c.Top + e.Y);   // card coordinates
                long now = Ticks.Now;
                Size near = new Size(Application.DoubleClickSize, Application.DoubleClickSize);
                if (_clickArmed && Ticks.Since(_clickTick, now) <= Application.DoubleClickTime   // (a click 24.9 to 49.7 days old read as a moment ago)
                    && Math.Abs(at.X - _clickAt.X) <= near.Width / 2 && Math.Abs(at.Y - _clickAt.Y) <= near.Height / 2)
                {
                    _clickArmed = false;
                    RaiseDoubleChosen();
                    return;
                }
                _clickArmed = true; _clickTick = now; _clickAt = at;
            };
            c.MouseDoubleClick += delegate(object s, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                _clickArmed = false;   // a third quick press starts a new pair
                RaiseDoubleChosen();
            };
            c.MouseEnter += delegate { if (!_hover) { _hover = true; Invalidate(); } };
            c.MouseLeave += delegate { if (_hover && !ClientRectangle.Contains(PointToClient(Application.MousePosition))) { _hover = false; Invalidate(); } };
        }

        void RaiseDoubleChosen() { EventHandler h = DoubleChosen; if (h != null) h(this, EventArgs.Empty); }

        public bool Selected
        {
            get { return _selected; }
            set { if (_selected == value) return; _selected = value; Invalidate(); }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (Width == _laidOutWidth || Width < 80) return;
            _laidOutWidth = Width;
            int pad = Theme.S(12), w = Width - pad * 2, y = pad;
            int name = Math.Min(w, UiUtil.Measure(_name.Text, _name.TextFont).Width + Theme.S(4)), fits = _fits.Text.Length > 0 ? UiUtil.Measure(_fits.Text, _fits.TextFont).Width + Theme.S(4) : 0;
            _name.SetBounds(pad, y, name, Theme.S(24));
            if (fits > 0 && name + Theme.S(6) + fits > w) y = _name.Bottom;   // (a narrow card: under the name)
            _fits.SetBounds(y == _name.Top ? _name.Right + Theme.S(6) : pad, y, Math.Min(fits, w), fits > 0 ? Theme.S(24) : 0);
            y = Math.Max(_name.Bottom, _fits.Bottom) + Theme.S(2);
            if (_why.Text.Length > 0)
            {
                int wh = UiUtil.MeasureWrap(_why.Text, Theme.Font(_why.FontPx), w).Height + Theme.S(2);
                _why.SetBounds(pad, y, w, wh); y = _why.Bottom + Theme.S(8);
            }
            else { _why.SetBounds(pad, y, w, 0); y += Theme.S(6); }
            for (int i = 0; i < _views.Count; i++)
            {
                int h = Math.Min(ControllerPanel.ViewHeight(_zones[i], w), Theme.S(180));
                _views[i].SetBounds(pad, y, w, h);
                y += h + Theme.S(6);
            }
            Height = y + pad - Theme.S(6);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            var r = new RectangleF(1f, 1f, Width - 2, Height - 2);
            Theme.FillRoundRect(g, r, Theme.SF(8), Theme.Panel);
            Color edge = _selected ? Theme.Accent : (_hover ? Theme.BorderLight : Theme.Border);
            Theme.DrawRoundRect(g, r, Theme.SF(8), edge, _selected ? Theme.SF(2) : Theme.SF(1));
        }
    }
}
