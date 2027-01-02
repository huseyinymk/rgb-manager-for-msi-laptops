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
    /// The dialog of one list of the Shortcut guide: the keys that have to be held, the keys that light with them -
    /// clicked on the keyboard's own picture, which shows them as the guide will -, their color, and the program the list is
    /// for (none: every program). UI thread only.
    /// </summary>
    public static class ShortcutDialog
    {
        /// <returns>the list, or null when cancelled</returns>
        public static ShortcutList Show(Control owner, ZoneInfo zone, ShortcutList list)
        {
            Func<ShortcutList> made;
            using (DialogPanel f = Build(zone, list, out made)) return ModalHost.Run(owner, f) == DialogResult.OK ? made() : null;
        }

        /// <summary>The dialog, and the list as it stands in it (the UI shots and the self-test open it without waiting for an answer).</summary>
        public static DialogPanel Build(ZoneInfo zone, ShortcutList list, out Func<ShortcutList> made)
        {
            var f = new DialogPanel(); f.Title = L.T("Shortcuts");
            int pad = Theme.S(20), w = Theme.S(820), gap = Theme.S(8), iw = w - pad * 2;
            ShortcutList now = ShortcutList.From(list.ToObject()) ?? new ShortcutList();

            DarkLabel hl = Caption(f, L.T("Held keys"), pad, pad);
            var held = new ToggleSwitch[ShortcutListEditor.Names.Length]; int x = pad;
            for (int n = 0; n < held.Length; n++)
            {
                held[n] = new ToggleSwitch(ShortcutListEditor.Names[n]); held[n].SwitchFirst = true; held[n].SetCheckedSilent((now.Held & 1 << n) != 0);
                held[n].Location = new Point(x, hl.Bottom + Theme.S(4)); x += held[n].Width + Theme.S(24);
                Explain.Set(held[n], L.T("Held keys"), L.T("The keys that have to be held, all of them together, for this list to light."));
                f.Controls.Add(held[n]);
            }

            LedViewBase view = ZoneViews.Create(zone);
            view.SetBounds(pad, held[0].Bottom + gap, iw, Theme.S(290)); view.BackColor = f.BackColor;
            Explain.Set(view, L.T("Keys that light"), L.T("Click the keys that light; a second click takes one out, a drag adds several."));
            f.Controls.Add(view);
            var ctx = new RenderContext(); ctx.Leds = view.Leds; ctx.Zone = zone;
            int[] usages = EffectSupport.KeyUsages(ctx); var rgb = new byte[view.Leds.Length * 3];

            DarkLabel cl = Caption(f, L.T("Color"), pad, view.Bottom + gap);
            var color = new ColorSwatch(); color.Size = Theme.SZ(120, 30); color.Location = new Point(pad, cl.Bottom + Theme.S(4)); color.SetColorSilent(Theme.FromHex(now.Color, Color.White)); f.Controls.Add(color);
            Explain.Set(color, L.T("Color"), L.T("The color of this list's keys."));
            int px = color.Right + Theme.S(20), pw = (w - pad - px - gap) / 2;
            DarkLabel pl = Caption(f, L.T("Only while this program is in front"), px, cl.Top);
            var program = new DarkTextBox(); program.Placeholder = L.T("every program"); program.Text = now.Program; program.SetBounds(px, color.Top, pw, color.Height); f.Controls.Add(program);
            Explain.Set(program, pl.Text, L.T("For example blender.exe. Empty: in every program."));
            var pick = new DropDown(); pick.Placeholder = L.T("…or pick a running program"); pick.SetBounds(program.Right + gap, color.Top, pw, color.Height);
            List<string> running = RuleDialog.RunningPrograms(); pick.Items = running.ToArray();
            pick.SelectedIndexChanged += delegate { if (pick.SelectedIndex >= 0) program.Text = running[pick.SelectedIndex]; };
            Explain.Set(pick, L.T("Pick a running program"), L.T("The programs with a window open now."));
            f.Controls.Add(pick);

            // the picture as the guide will light it
            Action show = delegate
            {
                int[] lit = EffectParams.ParseHex(now.Color);
                for (int i = 0; i < usages.Length; i++)
                {
                    int bit = ShortcutGuideEffect.BitOf(usages[i]);
                    ColorMath.Set(rgb, i * 3, (now.Held & bit) != 0 ? HeldColor : now.Keys.Contains(usages[i]) ? lit : Unlit, 1.0);
                }
                view.SetFrame(rgb);
            };
            Action<int, bool> turn = delegate(int id, bool add)
            {
                int i = Array.FindIndex(view.Leds, l => l.Id == id);
                if (i < 0 || usages[i] <= 0) return;
                int n = ModifierOf(ShortcutGuideEffect.BitOf(usages[i]));
                if (n >= 0) { if (!add) held[n].Toggle(); }   // a click on Ctrl in the picture is one on its switch
                else if (!now.Keys.Remove(usages[i]) || add) now.Keys.Add(usages[i]);
            };
            view.LedClicked += delegate(object s, LedClickEventArgs e) { turn(e.Id, false); view.ClearSelection(); show(); };
            view.MouseUp += delegate
            {
                // a band: its keys once it is let go, not the ones it passed over - after the view has taken the release itself
                view.BeginInvoke(delegate
                {
                    if (view.Selected.Count == 0) return;   // (a click: taken above)
                    foreach (int id in new List<int>(view.Selected)) turn(id, true);
                    view.ClearSelection(); show();
                });
            };
            foreach (ToggleSwitch t in held) t.CheckedChanged += delegate
            {
                now.Held = 0;
                for (int n = 0; n < held.Length; n++) if (held[n].Checked) now.Held |= 1 << n;
                show();
            };
            EventHandler colored = delegate { now.Color = Theme.ToHex(color.Color); show(); };
            color.ColorChanged += colored; color.ColorCommitted += colored;
            show();

            var ok = new DarkButton(L.T("Save")); ok.Primary = true;
            var cancel = new DarkButton(L.T("Cancel"));
            int by = color.Bottom + Theme.S(20);
            cancel.Location = new Point(w - pad - cancel.Width, by); ok.Location = new Point(cancel.Left - gap - ok.Width, by);
            f.Controls.Add(ok); f.Controls.Add(cancel);
            f.Size = new Size(w, by + ok.Height + pad); f.OkButton = ok; f.FirstFocus = held[0];
            ok.Click += delegate
            {
                string problem = now.Held == 0 ? L.T("Choose at least one key to hold.") : now.Keys.Count == 0 ? L.T("Choose the keys that light.") : null;
                if (problem != null) { Dialogs.Message(f, f.Title, problem); return; }
                f.DialogResult = DialogResult.OK; f.Close();
            };
            cancel.Click += delegate { f.DialogResult = DialogResult.Cancel; f.Close(); };
            made = delegate { now.Program = program.Text.Trim(); return now; };
            return f;
        }

        static readonly int[] HeldColor = { 255, 128, 0 }, Unlit = { 10, 10, 10 };

        static int ModifierOf(int bit)
        {
            for (int n = 0; n < ShortcutListEditor.Names.Length; n++) if (bit == 1 << n) return n;
            return -1;
        }

        static DarkLabel Caption(Control f, string text, int x, int y)
        {
            var l = new DarkLabel(); l.Text = text; l.Dim = true; l.Location = new Point(x, y);
            f.Controls.Add(l);
            return l;
        }
    }
}
