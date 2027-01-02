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
using SkiaSharp;

namespace RgbManagerForMsiLaptops.Ui
{
    // The text half of the toolkit: one typeface in a size of its own, measured in whole pixels a letter (the letters sit on the
    // pixels, as Windows' own ClearType puts them), with the letters the typeface lacks taken from whatever the system has.
    // The scripts whose letters change with their neighbors (Hindi, Bengali, Tamil, Telugu, Thai, Arabic ...) are shaped (Shaper),
    // and a line with letters that run from right to left is drawn in the order Bidi gives.

    [Flags]
    public enum TextFormatFlags
    {
        Left = 0, Top = 0, HorizontalCenter = 1, Right = 2, VerticalCenter = 4, Bottom = 8,
        WordBreak = 16, SingleLine = 32, NoPrefix = 64, NoPadding = 128, EndEllipsis = 256, NoClipping = 512, TextBoxControl = 1024
    }

    public sealed class Font : IDisposable
    {
        public readonly float Size;       // pixels, the em square's height
        public readonly FontStyle Style;
        readonly SKTypeface _face;
        readonly SKFont _font, _smooth;   // on the pixels with ClearType's edges; the pictures' letters: gray edges, between the pixels
        readonly Dictionary<string, int> _widths = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly Dictionary<SKTypeface, SKFont[]> _others = new Dictionary<SKTypeface, SKFont[]>();
        readonly Dictionary<SKTypeface, SKFont> _shaped = new Dictionary<SKTypeface, SKFont>();

        public Font(string family, float size, FontStyle style = FontStyle.Regular)
        {
            Size = size; Style = style;
            _face = Faces.Find(family, style);
            _font = Make(_face, false); _smooth = Make(_face, true);
            SKFontMetrics m = _font.Metrics;
            Ascent = (int)Math.Ceiling(-m.Ascent - 0.01f); Descent = (int)Math.Ceiling(m.Descent - 0.01f);   // as Windows counts a line
            Height = Ascent + Descent;
        }

        SKFont Make(SKTypeface face, bool smooth)
        {
            // Windows: the letters and their widths as its own programs have them; elsewhere the typeface's own hints bend them too much
            SKFontHinting hints = smooth ? SKFontHinting.None : OperatingSystem.IsWindows() ? SKFontHinting.Full : SKFontHinting.Slight;
            return new SKFont(face, Size) { Edging = smooth ? SKFontEdging.Antialias : SKFontEdging.SubpixelAntialias, Hinting = hints, Subpixel = smooth, BaselineSnap = !smooth };
        }

        /// <summary>Whole pixels above and below the line the letters stand on; Height = a line of it.</summary>
        public readonly int Ascent, Descent, Height;

        /// <summary>The text's width in whole pixels.</summary>
        public int Measure(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            int w;
            lock (_widths)
            {
                if (_widths.TryGetValue(text, out w)) return w;
                float sum = 0;
                foreach (Run r in Runs(text, false)) sum += WidthOf(text, r);
                w = (int)Math.Ceiling(sum - 0.01f);
                if (_widths.Count > 2000) _widths.Clear();
                _widths[text] = w;
                return w;
            }
        }

        /// <summary>The text's width as a picture's letters take it (DrawString): not in whole pixels.</summary>
        public float Width(string text)
        {
            float sum = 0;
            if (!string.IsNullOrEmpty(text)) foreach (Run r in Runs(text, true)) sum += WidthOf(text, r);
            return sum;
        }

        /// <summary>Shaped: the letters of one script that take their form and place from each other.</summary>
        struct Run { public SKFont Font; public int From, Length; public bool Shaped, RightToLeft; }

        float WidthOf(string text, Run r)
        {
            ReadOnlySpan<char> piece = text.AsSpan(r.From, r.Length);
            return r.Shaped ? Shaper.Of(r.Font.Typeface).Shape(piece, Size, r.RightToLeft).Width : r.Font.MeasureText(piece);
        }

