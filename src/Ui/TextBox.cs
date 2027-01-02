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

namespace RgbManagerForMsiLaptops.Ui
{
    public enum HorizontalAlignment { Left, Right, Center }

    /// <summary>
    /// A box to type in: one line, or many lines to read and copy from (the app types into one line only, so a box of many lines
    /// takes keys but is mostly read-only). It draws the text, the selection and the caret; the frame around it is the app's
    /// (DarkTextBox). A line with letters that run from right to left is drawn and walked through as Bidi orders it, and in a
    /// window from right to left the text begins at the right. What the system's input methods write together before it is final
    /// (Composing) stands underlined at the caret.
    /// </summary>
    public class TextBox : Control
    {
        int _caret, _anchor;          // between the letters: the caret, and where the selection began (the same = none)
        int _scrollX, _line;          // how far the text is moved to the left; the first line shown
        bool _readOnly, _multiline, _wordWrap = true, _caretOn, _dragging, _dragBar;
        int _dragOffset;
        HorizontalAlignment _align;
        string _composing = "";
        Timer _blink;
        long _wordAt;                 // a third press in quick succession takes the whole line
        struct Step { public string Text; public int Caret, Anchor; }
        readonly List<Step> _undo = new List<Step>(), _redo = new List<Step>();
        bool _typing;                 // letters typed one after another are one step back
        List<string> _lines; int[] _lineStart; int _linesWidth = -1; Font _linesFont;

        public Color SelectionColor = Color.FromArgb(61, 139, 255), PlaceholderColor = Color.Gray, BarColor = Color.Gray;
        public string PlaceholderText = "";
        public int MaxLength = 32767;
        public bool UpperCase;    // only capital letters
        /// <summary>The room around the text.</summary>
        public Padding TextInset { get { return _inset; } set { _inset = value; Invalidate(); } }
        Padding _inset;

        public TextBox() { Selectable = true; Cursor = CursorShape.IBeam; Straight = true; }

        public bool ReadOnly { get { return _readOnly; } set { _readOnly = value; Invalidate(); } }
        public virtual bool Multiline { get { return _multiline; } set { _multiline = value; _lines = null; Invalidate(); } }
        public bool WordWrap { get { return _wordWrap; } set { _wordWrap = value; _lines = null; Invalidate(); } }
        public HorizontalAlignment TextAlign { get { return _align; } set { _align = value; Invalidate(); } }

        /// <summary>Lines of a box of many that stand in its middle, each by its whole text; null = none.</summary>
        public HashSet<string> Centered { get { return _centered; } set { _centered = value; Invalidate(); } }
        HashSet<string> _centered;
        /// <summary>...and lines that are heads, each by its whole text, in their own font - one that is no wider than the box and as high as Font; null = none.</summary>
        public ICollection<string> Strong;
        public Font StrongFont;

        public override string Text
        {
            get { return base.Text; }
            set
            {
                string v = Clean(value);
                _undo.Clear(); _redo.Clear(); _typing = false; _composing = "";
                if (v == base.Text) return;
                _lines = null;
                _caret = _anchor = 0; _scrollX = 0;
                base.Text = v;
                _line = Math.Min(_line, MaxLine);
                if (!_multiline && Bidi.Needed(v)) ShowCaret();   // its beginning is at the right
            }
        }
        string Clean(string s)
        {
            s = (s ?? "").Replace("\r\n", "\n").Replace('\r', '\n');
            if (!_multiline) { int nl = s.IndexOf('\n'); if (nl >= 0) s = s.Substring(0, nl); s = s.Replace('\t', ' '); }
            if (UpperCase) s = s.ToUpperInvariant();
            return s.Length > MaxLength ? s.Substring(0, MaxLength) : s;
        }

        public int SelectionStart { get { return Math.Min(_caret, _anchor); } set { Select(value, 0); } }
        public int SelectionLength { get { return Math.Abs(_caret - _anchor); } }
        public string SelectedText { get { return Text.Substring(SelectionStart, SelectionLength); } }
        public void Select(int start, int length)
        {
            int n = Text.Length;
            _anchor = Math.Max(0, Math.Min(n, start)); _caret = Math.Max(0, Math.Min(n, start + length));
            _typing = false;
            if (!_multiline) ShowCaret();
            Invalidate();
        }
        public void SelectAll() { Select(0, Text.Length); }
        public int FirstLine { get { return _line; } set { _line = Math.Max(0, Math.Min(MaxLine, value)); Invalidate(); } }
        public void ScrollToCaret() { ShowCaret(); Invalidate(); }

