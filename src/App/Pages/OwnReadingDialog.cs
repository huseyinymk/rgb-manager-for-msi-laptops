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
    /// The EC dump tool's "A reading of its own": what a byte of the laptop's memory is when it is none of the
    /// standard signals - its name, whether it is a number, a switch or a choice, and the number's unit and range or the
    /// choice's values. The map being made declares it (EcMapDraft.Own), so a sensor or a switch that only this laptop has
    /// reaches the triggers, the gauge and the keys without a line of code. UI thread only.
    /// </summary>
    static class OwnReadingDialog
    {
        static readonly ReadingKind[] Kinds = { ReadingKind.Number, ReadingKind.YesNo, ReadingKind.Choice };

        /// <param name="taken">ids the map's readings have already</param>
        /// <returns>the reading, or null when cancelled</returns>
        public static Reading Show(Control owner, ICollection<string> taken)
        {
            Func<Reading> made;
            using (DialogPanel f = Build(taken, out made)) return ModalHost.Run(owner, f) == DialogResult.OK ? made() : null;
        }

        /// <summary>The dialog, and what it made once it closed with OK (the UI shots show it without waiting for an answer).</summary>
        internal static DialogPanel Build(ICollection<string> taken, out Func<Reading> made)
        {
            var f = new DialogPanel();
            f.Title = L.T("A reading of its own");
            int pad = Theme.S(20), w = Theme.S(500), gap = Theme.S(8), iw = w - pad * 2;
            var intro = new DarkLabel(); intro.AutoSize = false; intro.Wrap = true; intro.Dim = true;
            intro.Text = L.T("For something this laptop has that is not in the list. The map brings it along: the trigger conditions and the Laptop reading effect then offer it under this name.");
            intro.SetBounds(pad, pad, iw, UiUtil.MeasureWrap(intro.Text, Theme.Body, iw).Height + Theme.S(4)); f.Controls.Add(intro);

            DarkLabel nl = Caption(f, L.T("Name, in English"), pad, intro.Bottom + gap);
            var name = new DarkTextBox(); name.Placeholder = L.F("for example: {0}", "Voltage regulator temperature"); name.SetBounds(pad, nl.Bottom + Theme.S(4), iw, Theme.S(28)); f.Controls.Add(name);
            Explain.Set(name, L.T("Name"), L.T("Its name in the conditions and on the pages, in English."));
            DarkLabel kl = Caption(f, L.T("What it is"), pad, name.Bottom + Theme.S(12));
            var kind = new DropDown(); kind.Items = new[] { L.T("A number (a temperature, a speed)"), L.T("On or off (a switch)"), L.T("One of several values (a mode)") };
            kind.SetSelectedIndexSilent(0); kind.SetBounds(pad, kl.Bottom + Theme.S(4), iw, Theme.S(32)); f.Controls.Add(kind);
            Explain.Set(kind, L.T("What it is"), L.T("A number, on or off, or one of several values."));

            // a number's unit and range, a choice's values: one or the other, in the same place
            int y = kind.Bottom + Theme.S(12);
            DarkLabel ul = Caption(f, L.T("Unit"), pad, y);
            var unit = new DarkTextBox(); unit.Placeholder = "°C"; unit.SetBounds(pad, ul.Bottom + Theme.S(4), Theme.S(90), Theme.S(28)); f.Controls.Add(unit);
            int x2 = unit.Right + Theme.S(16);
            DarkLabel lo = Caption(f, L.T("From"), x2, y);
            NumberBox min = Box(f, 0, x2, unit.Top);
            int x3 = min.Right + Theme.S(16);
            DarkLabel hi = Caption(f, L.T("To"), x3, y);
            NumberBox max = Box(f, 100, x3, unit.Top);
            Explain.Set(min, L.T("Range"), L.T("The lowest and the highest value it has in use."));
            Explain.Set(max, L.T("Range"), L.T("The lowest and the highest value it has in use."));
            DarkLabel vl = Caption(f, L.T("The values, separated by commas"), pad, y);
            var values = new DarkTextBox(); values.Placeholder = L.F("for example: {0}", "Hybrid, Discrete"); values.SetBounds(pad, vl.Bottom + Theme.S(4), iw, Theme.S(28)); f.Controls.Add(values);
            Explain.Set(values, L.T("The values"), L.T("The values it can have, in English. Name one read after each."));
            Action sync = delegate
            {
                ReadingKind k = Kinds[Math.Max(0, kind.SelectedIndex)];
                foreach (Control c in new Control[] { ul, unit, lo, min, hi, max }) c.Visible = k == ReadingKind.Number;
                vl.Visible = values.Visible = k == ReadingKind.Choice;
            };
            kind.SelectedIndexChanged += delegate { sync(); };
            sync();

            var ok = new DarkButton(L.T("Add")); ok.Primary = true;
            var cancel = new DarkButton(L.T("Cancel"));
            int by = unit.Bottom + Theme.S(18);
            cancel.Location = new Point(w - pad - cancel.Width, by);
            ok.Location = new Point(cancel.Left - gap - ok.Width, by);
            f.Controls.Add(ok); f.Controls.Add(cancel);
            f.Size = new Size(w, by + ok.Height + pad);
            f.OkButton = ok;
            f.FirstFocus = name;
            Reading result = null;
            ok.Click += delegate
            {
                ReadingKind k = Kinds[Math.Max(0, kind.SelectedIndex)];
                string problem = null;
                var names = new List<string>();
                foreach (string v in values.Text.Split(',')) if (v.Trim().Length > 0) names.Add(v.Trim());
                if (name.Text.Trim().Length == 0) problem = L.T("Give it a name.");
                else if (k == ReadingKind.Number && max.Value <= min.Value) problem = L.T("The range ends above where it begins.");
                else if (k == ReadingKind.Choice && names.Count < 2) problem = L.T("Name at least two values.");
                if (problem != null) { Dialogs.Message(f, f.Title, problem); return; }
                result = Reading.Make(k, name.Text, unit.Text, min.Value, max.Value, names, taken);
                f.DialogResult = DialogResult.OK; f.Close();
            };
            cancel.Click += delegate { f.DialogResult = DialogResult.Cancel; f.Close(); };
            made = delegate { return result; };
            return f;
        }

        static DarkLabel Caption(Control f, string text, int x, int y)
        {
            var l = new DarkLabel(); l.Text = text; l.Dim = true; l.Location = new Point(x, y);
            f.Controls.Add(l);
            return l;
        }

        static NumberBox Box(Control f, double value, int x, int y)
        {
            var b = new NumberBox(); b.Minimum = -100000; b.Maximum = 100000; b.Step = 1; b.Decimals = 1; b.Size = Theme.SZ(110, 28); b.Location = new Point(x, y);
            b.SetValueSilent(value);
            f.Controls.Add(b);
            return b;
        }
    }
}
