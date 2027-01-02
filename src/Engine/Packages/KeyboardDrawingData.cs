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
using System.Globalization;
using System.Text.RegularExpressions;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// A keyboard's drawing file: the keyboard's look as vectors - the plate, the key caps and every
    /// key's legends (letters in the keyboard's own lettering, icons, the small indicator dots) -, which the app draws at
    /// the size it shows the keyboard (the app's KeyboardDrawing) and lights key by key in the LEDs' colors.
    ///
    /// The ONE grammar of the file: the package rules (PackageValidator) and the view read it through
    /// Parse, so a drawing the view could not use is refused by the checker with the reason, naming the key, the glyph or
    /// the icon. Until then the checker looked at the file's frame only (its size, four numbers for each cap, the glyph
    /// names) while the view parsed the paths itself: a path it could not read ('L1-2', a command 'Q') or a cap 1e300
    /// wide passed the checker, and the view fell back to the plain keyboard - or drew nothing - without a word.
    ///
    /// The file (JSON; the drawing's own units, e.g. the pixels of the render it copies - every length and place below):
    ///   "size": [w, h]                       the drawing's extent: 0 &lt; w, h &lt;= MaxExtent
    ///   "plate": { centre, edge, glow, radius }   the deck behind the caps: a soft radial glow (PlateStyle)
    ///   "cap": { ... }                       how a cap is drawn (CapStyle)
    ///   "ink": "#000000"                     the legends' color on the unlit keyboard
    ///   "spacing": 0.3                       the gap between two letters of a word, in legend heights
    ///   "counterLight": "#rrggbb"            the light inside letters' counters on the unlit face (glyphs' "hl"), optional
    ///   "marks": [ { "l": [x1, y1, x2, y2], "w": 1, "c": "#rrggbb" } ]   lines over the caps, under the legends, optional
    ///   "glyphs": { "A": { "w": 1.05, "s": ["M0,1 V0 H1.05 V1", "M0,0.55 H1.05"], "f": [], "cap": [top, height],
    ///                      "hl": [counter fill paths] }, ... }                                  (cap and hl optional)
    ///   "icons":  { "mute": { "w": 1.3, "s": [...], "f": [...] }, ... }
    ///   "keys": [ { "key": "0x29", "cap": [x, y, w, h],
    ///               "legends": [ { "t": "ESC", "x": 17, "y": 15, "h": 7, "wt": 1.1, "slot": "main" },
    ///                            { "i": "fnLock", "x": 42, "y": 22, "h": 12, "wt": 1 } ],
    ///               "dot": [x, y, r], "rim": [left, top, right, bottom], "bevel": [at, "#rrggbb"] or false,
    ///               "shineTop": [at, "#rrggbb"], "glow": { "at": [x, y], "size": [w, h] },
    ///               "clear": [share, "#rrggbb"], "edge": false } ]
    ///             (dot, rim, bevel, shineTop, glow, clear and edge optional: a key's own where the look differs from the
    ///             cap style; clear: a clear cap, whose whole face lets that share of the key's light through - its color
    ///             unlit; edge: false = this cap's sides do not light where the others' do)
    /// A legend may bring its own outline: "p", one path in drawing units from the face's top left, filled (a
    /// part inside a part is a hole). It is the print of that very key, and is
    /// what is drawn; its "t" still says which character it is and its x, y, h and wt where another layout's character goes.
    /// "spacing" is the gap between the letters of this word where it is not the drawing's.
    /// "light" (0 .. 1, 1 without it) is the share of the key's light it shows: what is seen through a clear cap. "white"
    /// (0 .. 1, 0 without it) is how far its light is white instead of the key's color: the bare light of a print in a clear cap.
    /// The cap style may have "edge": { "width", "gap", "unlit": "#rrggbb", "light": share } - sides that light in the key's
    /// color, a line of that width around the face, "gap" of the rim's color between them - and "sides": { "widths": [left, top, right, bottom], "colors": [four] } - the
    /// slopes of a tall cap, seen around its face. Both lie inside the rim.
    /// A key's "cap" is its face (inside the rim); a legend's x / y is the top left of its glyph's box relative to the face,
    /// h its height, wt the stroke weight. A glyph's "s" (strokes) and "f" (fills) are paths in its own box: height 1,
    /// width w - the ink may leave the box where the letter does (brackets, descenders, a wide €). Stroke coordinates
    /// name the CENTRE of the stroke, mapped so that a stroke at 0 or at the box's edge touches that edge with its outer
    /// side (whatever the weight). Fill coordinates map to the box itself. Path commands (absolute, SVG-like): M x,y
    /// L x,y  H x  V y  C x1,y1 x2,y2 x,y  Z, and two of our own: E cx,cy rx,ry (a whole ellipse) and A cx,cy rx,ry
    /// start,sweep (an arc of one, degrees, clockwise from +x). Numbers are separated by a comma or a space ("L1,-2",
    /// never SVG's "L1-2").
    ///
    /// The bounds (Parse refuses a number outside them): every place of the drawing - a cap, a mark's ends, a legend's
    /// top left, a dot's centre - lies inside the extent; a length (a rim, a radius, a legend's height and weight, a
    /// mark's width, the bevel's and the top light's distance from the face) is 0 .. the extent's larger side; the glows'
    /// places and sizes are shares of the face or the drawing (-10 .. 10, sizes 0 .. 10); a glyph's path stays within
    /// one box of its own box on every side (ink may leave the box - brackets, descenders -, a path far away is a
    /// mistake), its radii within that too, an arc's start and sweep within ±360 degrees.
    /// The smallest detail (MinDetail): a cap's face and a legend's height are at least a
    /// thousandth of the extent's larger side, and a corner radius (the cap style's rimRadius and faceRadius) is 0 or at
    /// least that much; an arc's radius in a glyph is 0 or at least MinArcRadius of its box. A face of 0.000001 passed
    /// and the view, drawing its rounded corners, threw (GDI+ refused an arc of almost no size) - the drawing broke the
    /// keyboard's view where the checker had taken it. A key is drawn once: two caps of one code are refused.
    /// A field this grammar does not know is ignored; a field it knows must have its form (a color is "#" and
    /// six hexadecimal digits - " 12345" with a space passed -, a light line's distance a number, never text).
    /// </summary>
    public sealed class KeyboardDrawingData
    {
        /// <summary>The largest extent a drawing may give (either side, in its own units).</summary>
        const float MaxExtent = 100000f;

        // ------------------------------------------------------------------ the data (colors 0xRRGGBB, -1 = none)

        /// <summary>The deck behind the caps: a radial glow from Glow (0..1 of the drawing) with Radius (0..1 of its width / height).</summary>
        public sealed class PlateStyle
        {
            public int Centre = 0x383637, Edge = 0x221f20;
            public float GlowX = 0.5f, GlowY = 0.0f;
            public float RadiusX = 0.45f, RadiusY = 1.1f;
        }

        /// <summary>
        /// How a cap is drawn: a dark rim around the face - RimLeft / RimTop / RimRight / RimBottom units wide, its outer
        /// corners RimRadius - with a thin lighter line in the right rim (Bevel, BevelAt units right of the face, BevelWidth
        /// wide: the cap's side catching the light), the face (corners FaceRadius) lit by a vertical gradient Top -&gt; Bottom
        /// (the file's "bottom" is "top" when it gives none: a flat face, as the reference keyboard's) and a soft highlight
        /// Glow at GlowX / GlowY (0..1 of the face) that fades out over GlowW / GlowH (0..1 of the face).
        /// </summary>
        public sealed class CapStyle
        {
            public float RimLeft = 5f, RimTop = 5f, RimRight = 5f, RimBottom = 5f, RimRadius = 10f, FaceRadius = 6f;
            public int Bevel = -1;
            public float BevelAt = 3f, BevelWidth = 1f;
            public int RimColor = 0x000000;
            public int Top = 0x343233, Bottom = 0x343233;
            public int Glow = 0x3a3839;
            public float GlowX = 0.5f, GlowY = 0.3f, GlowW = 0.9f, GlowH = 0.9f;
            /// <summary>A key without a LED - the package decides which: its virtualKeys (e.g. the reference keyboard's space bar) and any drawn key the zone does not have - is toned down to this share, so it reads as a dead key.</summary>
            public float VirtualShade = 0.68f;
            /// <summary>Sides that light in the key's color: a line of this width, EdgeGap away from the face, in EdgeUnlit without light and at EdgeLight of the key's. 0 = none.</summary>
            public float EdgeWidth, EdgeGap, EdgeLight = 1f;
            public int EdgeUnlit = 0x34373f;
            /// <summary>A tall cap's slopes around its face: their widths (left, top, right, bottom) and colors, or null.</summary>
            public float[] Sides;
            public int[] SideColors;
        }

        /// <summary>One command of a glyph's path.</summary>
        public struct PathOp
        {
            public char Op;
            public float[] V;
        }

        /// <summary>A letter or an icon: its width (the height is 1) and its stroked and filled paths, parsed.</summary>
        public sealed class Glyph
        {
            public float W = 1f;
            /// <summary>
            /// The part of the box a capital's height takes ("cap": [top, height], box units; default [0, 1]): a letter with
            /// a mark above or below (Ğ, Ç, É) has a taller box whose letter part lines up with the plain capitals - the
            /// renderer draws such a glyph larger by 1 / CapHeight and higher by CapTop, so its letter is the size of the
            /// others and the mark sits outside it.
            /// </summary>
            public float CapTop = 0f, CapHeight = 1f;
            public readonly List<PathOp[]> Strokes = new List<PathOp[]>();
            public readonly List<PathOp[]> Fills = new List<PathOp[]>();
            /// <summary>The counters the render lights ("hl": fill paths in the box), drawn in the drawing's CounterLight on the unlit face.</summary>
            public readonly List<PathOp[]> Highlights = new List<PathOp[]>();
        }

        /// <summary>One legend of a key: a text in the keyboard's lettering, or an icon.</summary>
        public sealed class Legend
        {
            public string Text, Icon;
            /// <summary>What the legend is on the key ("main", "shift", "altgr", "fn", "label") - lets a keyboard layout give another text.</summary>
            public string Slot = "";
            public float X, Y, H = 10f, Weight = 1.5f;
            /// <summary>This legend's own outline ("p"), in drawing units from the face's top left, or null: drawn with its glyphs or its icon.</summary>
            public PathOp[] Outline;
            /// <summary>The share of the key's light it shows ("light").</summary>
            public float Light = 1f;
            /// <summary>How far its light is white instead of the key's color ("white").</summary>
            public float White;
            /// <summary>The gap between this word's letters ("spacing", legend heights) where it is not the drawing's, or NaN: "F1" stands wider than "F2".</summary>
            public float Spacing = float.NaN;
        }

        /// <summary>A key as drawn: its package key ("key" hex, the same as the zone's key), its face and its legends.</summary>
        public sealed class Key
        {
            public int Code;
            /// <summary>The face (inside the rim), in drawing units.</summary>
            public float X, Y, W, H;
            public readonly List<Legend> Legends = new List<Legend>();
            /// <summary>The indicator LED of the key (centre and radius, relative to the face), or radius 0 without one.</summary>
            public float DotX, DotY, DotR;
            /// <summary>This key's rim widths (left, top, right, bottom) where they differ from the cap style's, or null: the reference render joins the \ key's rim with Enter's below it.</summary>
            public float[] Rim;
            /// <summary>
            /// This key's side-light line where the look has another than the cap style's: "bevel":
            /// [at, "#rrggbb"], or "bevel": false for none (BevelOff). The render's line differs from key to key.
            /// </summary>
            public float BevelAt = float.NaN;
            public int BevelColor = -1;
            public bool BevelOff;
            /// <summary>
            /// A thin light line in the top rim, above the face ("shineTop": [at, "#rrggbb"]): the face's outline
            /// `at` units outward, its top edge and its two top corners - one row of the render's keys has it. NaN = none.
            /// </summary>
            public float ShineAt = float.NaN;
            public int ShineColor = -1;
            /// <summary>This key's face glow where it differs from the cap style's ("glow": { "at": [x, y], "size": [w, h] }), each [2] or null: a wide key's glow is not stretched over its length in the render.</summary>
            public float[] GlowAt, GlowSize;
            /// <summary>
            /// A clear cap ("clear": [share, "#rrggbb"]): the light of the key's LED comes through its whole
            /// face, not through its legends alone - the face is lit at this share of the light, the legends fully - and
            /// the face is ClearColor unlit (the 24-zone keyboard's W, A, S, D and power key). 0 = an ordinary cap.
            /// </summary>
            public float Clear;
            public int ClearColor = -1;
            /// <summary>This cap's sides do not light ("edge": false), where the cap style's do.</summary>
            public bool EdgeOff;
        }

        /// <summary>
        /// A line drawn over the caps, under the legends ("marks", drawing units of the whole keyboard):
        /// details of the render that are no key's own - the light edge where the \ key's rim meets the Enter key's, a
        /// line along the gap under a row.
        /// </summary>
        public sealed class Mark
        {
            public float X1, Y1, X2, Y2, W = 1f;
            public int C = 0x000000;
        }

        public float Width = 1, Height = 1;
        public readonly PlateStyle Plate = new PlateStyle();
        public readonly CapStyle Cap = new CapStyle();
        public int Ink = 0x000000;
        /// <summary>
        /// The light inside a letter's counters ("counterLight"; a glyph's "hl" paths): the render lights the
        /// face inside an O, a D, a 6 a little brighter than around it. Drawn only on the unlit keyboard's face, never lit
        /// in the LED's color. -1 = none.
        /// </summary>
        public int CounterLight = -1;
        public float Spacing = 0.3f;
        public readonly List<Mark> Marks = new List<Mark>();
        public readonly Dictionary<string, Glyph> Glyphs = new Dictionary<string, Glyph>(StringComparer.Ordinal);
        public readonly Dictionary<string, Glyph> Icons = new Dictionary<string, Glyph>(StringComparer.Ordinal);
        public readonly List<Key> Keys = new List<Key>();

        /// <summary>The key of a zone key's code, or null.</summary>
        public Key KeyOf(int code)
        {
            foreach (Key k in Keys) if (k.Code == code) return k;
            return null;
        }

        /// <summary>The glyph a character of a legend is drawn with: its own, else its capital's (a layout's small letter); null = none.</summary>
        public Glyph GlyphOf(char ch)
        {
            Glyph g;
            string s = ch.ToString();
            if (Glyphs.TryGetValue(s, out g) || Glyphs.TryGetValue(s.ToUpperInvariant(), out g)) return g;
            return null;
        }

        /// <summary>
        /// The ink width of a text in the lettering at height h: its glyphs and the spacing between them. A character
        /// without a glyph (a keyboard layout's, never the drawing's own: the checker refuses those) counts
        /// unknownWidth(character, h) - the width the renderer draws it with -, or one height without it.
        /// </summary>
        public float TextWidth(string text, float h, Func<char, float, float> unknownWidth)
        {
            float w = 0; int n = 0;
            foreach (char ch in text)
            {
                Glyph gl = GlyphOf(ch);
                w += gl != null ? gl.W * h / gl.CapHeight : unknownWidth != null ? unknownWidth(ch, h) : h;
                n++;
            }
            return n > 1 ? w + (n - 1) * Spacing * h : w;
        }

        /// <summary>
        /// The drawing's first legend of a kind - "letter" (a main legend that is one letter A-Z), "main", "shift",
        /// "altgr", "label" - and its key: the style and place other keys borrow; null when the drawing has none.
        /// </summary>
        public Legend Reference(string kind, out Key key)
        {
            foreach (Key k in Keys)
                foreach (Legend l in k.Legends)
                {
                    if (l.Icon != null || l.Text == null) continue;
                    bool letter = l.Slot == "main" && l.Text.Length == 1 && l.Text[0] >= 'A' && l.Text[0] <= 'Z';
                    if (kind == "letter" ? letter : l.Slot == kind) { key = k; return l; }
                }
            key = null;
            return null;
        }

        /// <summary>
        /// The legend of a kind ("main", "shift") that is as high as most of them, and its key. A sign of another height is one
        /// printed so (a "^" lower, a "~" from a taller box): another layout's character in its place takes this one's.
        /// </summary>
        public Legend Usual(string slot, out Key key)
        {
            var all = new List<KeyValuePair<Key, Legend>>();
            foreach (Key k in Keys) foreach (Legend l in k.Legends) if (l.Icon == null && l.Text != null && l.Text.Length == 1 && l.Slot == slot) all.Add(new KeyValuePair<Key, Legend>(k, l));
            all.Sort((a, b) => a.Value.H.CompareTo(b.Value.H));
            key = all.Count > 0 ? all[all.Count / 2].Key : null;
            return all.Count > 0 ? all[all.Count / 2].Value : null;
        }

        /// <summary>
        /// The straight line y = slope * x + offset through points by least squares - how a
        /// picture's units follow the zone's key units: the caps' centres (drawing units) over the keys' centres (key
        /// units) give the key pitch (the keyboard view's outline and hit pad) and the place of a key the drawing does not
        /// have yet (the LED mapping tool). false with fewer than two different x.
        /// </summary>
        public static bool Fit(IList<double> x, IList<double> y, out double slope, out double offset)
        {
            slope = 0; offset = 0;
            int n = Math.Min(x.Count, y.Count);
            if (n < 2) return false;
            double mx = 0, my = 0;
            for (int i = 0; i < n; i++) { mx += x[i]; my += y[i]; }
            mx /= n; my /= n;
            double sxy = 0, sxx = 0;
            for (int i = 0; i < n; i++) { sxy += (x[i] - mx) * (y[i] - my); sxx += (x[i] - mx) * (x[i] - mx); }
            if (sxx < 1e-12) return false;
            slope = sxy / sxx;
            offset = my - slope * mx;
            return true;
        }

        /// <summary>
        /// What the drawing's own legends use and it has no glyph or icon for ("'B'", "icon mute"), in the order met; empty =
        /// nothing. A character without a glyph of its own would be drawn in the app's font - or (this
        /// said the font alone), a small letter whose capital has a glyph, as that capital (GlyphOf: the fallback is
        /// there for a keyboard layout's small letters), not as the legend writes it -, an icon without its paths not at
        /// all: all of them are the drawing's own mistakes, which the package rules refuse (a keyboard layout's characters
        /// the user picks may fall back - they are not the drawing's).
        /// </summary>
        public List<string> Lacking()
        {
            var lacking = new List<string>();
            foreach (Key k in Keys)
                foreach (Legend l in k.Legends)
                {
                    if (l.Outline != null) continue;   // it brings its own shape
                    if (l.Icon != null) { string i = "icon " + l.Icon; if (!Icons.ContainsKey(l.Icon) && !lacking.Contains(i)) lacking.Add(i); continue; }
                    foreach (char ch in l.Text)
                    {
                        string c = "'" + ch + "'";
                        if (!Glyphs.ContainsKey(ch.ToString()) && !lacking.Contains(c)) lacking.Add(c);
                    }
                }
            return lacking;
        }

        // ------------------------------------------------------------------ reading

        /// <summary>
        /// Reads a drawing file by the grammar (the class summary); null with the reason when it breaks it - a sentence that
        /// names the key, the glyph, the icon or the field and what is wrong (English: the package checker's and the log's).
        /// </summary>
        public static KeyboardDrawingData Parse(string json, out string error)
        {
            return ParseAs(json, out error, delegate(Dictionary<string, object> d) { var k = new KeyboardDrawingData(); k.Read(d); return k; });
        }

        /// <summary>A drawing file as `read` makes it of the JSON object; null with the reason when the file breaks the grammar. A keyboard's and a lid logo's (LogoDrawingData).</summary>
        internal static T ParseAs<T>(string json, out string error, Func<Dictionary<string, object>, T> read) where T : class
        {
            error = null;
            Dictionary<string, object> d;
            try { d = PackageJson.ParseObject(json); }
            catch (Exception ex) { error = "it is not a JSON object: " + ex.Message; return null; }
            try { return read(d); }
            catch (DrawingError ex) { error = ex.Message; return null; }
            catch (Exception ex) { error = "it cannot be read (" + ex.GetType().Name + ": " + ex.Message + ")"; return null; }   // a case the grammar did not foresee: said, never a crash of the checker
        }

        /// <summary>A place where the file breaks the grammar: its message is the sentence Parse gives.</summary>
        sealed class DrawingError : Exception
        {
            public DrawingError(string message) : base(message) { }
        }

        internal static Exception Error(string where, string what) { return new DrawingError(where + ": " + what); }

        /// <summary>The larger side of the extent: the bound of a length.</summary>
        float Span { get { return Math.Max(Width, Height); } }

        /// <summary>A drawing's "size": [width, height], its extent.</summary>
        internal static float[] SizeOf(Dictionary<string, object> d)
        {
            float[] size = Numbers(d, "size", 2, "the drawing");
            if (size == null) throw Error("the drawing", "\"size\" [width, height] is missing");
            if (!(size[0] > 0 && size[0] <= MaxExtent && size[1] > 0 && size[1] <= MaxExtent))
                throw Error("the drawing", "\"size\" " + List(size) + " is two numbers above 0 and at most " + Num(MaxExtent));
            return size;
        }

        void Read(Dictionary<string, object> d)
        {
            float[] size = SizeOf(d);
            Width = size[0]; Height = size[1];

            Dictionary<string, object> plate = ObjectOf(d, "plate", "the drawing");
            if (plate != null)
            {
                const string where = "the plate";
                Plate.Centre = ColorOf(plate, "centre", Plate.Centre, where);
                Plate.Edge = ColorOf(plate, "edge", Plate.Edge, where);
                float[] g = Numbers(plate, "glow", 2, where);
                if (g != null) { Plate.GlowX = Share(g[0], where, "glow"); Plate.GlowY = Share(g[1], where, "glow"); }
                float[] r = Numbers(plate, "radius", 2, where);
                if (r != null) { Plate.RadiusX = ShareSize(r[0], where, "radius"); Plate.RadiusY = ShareSize(r[1], where, "radius"); }
            }

            Dictionary<string, object> cap = ObjectOf(d, "cap", "the drawing");
            if (cap != null)
            {
                const string where = "the cap style";
                CapStyle c = Cap;
                // "rim": one width for every side, or [left, top, right, bottom]
                object rim = PackageJson.Get(cap, "rim");
                if (rim is List<object>)
                {
                    float[] r4 = Numbers(cap, "rim", 4, where);
                    c.RimLeft = Length(r4[0], where, "rim"); c.RimTop = Length(r4[1], where, "rim"); c.RimRight = Length(r4[2], where, "rim"); c.RimBottom = Length(r4[3], where, "rim");
                }
                else if (rim != null) { float r1 = Length(NumberOf(cap, "rim", 0, where), where, "rim"); c.RimLeft = c.RimTop = c.RimRight = c.RimBottom = r1; }
                c.RimRadius = Radius(NumberOf(cap, "rimRadius", c.RimRadius, where), where, "rimRadius");
                c.FaceRadius = Radius(NumberOf(cap, "faceRadius", c.FaceRadius, where), where, "faceRadius");
                c.Bevel = ColorOf(cap, "bevel", c.Bevel, where);
                c.BevelAt = Length(NumberOf(cap, "bevelAt", c.BevelAt, where), where, "bevelAt");
                c.BevelWidth = Length(NumberOf(cap, "bevelWidth", c.BevelWidth, where), where, "bevelWidth");
                c.RimColor = ColorOf(cap, "rimColor", c.RimColor, where);
                c.Top = ColorOf(cap, "top", c.Top, where); c.Bottom = ColorOf(cap, "bottom", c.Top, where); c.Glow = ColorOf(cap, "glow", c.Glow, where);   // no "bottom": a flat face
                float[] ga = Numbers(cap, "glowAt", 2, where); if (ga != null) { c.GlowX = Share(ga[0], where, "glowAt"); c.GlowY = Share(ga[1], where, "glowAt"); }
                float[] gs = Numbers(cap, "glowSize", 2, where); if (gs != null) { c.GlowW = ShareSize(gs[0], where, "glowSize"); c.GlowH = ShareSize(gs[1], where, "glowSize"); }
                c.VirtualShade = NumberOf(cap, "virtualShade", c.VirtualShade, where);
                if (!(c.VirtualShade >= 0 && c.VirtualShade <= 1)) throw Error(where, "\"virtualShade\" " + Num(c.VirtualShade) + " is a share 0 .. 1");
                Dictionary<string, object> edge = ObjectOf(cap, "edge", where);
                if (edge != null)
                {
                    c.EdgeWidth = Length(NumberOf(edge, "width", 0, where), where, "edge");
                    c.EdgeGap = Length(NumberOf(edge, "gap", 0, where), where, "edge gap");
                    c.EdgeUnlit = ColorOf(edge, "unlit", c.EdgeUnlit, where);
                    c.EdgeLight = Light(edge, where);
                    if (!(c.EdgeWidth > 0)) throw Error(where, "\"edge\" has a \"width\" above 0");
                }
                Dictionary<string, object> sides = ObjectOf(cap, "sides", where);
                if (sides != null)
                {
                    c.Sides = Numbers(sides, "widths", 4, where);
                    if (c.Sides == null) throw Error(where, "\"sides\" has \"widths\" [left, top, right, bottom]");
                    foreach (float s in c.Sides) Length(s, where, "sides");
                    List<object> colors = ArrayOf(sides, "colors", where);
                    c.SideColors = new int[4];
                    for (int i = 0; i < 4; i++)
                        if (colors == null || colors.Count != 4 || !TryColor(colors[i] as string, out c.SideColors[i])) throw Error(where, "\"sides\" has \"colors\" [left, top, right, bottom], each \"#rrggbb\"");
                }
            }
            Ink = ColorOf(d, "ink", Ink, "the drawing");
            CounterLight = ColorOf(d, "counterLight", -1, "the drawing");
            Spacing = NumberOf(d, "spacing", Spacing, "the drawing");
            if (!(Spacing >= 0 && Spacing <= 10)) throw Error("the drawing", "\"spacing\" " + Num(Spacing) + " is 0 .. 10 legend heights");

            List<object> marks = ArrayOf(d, "marks", "the drawing");
            if (marks != null)
                for (int i = 0; i < marks.Count; i++)
                {
                    string where = "mark " + (i + 1);
                    var md = marks[i] as Dictionary<string, object>;
                    if (md == null) throw Error(where, "it is not an object { \"l\": [x1, y1, x2, y2], \"w\": ..., \"c\": ... }");
                    float[] l = Numbers(md, "l", 4, where);
                    if (l == null) throw Error(where, "\"l\" [x1, y1, x2, y2] is missing");
                    var m = new Mark();
                    m.X1 = l[0]; m.Y1 = l[1]; m.X2 = l[2]; m.Y2 = l[3];
                    if (!Inside(m.X1, m.Y1) || !Inside(m.X2, m.Y2)) throw Error(where, "\"l\" " + List(l) + " leaves the drawing's extent " + Extent);
                    m.W = Length(NumberOf(md, "w", 1f, where), where, "w");
                    m.C = ColorOf(md, "c", 0x000000, where);
                    Marks.Add(m);
                }

            ReadGlyphs(ObjectOf(d, "glyphs", "the drawing"), Glyphs, "glyph");
            ReadGlyphs(ObjectOf(d, "icons", "the drawing"), Icons, "icon");

            List<object> keys = ArrayOf(d, "keys", "the drawing");
            if (keys == null || keys.Count == 0) throw Error("the drawing", "\"keys\" is missing or empty");
            var drawn = new Dictionary<int, int>();   // a key's code -> the place of its cap in "keys"
            for (int i = 0; i < keys.Count; i++)
            {
                var kd = keys[i] as Dictionary<string, object>;
                if (kd == null) throw Error("key " + (i + 1) + " of \"keys\"", "it is not an object");
                int code, first;
                if (!PackageJson.TryInt(PackageJson.Get(kd, "key"), out code) || code < 1 || code > 255)
                    throw Error("key " + (i + 1) + " of \"keys\"", "\"key\" is its HID usage code, 0x01..0xFF");
                // a key is drawn once: the view finds a key's cap by its code (KeyOf, the first), so a
                // second cap of the code was drawn over the keyboard and never lit
                if (drawn.TryGetValue(code, out first))
                    throw Error("key " + (i + 1) + " of \"keys\"", "the key 0x" + code.ToString("X2", CultureInfo.InvariantCulture) + " is drawn already (key " + first + "): a key has one cap");
                drawn[code] = i + 1;
                Keys.Add(ReadKey(kd, code));
            }
        }

        Key ReadKey(Dictionary<string, object> kd, int code)
        {
            string where = "key 0x" + code.ToString("X2", CultureInfo.InvariantCulture);
            var key = new Key();
            key.Code = code;
            float[] r = Numbers(kd, "cap", 4, where);
            if (r == null) throw Error(where, "\"cap\" [x, y, w, h] (its face) is missing");
            if (!(r[2] > 0 && r[3] > 0)) throw Error(where, "the cap " + List(r) + " has no area (a cap is more than 0 wide and high)");
            // a face the view can draw: one of 0.000001 passed, and its rounded corners threw in the view
            if (!(r[2] >= MinDetail && r[3] >= MinDetail)) throw Error(where, "the cap " + List(r) + " is smaller than " + Num(MinDetail) + " across or down (a thousandth of the drawing's larger side)");
            if (!Inside(r[0], r[1]) || !Inside(r[0] + r[2], r[1] + r[3])) throw Error(where, "the cap " + List(r) + " leaves the drawing's extent " + Extent);
            key.X = r[0]; key.Y = r[1]; key.W = r[2]; key.H = r[3];
            float[] dot = Numbers(kd, "dot", 3, where);
            if (dot != null)
            {
                if (!Inside(key.X + dot[0], key.Y + dot[1])) throw Error(where, "the dot " + List(dot) + " leaves the drawing's extent " + Extent);
                key.DotX = dot[0]; key.DotY = dot[1]; key.DotR = Length(dot[2], where, "dot");
            }
            float[] rim = Numbers(kd, "rim", 4, where);
            if (rim != null) { for (int i = 0; i < 4; i++) Length(rim[i], where, "rim"); key.Rim = rim; }
            object bv = PackageJson.Get(kd, "bevel");
            if (bv is bool) { if ((bool)bv) throw Error(where, "\"bevel\" is [at, \"#rrggbb\"], or false for none"); key.BevelOff = true; }
            else if (bv != null) { int c; key.BevelAt = Line(bv, where, "bevel", out c); key.BevelColor = c; }
            object sv = PackageJson.Get(kd, "shineTop");
            if (sv != null) { int c; key.ShineAt = Line(sv, where, "shineTop", out c); key.ShineColor = c; }
            Dictionary<string, object> kg = ObjectOf(kd, "glow", where);
            if (kg != null)
            {
                float[] ga = Numbers(kg, "at", 2, where);
                if (ga != null) { Share(ga[0], where, "glow at"); Share(ga[1], where, "glow at"); key.GlowAt = ga; }
                float[] gs = Numbers(kg, "size", 2, where);
                if (gs != null) { ShareSize(gs[0], where, "glow size"); ShareSize(gs[1], where, "glow size"); key.GlowSize = gs; }
            }
            object cv = PackageJson.Get(kd, "clear");
            if (cv != null)
            {
                var cl = cv as List<object>;
                int c;
                if (cl == null || cl.Count != 2 || !(cl[0] is double) || !TryColor(cl[1] as string, out c))
                    throw Error(where, "\"clear\" is [share, \"#rrggbb\"]: the share of the key's light its face lets through, and the face's color unlit");
                double share = (double)cl[0];
                if (!(share > 0 && share <= 1)) throw Error(where, "\"clear\" lets a share of the light through above 0 and at most 1 (it is " + share.ToString("R", CultureInfo.InvariantCulture) + ")");
                key.Clear = (float)share; key.ClearColor = c;
            }
            object ev = PackageJson.Get(kd, "edge");
            if (ev != null && !(ev is bool && !(bool)ev)) throw Error(where, "\"edge\" is false: this cap's sides do not light");
            key.EdgeOff = ev != null;
            List<object> legends = ArrayOf(kd, "legends", where);
            if (legends != null)
                for (int i = 0; i < legends.Count; i++)
                {
                    string lw = where + ", legend " + (i + 1);
                    var ld = legends[i] as Dictionary<string, object>;
                    if (ld == null) throw Error(lw, "it is not an object");
                    var l = new Legend();
                    l.Text = Text(ld, "t", lw); l.Icon = Text(ld, "i", lw);
                    string outline = Text(ld, "p", lw);
                    if (outline != null) l.Outline = OutlineOf(outline, key.X, key.Y, Width, Height, lw);
                    if (l.Text != null && l.Icon != null || l.Text == null && l.Icon == null && l.Outline == null) throw Error(lw, "it has a text (\"t\"), an icon (\"i\") or an outline of its own (\"p\")");
                    l.Light = Light(ld, lw);
                    l.White = NumberOf(ld, "white", 0, lw);
                    if (!(l.White >= 0 && l.White <= 1)) throw Error(lw, "\"white\" " + Num(l.White) + " is a share 0 .. 1");
                    l.Slot = Text(ld, "slot", lw) ?? "";
                    l.X = NumberOf(ld, "x", 0, lw); l.Y = NumberOf(ld, "y", 0, lw);
                    if (!Inside(key.X + l.X, key.Y + l.Y)) throw Error(lw, "its place [" + Num(l.X) + ", " + Num(l.Y) + "] on the face leaves the drawing's extent " + Extent);
                    l.H = Length(NumberOf(ld, "h", l.H, lw), lw, "h");
                    l.Weight = Length(NumberOf(ld, "wt", l.Weight, lw), lw, "wt");
                    if (ld.ContainsKey("spacing"))
                    {
                        l.Spacing = NumberOf(ld, "spacing", 0, lw);
                        if (!(l.Spacing >= 0 && l.Spacing <= 10)) throw Error(lw, "\"spacing\" " + Num(l.Spacing) + " is 0 .. 10 legend heights");
                    }
                    if (!(l.H > 0 && l.Weight > 0)) throw Error(lw, "its height \"h\" and its weight \"wt\" are more than 0");
                    // a legend the view can draw, as a cap's face
                    if (l.H < MinDetail) throw Error(lw, "its height \"h\" " + Num(l.H) + " is below " + Num(MinDetail) + " (a thousandth of the drawing's larger side)");
                    key.Legends.Add(l);
                }
            return key;
        }

        /// <summary>"light": a share of the key's light, above 0 and at most 1; 1 without it.</summary>
        static float Light(Dictionary<string, object> d, string where)
        {
            float v = NumberOf(d, "light", 1f, where);
            if (!(v > 0 && v <= 1)) throw Error(where, "\"light\" " + Num(v) + " is a share of the key's light above 0 and at most 1");
            return v;
        }

        /// <summary>An outline of its own - a legend's, a part of a lid logo -: lines and curves in drawing units from (x, y), all of it on the drawing of w x h.</summary>
        internal static PathOp[] OutlineOf(string text, float x, float y, float w, float h, string where)
        {
            PathOp[] ops;
            try { ops = ParsePath(text); }
            catch (FormatException ex) { throw Error(where + ", its outline", ex.Message); }
            if (ops.Length == 0) throw Error(where, "its outline \"p\" is empty");
            foreach (PathOp op in ops)
            {
                if (op.Op == 'Z') continue;
                if (op.Op != 'M' && op.Op != 'L' && op.Op != 'C') throw Error(where, "its outline \"p\" has the commands M L C Z ('" + op.Op + "' is another)");
                for (int i = 0; i < op.V.Length; i += 2)
                    if (!InRange(x + op.V[i], 0, w) || !InRange(y + op.V[i + 1], 0, h)) throw Error(where, "its outline leaves the drawing's extent " + Num(w) + " × " + Num(h) + " at " + List(op.V));
            }
            return ops;
        }

        /// <summary>A light line of a key: [at, "#rrggbb"], at a length from the face; its distance, the color through c.</summary>
        float Line(object v, string where, string field, out int c)
        {
            var l = v as List<object>;
            c = -1;
            // the distance a number, as every number of the grammar (Numbers, NumberOf): text that
            // reads as one ("0x02", through PackageJson.TryNumber) passed here alone
            if (l == null || l.Count != 2 || !(l[0] is double) || !TryColor(l[1] as string, out c))
                throw Error(where, "\"" + field + "\" is [at, \"#rrggbb\"]" + (field == "bevel" ? ", or false for none" : ""));
            double at = (double)l[0];
            if (Math.Abs(at) > MaxExtent) throw Error(where, "\"" + field + "\" (" + at.ToString("R", CultureInfo.InvariantCulture) + ") is beyond ±" + Num(MaxExtent));
            return Length((float)at, where, field);
        }

        void ReadGlyphs(Dictionary<string, object> d, Dictionary<string, Glyph> into, string kind)
        {
            if (d == null) return;
            foreach (KeyValuePair<string, object> e in d)
            {
                string where = kind + " \"" + e.Key + "\"";
                var gd = e.Value as Dictionary<string, object>;
                if (gd == null) throw Error(where, "it is not an object { \"w\": ..., \"s\": [...], \"f\": [...] }");
                var g = new Glyph();
                g.W = NumberOf(gd, "w", 1f, where);
                if (!(g.W >= 0 && g.W <= 100)) throw Error(where, "its width \"w\" " + Num(g.W) + " is 0 .. 100 box heights");
                float[] cap = Numbers(gd, "cap", 2, where);
                if (cap != null)
                {
                    if (!(cap[1] > 0.05f && cap[1] <= 1f && cap[0] >= 0 && cap[0] + cap[1] <= 1f))
                        throw Error(where, "\"cap\" " + List(cap) + " is [top, height] of its box: a height above 0.05, both within 0 .. 1");
                    g.CapTop = cap[0]; g.CapHeight = cap[1];
                }
                ReadPaths(gd, "s", "stroke", g, g.Strokes, where);
                ReadPaths(gd, "f", "fill", g, g.Fills, where);
                ReadPaths(gd, "hl", "counter", g, g.Highlights, where);
                into[e.Key] = g;
            }
        }

        /// <summary>A glyph's list of paths ("s", "f" or "hl"): each read by ParsePath and kept within the bounds around its box.</summary>
        static void ReadPaths(Dictionary<string, object> gd, string field, string kind, Glyph g, List<PathOp[]> into, string where)
        {
            List<object> list = ArrayOf(gd, field, where);
            if (list == null) return;
            for (int i = 0; i < list.Count; i++)
            {
                string pw = where + ", " + kind + " path " + (i + 1);
                var t = list[i] as string;
                if (t == null) throw Error(pw, "it is not a text (\"M0,1 V0 H1\")");
                PathOp[] ops;
                try { ops = ParsePath(t); }
                catch (FormatException ex) { throw Error(pw, ex.Message); }
                string bad = OutOfBox(ops, g.W);
                if (bad != null) throw Error(pw, bad);
                into.Add(ops);
            }
        }

        /// <summary>A number of a path that leaves the bounds around the glyph's box (width w, height 1), or null.</summary>
        static string OutOfBox(PathOp[] ops, float w)
        {
            float x0 = -1f, x1 = w + 1f, y0 = -1f, y1 = 2f, rMax = Math.Max(w, 1f) + 2f;
            foreach (PathOp op in ops)
            {
                float[] v = op.V;
                string what = "'" + op.Op + " " + List(v).Trim('[', ']') + "'";
                switch (op.Op)
                {
                    case 'M': case 'L':
                        if (!InRange(v[0], x0, x1) || !InRange(v[1], y0, y1)) return what + " leaves the box by more than its own size";
                        break;
                    case 'H': if (!InRange(v[0], x0, x1)) return what + " leaves the box by more than its own size"; break;
                    case 'V': if (!InRange(v[0], y0, y1)) return what + " leaves the box by more than its own size"; break;
                    case 'C':
                        for (int i = 0; i < 6; i += 2) if (!InRange(v[i], x0, x1) || !InRange(v[i + 1], y0, y1)) return what + " leaves the box by more than its own size";
                        break;
                    case 'E': case 'A':
                        if (!InRange(v[0], x0, x1) || !InRange(v[1], y0, y1)) return what + " has its center outside the box by more than its own size";
                        if (!InRange(v[2], 0, rMax) || !InRange(v[3], 0, rMax)) return what + " has a radius below 0 or beyond " + Num(rMax);
                        // a radius of almost nothing is no arc at any size, and the view's arc throws for it
                        if ((v[2] > 0 && v[2] < MinArcRadius) || (v[3] > 0 && v[3] < MinArcRadius)) return what + " has a radius above 0 and below " + Num(MinArcRadius) + " (0 or at least that)";
                        if (op.Op == 'A' && (!InRange(v[4], -360, 360) || !InRange(v[5], -360, 360))) return what + ": the start and the sweep are -360 .. 360 degrees";
                        break;
                }
            }
            return null;
        }

        static bool InRange(float v, float lo, float hi) { return v >= lo && v <= hi; }

        /// <summary>A plain number: an optional minus, digits with an optional fraction, an optional exponent (never "1-2", never "1.2.3").</summary>
        static readonly Regex PlainNumber = new Regex(@"^-?(\d+(\.\d*)?|\.\d+)([eE][-+]?\d+)?\z", RegexOptions.CultureInvariant);

        /// <summary>
        /// A path text ("M0,1 V0 H1") as commands; numbers are separated by commas or spaces. A FormatException names the
        /// command and the text that is wrong: an unknown command, a command without its numbers, a number that is not
        /// one ("1-2": two numbers without a separator), a number too large for the drawing.
        /// </summary>
        static PathOp[] ParsePath(string text)
        {
            var ops = new List<PathOp>();
            int i = 0, n = text.Length;
            while (i < n)
            {
                char c = text[i];
                if (char.IsWhiteSpace(c) || c == ',') { i++; continue; }
                if ("MLHVCZEA".IndexOf(c) < 0) throw new FormatException("'" + c + "' at character " + (i + 1) + " is not a path command (M L H V C Z E A)");
                i++;
                int count = c == 'M' || c == 'L' ? 2 : c == 'H' || c == 'V' ? 1 : c == 'C' ? 6 : c == 'E' ? 4 : c == 'A' ? 6 : 0;
                var v = new float[count];
                for (int k = 0; k < count; k++)
                {
                    while (i < n && (char.IsWhiteSpace(text[i]) || text[i] == ',')) i++;
                    int start = i;
                    while (i < n && (char.IsDigit(text[i]) || text[i] == '.' || text[i] == '-' || text[i] == '+' || text[i] == 'e' || text[i] == 'E')) i++;
                    if (start == i) throw new FormatException("'" + c + "' needs " + count + (count == 1 ? " number" : " numbers") + " (character " + (start + 1) + ")");
                    string token = text.Substring(start, i - start);
                    double num;
                    if (!PlainNumber.IsMatch(token) || !double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out num))
                        throw new FormatException("\"" + token + "\" after '" + c + "' (character " + (start + 1) + ") is not a number: numbers are separated by a comma or a space");
                    if (Math.Abs(num) > MaxExtent) throw new FormatException("\"" + token + "\" after '" + c + "' (character " + (start + 1) + ") is too large");
                    v[k] = (float)num;
                }
                var op = new PathOp(); op.Op = c; op.V = v;
                ops.Add(op);
            }
            return ops.ToArray();
        }

        // ------------------------------------------------------------------ the fields' forms and bounds

        string Extent { get { return Num(Width) + " × " + Num(Height); } }

        bool Inside(float x, float y) { return x >= 0 && y >= 0 && x <= Width && y <= Height; }

        /// <summary>A length of the drawing: 0 .. the extent's larger side.</summary>
        float Length(float v, string where, string field)
        {
            if (!(v >= 0 && v <= Span)) throw Error(where, "\"" + field + "\" " + Num(v) + " is a length 0 .. " + Num(Span) + " (the drawing's larger side)");
            return v;
        }

        /// <summary>
        /// The smallest detail of a drawing the view can draw: a thousandth of the extent's larger side
        /// (the reference drawing's smallest legend is 3 units of its 1,545). A cap's face and a legend's height are at least
        /// this; a corner's radius is 0 or at least this. The LED mapping tool writes no legend smaller (LedMap.PlainCap).
        /// </summary>
        public float MinDetail { get { return Span / 1000f; } }

        /// <summary>The smallest radius of a glyph's arc or ellipse above 0, in box heights (the reference drawing's smallest is 0.03).</summary>
        const float MinArcRadius = 0.01f;

        /// <summary>A corner's radius: a length, 0 or at least MinDetail - a radius of almost nothing made the view's rounded corner throw.</summary>
        float Radius(float v, string where, string field)
        {
            Length(v, where, field);
            if (v > 0 && v < MinDetail) throw Error(where, "\"" + field + "\" " + Num(v) + " is 0 or at least " + Num(MinDetail) + " (a thousandth of the drawing's larger side)");
            return v;
        }

        /// <summary>A place as a share of the face or the drawing: -10 .. 10.</summary>
        static float Share(float v, string where, string field)
        {
            if (!(v >= -10 && v <= 10)) throw Error(where, "\"" + field + "\" " + Num(v) + " is a share -10 .. 10");
            return v;
        }

        /// <summary>A size as a share of the face or the drawing: 0 .. 10.</summary>
        static float ShareSize(float v, string where, string field)
        {
            if (!(v >= 0 && v <= 10)) throw Error(where, "\"" + field + "\" " + Num(v) + " is a share 0 .. 10");
            return v;
        }

        /// <summary>A field of `count` numbers ([x, y]), or null without it; any other form is refused.</summary>
        static float[] Numbers(Dictionary<string, object> d, string field, int count, string where)
        {
            object v = PackageJson.Get(d, field);
            if (v == null) return null;
            var l = v as List<object>;
            bool ok = l != null && l.Count == count;
            for (int i = 0; ok && i < count; i++) if (!(l[i] is double)) ok = false;
            if (!ok) throw Error(where, "\"" + field + "\" is " + count + " numbers (it is " + PackageJson.Write(v).Trim() + ")");
            var r = new float[count];
            for (int i = 0; i < count; i++)
            {
                double x = (double)l[i];
                if (Math.Abs(x) > MaxExtent) throw Error(where, "a number of \"" + field + "\" (" + x.ToString("R", CultureInfo.InvariantCulture) + ") is beyond ±" + Num(MaxExtent));
                r[i] = (float)x;
            }
            return r;
        }

        /// <summary>A number field, or the fallback without it; any other form is refused.</summary>
        static float NumberOf(Dictionary<string, object> d, string field, float fallback, string where)
        {
            object v = PackageJson.Get(d, field);
            if (v == null) return fallback;
            if (!(v is double)) throw Error(where, "\"" + field + "\" is a number (it is " + PackageJson.Write(v).Trim() + ")");
            if (Math.Abs((double)v) > MaxExtent) throw Error(where, "\"" + field + "\" (" + ((double)v).ToString("R", CultureInfo.InvariantCulture) + ") is beyond ±" + Num(MaxExtent));
            return (float)(double)v;
        }

        static string Text(Dictionary<string, object> d, string field, string where)
        {
            object v = PackageJson.Get(d, field);
            if (v != null && !(v is string)) throw Error(where, "\"" + field + "\" is a text");
            return v as string;
        }

        static Dictionary<string, object> ObjectOf(Dictionary<string, object> d, string field, string where)
        {
            object v = PackageJson.Get(d, field);
            if (v != null && !(v is Dictionary<string, object>)) throw Error(where, "\"" + field + "\" is an object { ... }");
            return v as Dictionary<string, object>;
        }

        internal static List<object> ArrayOf(Dictionary<string, object> d, string field, string where)
        {
            object v = PackageJson.Get(d, field);
            if (v != null && !(v is List<object>)) throw Error(where, "\"" + field + "\" is a list [ ... ]");
            return v as List<object>;
        }

        /// <summary>A "#rrggbb" field as 0xRRGGBB, or the fallback without it; any other form is refused.</summary>
        internal static int ColorOf(Dictionary<string, object> d, string field, int fallback, string where)
        {
            object v = PackageJson.Get(d, field);
            if (v == null) return fallback;
            int c;
            if (!TryColor(v as string, out c)) throw Error(where, "\"" + field + "\" is a color \"#rrggbb\"");
            return c;
        }

        /// <summary>
        /// "#rrggbb" as 0xRRGGBB: "#" and six hexadecimal digits, nothing else. Each
        /// one a digit: NumberStyles.HexNumber lets spaces before and after the number through, so "# 12345" and "#12345 "
        /// passed as five-digit colors and "# ff000" was 0x0ff000 (AllowHexSpecifier alone lets no white space or sign
        /// through). (this note stood here and again in the body.)
        /// </summary>
        static bool TryColor(string s, out int rgb)
        {
            rgb = 0;
            return s != null && s.Length == 7 && s[0] == '#' && int.TryParse(s.Substring(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out rgb);
        }

        static string Num(float v) { return v.ToString("0.###", CultureInfo.InvariantCulture); }

        static string List(float[] v)
        {
            var parts = new string[v.Length];
            for (int i = 0; i < v.Length; i++) parts[i] = Num(v[i]);
            return "[" + string.Join(", ", parts) + "]";
        }
    }
}
