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
    /// Start page: one clickable card per lighting zone of this laptop (the zones recognition found) with a live
    /// virtual copy of the zone. A zone whose device has not shown up in this session has no card
    /// (RgbAppContext.ZonePresent: a zone comes with its controller - e.g. the reference machine's bar and
    /// logo); the cards that are shown share the page by weight (a keyboard more than a strip).
    /// </summary>
    public class HomePage : PageBase
    {
        class DeviceCard
        {
            public ZoneInfo Zone;
            public Card Card;
            public StatusDot Status;
            public DarkLabel Summary;
            public LedViewBase View;
            public double Weight;
            public bool Present = true;   // the zone exists on this laptop (its card is shown)
            public DeviceDesign Design;   // the zone's design as the card last read it (RefreshCard): what it follows for its brightness
            public int BrightnessPct = -1;   // the brightness the card's text names, in percent (UpdatePreview makes the text again when it moves)
        }

        readonly DeviceCard[] _cards;
        readonly Action _triggersHandler;   // App.TriggersChanged: the summaries follow the triggers
        readonly DarkLabel _empty;   // no zone to show: no controller found yet, or none the app knows

        /// <summary>Raised when a card is clicked.</summary>
        public event Action<string> DeviceSelected;   // the zone id

        public HomePage(RgbAppContext app) : base(app)
        {
            // a card for every zone of the loop, in its order (recognition's: on the reference machine keyboard, bar, logo)
            List<ZoneInfo> zones = App.Loop.Zones;
            _cards = new DeviceCard[zones.Count];
            for (int i = 0; i < zones.Count; i++) _cards[i] = MakeCard(zones[i], ZoneText.Card(zones[i]), ZoneViews.Create(zones[i]), WeightOf(zones[i]));
            _empty = new DarkLabel(); _empty.AutoSize = false; _empty.Wrap = true; _empty.Dim = true; _empty.TextAlign = ContentAlignment.MiddleCenter; _empty.Visible = false;
            _empty.Text = L.T("No lighting hardware found on this laptop yet.");
            Controls.Add(_empty);
            // the summaries name what plays right now: they follow the triggers (timer / power threads → UI thread)
            _triggersHandler = delegate { UiUtil.Invoke(this, delegate { if (!IsDisposed && IsPageVisible) RefreshInfo(); }); };
            App.TriggersChanged += _triggersHandler;
            RefreshInfo();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _triggersHandler != null) App.TriggersChanged -= _triggersHandler;
            base.Dispose(disposing);
        }

        /// <summary>UI shots: the pointer "comes over" / "leaves" the card of the zone with this id.</summary>
        public void TestHoverCard(string zoneId, bool on) { foreach (DeviceCard dc in _cards) if (dc.Zone.Id == zoneId) dc.Card.TestHover(on); }

        const double BarWeight = 2.1;

        /// <summary>How much of the page a zone's card takes: a keyboard the most, a matrix, a single light, a strip less.</summary>
        static double WeightOf(ZoneInfo zone)
        {
            if (DevicePackages.Look(zone) == PackageValidator.LookTouchPad) return 2.9;
            switch (zone.Type)
            {
                case ZoneType.Strip: return BarWeight;
                case ZoneType.Point: return 2.9;
                case ZoneType.Matrix: return 3.2;
                default: return 4.5;
            }
        }

        /// <summary>The live view on a zone's card, or null when the zone has no card: its picture is what travels to and from the zone's page (PageTransition).</summary>
        public LedViewBase ViewOf(string zoneId)
        {
            foreach (DeviceCard dc in _cards) if (dc.Zone.Id == zoneId) return dc.Present ? dc.View : null;
            return null;
        }

        DeviceCard MakeCard(ZoneInfo zone, string title, LedViewBase view, double weight)
        {
            var dc = new DeviceCard();
            dc.Zone = zone;
            string zoneId = zone.Id;
            dc.Weight = weight;
            dc.Card = new Card();
            dc.Card.Title = title;
            dc.Card.Clickable = true;
            dc.Card.Click += delegate { Select(zoneId); };
            Explain.Set(dc.Card, title, L.T("What this zone shows now. Click to open its page."));

            dc.Status = new StatusDot();
            dc.Status.Kind = StatusKind.Muted;
            dc.Status.Text = L.T("Checking…");
            dc.Status.Click += delegate { Select(zoneId); };
            Explain.Set(dc.Status, L.T("Connection"), !OperatingSystem.IsWindows() ? L.T("Green: the controller answers. Red: it was not found, or the app may not use it (rmfml udev). Orange: a write failed, the app tries again.") : L.T("Green: the controller answers. Red: it was not found. Orange: a write failed, the app tries again."));
            dc.Card.Controls.Add(dc.Status);

            dc.Summary = new DarkLabel();
            dc.Summary.Dim = true;
            dc.Summary.AutoSize = false;
            dc.Summary.Click += delegate { Select(zoneId); };
            Explain.Set(dc.Summary, L.T("What plays now"), L.T("The top effect, the number of layers, the brightness and the triggers."));
            dc.Card.Controls.Add(dc.Summary);

            dc.View = view;
            dc.View.Interactive = false;
            // no LED numbers under a strip on the small card (ShowLabels is the strip view's alone; a keyboard draws
            // its legends as part of its picture whatever it says)
            dc.View.ShowLabels = false;
            dc.View.Tight = true;
            dc.View.BackColor = Theme.Panel;
            dc.View.Cursor = CursorShape.Hand;
            dc.View.Click += delegate { Select(zoneId); };
            dc.Card.Controls.Add(dc.View);
            dc.Card.TrackChildHover(dc.Status); dc.Card.TrackChildHover(dc.Summary); dc.Card.TrackChildHover(dc.View);

            Controls.Add(dc.Card);
            return dc;
        }

        void Select(string zoneId)
        {
            Action<string> h = DeviceSelected;
            if (h != null) h(zoneId);
        }

        // ------------------------------------------------------------------ layout

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutCards();
        }

        public override void Relayout()
        {
            foreach (DeviceCard dc in _cards) dc.Card.Padding = Theme.PD(12);
            LayoutCards();
            base.Relayout();
        }

        void LayoutCards()
        {
            // only the zones this laptop has: a hidden card keeps no room
            var shown = new List<DeviceCard>(_cards.Length);
            foreach (DeviceCard dc in _cards) if (dc.Present) shown.Add(dc);
            _empty.Visible = shown.Count == 0;
            if (shown.Count == 0)
            {
                int ew = Math.Min(ClientSize.Width - Theme.S(48), Theme.S(640));
                if (ew > 50) _empty.SetBounds((ClientSize.Width - ew) / 2, ClientSize.Height / 3, ew, Theme.S(64));
                return;
            }
            int pad = Theme.S(16), gap = Theme.S(12);
            int w = ClientSize.Width - pad * 2;
            int h = ClientSize.Height - pad * 2 - gap * (shown.Count - 1);
            if (w < 50 || h < 50) return;
            double total = 0;
            foreach (DeviceCard dc in shown) total += dc.Weight;
            // a bar is as wide as its height lets it be: below this height of its card it is too small to be read, so there the others share what is left
            int least = Theme.S(120);
            bool low = h * BarWeight / total < least;
            if (low) foreach (DeviceCard dc in shown) if (dc.Weight == BarWeight) { h -= least; total -= BarWeight; }
            int y = pad;
            for (int i = 0; i < shown.Count; i++)
            {
                DeviceCard dc = shown[i];
                int ch = i == shown.Count - 1 ? (pad + ClientSize.Height - pad) - y - pad : low && dc.Weight == BarWeight ? least : (int)(h * dc.Weight / total);
                if (ch < Theme.S(80)) ch = Theme.S(80);
                dc.Card.SetBounds(pad, y, w, ch);
                LayoutCard(dc);
                y += ch + gap;
            }
        }

        /// <summary>Shows the cards of the zones this laptop has (a zone comes with its controller, which may show up after the start - e.g. the reference machine's bar and logo); true when that changed.</summary>
        bool SyncZones()
        {
            bool changed = false;
            foreach (DeviceCard dc in _cards)
            {
                bool present = App.ZonePresent(dc.Zone.Id);
                if (present == dc.Present) continue;
                // own flag, not Card.Visible: inside a hidden window (tray start) a control's Visible always reads false
                dc.Present = present; dc.Card.Visible = present; changed = true;
            }
            if (changed) LayoutCards();
            return changed;
        }

        void LayoutCard(DeviceCard dc)
        {
            Card c = dc.Card;
            Padding p = c.Padding;
            int top = p.Top + Theme.S(26);
            int innerW = c.Width - p.Horizontal;
            dc.Status.Location = new Point(c.Width - p.Right - dc.Status.Width, p.Top + Theme.S(2));
            dc.Summary.SetBounds(p.Left, top, innerW, Theme.S(20));
            int vy = top + Theme.S(24);
            int vh = c.Height - vy - p.Bottom;
            if (vh < 10) vh = 10;
            dc.View.SetBounds(p.Left, vy, innerW, vh);
        }

        // ------------------------------------------------------------------ data

        void RefreshInfo()
        {
            SyncZones();
            foreach (DeviceCard dc in _cards) RefreshCard(dc);
        }

        /// <summary>The card at the top of the page: the first zone this laptop has (the keyboard, on a laptop that has one).</summary>
        DeviceCard FirstShown()
        {
            foreach (DeviceCard dc in _cards) if (dc.Present) return dc;
            return null;
        }

        void RefreshCard(DeviceCard dc)
        {
            if (!dc.Present) return;
            DeviceStatus st = App.ZoneStatus(dc.Zone.Id);
            switch (st)
            {
                case DeviceStatus.Connected: dc.Status.Kind = StatusKind.Ok; dc.Status.Text = L.T("Connected"); break;
                case DeviceStatus.Error: dc.Status.Kind = StatusKind.Warn; dc.Status.Text = L.T("Error"); break;
                default: dc.Status.Kind = StatusKind.Danger; dc.Status.Text = RgbAppContext.RightsOf(App.Loop.DeviceOf(dc.Zone.Id)).Length > 0 ? L.T("Needs administrator rights") : L.T("Not found"); break;
            }
            DeviceDesign d = App.GetDesign(dc.Zone.Id);
            dc.Design = d;
            string text;
            // what the eye sees: the topmost enabled layer that covers the whole device (masked layers on top of
            // it are per-key overrides); when no layer covers everything, the topmost enabled one
            Layer top = null, topAny = null;
            int enabled = 0, ledCount = dc.View.Leds.Length;
            ICollection<string> active = App.ActiveGroups;
            List<Layer> leaves = d.Flatten();
            foreach (Layer l in leaves)
            {
                bool over;
                if (l == null || !l.Enabled || l.PaintsNothing || !PlaysNow(d, l, active, out over)) continue;   // what plays right now (a layer on no key shows nothing)
                enabled++;
                topAny = l;
                if (EffectRegistry.Get(l.EffectId) is ISelfShowing) continue;   // only there at times (the volume meter): not what the eye sees on the zone
                if (l.CoversAll || (l.Mask != null && ledCount > 0 && l.Mask.Count >= ledCount)) top = l;
            }
            if (top == null) top = topAny;
            bool oneColor = DevicePackages.FixedColor(dc.Zone) != null;   // no layers there: its brightness is all there is to say
            if (!d.Enabled) text = L.T("Disabled");
            else if (oneColor) text = "";
            else if (top == null) text = IdleText(d, leaves, active);
            else
            {
                text = EffectRegistry.Summarize(top);
                int extra = enabled - 1;
                if (extra > 0) text += "  + " + L.Count(extra, "1 layer", "{0} layers");
            }
            double brightness = CardBrightness(d, App.MasterBrightness, ScreenLevel);
            dc.BrightnessPct = Percent(brightness);
            text += (text.Length > 0 ? "   ·   " : "") + BrightnessText(brightness);
            string triggers = oneColor ? "" : TriggersSummary(d);
            if (triggers.Length > 0) text += "   ·   " + triggers;
            // on the first card shown (it was the keyboard's - a machine without a keyboard zone never said it)
            if (App.IsAutoProfile && dc == FirstShown()) text += "   ·   " + L.T("profile by app rule");
            dc.Summary.Text = text;
            dc.Status.Location = new Point(dc.Card.Width - dc.Card.Padding.Right - dc.Status.Width, dc.Card.Padding.Top + Theme.S(2));
        }

        /// <summary>
        /// "Brightness 80%" on a zone's card ("Parlaklık %80"): one text with the value as the language writes it (L.Num).
        /// It was "80 %" in every language. The loop self-test reads it in English and Turkish.
        /// </summary>
        static string BrightnessText(double brightness)
        {
            return L.F("Brightness {0}", L.Num(Percent(brightness), "0", "%"));
        }

        /// <summary>A brightness of 0..1 in whole percent, as the card names it.</summary>
        static int Percent(double brightness) { return (int)Math.Round(brightness * 100); }

        /// <summary>
        /// The brightness a zone's card names: what the zone is lit at - the value its page's slider
        /// shows (PageBase.FollowedBrightness: the main brightness or the screen's while the zone follows one, as a zone does
        /// by default; its own otherwise), and none while the lights are off (a main brightness of 0 darkens every zone, as
        /// RenderLoop.Effective has it). The card said the zone's own stored value whatever the zone followed: "Brightness
        /// 100%" with the main slider at 40 % or the lights off. Static: the loop self-test reads it.
        /// </summary>
        static double CardBrightness(DeviceDesign d, double master, Func<double> screen)
        {
            return master <= 0.005 ? 0 : FollowedBrightness(d, master, screen);
        }

        /// <summary>
        /// The card's text when layers exist but none plays right now (layers inside triggers only, say): how many could
        /// play and for which triggers, not "No layers". Only a layer whose groups are all switched
        /// on counts, and only such a trigger is named: every switched-on layer counted and every trigger around it was
        /// named, switched on or not - a sequence switched off by its eye read "No layer for now (2 layers for: )", a
        /// switched-off trigger was named although the triggers after it (TriggersSummary) leave it out.
        /// A sequence that has played once and is over - its "Stop" after the last step - is said as
        /// such, the reason nothing plays (PlaysNow: active is what the engine says plays); and layers that wait for no
        /// trigger at all (the other steps of a sequence whose step now shows nothing) are counted without the "for:" and
        /// its empty list of names. Both read "No layer for now (2 layers for: )".
        /// </summary>
        static string IdleText(DeviceDesign d, List<Layer> leaves, ICollection<string> active)
        {
            var names = new List<string>(); int total = 0;
            bool over = false;
            foreach (Layer l in leaves)
            {
                if (l == null || !l.Enabled || l.PaintsNothing || !GroupsEnabled(d, l)) continue;   // (a layer on no key never shows)
                total++;
                bool done;
                PlaysNow(d, l, active, out done);
                if (done) over = true;
                foreach (Layer t in d.AncestorsOf(l.Id)) { if (!t.IsTrigger) continue; string n = TriggerText(t); if (!names.Contains(n)) names.Add(n); }   // a sequence is no condition
            }
            if (total == 0) return L.T("No layers");
            if (over) return L.T("No layer for now (a sequence that has played once)");
            string count = L.Count(total, "1 layer", "{0} layers");
            return names.Count == 0 ? L.F("No layer for now ({0})", count) : L.F("No layer for now ({0} for: {1})", count, string.Join(", ", names.ToArray()));
        }

        /// <summary>true when every group the layer sits inside - trigger, sequence - is switched on: switched off, one takes its layers out.</summary>
        static bool GroupsEnabled(DeviceDesign d, Layer l)
        {
            foreach (Layer g in d.AncestorsOf(l.Id)) if (!g.Enabled) return false;
            return true;
        }

        /// <summary>
        /// true when the layer plays right now: every group it sits inside is switched on, every trigger above it is
        /// active, and inside a sequence it is the step whose turn it is (Layer.CurrentStep: a step a page pins, else the
        /// engine's, else - a design the engine does not run - the first), as the compositor lets it take part.
        /// (a SEQUENCE was asked for like a trigger - it is never in the active set, so none of its layers
        /// ever counted and the card of a zone with a sequence said "No layer for now".) The
        /// one rule of "plays now" for the start page's cards and the zone page's strip (DevicePage.ShownNow): the strip
        /// asked no sequence ("a sequence always has one of its steps showing"), and said "Now: Normal lighting" over a zone
        /// a sequence that had played once left dark. over: the layer does not play because a sequence above it, which
        /// everything above it lets through, has played once and is over - the engine runs it and gives it no step
        /// (Layer.PlayOnce, "Stop" after the last step).
        /// </summary>
        internal static bool PlaysNow(DeviceDesign d, Layer l, ICollection<string> active, out bool over)
        {
            over = false;
            List<Layer> path = d.AncestorsOf(l.Id);   // outermost first
            for (int i = 0; i < path.Count; i++)
            {
                Layer t = path[i];
                if (!t.Enabled) return false;
                if (t.IsTrigger) { if (!active.Contains(t.Id)) return false; }
                else if (t.IsSequence)
                {
                    Layer step = Layer.CurrentStep(t, active);
                    if (step == null && t.PlayOnce && active.Contains(Layer.StepKey(t.Id))) { over = true; return false; }
                    if (!ReferenceEquals(step, i + 1 < path.Count ? path[i + 1] : l)) return false;
                }
            }
            return true;
        }

        /// <summary>UI shots: a zone whose only content is a sequence of two layers - which of them the card counts as playing (the step whose turn it is, and only that one).</summary>
        internal static string TestSequencePlays()
        {
            var d = new DeviceDesign();
            Layer seq = Layer.NewSequence();
            var a = new Layer(); a.EffectId = "static"; var b = new Layer(); b.EffectId = "static";
            seq.ChildList.Add(a); seq.ChildList.Add(b);
            d.Layers.Add(seq);
            AppStore.NormalizeDesign(d);
            var none = new List<string>();
            Layer step = Layer.CurrentStep(seq, none);
            bool over;
            bool first = PlaysNow(d, step, none, out over), other = PlaysNow(d, ReferenceEquals(step, a) ? b : a, none, out over);
            return "the step whose turn it is " + (first ? "plays" : "DOES NOT PLAY") + ", the other one " + (other ? "PLAYS TOO" : "does not");
        }

        /// <summary>Translated label of a trigger: its name, else its conditions ("App start + Plugged in").</summary>
        public static string TriggerText(Layer t)
        {
            // the engine's one label (TriggerKinds.Label) in the app's words: each condition's phrase
            // and its number with the unit through the language pack (whole phrases, the language's decimal
            // mark - L.Numbers), a choice as TriggerEditor.ChoiceText shows it (a signal's value by its driver's name). It
            // was the same switch over the parameter kinds written out here a second time.
            return TriggerKinds.Label(t, L.T, TriggerEditor.ChoiceText, L.Numbers, L.Code);
        }

        /// <summary>
        /// "App start 3 s · No input for 10 min" — the triggers this device has, top-level first: switched on, inside
        /// groups that are switched on, each with its run when it is a number of passes or of seconds
        /// (TriggerEditor.RunAmount). A trigger inside a switched-off group was listed. (Static: the loop
        /// self-test reads it in English and Turkish.)
        /// </summary>
        static string TriggersSummary(DeviceDesign d)
        {
            var sb = new System.Text.StringBuilder();
            if (d == null) return "";
            foreach (Layer t in d.AllLayers())
            {
                if (!t.IsTrigger || !t.Enabled || !GroupsEnabled(d, t)) continue;
                if (sb.Length > 0) sb.Append(" · ");
                sb.Append(TriggerText(t));
                string run = TriggerEditor.RunAmount(t);
                if (run.Length > 0) sb.Append(' ').Append(run);
            }
            return sb.ToString();
        }

        public override void UpdatePreview()
        {
            RenderLoop loop = App.Loop;
            double master = App.MasterBrightness;
            foreach (DeviceCard dc in _cards)
            {
                if (!dc.Present) continue;
                PreviewFrame f = loop.GetPreview(dc.Zone.Id);
                if (f != null && f.Rgb != null) dc.View.SetFrame(f.Rgb);
                // the brightness the card names moves with the header's slider, a hotkey, the tray, the
                // schedule or the screen's keys, and the screen's tells the app nothing: it is looked at with every preview
                // frame, as the zone page's slider is (DevicePage.SyncBrightnessSlider), and the text is made again when its
                // percent changed. (The card said its value once, when the triggers or the design changed.)
                if (dc.Design != null && Percent(CardBrightness(dc.Design, master, ScreenLevel)) != dc.BrightnessPct) RefreshCard(dc);
            }
        }

        protected override void OnPageShown() { RefreshInfo(); }
        public override void OnDeviceStatusChanged() { RefreshInfo(); }
        public override void OnProfileChanged() { RefreshInfo(); }
        public override void OnDesignChanged(string zoneId) { foreach (DeviceCard dc in _cards) if (dc.Zone.Id == zoneId) RefreshCard(dc); }
    }
}