        /// <summary>The text in pieces of one typeface (and of one script, where that is shaped) each: nearly always one, the font's own.</summary>
        IEnumerable<Run> Runs(string text, bool smooth)
        {
            SKFont own = smooth ? _smooth : _font;
            if (!Shaper.Needed(text) && own.ContainsGlyphs(text)) { yield return new Run { Font = own, From = 0, Length = text.Length }; yield break; }
            if (!Bidi.Needed(text)) { foreach (Run r in Runs(text, 0, text.Length, smooth)) yield return r; yield break; }
            foreach (Bidi.Piece p in Bidi.Pieces(text))
            {
                if (!p.RightToLeft) { foreach (Run r in Runs(text, p.From, p.From + p.Length, smooth)) yield return r; continue; }
                var turned = new List<Run>(Runs(text, p.From, p.From + p.Length, smooth));
                for (int i = turned.Count - 1; i >= 0; i--) { Run r = turned[i]; r.RightToLeft = r.Shaped = true; r.Font = ForShaping(r.Font.Typeface, smooth); yield return r; }
            }
        }

        IEnumerable<Run> Runs(string text, int from, int end, bool smooth)
        {
            SKFont own = smooth ? _smooth : _font;
            int script = 0; SKFont now = null;
            for (int i = from; i < end;)
            {
                int step = char.IsHighSurrogate(text[i]) && i + 1 < end && char.IsLowSurrogate(text[i + 1]) ? 2 : 1;
                int code = step == 2 ? char.ConvertToUtf32(text[i], text[i + 1]) : text[i];
                int s = Shaper.ScriptOf(code);
                if (script != 0 && s == Shaper.Any) { i += step; continue; }   // a joiner or a full stop goes with the letters before it
                SKFont f = own.ContainsGlyph(code) || code < 32 ? own : Other(code, smooth) ?? own;
                if (s != 0) f = ForShaping(f.Typeface, smooth);
                if (now != null && (s != script || !ReferenceEquals(f, now))) { yield return new Run { Font = now, From = from, Length = i - from, Shaped = script != 0 }; from = i; }
                now = f; script = s; i += step;
            }
            if (now != null) yield return new Run { Font = now, From = from, Length = end - from, Shaped = script != 0 };
        }

        SKFont Other(int code, bool smooth)
        {
            SKTypeface face = Faces.With(code, Style);
            if (face == null) return null;
            SKFont[] pair;
            if (!_others.TryGetValue(face, out pair)) _others[face] = pair = new[] { Make(face, false), Make(face, true) };
            return pair[smooth ? 1 : 0];
        }

        /// <summary>The font of shaped letters: between the pixels, so that the ones that hang together (the line over Hindi's) meet.</summary>
        SKFont ForShaping(SKTypeface face, bool smooth)
        {
            SKFont f;
            if (smooth) return face == _face ? _smooth : _others[face][1];
            if (!_shaped.TryGetValue(face, out f)) { f = Make(face, false); f.Subpixel = true; f.Hinting = SKFontHinting.Slight; _shaped[face] = f; }
            return f;
        }

        /// <summary>mirrored: the window is drawn from right to left (Control.Mirrored); the text stands where it would, but is not turned around with the rest.</summary>
        internal void Draw(SKCanvas canvas, string text, float x, float baseline, SKPaint paint, bool onPixels, bool mirrored)
        {
            if (mirrored)
            {
                int was = canvas.Save();
                canvas.Translate(2 * x + (onPixels ? Measure(text) : Width(text)), 0); canvas.Scale(-1, 1);
                Draw(canvas, text, x, baseline, paint, onPixels, false);
                canvas.RestoreToCount(was);
                return;
            }
            foreach (Run r in Runs(text, !onPixels))
            {
                ReadOnlySpan<char> piece = text.AsSpan(r.From, r.Length);
                if (r.Shaped)
                {
                    Shaper.Line line = Shaper.Of(r.Font.Typeface).Shape(piece, Size, r.RightToLeft);
                    using (var b = new SKTextBlobBuilder())
                    {
                        b.AddPositionedRun(line.Glyphs, r.Font, line.Places);
                        using (SKTextBlob blob = b.Build()) if (blob != null) canvas.DrawText(blob, x, baseline, paint);
                    }
                    x += line.Width;
                    continue;
                }
                using (SKTextBlob blob = SKTextBlob.Create(piece, r.Font)) if (blob != null) canvas.DrawText(blob, x, baseline, paint);
                x += r.Font.MeasureText(piece);
            }
        }

