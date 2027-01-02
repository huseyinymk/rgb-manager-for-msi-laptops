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

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>Small UI helpers shared by every page and control. All members are UI-thread only unless noted.</summary>
    public static class UiUtil
    {

        /// <summary>
        /// The one kind of box that still comes when the mouse rests on something (what a thing does is
        /// told by the question mark alone): a text that is cut where it stands, whole. null = none.
        /// </summary>
        public static void SetHoverBox(Control c, string text) { HoverBox.Set(c, text); }

        /// <summary>A picture embedded in the exe (build.ps1 /resource), or null when it is not there.</summary>
        public static Bitmap LoadEmbeddedImage(string resourceName)
        {
            using (System.IO.Stream s = typeof(UiUtil).Assembly.GetManifestResourceStream(resourceName)) return s != null ? new Bitmap(s) : null;
        }

        /// <summary>
        /// Opens a web address in the user's browser. An app that runs with administrator rights must not start the
        /// browser itself - the browser would inherit those rights: Explorer, which runs as the user, opens it then.
        /// </summary>
        public static bool OpenUrl(string url)
        {
            if (string.IsNullOrEmpty(url) || !(url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("http://", StringComparison.OrdinalIgnoreCase))) return false;
            if (UiTest.Enabled) { UiTest.Opened = url; return true; }   // a made-up laptop opens no browser
            try
            {
                if (Installer.IsElevated) System.Diagnostics.Process.Start("explorer.exe", "\"" + url + "\"");
                else
                {
                    var psi = new System.Diagnostics.ProcessStartInfo(url);
                    psi.UseShellExecute = true;
                    System.Diagnostics.Process.Start(psi);
                }
                return true;
            }
            catch { return false; }
        }

        /// <summary>
        /// Where the controls and views write what went wrong: the app's log.txt (MainForm sets it before it makes a page);
        /// null = nowhere (a self-test that makes controls of its own). It was the zone views' own
        /// hook until then; Invoke writes to it too.
        /// </summary>
        public static Action<string> Log;

        /// <summary>A line to Log, when there is one; what the log does wrong is not this caller's. Any thread.</summary>
        public static void WriteLog(string line)
        {
            Action<string> log = Log;
            if (log != null) { try { log(line); } catch { } }
        }

        /// <summary>
        /// Runs a on the UI thread: at once when already there, else as soon as that thread is free - unless c is gone by then
        /// (a disposed control's call came with the main window gone at exit, or from a tool that was closed while it read).
        /// c == null: a runs inline, whatever thread asks. Safe from any thread. What a call throws is
        /// written to the log (WriteLog) and goes no further, as the caller expects.
        /// </summary>
        public static void Invoke(Control c, Action a)
        {
            if (a == null) return;
            if (c != null && !Application.OnUiThread) { Application.Post(delegate { if (!c.IsDisposed) Run(a); }); return; }
            Run(a);
        }

        static void Run(Action a)
        {
            try { a(); }
            catch (Exception ex) { WriteLog("A call on the UI thread failed: " + ex); }
        }

        public static Color ToColor(int[] rgb)
        {
            if (rgb == null || rgb.Length < 3) return Color.White;
            return Color.FromArgb(Clamp(rgb[0]), Clamp(rgb[1]), Clamp(rgb[2]));
        }

        static int Clamp(int v) { return v < 0 ? 0 : (v > 255 ? 255 : v); }

        /// <summary>
        /// The control that has the keyboard focus under root, as deep as it goes: a container's
        /// ActiveControl - a Form's too - stops at the nearest container control under it (a zone page's split container,
        /// a dialog panel), and a composite control's own inner box (a NumberBox's text box) is no container at all. The
        /// walk goes through both. What asked for the form's ActiveControl alone took the split container for the focused
        /// control: Ctrl+Z in a text box of a zone page undid the design, and a dialog gave the focus back to the split
        /// container, whose arrow keys then moved the page's divider. null when nothing under root is active.
        /// </summary>
        public static Control FocusedLeaf(Control root)
        {
            var cc = root as ContainerControl;
            Control c = cc != null ? cc.ActiveControl : null;
            while (c != null)
            {
                var inner = c as ContainerControl;
                if (inner == null || inner.ActiveControl == null) break;
                c = inner.ActiveControl;
            }
            if (c != null) foreach (Control k in c.Controls) if (k.Focused) return k;
            return c;
        }

        // ---- text helpers (measured with the font that draws: MeasureText) ----
        public const TextFormatFlags TfSingle = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
        public const TextFormatFlags TfLeft = TfSingle | TextFormatFlags.Left;
        public const TextFormatFlags TfCenter = TfSingle | TextFormatFlags.HorizontalCenter;
        public const TextFormatFlags TfRight = TfSingle | TextFormatFlags.Right;
        public const TextFormatFlags TfWrap = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.WordBreak | TextFormatFlags.Left | TextFormatFlags.Top;

        /// <summary>A text's size as TextRenderer draws it: its own width, with no room beside it. Any thread.</summary>
        public static Size MeasureText(string text, Font font) { return TextRenderer.MeasureText(text, font); }

        public static Size Measure(string text, Font font)
        {
            if (string.IsNullOrEmpty(text)) return new Size(0, font.Height);
            return MeasureText(text, font);
        }

        public static Size MeasureWrap(string text, Font font, int width)
        {
            if (string.IsNullOrEmpty(text)) return new Size(0, font.Height);
            List<string> lines = WrapLines(text, font, Math.Max(1, width));
            int w = 0;
            foreach (string line in lines) { int lw = Measure(line, font).Width; if (lw > w) w = lw; }
            return new Size(Math.Min(w, Math.Max(1, width)), lines.Count * LineHeight(font));
        }

        /// <summary>
        /// What an empty control says - a list without items (DarkListView.EmptyText), a mapping canvas without
        /// a zone, an empty memory grid -: wrapped to the width inside a margin of 12 px each side and centred both ways.
        /// Drawn on one line with an ellipsis it was cut where the control is narrow: the zone page's layer list (250 px
        /// at 100 %) showed "Henüz katman yok: eklemek için aşağıd…" once an earlier change gave the list its text (the UI tour's
        /// picture 03-keyboard-empty and its CUT OFF note).
        /// </summary>
        public static void DrawPlaceholder(Graphics g, string text, Font font, Rectangle r, Color color)
        {
            Rectangle inner = new Rectangle(r.X + Theme.S(12), r.Y, r.Width - Theme.S(24), r.Height);
            if (string.IsNullOrEmpty(text) || inner.Width <= 0 || inner.Height <= 0) return;
            int h = Math.Min(inner.Height, MeasureWrap(text, font, inner.Width).Height);
            DrawText(g, text, font, new Rectangle(inner.X, inner.Y + (inner.Height - h) / 2, inner.Width, h), color, TfWrap | TextFormatFlags.HorizontalCenter);
        }

        public static void DrawText(Graphics g, string text, Font font, Rectangle r, Color color, TextFormatFlags flags)
        {
            if (string.IsNullOrEmpty(text) || r.Width <= 0 || r.Height <= 0) return;
            if (UiTest.Enabled) UiTest.NoteText(text, font, r, flags);   // the shots list every text that does not fit where it is drawn
            if ((flags & TextFormatFlags.WordBreak) != 0) { DrawWrapped(g, text, font, r, color, flags); return; }
            TextRenderer.DrawText(g, text, font, r, color, flags);
        }

        // ---- word wrap of our own (the only one there is) ---- Windows' own wrap (DT_WORDBREAK), which drew them
        // then, wrapped at spaces - and ALSO before and after every letter outside the Western code page, because it
        // lays such a text out in runs and takes a run's end for a place to wrap: ı ş ğ İ. Turkish words came apart in
        // every wrapped text ("çıkı / ş animasyonları", "se / ç.", "başladı / ğında" - seen in the tour's own pictures
        // and reproduced with six widths in a scratch script). Wrapped texts are therefore wrapped here, at the places
        // LineBreaks gives and line breaks only, measured and drawn line by line with the single-line flags; everything
        // that measures a wrapped text asks MeasureWrap, so the two always agree.
        const TextFormatFlags TfLine = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.EndEllipsis;
        static readonly Dictionary<string, List<string>> _wrapCache = new Dictionary<string, List<string>>();
        // Keyed by the FONT, not by its hash code: GDI+'s Font.GetHashCode was made of the style,
        // the unit and the size cut to a whole number, and at 100 % scaling Theme.Small (11.5 px, a 16 px line) and the
        // library's legend (11 px, a 15 px line) shared one entry - the notes could lose the lowest pixel row of every line.
        // The toolkit's own Font is equal to itself alone: Theme keeps one of each size and style (Theme.Cached), so
        // one font is one key, and a scale's new fonts are new keys (the 64 kept are let go of then).
        static readonly Dictionary<Font, int> _lineHeights = new Dictionary<Font, int>();
        static readonly Dictionary<Font, int> _fontIds = new Dictionary<Font, int>();

        /// <summary>The height of one line of a wrapped text in this font.</summary>
        static int LineHeight(Font font)
        {
            int h;
            if (_lineHeights.TryGetValue(font, out h)) return h;
            h = Math.Max(1, MeasureText("Ağjy", font).Height);
            if (_lineHeights.Count > 64) _lineHeights.Clear();
            _lineHeights[font] = h;
            return h;
        }

        /// <summary>UI shots: the cached line heights of the two small fonts against a fresh measurement of each (at 100 % scaling their hash codes are the same, and the second one asked got the first one's height), and none lower than its letters.</summary>
        internal static string TestLineHeights()
        {
            Font a = Theme.Font(11), b = Theme.Small;
            int ha = LineHeight(a), hb = LineHeight(b);
            int ma = Math.Max(1, MeasureText("Ağjy", a).Height);
            int mb = Math.Max(1, MeasureText("Ağjy", b).Height);
            return "11 px " + ha + " (measured " + ma + "), 11.5 px " + hb + " (measured " + mb + ")" + (ha == ma && hb == mb && Math.Min(ha, hb) >= 11 ? ": ok" : ": WRONG");
        }

        /// <summary>A small number that stands for this font in the key of a cached wrap (equal fonts share it).</summary>
        static int FontId(Font font)
        {
            int id;
            if (_fontIds.TryGetValue(font, out id)) return id;
            if (_fontIds.Count > 64) { _fontIds.Clear(); _wrapCache.Clear(); }   // the numbers start again: no cached wrap may keep an old one
            id = _fontIds.Count + 1;
            _fontIds[font] = id;
            return id;
        }

        /// <summary>The lines of a text wrapped where LineBreaks says (at spaces; in Chinese and Japanese between the letters) and at its own line breaks. A single word wider than the width stays whole (it is drawn with an ellipsis).</summary>
        public static List<string> WrapLines(string text, Font font, int width)
        {
            string key = width + "\u0001" + FontId(font) + "\u0001" + text;
            List<string> lines;
            if (_wrapCache.TryGetValue(key, out lines)) return lines;
            lines = new List<string>();
            foreach (string para in text.Replace("\r\n", "\n").Split('\n'))
            {
                string line = "";
                foreach (RgbManagerForMsiLaptops.Core.LineBreaks.Piece p in RgbManagerForMsiLaptops.Core.LineBreaks.Pieces(para))
                {
                    string longer = line.Length == 0 ? p.Text : p.Space ? line + " " + p.Text : line + p.Text;
                    if (line.Length > 0 && Measure(longer, font).Width > width) { lines.Add(line); line = p.Text; }
                    else line = longer;
                }
                lines.Add(line);
            }
            if (_wrapCache.Count > 400) _wrapCache.Clear();   // texts and widths change with the language, the scale and the window: a bounded memory, not a growing one
            _wrapCache[key] = lines;
            return lines;
        }

        /// <summary>Draws a text wrapped to the rectangle's width, from its top; lines that do not fit into its height are left out.</summary>
        public static void DrawWrapped(Graphics g, string text, Font font, Rectangle r, Color color) { DrawWrapped(g, text, font, r, color, TfWrap); }

        /// <summary>
        /// The same, every line placed across by the alignment flags among flags: centred
        /// (HorizontalCenter) or at the right (Right); Left is the plain case. A wrapped label drew every line at the left
        /// whatever its TextAlign: the start page's centred "no controller found" message stood at the left of its box.
        /// </summary>
        static void DrawWrapped(Graphics g, string text, Font font, Rectangle r, Color color, TextFormatFlags flags)
        {
            if (string.IsNullOrEmpty(text) || r.Width <= 0 || r.Height <= 0) return;
            int lh = LineHeight(font), y = r.Y;
            TextFormatFlags each = TfLine | (flags & (TextFormatFlags.HorizontalCenter | TextFormatFlags.Right));
            foreach (string line in WrapLines(text, font, r.Width))
            {
                if (y + lh > r.Bottom + Math.Max(2, lh / 4)) break;
                if (line.Length > 0) TextRenderer.DrawText(g, line, font, new Rectangle(r.X, y, r.Width, lh), color, each);
                y += lh;
            }
        }
    }

    /// <summary>
    /// Base for all custom-painted controls: double buffering, hover/pressed/focus tracking, dark background.
    /// Subclasses paint everything in OnPaint. UI thread only.
    /// </summary>
    public abstract class DarkControl : Control
    {
        bool _hover, _pressed;
        Fade _hoverFade, _pressFade;      // created with the first hover / press: most labels never have one
        string _helpText;

        protected DarkControl(bool selectable)
        {
            Selectable = selectable;
            // Every press counts. Windows hands the second press of a fast pair over as WM_LBUTTONDBLCLK, and a
            // control with the standard double-click style raises DoubleClick for it and NO Click: every other press of
            // a button pressed quickly was lost - the question mark of the explain mode could not be switched off
            // again "for a second or two", a layer moved up once for two presses of its arrow, a switch flipped once.
            // The two controls that mean something by a double-click (the slider's reset, the lists) switch it back on.
            DoubleClicks = false;
            TabStop = selectable;
            Font = Theme.Body;
        }

        protected bool IsHover { get { return _hover; } }
        protected bool IsPressed { get { return _pressed; } }
        /// <summary>
        /// How much of the hover look shows right now, 0..1: it comes up and goes away over a moment instead of
        /// switching (Motion). Painting code mixes its resting and its hover colors by this - Theme.Mix(rest,
        /// hover, HoverT) - instead of choosing between them; a disabled control reads 0.
        /// </summary>
        protected double HoverT { get { return !Enabled ? 0.0 : (_hoverFade != null ? _hoverFade.Value : (_hover ? 1.0 : 0.0)); } }
        /// <summary>The same for the pressed look.</summary>
        protected double PressT { get { return !Enabled ? 0.0 : (_pressFade != null ? _pressFade.Value : (_pressed ? 1.0 : 0.0)); } }

        void ShowHover(bool on)
        {
            _hover = on;
            if (_hoverFade == null) _hoverFade = new Fade(this, on ? 0.0 : 1.0);
            _hoverFade.To(on ? 1.0 : 0.0, on ? Motion.HoverIn : Motion.HoverOut);
            Invalidate();
        }

        void ShowPressed(bool on)
        {
            _pressed = on;
            if (_pressFade == null) _pressFade = new Fade(this, on ? 0.0 : 1.0);
            _pressFade.To(on ? 1.0 : 0.0, on ? Motion.PressIn : Motion.PressOut);
            Invalidate();
        }
        // No focus ring. The ring was meant for keyboard focus only (not after a mouse click), but a window
        // that is deactivated and activated again hands the focus back without a click: a click in the app, then one in
        // another program, left a blue line around the list, slider or button last used, in every page
        // (with a screenshot of the Settings list). The text boxes show where typing goes with a neutral border.
        // (The ring's code, which drew nothing since then, was taken out.)

        /// <summary>What the control does, in a sentence: its explanation in the explain mode while it has no longer one (Explain.Set), and what a screen reader says of it (DarkAccessible). Nothing shows it by itself (UiUtil.SetHoverBox).</summary>
        public string HelpText
        {
            get { return _helpText; }
            set { _helpText = value; Explain.SetHelp(this, value); }
        }

        // ---- accessibility ----
        // A screen reader (Narrator) asks a control for its name, its role, its value and its state. The app draws its
        // controls itself, and a Control says none of that by itself: the picture buttons had no name, a switch did not
        // say whether it was on, a drop-down not what it showed - Narrator read an unnamed "client" everywhere. The
        // controls give their roles (AccessibleRole) and these, which DarkAccessible answers with.

        /// <summary>The name when no AccessibleName is set: the control's own label (a switch's, a slider's); null = Windows' (the window's text).</summary>
        internal virtual string AccName { get { return null; } }
        /// <summary>What the control shows as its value (a drop-down's choice, a slider's value); null = none.</summary>
        internal virtual string AccValue { get { return null; } }
        /// <summary>States beyond the window's own (a switch that is on: Checked).</summary>
        internal virtual AccessibleStates AccStates { get { return AccessibleStates.None; } }
        /// <summary>The name of the control's default action (a button's "Press"); null = none.</summary>
        internal virtual string AccAction { get { return null; } }
        /// <summary>Does the default action (AccAction).</summary>
        internal virtual void AccDo() { }

        protected override AccessibleObject CreateAccessibilityInstance() { return new DarkAccessible(this); }

        /// <summary>Tells a screen reader that the control's value or state changed (nothing before the control has a window).</summary>
        protected void NotifyAccessibility(AccessibleEvents e)
        {
            if (!IsHandleCreated) return;
            try { AccessibilityNotifyClients(e, -1); } catch { }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (BackColor.A < 255) { base.OnPaintBackground(e); return; }
            e.Graphics.Clear(BackColor);
        }

        protected override void OnMouseEnter(EventArgs e) { ShowHover(true); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { ShowHover(false); if (_pressed) ShowPressed(false); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) ShowPressed(true);
            base.OnMouseDown(e);
        }
        protected override void OnMouseUp(MouseEventArgs e) { if (_pressed) ShowPressed(false); base.OnMouseUp(e); }
        /// <summary>A control that is hidden under the pointer (its page changes) gets no mouse-leave: it must not come back still lit.</summary>
        protected override void OnVisibleChanged(EventArgs e)
        {
            if (!Visible)
            {
                _hover = false; _pressed = false;
                if (_hoverFade != null) _hoverFade.Jump(0);
                if (_pressFade != null) _pressFade.Jump(0);
            }
            base.OnVisibleChanged(e);
        }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

        protected static RectangleF Inset(Rectangle r, float inset)
        {
            return new RectangleF(r.X + inset, r.Y + inset, r.Width - 2 * inset, r.Height - 2 * inset);
        }
    }

    /// <summary>
    /// What a screen reader learns of a DarkControl: its name (AccessibleName, else its own label -
    /// DarkControl.AccName -, else its text, else its help text: an icon or picture button has no text), its description (the
    /// help text, where it is not the name), its role (the control's
    /// AccessibleRole), its value, its state and its default action.
    /// </summary>
    sealed class DarkAccessible : ControlAccessible
    {
        readonly DarkControl _c;
        public DarkAccessible(DarkControl c) : base(c) { _c = c; }

        public override string Name
        {
            get
            {
                if (!string.IsNullOrEmpty(_c.AccessibleName)) return _c.AccessibleName;
                string own = _c.AccName;
                if (!string.IsNullOrEmpty(own)) return own;
                if (!string.IsNullOrEmpty(_c.Text)) return _c.Text;
                if (!string.IsNullOrEmpty(_c.HelpText)) return _c.HelpText;
                return base.Name;
            }
        }

        public override string Description
        {
            get
            {
                if (!string.IsNullOrEmpty(_c.AccessibleDescription)) return _c.AccessibleDescription;
                string tip = _c.HelpText;
                return !string.IsNullOrEmpty(tip) && tip != Name ? tip : base.Description;
            }
        }

        public override string Value { get { string v = _c.AccValue; return v ?? base.Value; } }
        public override AccessibleStates State { get { return base.State | _c.AccStates; } }
        public override string DefaultAction { get { return _c.AccAction ?? base.DefaultAction; } }
        public override void DoDefaultAction() { if (_c.AccAction != null) _c.AccDo(); else base.DoDefaultAction(); }
    }

    /// <summary>Plain text label. AutoSize by default; Wrap = true wraps at the current width.</summary>
    public class DarkLabel : DarkControl
    {
        bool _dim, _bold, _wrap, _muted, _mono;
        ContentAlignment _align = ContentAlignment.MiddleLeft;
        double _fontPx = 13;

        public DarkLabel() : base(false)
        {
            AutoSize = true;
            Size = Theme.SZ(80, 20);
            AccessibleRole = AccessibleRole.StaticText;
        }

        public bool Dim { get { return _dim; } set { _dim = value; Invalidate(); } }
        public bool Muted { get { return _muted; } set { _muted = value; Invalidate(); } }
        /// <summary>UI shots: raises Click as a mouse click on the label would (a blocked row's name offers administrator mode).</summary>
        internal void TestClick() { OnClick(EventArgs.Empty); }
        public bool Bold { get { return _bold; } set { _bold = value; FitIfAuto(); Invalidate(); } }
        public bool Wrap { get { return _wrap; } set { _wrap = value; FitIfAuto(); Invalidate(); } }
        public double FontPx { get { return _fontPx; } set { _fontPx = value; FitIfAuto(); Invalidate(); } }
        /// <summary>The monospaced font at FontPx - 1 (hex and JSON: the EC dump tool's entry line); Bold is ignored then.</summary>
        public bool Mono { get { return _mono; } set { _mono = value; FitIfAuto(); Invalidate(); } }
        public ContentAlignment TextAlign { get { return _align; } set { _align = value; Invalidate(); } }
        /// <summary>
        /// A color of its own for the text (null: by Dim / Muted). Setting it repaints the label: it
        /// was a plain property, and a color that changed while the text stayed (a hint that turns amber, a test
        /// state) showed only after something else had the label painted again.
        /// </summary>
        public Color? TextColor
        {
            get { return _textColor; }
            set { if (Nullable.Equals(_textColor, value)) return; _textColor = value; Invalidate(); }
        }
        Color? _textColor;

        Font CurrentFont { get { return _mono ? Theme.Mono(_fontPx - 1) : Theme.Font(_fontPx, _bold ? FontStyle.Bold : FontStyle.Regular); } }

        /// <summary>The font the label draws with (for a caller that measures its text).</summary>
        public Font TextFont { get { return CurrentFont; } }

        protected override void OnTextChanged(EventArgs e) { FitIfAuto(); base.OnTextChanged(e); }
        protected override void OnAutoSizeChanged(EventArgs e) { FitIfAuto(); base.OnAutoSizeChanged(e); }
        protected override void OnResize(EventArgs e) { base.OnResize(e); if (_wrap && AutoSize) FitIfAuto(); }

        void FitIfAuto()
        {
            if (!AutoSize) return;
            Size s = GetPreferredSize(Size.Empty);
            if (_wrap) { if (Height != s.Height) Height = s.Height; }
            else if (Size != s) Size = s;
        }

        /// <summary>A line cut off with "…" says all of it in a hover box, as a drop-down's choice and a list's row do: the zone page's "Preview: ..." had none.</summary>
        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            UiUtil.SetHoverBox(this, !_wrap && UiUtil.Measure(Text, CurrentFont).Width > ClientSize.Width ? Text : null);
        }

        public override Size GetPreferredSize(Size proposedSize)
        {
            if (_wrap)
            {
                int w = Width > 0 ? Width : Theme.S(200);
                Size m = UiUtil.MeasureWrap(Text, CurrentFont, w);
                return new Size(w, m.Height + Theme.S(2));
            }
            Size ms = UiUtil.Measure(Text, CurrentFont);
            return new Size(ms.Width + Theme.S(2), Math.Max(ms.Height, CurrentFont.Height) + Theme.S(2));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Color c = TextColor.HasValue ? TextColor.Value : (_muted ? Theme.TextMuted : (_dim ? Theme.TextDim : Theme.Text));
            if (!Enabled) c = Theme.TextMuted;
            // TextAlign places the text across - every line of a wrapped one (a wrapped text ignored it,
            // and the start page's centred "no controller found" message stood at the left). Up and down, a single line is
            // centred in its box (TfSingle) and a wrapped text starts at the top: its box is made as tall as the text.
            TextFormatFlags f = _wrap ? UiUtil.TfWrap : UiUtil.TfSingle;
            switch (_align)
            {
                case ContentAlignment.MiddleCenter: case ContentAlignment.TopCenter: case ContentAlignment.BottomCenter: f |= TextFormatFlags.HorizontalCenter; break;
                case ContentAlignment.MiddleRight: case ContentAlignment.TopRight: case ContentAlignment.BottomRight: f |= TextFormatFlags.Right; break;
            }
            UiUtil.DrawText(g, Text, CurrentFont, ClientRectangle, c, f);
        }
    }

    /// <summary>
    /// A note with an exclamation mark in front of it: something the user should know about the settings above it
    /// (what an exit does to what comes next). The text wraps at the control's width; GetPreferredSize gives the height.
    /// Blue (it was the amber of a warning): a note informs, nothing is wrong.
    /// </summary>
    public class NoteLabel : DarkControl
    {
        NoteLabel() : base(false) { Size = Theme.SZ(200, 24); AccessibleRole = AccessibleRole.StaticText; }

        public NoteLabel(string text) : this() { Text = text; }

        int MarkSize { get { return Theme.S(16); } }
        int TextLeft { get { return MarkSize + Theme.S(8); } }

        public override Size GetPreferredSize(Size proposedSize)
        {
            int w = proposedSize.Width > 0 ? proposedSize.Width : (Width > 0 ? Width : Theme.S(200));
            Size m = UiUtil.MeasureWrap(Text, Theme.Small, Math.Max(Theme.S(40), w - TextLeft));
            return new Size(w, Math.Max(MarkSize, m.Height) + Theme.S(4));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            int s = MarkSize;
            var mark = new RectangleF(0.5f, Theme.S(1) + 0.5f, s - 1, s - 1);
            using (var b = new SolidBrush(Theme.WithAlpha(Theme.Accent2, 48))) g.FillEllipse(b, mark);
            using (var p = new Pen(Theme.Accent2, Theme.SF(1.2))) g.DrawEllipse(p, mark);
            UiUtil.DrawText(g, "!", Theme.Font(12, FontStyle.Bold), Rectangle.Round(mark), Theme.Accent2, UiUtil.TfSingle | TextFormatFlags.HorizontalCenter);
            UiUtil.DrawText(g, Text, Theme.Small, new Rectangle(TextLeft, Theme.S(1), Math.Max(1, Width - TextLeft), Math.Max(1, Height - Theme.S(1))), Theme.TextDim, UiUtil.TfWrap);
        }
    }

    /// <summary>
    /// The thin line between two columns of a page, in the rules' color. It leaves the columns' ends free, so that it ends
    /// where their content does and does not run into the page's divider. (nothing separated a zone
    /// page's layers, the selected layer's settings and the device's settings from each other)
    /// </summary>
    public sealed class ColumnLine : Control
    {
        public ColumnLine()
        {
            Selectable = false;
            TabStop = false; BackColor = Theme.Bg;
            AccessibleRole = AccessibleRole.Separator;
            Width = Theme.S(1);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            int end = Theme.S(10);
            using (var b = new SolidBrush(Theme.Border)) e.Graphics.FillRectangle(b, 0, end, Width, Math.Max(0, Height - 2 * end));
        }
    }

    /// <summary>Bold caption with a thin rule underneath. Height: 28 logical px, or Tall with a button in it (PlaceButton).</summary>
    public class SectionHeader : DarkControl
    {
        /// <summary>
        /// The logical height of a heading with
        /// a button, and of those beside it: the rule stays where a plain heading's is, and the heading begins Rise higher.
        /// The button was as tall as the room above the rule allowed, two pixels from it.
        /// </summary>
        public const int Tall = 34, Rise = Tall - 28;

        /// <summary>Puts a button at the right end of the heading, with as much room around it above the rule as a 22 px square leaves.</summary>
        public void PlaceButton(IconButton button)
        {
            int side = Theme.S(22);
            button.SetBounds(Width - side, Math.Max(0, (Height - Theme.S(4) - side) / 2), side, side);
        }

        SectionHeader() : base(false)
        {
            Size = Theme.SZ(200, 28);
            AccessibleRole = AccessibleRole.StaticText;
        }

        public SectionHeader(string text) : this() { Text = text; }

        public override Size GetPreferredSize(Size proposedSize)
        {
            return new Size(Math.Max(Theme.S(40), UiUtil.Measure(Text, Theme.Bold(13)).Width + Theme.S(4)), Theme.S(28));   // the font OnPaint draws with
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Rectangle r = ClientRectangle;
            Font font = Theme.Bold(13);
            var textRect = new Rectangle(0, 0, r.Width, r.Height - Theme.S(4));
            UiUtil.DrawText(g, Text, font, textRect, Theme.Text, UiUtil.TfLeft);
            int lineY = r.Height - Theme.S(2);
            using (var pen = new Pen(Theme.Border, Theme.SF(1)))
                g.DrawLine(pen, 0, lineY, r.Width, lineY);
        }
    }

    /// <summary>
    /// Rounded panel with Theme.Panel background and border, optional title, optional click behaviour: a clickable one is a
    /// button for the keyboard and a screen reader too (a zone's page was opened by the mouse alone).
    /// </summary>
    public class Card : Panel
    {
        string _title;
        bool _clickable, _hover, _pressed;
        Fade _hoverFade, _pressFade;
        const int Radius = 8;   // logical px (no setter for the radius nor the two colors: every card is Theme.Panel with a Theme.Border edge)
        Padding _userPadding;

        public Card()
        {
            BackColor = Theme.Panel;
            ForeColor = Theme.Text;
            Font = Theme.Body;
            _userPadding = Theme.PD(12);
            base.Padding = _userPadding;
            Size = Theme.SZ(200, 120);
        }

        /// <summary>Caption drawn at the top; the top padding grows to make room for it.</summary>
        public string Title
        {
            get { return _title; }
            set { _title = value; AccessibleName = value; ApplyPadding(); Invalidate(); }
        }

        public new Padding Padding
        {
            get { return _userPadding; }
            set { _userPadding = value; ApplyPadding(); }
        }

        public bool Clickable
        {
            get { return _clickable; }
            set
            {
                _clickable = value;
                Cursor = value ? CursorShape.Hand : CursorShape.Default;
                Selectable = value;
                AccessibleRole = value ? AccessibleRole.PushButton : AccessibleRole.Default;
                Invalidate();
            }
        }

        void ApplyPadding()
        {
            Padding p = _userPadding;
            if (!string.IsNullOrEmpty(_title)) p = new Padding(p.Left, p.Top + Theme.S(26), p.Right, p.Bottom);
            base.Padding = p;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Color parentBg = Parent != null ? Parent.BackColor : Theme.Bg;
            if (parentBg.A < 255) parentBg = Theme.Bg;
            g.Clear(parentBg);
            // The fill never changes with hover / press: the card hosts opaque children (labels, live views) that
            // paint their own background in the card color, so a lighter hover fill would show them as dark
            // rectangles. Hover and press are shown by the border only.
            Color fill = Theme.Panel;
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            float rad = Theme.SF(Radius);
            Theme.FillRoundRect(g, r, rad, fill);
            // the border fades from one look to the next: resting -> under the pointer -> pressed
            double h = !_clickable ? 0 : Focused ? 1 : Level(_hoverFade, _hover), p = _clickable ? Level(_pressFade, _pressed) : 0;
            Color border = Theme.Mix(Theme.Border, Theme.Mix(Theme.BorderLight, Theme.Accent, 0.55), h);
            border = Theme.Mix(border, Theme.Accent, p);
            float bw = 1f + 0.5f * (float)Math.Max(h, p);
            Theme.DrawRoundRect(g, r, rad, border, Theme.SF(bw));
        }

        static double Level(Fade f, bool on) { return f != null ? f.Value : (on ? 1.0 : 0.0); }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (!string.IsNullOrEmpty(_title))
            {
                var tr = new Rectangle(_userPadding.Left, _userPadding.Top, Width - _userPadding.Horizontal, Theme.S(22));
                UiUtil.DrawText(e.Graphics, _title, Theme.Heading, tr, Theme.Text, UiUtil.TfLeft);
            }
        }

        protected override void OnMouseEnter(EventArgs e) { SetHover(true); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { SetHover(CursorInside()); SetPressed(false); base.OnMouseLeave(e); }

        /// <summary>
        /// Is the pointer over the card - a card that can be SEEN. A card on a hidden page still has its window and its
        /// place: the mouse-leave of the child that was clicked arrives after the page has gone, the pointer is still
        /// "inside", and the card came back with its border lit for good (seen on the start page: the
        /// cards of the two zones visited last were both red).
        /// </summary>
        bool CursorInside()
        {
            try { return Visible && IsHandleCreated && ClientRectangle.Contains(PointToClient(Application.MousePosition)); } catch { return false; }
        }

        void SetHover(bool on)
        {
            if (on && !Visible) on = false;   // a hidden card is under no pointer
            if (_hover == on) return;
            _hover = on;
            if (!_clickable) return;
            if (_hoverFade == null) _hoverFade = new Fade(this, on ? 0.0 : 1.0);
            _hoverFade.To(on ? 1.0 : 0.0, on ? Motion.HoverIn : Motion.HoverOut);
        }

        void SetPressed(bool on)
        {
            if (_pressed == on) return;
            _pressed = on;
            if (_pressFade == null) _pressFade = new Fade(this, on ? 0.0 : 1.0);
            _pressFade.To(on ? 1.0 : 0.0, on ? Motion.PressIn : Motion.PressOut);
        }

        /// <summary>Hidden under the pointer (the page changed on the click): no mouse-leave follows, and the card must not come back with its border still lit.</summary>
        protected override void OnVisibleChanged(EventArgs e)
        {
            if (!Visible)
            {
                _hover = false; _pressed = false;
                if (_hoverFade != null) _hoverFade.Jump(0);
                if (_pressFade != null) _pressFade.Jump(0);
            }
            base.OnVisibleChanged(e);
        }

        /// <summary>UI shots: the pointer "comes over" / "leaves" the card.</summary>
        internal void TestHover(bool on) { SetHover(on); }

        /// <summary>
        /// Makes the card's hover state follow the mouse over its children too (MouseEnter/Leave are per control:
        /// moving onto a child label or live view would otherwise end the card's hover).
        /// </summary>
        public void TrackChildHover(Control child)
        {
            if (child == null) return;
            child.MouseEnter += delegate { SetHover(true); };
            child.MouseLeave += delegate { SetHover(CursorInside()); };
        }
        protected override void OnMouseDown(MouseEventArgs e) { if (_clickable && e.Button == MouseButtons.Left) SetPressed(true); base.OnMouseDown(e); }

        // ---- Space and Enter, as on a button (PushControl)
        readonly PressKeys _keys = new PressKeys();
        protected override bool IsInputKey(Keys keyData) { return _clickable && (keyData == Keys.Space || keyData == Keys.Enter) || base.IsInputKey(keyData); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (!_clickable || e.Alt || e.Control || e.KeyCode != Keys.Space && e.KeyCode != Keys.Enter) return;
            e.Handled = true;
            if (_keys.Down(e.KeyCode)) OnClick(EventArgs.Empty);
        }
        protected override void OnKeyUp(KeyEventArgs e) { base.OnKeyUp(e); if (_clickable && _keys.Up(e.KeyCode)) { e.Handled = true; OnClick(EventArgs.Empty); } }
        protected override void OnGotFocus(EventArgs e) { _keys.Got(); Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { _keys.Lost(); Invalidate(); base.OnLostFocus(e); }

        protected override AccessibleObject CreateAccessibilityInstance() { return new CardAccessible(this); }
        sealed class CardAccessible : ControlAccessible
        {
            readonly Card _c;
            public CardAccessible(Card c) : base(c) { _c = c; }
            public override string DefaultAction { get { return _c._clickable ? L.T("Press") : null; } }
            public override void DoDefaultAction() { if (_c._clickable) _c.OnClick(EventArgs.Empty); }
        }
        protected override void OnMouseUp(MouseEventArgs e) { SetPressed(false); base.OnMouseUp(e); }
    }

    /// <summary>Horizontal row of buttons with Theme spacing (FlowPanel).</summary>
    public class Toolbar : FlowPanel
    {
        int _gap = 6;

        public Toolbar()
        {
            AutoSize = true;
            Margin = Padding.Empty;
            Height = Theme.S(32);
        }

        /// <summary>Space between items in logical px (default 6). A spacer (AddSpacer) is extra room and keeps no gap of its own.</summary>
        int Gap { get { return _gap; } set { _gap = value; foreach (Control c in Controls) ApplyMargin(c); } }

        /// <summary>
        /// The item's gap after it at the current scale - none for a spacer, which is made as wide as it was asked to be at
        /// the current scale too. A spacer got the gap margin as well (the margin AddSpacer gave it
        /// was replaced here when it was added): the zone page's layer toolbar was 6 px wider than its own comment said.
        /// </summary>
        void ApplyMargin(Control c)
        {
            var sp = c as Spacer;
            if (sp != null) { c.Margin = Padding.Empty; c.Width = Theme.S(sp.LogicalWidth); }
            else c.Margin = new Padding(0, 0, Theme.S(_gap), 0);
        }

        protected override void OnControlAdded(Control c)
        {
            ApplyMargin(c);
            base.OnControlAdded(c);
        }

        public void Add(Control c) { Controls.Add(c); }

        sealed class Spacer : Panel { public int LogicalWidth; }

        public void AddSpacer(int logicalWidth)
        {
            var p = new Spacer();
            p.LogicalWidth = logicalWidth;
            p.Size = new Size(Theme.S(logicalWidth), 1);
            p.BackColor = Color.Transparent;
            Controls.Add(p);
        }

        /// <summary>
        /// The row's width from its first item's left edge to its last item's right edge (the gap after the last one is
        /// not part of it).
        /// </summary>
        int RowWidth
        {
            get
            {
                int w = 0;
                Control last = null;
                foreach (Control c in Controls) { w += c.Width + c.Margin.Horizontal; last = c; }
                return last != null ? w - last.Margin.Right : 0;
            }
        }

        /// <summary>
        /// Takes the widest gap, from maxGap logical px down to 1, at which the row fits width. What
        /// fits is decided in whole pixels at the current scale: every size is rounded on its own, and a fixed gap that
        /// fitted at one scale ran over the column at another (the zone page's layer toolbar: 2 to 5 px of its Redo button
        /// were cut at 100, 125 and 200 %). At a gap of 1 the row is as narrow as it gets.
        /// </summary>
        public void FitGap(int width, int maxGap)
        {
            for (int g = maxGap; g >= 1; g--)
            {
                Gap = g;
                if (RowWidth <= width) return;
            }
        }
    }

    /// <summary>The app's split panel in its colors: a Theme.Border bar between two Theme.Bg panels.</summary>
    public class DarkSplitContainer : SplitPanel
    {
        public DarkSplitContainer()
        {
            BackColor = Theme.Border;
            Panel1.BackColor = Theme.Bg;
            Panel2.BackColor = Theme.Bg;
            SplitterWidth = Math.Max(1, Theme.S(6));
            TabStop = false;
        }
    }

    public enum StatusKind { Ok = 0, Warn = 1, Danger = 2, Muted = 3 }

    /// <summary>Colored dot followed by a text (device status, etc.).</summary>
    public class StatusDot : DarkControl
    {
        StatusKind _kind = StatusKind.Muted;

        public StatusDot() : base(false)
        {
            AutoSize = true;
            Size = Theme.SZ(80, 20);
            AccessibleRole = AccessibleRole.StaticText;
        }

        public StatusKind Kind { get { return _kind; } set { _kind = value; Invalidate(); } }

        Color DotColor
        {
            get
            {
                switch (_kind)
                {
                    case StatusKind.Ok: return Theme.Ok;
                    case StatusKind.Warn: return Theme.Warn;
                    case StatusKind.Danger: return Theme.Danger;
                    default: return Theme.TextMuted;
                }
            }
        }

        protected override void OnTextChanged(EventArgs e) { if (AutoSize) Size = GetPreferredSize(Size.Empty); base.OnTextChanged(e); }

        /// <summary>
        /// Where the text starts: after the dot's halo (2 px around the 10 px dot) and a gap. The dot
        /// stood at x 0 and its halo 2 px further left, outside the control: the halo was cut off on the left.
        /// </summary>
        int TextLeft { get { return Theme.S(2) + Theme.S(10) + Theme.S(7); } }

        public override Size GetPreferredSize(Size proposedSize)
        {
            Size ms = UiUtil.Measure(Text, Theme.Body);
            return new Size(TextLeft + ms.Width + Theme.S(2), Math.Max(Theme.S(20), ms.Height + Theme.S(2)));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            float d = Theme.SF(10), halo = Theme.SF(2);
            float y = (Height - d) / 2f;
            using (var b = new SolidBrush(DotColor)) g.FillEllipse(b, halo, y, d, d);
            if (_kind != StatusKind.Muted)
                using (var b = new SolidBrush(Theme.WithAlpha(DotColor, 60))) g.FillEllipse(b, 0, y - halo, d + 2 * halo, d + 2 * halo);
            int tx = TextLeft;
            UiUtil.DrawText(g, Text, Theme.Body, new Rectangle(tx, 0, Width - tx, Height), Enabled ? Theme.Text : Theme.TextMuted, UiUtil.TfLeft);
        }
    }
}