        // ------------------------------------------------------------------ the lines of a box of many

        int TextWidth { get { return Math.Max(1, ClientSize.Width - _inset.Horizontal - (_multiline ? BarWidth : 0)); } }
        Rectangle TextArea { get { return new Rectangle(_inset.Left + BarLeft, _inset.Top, TextWidth, Math.Max(1, ClientSize.Height - _inset.Vertical - (MaxX > 0 ? BarWidth : 0))); } }
        /// <summary>How far a box whose lines are not broken goes to the right: the longest one's end.</summary>
        int MaxX { get { if (!_multiline || _wordWrap) return 0; Lines(); return Math.Max(0, _widest - TextWidth); } }
        int _widest;
        int LineHeight { get { return Math.Max(1, Font.Height); } }
        int LinesShown { get { return Math.Max(1, TextArea.Height / LineHeight); } }
        int MaxLine { get { return _multiline ? Math.Max(0, Lines().Count - LinesShown) : 0; } }
        int BarWidth { get { return Math.Max(8, LineHeight / 2); } }
        /// <summary>The room of the scroll bar, where it stands at the left: in a window from right to left.</summary>
        int BarLeft { get { return _multiline && Turned ? BarWidth : 0; } }

        /// <summary>The text's lines as they are shown - broken where the box is full when it wraps -, each with where it starts (LineStart).</summary>
        List<string> Lines()
        {
            int width = _wordWrap && _multiline ? TextWidth : int.MaxValue;
            if (_lines != null && _linesWidth == width && ReferenceEquals(_linesFont, Font)) return _lines;
            var lines = new List<string>(); var starts = new List<int>();
            string t = Text;
            int at = 0;
            foreach (string para in t.Split('\n'))
            {
                int from = 0;
                while (width != int.MaxValue && Font.Measure(para.Substring(from)) > width)
                {
                    int fit = Fit(para, from, width), cut = para.LastIndexOf(' ', Math.Min(para.Length - 1, from + fit), fit);
                    int take = cut > from ? cut - from + 1 : Math.Max(After(para, from) - from, TextRenderer.Whole(para, from + fit) - from);
                    lines.Add(para.Substring(from, take)); starts.Add(at + from);
                    from += take;
                }
                lines.Add(para.Substring(from)); starts.Add(at + from);
                at += para.Length + 1;
            }
            _lines = lines; _lineStart = starts.ToArray(); _linesWidth = width; _linesFont = Font;
            // the longest line in letters is not always the widest: those near it are measured too
            _widest = 0;
            if (_multiline && !_wordWrap)
            {
                int most = 0;
                foreach (string l in lines) most = Math.Max(most, l.Length);
                foreach (string l in lines) if (l.Length * 4 >= most * 3) _widest = Math.Max(_widest, Font.Measure(l));
            }
            return lines;
        }
        int Fit(string s, int from, int width)
        {
            int lo = 0, hi = s.Length - from;
            while (lo < hi) { int mid = (lo + hi + 1) / 2; if (Font.Measure(s.Substring(from, mid)) <= width) lo = mid; else hi = mid - 1; }
            return lo;
        }
        int LineOf(int index)
        {
            Lines();
            int i = Array.BinarySearch(_lineStart, index);
            return i >= 0 ? i : Math.Max(0, ~i - 1);
        }

        // ------------------------------------------------------------------ places