        /// <summary>Where each letter of a line begins and ends, in pixels from the line's left end: a letter that runs from right to left begins at its right.</summary>
        void Places(string text, float[] begins, float[] ends)
        {
            float x = 0;
            foreach (Run r in Runs(text, false))
            {
                ReadOnlySpan<char> piece = text.AsSpan(r.From, r.Length);
                float width = WidthOf(text, r);
                Shaper.Line line = r.Shaped ? Shaper.Of(r.Font.Typeface).Shape(piece, Size, r.RightToLeft) : default;
                float[] shaped = r.Shaped ? line.Ends() : null;
                float at = 0;
                for (int i = 0; i < r.Length; i++)
                {
                    float next = r.Shaped ? shaped[i] : r.Font.MeasureText(piece.Slice(0, i + 1));
                    begins[r.From + i] = r.RightToLeft ? x + width - at : x + at;
                    ends[r.From + i] = r.RightToLeft ? x + width - next : x + next;
                    at = next;
                }
                x += width;
            }
        }
        /// <summary>Where the caret stands before a letter of a line that has two directions (behind the last one: at its end).</summary>
        public int CaretX(string text, int index)
        {
            if (text.Length == 0) return 0;
            float[] b = new float[text.Length], e = new float[text.Length];
            Places(text, b, e);
            return (int)Math.Round(index < text.Length ? b[Math.Max(0, index)] : e[text.Length - 1]);
        }
        /// <summary>The place between two letters that is nearest to x.</summary>
        public int CaretAt(string text, int x)
        {
            float[] b = new float[text.Length], e = new float[text.Length];
            Places(text, b, e);
            int best = 0; float least = float.MaxValue;
            for (int i = 0; i <= text.Length && text.Length > 0; i++)
            {
                float off = Math.Abs((i < text.Length ? b[i] : e[text.Length - 1]) - x);
                if (off < least) { least = off; best = i; }
            }
            return best;
        }
        /// <summary>What the letters from one place to another cover: more than one stretch where the direction changes between them.</summary>
        public List<Rectangle> Stretches(string text, int from, int to)
        {
            var all = new List<Rectangle>();
            float[] b = new float[text.Length], e = new float[text.Length];
            Places(text, b, e);
            for (int i = Math.Max(0, from); i < Math.Min(to, text.Length); i++)
            {
                int left = (int)Math.Round(Math.Min(b[i], e[i])), right = (int)Math.Round(Math.Max(b[i], e[i]));
                if (all.Count > 0 && left <= all[all.Count - 1].Right && right >= all[all.Count - 1].Left) all[all.Count - 1] = Rectangle.FromLTRB(Math.Min(left, all[all.Count - 1].Left), 0, Math.Max(right, all[all.Count - 1].Right), 0);
                else all.Add(Rectangle.FromLTRB(left, 0, right, 0));
            }
            return all;
        }

        public void Dispose() { }   // the fonts are shared (Theme.Font) and live as long as the app
    }

    /// <summary>
    /// The letters of the scripts that are not simply set side by side: a vowel stands before, above or below its
    /// consonant, two consonants become one form. HarfBuzz, which the window's toolkit brings with it, says which forms and
    /// where. One for each typeface, for as long as the app runs.
    /// </summary>
    sealed class Shaper
    {
        public const int Any = -1;   // of the script it stands in

        /// <summary>The script a letter is shaped with (a number of its own for each block of Unicode); 0: it needs no shaping.</summary>
        public static int ScriptOf(int code)
        {
            if (code == 0x200C || code == 0x200D || code == 0x964 || code == 0x965) return Any;   // the joiners, the full stops India's scripts share
            return code >= 0x900 && code < 0xE80 ? code >> 7 : Bidi.ScriptOf(code);
        }

        public static bool Needed(string text)
        {
            foreach (char c in text) if (c >= 0x590 && ScriptOf(c) != 0) return true;
            return false;
        }

        static readonly Dictionary<SKTypeface, Shaper> _all = new Dictionary<SKTypeface, Shaper>();
        readonly HarfBuzzSharp.Font _font;
        readonly float _em;

        public static Shaper Of(SKTypeface face)
        {
            lock (_all)
            {
                Shaper s;
                if (!_all.TryGetValue(face, out s)) _all[face] = s = new Shaper(face);
                return s;
            }
        }

