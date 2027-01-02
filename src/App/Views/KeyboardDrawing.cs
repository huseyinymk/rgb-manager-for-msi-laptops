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
using RgbManagerForMsiLaptops.Engine;
using RgbManagerForMsiLaptops.Ui;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// A keyboard's look as data, drawn by the app at run time. A keyboard zone's device package
    /// may carry a "drawing" file: the plate, the key caps and every key's legends (letters in the keyboard's own
    /// lettering, icons, the small indicator dots), all as vectors - no picture. KeyboardView draws it at the size it
    /// shows the keyboard, so it is sharp at every size, and lights the legends in the key's LED color as it
    /// lights the dark strokes of a package's picture.
    ///
    /// The file and its grammar are the engine's (KeyboardDrawingData: the package checker reads it
    /// with the same Parse, so a drawing this class could not draw is refused there); this class draws its data.
    /// </summary>
    public sealed class KeyboardDrawing
    {
        /// <summary>The drawing's data, as KeyboardDrawingData.Parse read it.</summary>
        readonly KeyboardDrawingData _data;

        public KeyboardDrawing(KeyboardDrawingData data) { _data = data; }

        public float Width { get { return _data.Width; } }
        public float Height { get { return _data.Height; } }
        public List<KeyboardDrawingData.Key> Keys { get { return _data.Keys; } }

        /// <summary>The key of a zone key's code, or null.</summary>
        public KeyboardDrawingData.Key KeyOf(int code) { return _data.KeyOf(code); }

        static Color C(int rgb) { return Color.FromArgb((rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255); }

        // ------------------------------------------------------------------ drawing

        /// <summary>
        /// What the light shines through - the print,
        /// a clear cap, a cap's lit sides - as it looks with no light behind it: dark enough that a light going out only ever
        /// gets darker, and the letters can still be read.
        /// </summary>
        static Color Unlit(int color) { Color c = C(color); return Shade(c, Math.Min(0.7f, 70f / Math.Max(1f, Math.Max(c.R, Math.Max(c.G, c.B))))); }

        /// <summary>
        /// The unlit keyboard at `scale` pixels per drawing unit: the plate, every cap and its legends in ink (the dots
        /// are dark holes like the lettering). legendsOf gives a key's legends (a keyboard layout's: LegendsFor); null
        /// = the drawing's own. dead: the keys drawn as keys without a LED (the cap style's virtualShade), by their code -
        /// the package's answer (the drawing had a "virtual" flag of its own, a second source that
        /// could disagree with the package's virtualKeys); null = none.
        /// </summary>
        public Bitmap RenderArt(float scale, Func<KeyboardDrawingData.Key, IList<KeyboardDrawingData.Legend>> legendsOf, ICollection<int> dead)
        {
            // the size KeyboardView shows the drawing at: its extent rounded UP to whole units, then
            // scaled (ComputeLayout's dw / dh). The picture was the extent itself scaled - one pixel narrower for a drawing of
            // a fractional size, and the view's composite kept a black column (or row) where the plate should have been
            int w = Math.Max(1, (int)Math.Round((int)Math.Ceiling(Width) * scale)), h = Math.Max(1, (int)Math.Round((int)Math.Ceiling(Height) * scale));
            var bmp = new Bitmap(w, h);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                DrawPlate(g, w, h);
                foreach (KeyboardDrawingData.Key k in Keys) DrawCap(g, k, scale, dead != null && dead.Contains(k.Code));
                foreach (KeyboardDrawingData.Mark m in _data.Marks)
                    using (var path = new GraphicsPath())
                    using (var mp = new Pen(C(m.C), m.W * scale))
                    {
                        mp.StartCap = LineCap.Flat; mp.EndCap = LineCap.Flat;
                        path.AddLine(m.X1 * scale, m.Y1 * scale, m.X2 * scale, m.Y2 * scale);
                        g.DrawPath(mp, path);
                    }
                Color print = Unlit(_data.Ink);
                using (var ink = new SolidBrush(print))
                using (var pen = new Pen(print))
                {
                    foreach (KeyboardDrawingData.Key k in Keys)
                    {
                        foreach (KeyboardDrawingData.Legend l in legendsOf != null ? legendsOf(k) : k.Legends)
                        {
                            if (l.Light >= 1) { DrawLegend(g, k, l, scale, pen, ink, true); continue; }
                            // what is seen through a clear cap lies in its shade, so that the print over it reads
                            // (it was drawn in the ink, as light as the letter)
                            Color shade = Color.FromArgb(90, Color.Black);
                            using (var sp = new Pen(shade)) using (var sb = new SolidBrush(shade)) DrawLegend(g, k, l, scale, sp, sb, true);
                        }
                        if (k.DotR > 0)
                        {
                            float r = k.DotR * scale;
                            g.FillEllipse(ink, (k.X + k.DotX) * scale - r, (k.Y + k.DotY) * scale - r, 2 * r, 2 * r);
                        }
                    }
                }
            }
            return bmp;
        }

        void DrawPlate(Graphics g, int w, int h)
        {
            KeyboardDrawingData.PlateStyle plate = _data.Plate;
            Color edge = C(plate.Edge);
            using (var b = new SolidBrush(edge)) g.FillRectangle(b, 0, 0, w, h);
            float cx = plate.GlowX * w, cy = plate.GlowY * h, rx = plate.RadiusX * w, ry = plate.RadiusY * h;
            if (rx <= 0 || ry <= 0) return;
            var glow = new RectangleF(cx - rx, cy - ry, 2 * rx, 2 * ry);
            using (var pg = new RadialBrush(glow, C(plate.Centre), Color.FromArgb(0, edge))) g.FillEllipse(pg, glow);
        }

        /// <summary>A key's face (inside its rim) at `scale`.</summary>
        static RectangleF Face(KeyboardDrawingData.Key k, float scale) { return new RectangleF(k.X * scale, k.Y * scale, k.W * scale, k.H * scale); }

        /// <summary>
        /// A key's frame - its rim, between the face and the cap's outer edge - at `scale`,
        /// moved by (x, y): what turns white while the pointer is on the key or it is selected (KeyboardView).
        /// </summary>
        public GraphicsPath Frame(KeyboardDrawingData.Key k, float scale, float x, float y)
        {
            RectangleF outer = Outer(k, scale), face = Face(k, scale);
            outer.Offset(x, y); face.Offset(x, y);
            GraphicsPath ring = Theme.RoundRect(outer, _data.Cap.RimRadius * scale);   // (filled: the face inside is a hole)
            using (GraphicsPath inner = Theme.RoundRect(face, _data.Cap.FaceRadius * scale)) ring.AddPath(inner, false);
            return ring;
        }

        /// <summary>A key's whole cap, its rim with its face, at `scale`.</summary>
        RectangleF Outer(KeyboardDrawingData.Key k, float scale)
        {
            KeyboardDrawingData.CapStyle c = _data.Cap;
            RectangleF face = Face(k, scale);
            float[] rw = k.Rim ?? new[] { c.RimLeft, c.RimTop, c.RimRight, c.RimBottom };
            return RectangleF.FromLTRB(face.Left - rw[0] * scale, face.Top - rw[1] * scale, face.Right + rw[2] * scale, face.Bottom + rw[3] * scale);
        }

        /// <summary>What a clear cap covers: the face, and where the other caps' sides light the line around it too - as large as they look.</summary>
        GraphicsPath ClearCap(KeyboardDrawingData.Key k, float scale)
        {
            return Theme.RoundRect(Grown(Face(k, scale), LitSides * scale), (_data.Cap.FaceRadius + LitSides) * scale);
        }

        /// <summary>How far the caps' lit sides reach out of their faces (0: they do not light).</summary>
        float LitSides { get { return _data.Cap.EdgeWidth > 0 ? _data.Cap.EdgeGap + _data.Cap.EdgeWidth : 0; } }

        /// <summary>One cap: its rim, its side and top light lines, its face and the face's glow; dead = a key without a LED (shaded).</summary>
        void DrawCap(Graphics g, KeyboardDrawingData.Key k, float scale, bool dead)
        {
            KeyboardDrawingData.CapStyle c = _data.Cap;
            RectangleF face = Face(k, scale);
            RectangleF outer = Outer(k, scale);
            Color top = C(c.Top), bottom = C(c.Bottom), glow = C(c.Glow);
            // a clear cap's face is its own color, flat: the cap style's highlight, darker than such a face,
            // would lie on it as a smudge
            bool clear = k.Clear > 0;
            if (clear) top = bottom = Unlit(k.ClearColor);
            if (dead) { top = Shade(top, c.VirtualShade); bottom = Shade(bottom, c.VirtualShade); glow = Shade(glow, c.VirtualShade); }
            // a clear cap has no black rim and none of the light lines
            // of a dark cap's sides, or it would look larger than the keys beside it. It is as large
            // as what is seen of those (ClearCap): the rim had been filled in its color, 11 % wider and 17 % taller than they look
            using (GraphicsPath cap = clear ? ClearCap(k, scale) : Theme.RoundRect(outer, c.RimRadius * scale))
            using (var rb = new SolidBrush(clear ? top : C(c.RimColor))) g.FillPath(rb, cap);
            // the side's light: a straight line in the right rim, as tall as the face's straight edge - the cap style's, or
            // the key's own where the render shows another (or none)
            bool ownBevel = !float.IsNaN(k.BevelAt);
            int bevel = k.BevelOff || clear ? -1 : ownBevel ? k.BevelColor : c.Bevel;
            float bevelAt = ownBevel ? k.BevelAt : c.BevelAt;
            if (bevel >= 0 && c.BevelWidth > 0)
            {
                float bx = face.Right + bevelAt * scale, r = c.FaceRadius * scale;
                using (var path = new GraphicsPath())
                using (var bp = new Pen(dead ? Shade(C(bevel), c.VirtualShade) : C(bevel), c.BevelWidth * scale))
                {
                    path.AddLine(bx, face.Top + r, bx, face.Bottom - r);
                    g.DrawPath(bp, path);   // at its true width, as every thin line (Stroke)
                }
            }
            // the light line in the top rim of a row of the render's keys: the face's outline ShineAt outward, its top
            // edge and its two top corners
            if (!float.IsNaN(k.ShineAt) && k.ShineColor >= 0 && !clear)
            {
                RectangleF sr = face;
                sr.Inflate(k.ShineAt * scale, k.ShineAt * scale);
                float d = Math.Max(0.1f, 2 * (c.FaceRadius + k.ShineAt) * scale);
                using (var path = new GraphicsPath())
                using (var sp = new Pen(C(k.ShineColor), Math.Max(0.1f, c.BevelWidth * scale)))
                {
                    path.AddArc(sr.X, sr.Y, d, d, 180, 90);
                    path.AddArc(sr.Right - d, sr.Y, d, d, 270, 90);
                    sp.StartCap = LineCap.Flat; sp.EndCap = LineCap.Flat;
                    g.DrawPath(sp, path);
                }
            }
            if (c.Sides != null) DrawSides(g, face, scale, dead);
            if (c.EdgeWidth > 0 && !k.EdgeOff && !clear)
                using (GraphicsPath ring = Theme.RoundRect(Grown(face, (c.EdgeGap + c.EdgeWidth) * scale), (c.FaceRadius + c.EdgeGap + c.EdgeWidth) * scale))
                using (GraphicsPath gap = Theme.RoundRect(Grown(face, c.EdgeGap * scale), (c.FaceRadius + c.EdgeGap) * scale))
                using (var eb = new SolidBrush(dead ? Shade(Unlit(c.EdgeUnlit), c.VirtualShade) : Unlit(c.EdgeUnlit)))
                using (var gb = new SolidBrush(C(c.RimColor)))
                {
                    g.FillPath(eb, ring);
                    if (c.EdgeGap > 0) g.FillPath(gb, gap);
                }
            using (GraphicsPath fp = Theme.RoundRect(face, c.FaceRadius * scale))
            {
                // a flat face - the reference keyboard's: its style gives no "bottom" - in one color;
                // a gradient between two equal colors painted the same pixels at more cost
                using (Brush fb = top == bottom ? (Brush)new SolidBrush(top) : new LinearGradientBrush(new PointF(0, face.Top - 1), new PointF(0, face.Bottom + 1), top, bottom))
                    g.FillPath(fb, fp);
                // the soft highlight: an ellipse fading from the glow color to nothing, clipped to the face - a key's own
                // glow where it has one (a wide key's is not stretched)
                float gw = (k.GlowSize != null ? k.GlowSize[0] : c.GlowW) * face.Width, gh = (k.GlowSize != null ? k.GlowSize[1] : c.GlowH) * face.Height;
                if (gw > 0 && gh > 0 && !clear)
                {
                    float gx = face.X + (k.GlowAt != null ? k.GlowAt[0] : c.GlowX) * face.Width, gy = face.Y + (k.GlowAt != null ? k.GlowAt[1] : c.GlowY) * face.Height;
                    var spot = new RectangleF(gx - gw / 2, gy - gh / 2, gw, gh);
                    using (var pg = new RadialBrush(spot, glow, Color.FromArgb(0, glow)))
                    {
                        GraphicsState was = g.Save();
                        g.SetClip(fp, CombineMode.Intersect);
                        g.FillEllipse(pg, spot);
                        g.Restore(was);
                    }
                }
            }
        }

        static RectangleF Grown(RectangleF r, float by) { return RectangleF.Inflate(r, by, by); }

        /// <summary>The slopes of a tall cap: from the face's edges to its foot, each side in its own color.</summary>
        void DrawSides(Graphics g, RectangleF face, float scale, bool dead)
        {
            KeyboardDrawingData.CapStyle c = _data.Cap;
            float[] w = c.Sides;
            RectangleF foot = RectangleF.FromLTRB(face.Left - w[0] * scale, face.Top - w[1] * scale, face.Right + w[2] * scale, face.Bottom + w[3] * scale);
            PointF[] f = { new PointF(foot.Left, foot.Top), new PointF(foot.Right, foot.Top), new PointF(foot.Right, foot.Bottom), new PointF(foot.Left, foot.Bottom) };
            // the face's corners a little inside: its own round corners lie over the seams
            float q = c.FaceRadius * scale * 0.6f;
            PointF[] t = { new PointF(face.Left + q, face.Top + q), new PointF(face.Right - q, face.Top + q), new PointF(face.Right - q, face.Bottom - q), new PointF(face.Left + q, face.Bottom - q) };
            int[] from = { 3, 0, 1, 2 };   // left, top, right, bottom: each from this corner to the next
            using (GraphicsPath around = Theme.RoundRect(foot, c.RimRadius * 0.7f * scale))
            {
                GraphicsState was = g.Save();
                g.SetClip(around, CombineMode.Intersect);
                for (int i = 0; i < 4; i++)
                {
                    int a = from[i], b = (a + 1) % 4;
                    using (var side = new SolidBrush(dead ? Shade(C(c.SideColors[i]), c.VirtualShade) : C(c.SideColors[i]))) g.FillPolygon(side, new[] { f[a], f[b], t[b], t[a] });
                }
                g.Restore(was);
            }
        }

        static Color Shade(Color c, float k) { return Color.FromArgb((int)(c.R * k), (int)(c.G * k), (int)(c.B * k)); }

        /// <summary>Draws one legend with pen / brush (their color is the caller's; the width is set here).</summary>
        void DrawLegend(Graphics g, KeyboardDrawingData.Key k, KeyboardDrawingData.Legend l, float scale, Pen pen, Brush brush, bool art)
        {
            if (l.Outline != null)
            {
                using (GraphicsPath gp = BuildPath(l.Outline, k.X * scale, k.Y * scale, scale, scale)) g.FillPath(brush, gp);
                return;
            }
            float x = (k.X + l.X) * scale, y = (k.Y + l.Y) * scale, h = l.H * scale, wt = Math.Max(0.5f, l.Weight * scale);
            pen.Width = wt;
            pen.StartCap = LineCap.Square; pen.EndCap = LineCap.Square; pen.LineJoin = LineJoin.Miter;
            if (l.Icon != null)
            {
                KeyboardDrawingData.Glyph ic;
                if (_data.Icons.TryGetValue(l.Icon, out ic)) DrawGlyph(g, ic, x, y, h, wt, pen, brush, Color.Empty);
                return;
            }
            string text = l.Text;
            if (string.IsNullOrEmpty(text)) return;
            float gap = (float.IsNaN(l.Spacing) ? _data.Spacing : l.Spacing) * h;
            Color counterLight = art && _data.CounterLight >= 0 ? C(_data.CounterLight) : Color.Empty;   // the counters' light on the unlit face only
            foreach (char ch in text)
            {
                KeyboardDrawingData.Glyph gl = _data.GlyphOf(ch);
                if (gl == null)
                {
                    // a character the lettering does not have (a keyboard layout's): the system's font, as large as the letters,
                    // advancing by the width TextWidth counts for it (FallbackWidth)
                    DrawFallback(g, ch, x, y, h, brush);
                    x += FallbackWidth(ch, h) + gap;
                    continue;
                }
                // a letter with a mark (Ğ, Ç) has a taller box: its letter part is the height of the others (Glyph.CapHeight)
                float gh = h / gl.CapHeight;
                DrawGlyph(g, gl, x, y - gl.CapTop * gh, gh, wt, pen, brush, counterLight);
                x += gl.W * gh + gap;
            }
        }

        /// <summary>
        /// A key's legends for another print than the drawing's own: the characters a keyboard layout puts on
        /// the key, placed where the drawing places its own. A letter is one large letter in the drawing's letter style,
        /// centred on the key as the letters are (a Turkish Ğ on the US [ key), with its AltGr character where the AltGr
        /// legends stand (Turkish Q's @ on Q); otherwise the main character takes the
        /// place of the key's main legend (centred on it), the shifted one the place of its shift legend (top left) and
        /// the AltGr one the place of its AltGr legend (bottom right) - on a key without such a legend, where the
        /// drawing's first key with one has it. Icons and words (Fn functions, ENTER) stay. has = false: the layout
        /// gives the key no character - its own legends stay.
        /// </summary>
        public List<KeyboardDrawingData.Legend> LegendsFor(KeyboardDrawingData.Key k, bool has, KeyLayouts.Legends chars)
        {
            var list = new List<KeyboardDrawingData.Legend>();
            if (!has) { list.AddRange(k.Legends); return list; }
            KeyboardDrawingData.Legend main = null, shift = null, alt = null;
            foreach (KeyboardDrawingData.Legend l in k.Legends)
            {
                if (l.Icon == null && l.Slot == "main") main = l;
                else if (l.Icon == null && l.Slot == "shift") shift = l;
                else if (l.Icon == null && l.Slot == "altgr") alt = l;
                else list.Add(l);   // icons and words stay
            }
            KeyboardDrawingData.Key rk;
            // a key whose print is the layout's already keeps it as it is, with what else is printed there (a € the
            // layout does not know): the outline of its own keyboard
            if (main != null && main.Outline != null && main.Text == chars.Main && (chars.IsLetter || (shift != null ? shift.Text ?? "" : "") == chars.Shift) && (chars.AltGr.Length == 0 || alt != null && alt.Text == chars.AltGr))
            {
                list.Clear(); list.AddRange(k.Legends);
                return list;
            }
            if (chars.IsLetter)
            {
                KeyboardDrawingData.Legend r = _data.Reference("letter", out rk);
                KeyboardDrawingData.Legend s = r ?? main;
                if (s == null) return list;
                // the letters' height, at the same share of the key's height as on the reference letter key
                float cy = r != null ? (r.Y + r.H / 2f) / rk.H * k.H : s.Y + s.H / 2f;
                list.Add(Place(chars.Main, (k.W - TextWidth(chars.Main, s.H)) / 2f, cy - s.H / 2f, s));
                // a letter's AltGr character too (Turkish Q's @ on Q, € on E), where the AltGr legends
                // stand: a letter key got its letter alone, and the printed @ / € of a Turkish or German keyboard was missing
                if (chars.AltGr.Length > 0) PlaceAltGr(list, k, alt, chars.AltGr);
                return list;
            }
            if (chars.Main.Length > 0)
            {
                KeyboardDrawingData.Legend s = main != null ? StyleOf(k, main, chars.Main) : null;
                if (s != null) list.Add(Place(chars.Main, main.X + (TextWidth(main.Text ?? "", main.H) - TextWidth(chars.Main, s.H)) / 2f, s.Y, s));
                else
                {
                    KeyboardDrawingData.Legend r = _data.Reference("main", out rk);
                    if (r != null) list.Add(Place(chars.Main, (k.W - TextWidth(chars.Main, r.H)) / 2f, r.Y / rk.H * k.H, r));
                }
            }
            if (chars.Shift.Length > 0)
            {
                KeyboardDrawingData.Legend r = shift != null ? StyleOf(k, shift, chars.Shift) : _data.Reference("shift", out rk);
                if (r != null) list.Add(Place(chars.Shift, r.X, r.Y, r));
            }
            if (chars.AltGr.Length > 0) PlaceAltGr(list, k, alt, chars.AltGr);
            return list;
        }

        /// <summary>
        /// The height and place a layout's character takes from the printed sign it stands for: the sign's own, or where that one is
        /// printed much higher or lower than the others (Usual), theirs - on the Cyborg's keyboard the É of a Turkish ~ key ran out of
        /// the key, and the &amp; of its 6 was as small as a ^.
        /// </summary>
        KeyboardDrawingData.Legend StyleOf(KeyboardDrawingData.Key k, KeyboardDrawingData.Legend own, string text)
        {
            KeyboardDrawingData.Key uk;
            KeyboardDrawingData.Legend u = _data.Usual(own.Slot, out uk);
            if (own.Text == text || u == null || Math.Abs(own.H / u.H - 1) <= 0.25f) return own;
            return Place(text, own.Slot == "shift" ? u.X : own.X, u.Y / uk.H * k.H, u);
        }

        /// <summary>
        /// An AltGr character on key k: right-aligned where the key's own AltGr legend (alt) ends - or the drawing's first
        /// key's with one -, as far from the bottom; nothing when the drawing has no AltGr legend to place it by.
        /// </summary>
        void PlaceAltGr(List<KeyboardDrawingData.Legend> list, KeyboardDrawingData.Key k, KeyboardDrawingData.Legend alt, string text)
        {
            KeyboardDrawingData.Key rk = k;
            KeyboardDrawingData.Legend r = alt ?? _data.Reference("altgr", out rk);
            if (r == null) return;
            float right = k.W - (rk.W - (r.X + TextWidth(r.Text ?? "", r.H))), top = k.H - (rk.H - r.Y);
            list.Add(Place(text, right - TextWidth(text, r.H), top, r));
        }

        static KeyboardDrawingData.Legend Place(string text, float x, float y, KeyboardDrawingData.Legend style)
        {
            var l = new KeyboardDrawingData.Legend(); l.Text = text; l.Slot = style.Slot; l.X = x; l.Y = y; l.H = style.H; l.Weight = style.Weight;
            return l;
        }

        /// <summary>
        /// The ink width of a text in the lettering at height h: its letters and the spacing, a character without a glyph
        /// as wide as DrawLegend draws it (FallbackWidth). Such a character counted one height here
        /// while the drawing advanced by the font's width: a centred or right-aligned legend of a layout's character stood
        /// off its place - tr-Q's ½ on the 5 key 2.3 units past the edge per 10 of height.
        /// </summary>
        float TextWidth(string text, float h) { return _data.TextWidth(text, h, FallbackWidth); }

        /// <summary>
        /// The fallback font of a character the lettering does not have, at a legend height h (drawing px): the app's typeface
        /// in its semibold weight (the family's name was written out again here, beside
        /// Theme.FontFamily, "every text it draws").
        /// </summary>
        const string FallbackFont = Theme.FontFamily + " Semibold";
        const float FallbackSize = 1.3f;   // the font's em in legend heights: its capitals about as tall as the lettering's
        const float MeasureHeight = 100f;  // the legend height a character's width is measured at, once (see FallbackWidth)
        static readonly Dictionary<char, float> _fallbackWidths = new Dictionary<char, float>();

        /// <summary>
        /// A fallback character's advance at legend height h: its typographic width in the fallback font, measured once at a
        /// large size and scaled - the same number for the layout (TextWidth) and the drawing (DrawLegend) at every size.
        /// </summary>
        static float FallbackWidth(char ch, float h)
        {
            float perHeight;
            lock (_fallbackWidths)
            {
                if (!_fallbackWidths.TryGetValue(ch, out perHeight))
                {
                    using (var f = new Font(FallbackFont, MeasureHeight * FallbackSize)) perHeight = f.Width(ch.ToString()) / MeasureHeight;
                    _fallbackWidths[ch] = perHeight;
                }
            }
            return perHeight * h;
        }

        static void DrawFallback(Graphics g, char ch, float x, float y, float h, Brush brush)
        {
            using (var f = new Font(FallbackFont, Math.Max(1f, h * FallbackSize))) g.DrawString(ch.ToString(), f, brush, x, y - h * 0.3f);
        }

        /// <summary>A glyph in the box (x, y, height h, width W * h): strokes mapped inside by half the weight, fills to the box.</summary>
        static void DrawGlyph(Graphics g, KeyboardDrawingData.Glyph gl, float x, float y, float h, float wt, Pen pen, Brush brush, Color light)
        {
            float bw = gl.W * h;
            // the light inside the counters, under the ink: brightest at a counter's middle, fading to nothing at its edge
            if (light != Color.Empty)
                foreach (KeyboardDrawingData.PathOp[] p in gl.Highlights)
                    using (GraphicsPath gp = BuildPath(p, x, y, h, h))
                    {
                        RectangleF hb = gp.GetBounds();
                        if (hb.Width <= 0 || hb.Height <= 0) continue;
                        using (var pg = new RadialBrush(hb, light, Color.FromArgb(0, light))) g.FillPath(pg, gp);
                    }
            foreach (KeyboardDrawingData.PathOp[] p in gl.Strokes)
            {
                // the stroke's centre line: 0 .. W -> x + wt/2 .. x + bw - wt/2, and 0 .. 1 -> y + wt/2 .. y + h - wt/2
                float sx = gl.W > 0 ? Math.Max(0, bw - wt) / gl.W : 0, sy = Math.Max(0, h - wt);
                using (GraphicsPath gp = BuildPath(p, x + wt / 2, y + wt / 2, sx, sy)) g.DrawPath(pen, gp);
            }
            foreach (KeyboardDrawingData.PathOp[] p in gl.Fills)
                using (GraphicsPath gp = BuildPath(p, x, y, h, h)) g.FillPath(brush, gp);
        }

        /// <summary>A path's commands as a GraphicsPath: X = ox + x * sx, Y = oy + y * sy.</summary>
        internal static GraphicsPath BuildPath(KeyboardDrawingData.PathOp[] ops, float ox, float oy, float sx, float sy)
        {
            var gp = new GraphicsPath();
            float cx = 0, cy = 0, startX = 0, startY = 0;
            bool open = false;
            foreach (KeyboardDrawingData.PathOp op in ops)
            {
                float[] v = op.V;
                switch (op.Op)
                {
                    case 'M':
                        gp.StartFigure(); cx = startX = v[0]; cy = startY = v[1]; open = true; break;
                    case 'L':
                        gp.AddLine(ox + cx * sx, oy + cy * sy, ox + v[0] * sx, oy + v[1] * sy); cx = v[0]; cy = v[1]; break;
                    case 'H':
                        gp.AddLine(ox + cx * sx, oy + cy * sy, ox + v[0] * sx, oy + cy * sy); cx = v[0]; break;
                    case 'V':
                        gp.AddLine(ox + cx * sx, oy + cy * sy, ox + cx * sx, oy + v[0] * sy); cy = v[0]; break;
                    case 'C':
                        gp.AddBezier(ox + cx * sx, oy + cy * sy, ox + v[0] * sx, oy + v[1] * sy, ox + v[2] * sx, oy + v[3] * sy, ox + v[4] * sx, oy + v[5] * sy);
                        cx = v[4]; cy = v[5]; break;
                    case 'Z':
                        if (open) gp.CloseFigure(); cx = startX; cy = startY; open = false; break;
                    case 'E':
                        gp.StartFigure();
                        gp.AddEllipse(ox + (v[0] - v[2]) * sx, oy + (v[1] - v[3]) * sy, 2 * v[2] * sx, 2 * v[3] * sy);
                        open = false; break;
                    case 'A':
                    {
                        float rx = v[2] * sx, ry = v[3] * sy;
                        // an arc of almost no size is left out: GDI+ refused an arc whose box is that small
                        // (a legend whose weight nearly fills its height leaves almost no box for its glyph)
                        if (rx > 0.001f && ry > 0.001f) gp.AddArc(ox + v[0] * sx - rx, oy + v[1] * sy - ry, 2 * rx, 2 * ry, v[4], v[5]);
                        double end = (v[4] + v[5]) * Math.PI / 180.0;
                        cx = v[0] + (float)(v[2] * Math.Cos(end)); cy = v[1] + (float)(v[3] * Math.Sin(end));
                        break;
                    }
                }
            }
            return gp;
        }

        /// <summary>
        /// A key's legends (and, separately, its indicator dot) as coverage masks at `scale`: 0..255 per pixel of
        /// area (drawing px of the whole keyboard, the face grown by a pixel). The view lights the legend pixels in
        /// the key's color - or, as far as white says (null: nowhere), in white - and the dot in the indicator's.
        /// </summary>
        public void Masks(KeyboardDrawingData.Key k, float scale, Func<KeyboardDrawingData.Key, IList<KeyboardDrawingData.Legend>> legendsOf, out Rectangle area, out byte[] legend, out byte[] white, out byte[] dot)
        {
            RectangleF face = Face(k, scale);
            float edge = k.EdgeOff ? 0 : _data.Cap.EdgeWidth * scale, apart = edge > 0 ? _data.Cap.EdgeGap * scale : 0;
            RectangleF lit = Grown(face, k.Clear > 0 ? LitSides * scale : edge + apart);   // (a clear cap: all of it, ClearCap)
            area = Rectangle.FromLTRB((int)Math.Floor(lit.Left) - 1, (int)Math.Floor(lit.Top) - 1, (int)Math.Ceiling(lit.Right) + 1, (int)Math.Ceiling(lit.Bottom) + 1);
            legend = new byte[area.Width * area.Height];
            dot = new byte[area.Width * area.Height];
            IList<KeyboardDrawingData.Legend> all = legendsOf != null ? legendsOf(k) : k.Legends;
            white = null;
            foreach (KeyboardDrawingData.Legend l in all) if (l.White > 0) { white = new byte[area.Width * area.Height]; break; }
            if (area.Width <= 0 || area.Height <= 0) return;
            using (var bmp = new Bitmap(area.Width, area.Height))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Color.Black);
                    g.TranslateTransform(-area.X, -area.Y);
                    // sides that light: the line around the face, the face itself dark again
                    if (edge > 0)
                        using (GraphicsPath ring = Theme.RoundRect(lit, (_data.Cap.FaceRadius * scale) + apart + edge))
                        using (GraphicsPath inner = Theme.RoundRect(Grown(face, apart), _data.Cap.FaceRadius * scale + apart))
                        using (var share = new SolidBrush(Color.FromArgb((int)Math.Round(_data.Cap.EdgeLight * 255), 0, 0)))
                        {
                            g.FillPath(share, ring);
                            g.FillPath(Brushes.Black, inner);
                        }
                    // a clear cap lets the light through its whole face: the face at the cap's share, under
                    // the legends at full; its sides as well - all of the cap, as it is drawn
                    if (k.Clear > 0)
                        using (GraphicsPath fp = ClearCap(k, scale))
                        using (var share = new SolidBrush(Color.FromArgb((int)Math.Round(k.Clear * 255), 0, 0)))
                            g.FillPath(share, fp);
                    // legends in red, their white in green, the dot in blue: one drawing gives all masks
                    using (var pen = new Pen(Color.FromArgb(255, 0, 0)))
                    using (var red = new SolidBrush(Color.FromArgb(255, 0, 0)))
                        foreach (KeyboardDrawingData.Legend l in all)
                        {
                            if (l.Light >= 1 && l.White <= 0) { DrawLegend(g, k, l, scale, pen, red, false); continue; }
                            Color part = Color.FromArgb((int)Math.Round(l.Light * 255), (int)Math.Round(l.White * 255), 0);
                            using (var pp = new Pen(part)) using (var pb = new SolidBrush(part)) DrawLegend(g, k, l, scale, pp, pb, false);
                        }
                    if (k.DotR > 0)
                    {
                        float r = k.DotR * scale;
                        using (var blue = new SolidBrush(Color.FromArgb(0, 0, 255)))
                        {
                            g.CompositingMode = CompositingMode.SourceOver;
                            g.FillEllipse(blue, (k.X + k.DotX) * scale - r, (k.Y + k.DotY) * scale - r, 2 * r, 2 * r);
                        }
                    }
                }
                int[] px = bmp.GetPixels();
                for (int i = 0; i < px.Length; i++)
                {
                    legend[i] = (byte)((px[i] >> 16) & 255);
                    if (white != null) white[i] = (byte)((px[i] >> 8) & 255);
                    dot[i] = (byte)(px[i] & 255);
                }
            }
        }
    }
}