        /// <summary>
        /// The side the lines begin at. In a window from right to left it is the other one - of a box of many lines only where the
        /// text is written that way: a log, a license in English stay as they are.
        /// </summary>
        HorizontalAlignment Side
        {
            get
            {
                if (_multiline) return Turned && _wordWrap && Bidi.Needed(Text) ? HorizontalAlignment.Right : HorizontalAlignment.Left;
                return !Turned || _align == HorizontalAlignment.Center ? _align : _align == HorizontalAlignment.Left ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            }
        }
        /// <summary>How far from the line's left end the caret stands before the letter.</summary>
        int Along(string line, int index) { return Bidi.Needed(line) ? AsRead(() => Font.CaretX(line, index)) : Font.Measure(line.Substring(0, index)); }
        /// <summary>Lines that are not broken are a log's or a file's: each has the direction of its own first letter.</summary>
        T AsRead<T>(Func<T> f) { Bidi.ByFirstLetter = _multiline && !_wordWrap; try { return f(); } finally { Bidi.ByFirstLetter = false; } }
        /// <summary>What the letters from one place to another cover, from the line's left end.</summary>
        List<Rectangle> Stretches(string line, int from, int to)
        {
            if (Bidi.Needed(line)) return AsRead(() => Font.Stretches(line, from, to));
            int a = Font.Measure(line.Substring(0, from));
            return new List<Rectangle> { new Rectangle(a, 0, Font.Measure(line.Substring(0, to)) - a, 0) };
        }
        int StartX(string line)
        {
            Rectangle r = TextArea;
            bool middle = _multiline && _centered != null && _centered.Contains(line);
            if (!middle && Side == HorizontalAlignment.Left) return r.X - _scrollX;
            int w = Font.Measure(line);
            if (_multiline && !middle) return r.Right - w;
            if (middle) return r.X - _scrollX + Math.Max(0, (r.Width - w) / 2);
            return w > r.Width ? r.X - _scrollX : Side == HorizontalAlignment.Right ? r.Right - w : r.X + (r.Width - w) / 2;
        }
        Point PlaceOf(int index)
        {
            List<string> lines = Lines();
            int l = LineOf(index), in_ = Math.Min(index - _lineStart[l], lines[l].Length);
            Rectangle r = TextArea;
            int y = _multiline ? r.Y + (l - _line) * LineHeight : r.Y + (r.Height - LineHeight) / 2;
            return new Point(StartX(lines[l]) + Along(lines[l], in_), y);
        }
        int IndexAt(Point p)
        {
            List<string> lines = Lines();
            Rectangle r = TextArea;
            int l = _multiline ? Math.Max(0, Math.Min(lines.Count - 1, _line + (int)Math.Floor((p.Y - r.Y) / (double)LineHeight))) : 0;
            string s = lines[l];
            int x = p.X - StartX(s);
            if (Bidi.Needed(s)) return _lineStart[l] + TextRenderer.Whole(s, AsRead(() => Font.CaretAt(s, x)));
            int i = TextRenderer.Whole(s, Fit(s, 0, Math.Max(0, x))), next = After(s, i);
            if (x - Font.Measure(s.Substring(0, i)) > Font.Measure(s.Substring(0, next)) - x) i = next;   // the nearer side of the letter
            return _lineStart[l] + i;
        }
        /// <summary>Where the letter ends that begins at i, and where the one begins that ends there: a letter may be several characters (TextRenderer.Whole).</summary>
        static int After(string s, int i) { return i >= s.Length ? s.Length : i + StringInfo.GetNextTextElementLength(s, i); }
        static int Before(string s, int i) { return i <= 0 ? 0 : TextRenderer.Whole(s, i - 1); }
        /// <summary>What Backspace takes: an emoji whole, of a consonant with a vowel sign on it the sign alone.</summary>
        static int Struck(string s, int i)
        {
            int from = Before(s, i);
            for (int k = from; k < i; k++) if (char.IsSurrogate(s[k])) return from;
            return Math.Max(0, i - 1);
        }
        /// <summary>Where the caret stands, in the control: for the window of an input method.</summary>
        public Rectangle CaretRectangle { get { Point p = PlaceOf(_caret); return new Rectangle(p.X, p.Y, 1, LineHeight); } }

        void ShowCaret()
        {
            Rectangle r = TextArea;
            if (_multiline)
            {
                int l = LineOf(_caret);
                if (l < _line) _line = l; else if (l >= _line + LinesShown) _line = l - LinesShown + 1;
                _line = Math.Max(0, Math.Min(MaxLine, _line));
                if (_wordWrap) { _scrollX = 0; return; }
            }
            int x = PlaceOf(_caret).X;
            if (x < r.X) _scrollX -= r.X - x; else if (x > r.Right - 1) _scrollX += x - (r.Right - 1);
            if (!_multiline) _scrollX = Math.Min(_scrollX, Math.Max(0, Font.Measure(Text + _composing) - r.Width + 1));
            else _scrollX = Math.Min(_scrollX, MaxX);
            if (_scrollX < 0) _scrollX = 0;
        }