        Shaper(SKTypeface typeface)
        {
            int index;
            SKStreamAsset data = typeface.OpenStream(out index);
            IntPtr at = data.GetMemoryBase();
            HarfBuzzSharp.Blob blob;
            if (at != IntPtr.Zero) blob = new HarfBuzzSharp.Blob(at, data.Length, HarfBuzzSharp.MemoryMode.ReadOnly, data.Dispose);
            else { var bytes = new byte[data.Length]; data.Read(bytes, bytes.Length); data.Dispose(); blob = HarfBuzzSharp.Blob.FromStream(new System.IO.MemoryStream(bytes)); }
            using (blob)
            using (var face = new HarfBuzzSharp.Face(blob, index))
            {
                _em = face.UnitsPerEm;
                _font = new HarfBuzzSharp.Font(face);
                _font.SetScale(face.UnitsPerEm, face.UnitsPerEm);
            }
        }

        public struct Line
        {
            public ushort[] Glyphs; public SKPoint[] Places; public float Width;
            public int[] From; public float[] Advance;   // of each form: the first of the letters it is made of, and how far it goes
            /// <summary>How far the line goes up to the end of each letter, in the order they are read; those that make one form share it equally.</summary>
            public float[] Ends()
            {
                var ends = new float[Letters];
                foreach (int f in From) if (f > 0) ends[f - 1] = -1;   // (a form begins behind this letter)
                var go = new float[Letters];
                for (int i = 0; i < Glyphs.Length; i++) go[From[i]] += Advance[i];
                float at = 0;
                for (int i = 0; i < Letters;)
                {
                    int end = i; while (end < Letters - 1 && ends[end] >= 0) end++;
                    for (int k = i; k <= end; k++) ends[k] = at + go[i] * (k - i + 1) / (end - i + 1);
                    at += go[i]; i = end + 1;
                }
                return ends;
            }
            public int Letters;
        }

        /// <summary>The forms of these letters, all of one script, and where they stand at this size.</summary>
        public Line Shape(ReadOnlySpan<char> text, float size, bool rightToLeft = false)
        {
            using (var b = new HarfBuzzSharp.Buffer())
            {
                b.AddUtf16(text);
                if (Faces.Language != null) b.Language = new HarfBuzzSharp.Language(Faces.Language);   // Marathi writes some of Hindi's letters its own way
                b.GuessSegmentProperties();
                if (rightToLeft) b.Direction = HarfBuzzSharp.Direction.RightToLeft;   // (a bracket alone says nothing of it; and it is turned with the text)
                lock (_font) _font.Shape(b);
                ReadOnlySpan<HarfBuzzSharp.GlyphInfo> forms = b.GetGlyphInfoSpan();
                ReadOnlySpan<HarfBuzzSharp.GlyphPosition> places = b.GetGlyphPositionSpan();
                var line = new Line { Glyphs = new ushort[forms.Length], Places = new SKPoint[forms.Length], From = new int[forms.Length], Advance = new float[forms.Length], Letters = text.Length };
                float unit = size / _em, x = 0;
                for (int i = 0; i < forms.Length; i++)
                {
                    line.Glyphs[i] = (ushort)forms[i].Codepoint;
                    line.Places[i] = new SKPoint(x + places[i].XOffset * unit, -places[i].YOffset * unit);
                    line.From[i] = (int)forms[i].Cluster; line.Advance[i] = places[i].XAdvance * unit;
                    x += line.Advance[i];
                }
                line.Width = x;
                return line;
            }
        }
    }

    /// <summary>The typefaces: the app's own, found once, and the ones that fill in for a letter it lacks.</summary>
    public static class Faces
    {
        /// <summary>The language of the app's texts, by its script ("zh-Hant", "ja"; null: none): the same Chinese character is drawn differently in each.</summary>
        public static string Language;
        static readonly Dictionary<string, SKTypeface> _found = new Dictionary<string, SKTypeface>();
        static readonly Dictionary<(int, FontStyle, string), SKTypeface> _with = new Dictionary<(int, FontStyle, string), SKTypeface>();

        static SKFontStyle StyleOf(FontStyle s)
        {
            return new SKFontStyle((s & FontStyle.Bold) != 0 ? SKFontStyleWeight.Bold : SKFontStyleWeight.Normal, SKFontStyleWidth.Normal, (s & FontStyle.Italic) != 0 ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright);
        }

        /// <summary>Where the system has no typeface of that name: the first of these it has, else its own choice.</summary>
        static readonly string[] Stand = { "Selawik", "Inter", "Noto Sans", "Ubuntu", "Cantarell", "DejaVu Sans" };
        static readonly string[] StandMono = { "JetBrains Mono", "Noto Sans Mono", "Ubuntu Mono", "DejaVu Sans Mono", "Liberation Mono" };