        // ------------------------------------------------------------------ painting

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            List<string> lines = Lines();
            Rectangle r = TextArea;
            GraphicsState st = g.Save();
            g.SetClip(new RectangleF(r.X, r.Y, r.Width + 1, r.Height));
            Color color = Enabled ? ForeColor : PlaceholderColor;
            if (Text.Length == 0 && _composing.Length == 0 && !string.IsNullOrEmpty(PlaceholderText))
                TextRenderer.DrawText(g, PlaceholderText, Font, r, PlaceholderColor, TextFormatFlags.EndEllipsis | (Turned && _align == HorizontalAlignment.Left ? TextFormatFlags.Right : 0) | (_multiline ? 0 : TextFormatFlags.VerticalCenter));
            int from = SelectionStart, to = from + SelectionLength;
            bool focused = Focused;
            int shown = _multiline ? Math.Min(lines.Count, _line + LinesShown) : 1;
            for (int l = _multiline ? _line : 0; l < shown; l++)
            {
                string s = lines[l];
                int start = _lineStart[l], y = PlaceOf(start).Y;
                if (!_multiline && _composing.Length > 0) s = s.Insert(Math.Min(_caret, s.Length), _composing);
                int x = StartX(s);
                Draw(g, s, x, y, color);
                int a = Math.Max(from, start) - start, b = Math.Min(to, start + s.Length) - start;
                bool lineEnd = to > start + s.Length && from <= start + s.Length && l + 1 < lines.Count;
                if ((b > a || lineEnd) && to > from && (focused || _readOnly) && _composing.Length == 0)
                {
                    List<Rectangle> parts = Stretches(s, Math.Max(0, a), Math.Max(0, b));
                    if (lineEnd) { int end = Along(s, s.Length), w = LineHeight / 4; parts.Add(new Rectangle(AsRead(() => Bidi.FromRight(s)) ? end - w : end, 0, w, 0)); }
                    foreach (Rectangle part in parts)
                    {
                        GraphicsState sel = g.Save();
                        g.SetClip(new RectangleF(x + part.X, y, part.Width, LineHeight));
                        using (var br = new SolidBrush(SelectionColor)) g.FillRectangle(br, x + part.X, y, part.Width, LineHeight);
                        Draw(g, s, x, y, Color.White);
                        g.Restore(sel);
                    }
                }
                if (!_multiline && _composing.Length > 0)
                {
                    using (var pen = new Pen(color))
                        foreach (Rectangle part in Stretches(s, _caret, _caret + _composing.Length)) g.DrawLine(pen, x + part.X, y + LineHeight - 0.5f, x + part.Right, y + LineHeight - 0.5f);
                }
            }
            if (focused && _caretOn && !_readOnly)
            {
                Point p = PlaceOf(_caret);
                if (_composing.Length > 0) { string all = Text.Insert(_caret, _composing); p.X = StartX(all) + Along(all, _caret + _composing.Length); }
                using (var br = new SolidBrush(ForeColor)) g.FillRectangle(br, p.X, p.Y, Math.Max(1, LineHeight / 16), LineHeight);
            }
            g.Restore(st);
            using (var br = new SolidBrush(BarColor))
            {
                if (_multiline && MaxLine > 0) using (GraphicsPath path = Round(Thumb)) g.FillPath(br, path);
                if (MaxX > 0) using (GraphicsPath path = Round(WideThumb)) g.FillPath(br, path);
            }
            base.OnPaint(e);
        }
        void Draw(Graphics g, string s, int x, int y, Color c)
        {
            Font font = Strong != null && Strong.Contains(s) ? StrongFont : Font;
            if (s.Length > 0) AsRead(() => { TextRenderer.DrawText(g, s, font, new Rectangle(x, y, int.MaxValue / 4, LineHeight), c, TextFormatFlags.NoClipping); return 0; });
        }
        Rectangle Thumb
        {
            get
            {
                Size s = ClientSize;
                int w = BarWidth / 2 + 1, room = s.Height - 8, n = Lines().Count, h = Math.Max(24, room * LinesShown / Math.Max(1, n));
                return new Rectangle(BarLeft > 0 ? 4 : s.Width - w - 4, 4 + (room - h) * _line / Math.Max(1, MaxLine), w, h);
            }
        }
        Rectangle WideThumb
        {
            get
            {
                Size s = ClientSize;
                int h = BarWidth / 2 + 1, room = s.Width - 8 - BarWidth, w = Math.Max(24, (int)((long)room * TextWidth / Math.Max(1, _widest)));
                return new Rectangle(4 + BarLeft + (int)((long)(room - w) * _scrollX / Math.Max(1, MaxX)), s.Height - h - 4, w, h);
            }
        }
        static GraphicsPath Round(Rectangle r)
        {
            var p = new GraphicsPath(); int d = Math.Min(r.Width, r.Height);
            if (r.Height >= r.Width) { p.AddArc(r.X, r.Y, d, d, 180, 180); p.AddArc(r.X, r.Bottom - d, d, d, 0, 180); }
            else { p.AddArc(r.X, r.Y, d, d, 90, 180); p.AddArc(r.Right - d, r.Y, d, d, 270, 180); }
            p.CloseFigure();
            return p;
        }

        // ------------------------------------------------------------------ the caret and the focus

        protected override void OnGotFocus(EventArgs e) { Blink(true); Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Blink(false); _composing = ""; _dragging = false; _typing = false; Invalidate(); base.OnLostFocus(e); }
        void Blink(bool on)
        {
            _caretOn = on;
            if (!on) { if (_blink != null) _blink.Stop(); return; }
            if (_blink == null) { _blink = new Timer { Interval = 530 }; _blink.Tick += delegate { _caretOn = !_caretOn; Invalidate(); }; }
            _blink.Stop(); _blink.Start();
        }
        protected override void Dispose(bool disposing) { if (disposing && _blink != null) { _blink.Dispose(); _blink = null; } base.Dispose(disposing); }
        protected override void OnResize(EventArgs e) { _lines = null; _line = Math.Min(_line, MaxLine); if (!_multiline && Bidi.Needed(Text)) ShowCaret(); base.OnResize(e); }
        protected override void OnFontChanged(EventArgs e) { _lines = null; base.OnFontChanged(e); }

        // ------------------------------------------------------------------ the mouse

        bool OverBar(Point p) { return _multiline && MaxLine > 0 && (BarLeft > 0 ? p.X < BarWidth : p.X >= ClientSize.Width - BarWidth); }
        bool OverWideBar(Point p) { return MaxX > 0 && p.Y >= ClientSize.Height - BarWidth; }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            if (OverBar(e.Location)) { Rectangle t = Thumb; _dragBar = true; _dragOffset = t.Contains(e.Location) ? e.Y - t.Y : t.Height / 2; DragBar(e.Y); return; }
            if (OverWideBar(e.Location)) { Rectangle w = WideThumb; _dragWide = true; _dragOffset = w.Contains(e.Location) ? e.X - w.X : w.Width / 2; DragWide(e.X); return; }
            int i = IndexAt(e.Location);
            if (e.Clicks > 1) { SelectWord(i); _wordAt = Application.Now; return; }
            if (Application.Now - _wordAt < Application.DoubleClickTime) { if (_multiline) { int l = LineOf(i); Select(_lineStart[l], Lines()[l].Length); } else SelectAll(); return; }
            bool more = (Application.ModifierKeys & Keys.Shift) != 0;
            _caret = i; if (!more) _anchor = i;
            _dragging = true; _typing = false;
            Blink(true); Invalidate();
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragBar) { DragBar(e.Y); return; }
            if (_dragWide) { DragWide(e.X); return; }
            Cursor = !_dragging && (OverBar(e.Location) || OverWideBar(e.Location)) ? CursorShape.Default : CursorShape.IBeam;   // a scroll bar is no text
            if (!_dragging) return;
            _caret = IndexAt(e.Location); ShowCaret(); Invalidate();
        }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _dragging = false; _dragBar = _dragWide = false; }
        protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if (!Capture) { _dragging = false; _dragBar = _dragWide = false; } }
        void DragBar(int y) { Rectangle t = Thumb; int room = ClientSize.Height - 8 - t.Height; FirstLine = room <= 0 ? 0 : (int)Math.Round((y - _dragOffset - 4) / (double)room * MaxLine); }
        bool _dragWide;
        void ScrollWide(int x) { _scrollX = Math.Max(0, Math.Min(MaxX, x)); Invalidate(); }
        void DragWide(int x) { Rectangle t = WideThumb; int room = ClientSize.Width - 8 - BarWidth - t.Width; ScrollWide(room <= 0 ? 0 : (int)Math.Round((x - _dragOffset - 4 - BarLeft) / (double)room * MaxX)); }
        int _wheelAcc;   // wheel units not yet turned into a step
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (MaxX > 0 && (Application.ModifierKeys & Keys.Shift) != 0) { e.Handled = true; ScrollWide(_scrollX - MouseEventArgs.Notches(ref _wheelAcc, e.Delta) * 6 * LineHeight); }   // sideways, as everywhere with Shift
            else if (_multiline && MaxLine > 0) { e.Handled = true; FirstLine = _line - MouseEventArgs.Notches(ref _wheelAcc, e.Delta) * 3; }
            base.OnMouseWheel(e);
        }
        void SelectWord(int i)
        {
            string t = Text; int a = i, b = i;
            while (a > 0 && Word(t[a - 1])) a--;
            while (b < t.Length && Word(t[b])) b++;
            if (a == b) b = After(t, b);
            _anchor = a; _caret = b; Invalidate();
        }
        /// <summary>A letter of a word; the signs on a letter (a vowel of Hindi, an accent of its own) are part of it.</summary>
        static bool Word(char c)
        {
            UnicodeCategory k = char.GetUnicodeCategory(c);
            return char.IsLetterOrDigit(c) || c == '_' || k == UnicodeCategory.NonSpacingMark || k == UnicodeCategory.SpacingCombiningMark;
        }

        // ------------------------------------------------------------------ the keys

        protected override bool IsInputKey(Keys k)
        {
            switch (k & Keys.KeyCode)
            {
                case Keys.Left: case Keys.Right: case Keys.Home: case Keys.End: return (k & Keys.Alt) == 0;
                case Keys.Up: case Keys.Down: case Keys.PageUp: case Keys.PageDown: return _multiline;
                case Keys.Enter: return _multiline && !_readOnly;
            }
            return base.IsInputKey(k);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Handled) return;
            bool ctrl = e.Control && !e.Alt, shift = e.Shift;
            e.Handled = true;
            Keys key = e.KeyCode;
            if ((key == Keys.Left || key == Keys.Right) && AsRead(() => Bidi.FromRight(Lines()[LineOf(_caret)]))) key = key == Keys.Left ? Keys.Right : Keys.Left;   // back is to the right there
            switch (key)
            {
                case Keys.Left: Go(!shift && SelectionLength > 0 && !ctrl ? SelectionStart : ctrl ? WordLeft(_caret) : Before(Text, _caret), shift); return;
                case Keys.Right: Go(!shift && SelectionLength > 0 && !ctrl ? SelectionStart + SelectionLength : ctrl ? WordRight(_caret) : After(Text, _caret), shift); return;
                case Keys.Home: Go(ctrl || !_multiline ? 0 : _lineStart[LineOf(_caret)], shift); return;
                case Keys.End: { int l = LineOf(_caret); Go(ctrl || !_multiline ? Text.Length : _lineStart[l] + Lines()[l].Length, shift); return; }
                case Keys.Up: case Keys.Down: case Keys.PageUp: case Keys.PageDown:
                    if (!_multiline) break;
                    { int d = e.KeyCode == Keys.Up ? -1 : e.KeyCode == Keys.Down ? 1 : e.KeyCode == Keys.PageUp ? -LinesShown : LinesShown; Point p = PlaceOf(_caret); if (_readOnly && !shift) FirstLine = _line + d; else Go(IndexAt(new Point(p.X, p.Y + d * LineHeight + LineHeight / 2)), shift); }
                    return;
                case Keys.Back: if (!_readOnly) { if (SelectionLength == 0) _anchor = ctrl ? WordLeft(_caret) : Struck(Text, _caret); Replace("", false); } return;
                case Keys.Delete: if (shift) { Cut(); return; } if (!_readOnly) { if (SelectionLength == 0) _anchor = ctrl ? WordRight(_caret) : After(Text, _caret); Replace("", false); } return;
                case Keys.Insert: if (ctrl) Copy(); else if (shift) Paste(); return;
                case Keys.Enter: if (_multiline && !_readOnly) { Replace("\n", false); return; } break;
                case Keys.A: if (ctrl) { SelectAll(); return; } break;
                case Keys.C: if (ctrl) { Copy(); return; } break;
                case Keys.X: if (ctrl) { Cut(); return; } break;
                case Keys.V: if (ctrl) { Paste(); return; } break;
                case Keys.Z: if (ctrl) { if (shift) Redo(); else Undo(); return; } break;
                case Keys.Y: if (ctrl) { Redo(); return; } break;
            }
            e.Handled = false;
        }
        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            base.OnKeyPress(e);
            if (e.Handled || _readOnly || e.KeyChar < 32 || e.KeyChar == 127) return;
            Replace(e.KeyChar.ToString(), true);
        }

        void Go(int to, bool select) { _caret = to; if (!select) _anchor = to; _typing = false; ShowCaret(); Blink(Focused); Invalidate(); }
        int WordLeft(int i) { string t = Text; while (i > 0 && !Word(t[i - 1])) i--; while (i > 0 && Word(t[i - 1])) i--; return i; }
        int WordRight(int i) { string t = Text; while (i < t.Length && Word(t[i])) i++; while (i < t.Length && !Word(t[i])) i++; return i; }

        // ------------------------------------------------------------------ changes

        /// <summary>Puts a text in the place of the selection. typed: a letter of the keyboard - a row of them is one step back.</summary>
        void Replace(string s, bool typed)
        {
            s = _multiline ? s : Clean(s);
            if (UpperCase) s = s.ToUpperInvariant();
            int a = SelectionStart, n = SelectionLength;
            int room = MaxLength - (Text.Length - n);
            if (s.Length > room) s = s.Substring(0, Math.Max(0, room));
            if (s.Length == 0 && n == 0) return;
            if (!typed || !_typing || n > 0) { _undo.Add(new Step { Text = Text, Caret = _caret, Anchor = _anchor }); if (_undo.Count > 200) _undo.RemoveAt(0); }
            _redo.Clear();
            _typing = typed;
            Put(Text.Remove(a, n).Insert(a, s), a + s.Length, a + s.Length);
        }
        void Put(string text, int caret, int anchor)
        {
            _lines = null;
            _caret = Math.Min(caret, text.Length); _anchor = Math.Min(anchor, text.Length);
            base.Text = text;
            ShowCaret(); Blink(Focused); Invalidate();
        }
        public void Undo() { Back(_undo, _redo); }
        public void Redo() { Back(_redo, _undo); }
        void Back(List<Step> from, List<Step> to)
        {
            if (_readOnly || from.Count == 0) return;
            Step s = from[from.Count - 1]; from.RemoveAt(from.Count - 1);
            to.Add(new Step { Text = Text, Caret = _caret, Anchor = _anchor });
            _typing = false;
            Put(s.Text, s.Caret, s.Anchor);
        }
        public void Copy() { if (SelectionLength > 0) Application.SetClipboard(SelectedText.Replace("\n", Environment.NewLine)); }
        public void Cut() { Copy(); if (!_readOnly && SelectionLength > 0) Replace("", false); }
        public void Paste() { if (_readOnly) return; Application.GetClipboard(t => { if (!IsDisposed && !string.IsNullOrEmpty(t)) Replace(Clean(t), false); }); }

        /// <summary>What an input method has written so far: shown at the caret, not yet part of the text.</summary>
        public string Composing { get { return _composing; } set { if (_readOnly) return; _composing = value ?? ""; if (_composing.Length > 0 && SelectionLength > 0) Replace("", false); ShowCaret(); Invalidate(); } }
    }
}