        internal static SKTypeface Find(string family, FontStyle style)
        {
            string key = family + "|" + (int)style;
            lock (_found)
            {
                SKTypeface face;
                if (_found.TryGetValue(key, out face)) return face;
                face = Match(family, style);
                if (face == null) foreach (string f in family == "Consolas" ? StandMono : Stand) if ((face = Match(f, style)) != null) break;
                // (its own choice by a letter: SKTypeface.Default is a typeface without letters and 0 high where fontconfig names none for no family)
                return _found[key] = face ?? SKFontManager.Default.MatchCharacter(family == "Consolas" ? "monospace" : "sans-serif", StyleOf(style), null, 'a') ?? SKTypeface.Default;
            }
        }

        static SKTypeface Match(string family, FontStyle style)
        {
            // Windows names a family's semibold as a family of its own; the font managers know it as a weight of the family
            const string semibold = " Semibold";
            bool half = family.EndsWith(semibold, StringComparison.Ordinal);
            string name = half ? family.Substring(0, family.Length - semibold.Length) : family;
            SKFontStyle s = StyleOf(style);
            SKTypeface f = SKFontManager.Default.MatchFamily(name, half && s.Weight == (int)SKFontStyleWeight.Normal ? new SKFontStyle(SKFontStyleWeight.SemiBold, s.Width == 0 ? SKFontStyleWidth.Normal : (SKFontStyleWidth)s.Width, s.Slant) : s);
            return f != null && string.Equals(f.FamilyName, name, StringComparison.OrdinalIgnoreCase) ? f : null;
        }

        public static SKTypeface With(int code, FontStyle style)
        {
            var key = (code, style, Language);
            lock (_with)
            {
                SKTypeface face;
                if (!_with.TryGetValue(key, out face)) _with[key] = face = SKFontManager.Default.MatchCharacter(null, StyleOf(style), Language == null ? null : new[] { Language }, code);
                return face;
            }
        }
    }

    public static class TextRenderer
    {
        const string Dots = "…";

        public static Size MeasureText(string text, Font font) { return new Size(font.Measure(text), font.Height); }

        /// <summary>One line of text in a rectangle (the pages break their lines themselves: UiUtil.WrapLines).</summary>
        public static void DrawText(Graphics g, string text, Font font, Rectangle r, Color color, TextFormatFlags flags)
        {
            if (string.IsNullOrEmpty(text) || r.Width <= 0 || r.Height <= 0) return;
            int w = font.Measure(text);
            if (w > r.Width && (flags & TextFormatFlags.EndEllipsis) != 0) { text = Shorten(text, font, r.Width); w = font.Measure(text); }
            int x = (flags & TextFormatFlags.HorizontalCenter) != 0 ? r.X + (r.Width - w) / 2 : (flags & TextFormatFlags.Right) != 0 ? r.Right - w : r.X;
            int y = (flags & TextFormatFlags.VerticalCenter) != 0 ? r.Y + (r.Height - font.Height) / 2 : (flags & TextFormatFlags.Bottom) != 0 ? r.Bottom - font.Height : r.Y;
            bool clip = (flags & TextFormatFlags.NoClipping) == 0 && (w > r.Width || font.Height > r.Height);
            if (clip) { g.Canvas.Save(); g.Canvas.ClipRect(new SKRect(r.Left, r.Top, r.Right, r.Bottom)); }
            using (var p = new SKPaint { Color = Sk.Of(color), IsAntialias = true }) font.Draw(g.Canvas, text, x, y + font.Ascent, p, true, g.Mirrored);
            if (clip) g.Canvas.Restore();
        }

        /// <summary>As much of the text as fits with three dots behind it.</summary>
        static string Shorten(string text, Font font, int width)
        {
            int lo = 0, hi = text.Length;   // lo letters fit, hi do not
            while (hi - lo > 1)
            {
                int mid = (lo + hi) / 2;
                if (font.Measure(text.Substring(0, mid).TrimEnd() + Dots) <= width) lo = mid; else hi = mid;
            }
            return text.Substring(0, Whole(text, lo)).TrimEnd() + Dots;
        }

        /// <summary>The last place at or before i that is not inside a letter: a pair of surrogates, a consonant and the vowel on it, an emoji of several.</summary>
        internal static int Whole(string text, int i)
        {
            int whole = 0;
            for (int next; whole < text.Length && (next = whole + StringInfo.GetNextTextElementLength(text, whole)) <= i; whole = next) { }
            return whole;
        }
    }
}
