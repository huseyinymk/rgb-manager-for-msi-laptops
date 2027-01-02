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
using System.IO;
using RgbManagerForMsiLaptops.Engine;
using RgbManagerForMsiLaptops.Ui;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// Live view of a point zone - one light. Two faces, chosen by the zone's device package:
    ///
    /// A zone WITH a logo (its package's "drawing", or else its "image", a picture) is a laptop lid - on the reference machine the back-lid logo: the
    /// closed lid seen from behind (16:10 dark plate) with the logo as its emblem, where the package puts it ("lid"). As on the physical
    /// lid only the motif is lit with the LED color; a drawing says which shapes those are, for a picture the package says which pixels ("lights",
    /// DevicePackages.PictureLights): the saturated ones (the default - a colored emblem with a grey metal rim and a black
    /// interior) or the bright ones (a white logo).
    ///
    /// A zone WITHOUT a logo is a plain lamp: a round lens in the LED color in a dark bezel, with a soft glow around
    /// it - drawn like the strip and matrix views' squares (their housing and unlit colors, their frosted highlight). So
    /// is a zone whose picture cannot be read, or of which its rule leaves nothing once the outside is taken away (a
    /// white logo on a transparent background under the default rule: all of it is the outside) - there is no emblem to
    /// draw, and a bare lid would show no light (docs/guides/device-packages.md says so).
    /// At first such a zone was drawn as a laptop lid with a plain shield (the MSI emblem's outline): any single
    /// light - a power button's, a mouse's LED - looked like the reference machine's lid.
    ///
    /// Clicking the emblem or the lamp selects the zone's LED. UI thread only.
    ///
    /// Artwork: a drawing (until then a PNG) is read once per process and zone and drawn at the emblem's size into
    /// the first two of three ARGB layers; a PNG's pixels are classified once at source resolution into them: BASE
    /// (the unlit picture: grey rim + black interior, transparent outside), MASK (white, alpha = emblem coverage) and GLOW
    /// (the mask box-downscaled to ~1/10 and Gaussian-blurred). ComputeLayout caches copies at the emblem size; a
    /// paint is one stretched picture (lid + bloom composed in the low-res scene) plus three 1:1 ones - the glow and the
    /// emblem tinted as they are drawn, the tints made again only when the color changes. The lamp is one stretched
    /// picture (background + glow) plus a few anti-aliased ellipses.
    /// </summary>
    public class LogoView : LedViewBase
    {
        const double EmblemHeightFrac = 0.26;    // emblem height / lid height: on the reference machine's lid the emblem is small (was 0.52)
        const double EmblemWidthFrac = 0.8;      // the emblem's widest share of the lid: a wide logo is made smaller to stay on the lid
        const double EmblemCenterYFrac = 0.38;   // emblem centre, measured from the lid's top / lid height: above the middle (was centred)
        const float GlowScale = 1.35f;           // glow bitmap size relative to the emblem (spill around the emblem)
        // the strength of the halo around the lit emblem, 0..1: a settable property of every LED view until
        // now, set by no one and read here alone
        const double GlowStrength = 0.8;
        const double GlowMax = 0.55;             // glow alpha at full LED level and GlowStrength = 1
        const double BloomAmplitude = 0.42;      // lid bloom intensity at the emblem centre at GlowStrength = 1
        const double LitWhiteMix = 0.15;         // white mixed into the lit emblem tint at full level (keeps pure blue visible)
        const int GlowSource = 400;              // a drawing's larger side when its glow is made, px (the glow itself has a quarter of them)
        const double GlowPadFrac = 0.16;         // glow canvas padding around the picture's crop (fraction of the crop height)
        const double GlowSigmaFrac = 0.045;      // Gaussian sigma of the glow blur (fraction of the glow canvas height)
        const float GlowGain = 3.0f;             // gain applied to the blurred mask before clamping
        static readonly Color UnlitEmblem = Color.FromArgb(55, 57, 64);

        // ---- "lights": "light": how bright a pixel of a light logo must be to light, and to light fully ----
        const int LightFrom = 70;                // darker than this: the unlit interior (the colorful rule's interior bound)
        const int LightFull = 200;               // from here on the pixel is lit through (the anti-aliased edge ramps below it)

        // ---- the lamp: a point without a logo ----
        const double LampSizeFrac = 0.36;        // lens diameter / the shorter side of the view: the glow round it fits in the view
        const float LampBezelFrac = 1.18f;       // bezel diameter / lens diameter
        const double LampGlowRadius = 1.25;      // glow radius / lens diameter (the glow's square is 2.5 lenses wide)
        const double LampBloomAmplitude = 0.75;  // glow intensity at the lamp's centre at GlowStrength = 1 (the lens covers the middle)
        // (the lamp's bezel, lens and highlight: the strip and matrix views' housing and squares - CellCanvas's colors)

        /// <summary>Analysed artwork at source resolution, shared by every LogoView of the process.</summary>
        sealed class Artwork
        {
            public Bitmap Base, Mask, Glow;
            public int Width, Height;        // Base / Mask size (the picture's crop: without its outside, see Crop)
            public int GlowPad, GlowDown;    // Glow covers crop x/y from -GlowPad over Glow.Width * GlowDown source pixels
            public LogoDrawingData Drawing;  // the package's drawing: Base and Mask are drawn from it at the emblem's size; null = a picture's are scaled
        }
        /// <summary>
        /// The analysed pictures, per package id and zone id, each with the package object it was made from (null: the
        /// zone has no picture, none that could be read, or one its rule leaves nothing of - a lamp). It was keyed by the package object: a
        /// package read again (installed, changed in the mapping tool) added an entry, and the old one kept its three
        /// bitmaps for the life of the process. Now the new reading replaces it.
        /// </summary>
        static readonly Dictionary<string, KeyValuePair<Package, Artwork>> _arts = new Dictionary<string, KeyValuePair<Package, Artwork>>(StringComparer.Ordinal);
        static readonly object ArtLock = new object();
        readonly ZoneInfo _zone;

        // ---- per-instance geometry (rebuilt in ComputeLayout only) ----
        bool _lamp;                              // the zone has no picture: the view is a lamp, not a lid
        RectangleF _lid;
        Rectangle _emblem, _glowRect, _hit;      // _emblem: the lit part - the lid's emblem, or the lamp's bezel
        GraphicsPath _lidPath, _lidInnerPath, _outline;
        GraphicsPath _lensPath, _bezelPath, _highlightPath;   // the lamp
        Rectangle _lampBox;                      // the lamp with its glow: what travels between the start page and the zone's page
        Bitmap _base, _mask, _glow;
        LivePixels _scene;
        int _sceneGrid = 2;                      // screen px per pixel of the low-res scene (LayoutLid): how far the lid's painted edge reaches out (HeroRect)
        int[] _template = new int[0];
        Rectangle _sceneDest;
        int _bloomX, _bloomY, _bloomW, _bloomH;  // bloom rectangle in scene pixels
        int[] _bloomWeights = new int[0];        // 0..256 Gaussian weights (0 outside the lid)
        int _bloomR = -1, _bloomG = -1, _bloomB = -1;  // color currently composed into the scene
        double _bloomGlow = -1;

        // ---- tint state (the tints are made anew only when the color changes) ----
        Tint _maskTint, _glowTint;
        int _maskR = -1, _maskG = -1, _maskB = -1;
        int _glowR = -1, _glowG = -1, _glowB = -1, _glowA = -1;

        public LogoView(ZoneInfo zone)
        {
            _zone = zone;
            Leds = zone.CopyLeds();
        }

        /// <summary>
        /// The view draws a lamp, not a lid: the zone has no drawing and no picture, none that could be read, or one its "lights" rule
        /// leaves nothing of. Read by the UI shots and (so public) by the loop self-test, which holds the
        /// guide's word on which face a point takes.
        /// </summary>
        public bool IsLamp { get { return _lamp; } }

        /// <summary>
        /// The lid WITH its outline: the border line is drawn on the lid's edge, half of it (and its soft fringe) just
        /// outside the lid's rectangle. While only the rectangle itself travelled, that line stayed behind - a thin
        /// empty frame where the lid was yet to land (PageTransition.TestHeroRemnants counts it).
        /// A lamp: its square with the glow - the glow plays with the light, so it travels with it rather
        /// than standing still in the page's picture; a square has the same proportions at every size of the view.
        /// </summary>
        public override Rectangle HeroRect
        {
            get
            {
                if (_lamp)
                {
                    if (_lampBox.Width < 4) return ClientRectangle;
                    Rectangle b = _lampBox;
                    b.Intersect(ClientRectangle);
                    return b;
                }
                if (_lid.Width < 4) return ClientRectangle;
                // the lid as it is painted, rounded outward: its edge lies in the low-res scene's
                // cells of _sceneGrid px, and a cell the edge cuts is painted whole - up to three quarters of a cell out of the
                // lid's rectangle -, the outline's soft fringe a pixel further. Rectangle.Round(_lid) grown by 2 px missed
                // that where the cells were 3 or 4 px (a lid 300 px and more high: the 1536 x 864 window at 250 %), and the
                // flight left a ring of the lid's edge behind (the tour's remnant check: 1144 px)
                RectangleF o = _lid;
                float reach = _sceneGrid + 1;
                o.Inflate(reach, reach);
                Rectangle r = Rectangle.FromLTRB((int)Math.Floor(o.Left), (int)Math.Floor(o.Top), (int)Math.Ceiling(o.Right), (int)Math.Ceiling(o.Bottom));
                r.Intersect(ClientRectangle);
                return r;
            }
        }

        protected override bool OwnsBackground { get { return _scene != null; } }

        // ================================================================================================
        // Layout
        // ================================================================================================

        protected override void ComputeLayout(Rectangle content)
        {
            DisposeGeometry();
            // a drawing or a picture makes the zone a lid with that emblem - also one whose pixels light nothing (its
            // emblem then stays dark). No picture, one that cannot be read, or one of which nothing is left once its
            // outside is taken away (8 px or fewer either way: Analyse / AnalyseLight return null) makes it a lamp: a
            // lid with no emblem at all would show no light and give nothing to click.
            Artwork art = GetArtwork(_zone);
            _lamp = art == null || art.Base == null || art.Mask == null;
            if (_lamp) LayoutLamp(content);
            else LayoutLid(content, art);
        }

        /// <summary>
        /// The emblem's size on a lid of w x h for a logo of this width / height: this share of the lid's height -
        /// and at most EmblemWidthFrac of its width, the height following: it was sized by the height
        /// alone, and a wide logo (a word mark, a picture the rules let through) reached past the lid and out of the view,
        /// its click area with it.
        /// </summary>
        static Size EmblemSize(float w, float h, double aspect, double share)
        {
            int eh = Math.Max(1, (int)Math.Round(h * share));
            int ew = Math.Max(1, (int)Math.Round(eh * aspect));
            int most = Math.Max(1, (int)Math.Round(w * EmblemWidthFrac));
            if (ew > most) { ew = most; eh = Math.Max(1, (int)Math.Round(ew / aspect)); }
            return new Size(ew, eh);
        }

        /// <summary>The lid with its emblem: art has its Base and Mask (ComputeLayout makes a lamp otherwise).</summary>
        void LayoutLid(Rectangle content, Artwork art)
        {
            float w = Math.Min(content.Width, content.Height * 1.6f);
            float h = w / 1.6f;
            if (w < 4) { w = 4; h = 2.5f; }
            _lid = new RectangleF((float)Math.Round(content.X + (content.Width - w) / 2f), (float)Math.Round(content.Y + (content.Height - h) / 2f), w, h);
            float radius = h * 0.06f;
            _lidPath = Theme.RoundRect(_lid, radius);
            RectangleF inner = _lid; inner.Inflate(-1.5f, -1.5f);
            _lidInnerPath = Theme.RoundRect(inner, Math.Max(1f, radius - 1.5f));

            // ---- emblem: the package's drawing or picture ----
            // where the package says it sits on its laptop's lid; else in the middle, small and above the center like
            // the reference machine's real lid (EmblemHeightFrac / EmblemCenterYFrac)
            double lx, ly, lh;
            if (!DevicePackages.LidPlace(_zone, out lx, out ly, out lh)) { lx = 0.5; ly = EmblemCenterYFrac; lh = EmblemHeightFrac; }
            Size es = EmblemSize(w, h, (double)art.Width / art.Height, lh);
            int eh = es.Height, ew = es.Width;
            int ex = (int)Math.Round(_lid.X + w * lx - ew / 2.0), ey = (int)Math.Round(_lid.Y + h * ly - eh / 2.0);
            _emblem = new Rectangle(ex, ey, ew, eh);
            _hit = _emblem; _hit.Inflate(ew / 25, eh / 25);
            RectangleF ol = _emblem; ol.Inflate(ew * 0.07f, eh * 0.05f);
            _outline = Theme.RoundRect(ol, ew * 0.14f);
            float cx = ex + ew / 2f, cy = ey + eh / 2f;
            if (ew >= 4 && eh >= 4)
            {
                _base = art.Drawing != null ? Draw(art.Drawing, ew, eh, false) : Scaled(art.Base, ew, eh);
                _mask = art.Drawing != null ? Draw(art.Drawing, ew, eh, true) : Scaled(art.Mask, ew, eh);
                if (art.Glow != null)
                {
                    double gsc = (double)ew / art.Width * GlowScale;   // screen px per source px of the enlarged glow
                    int gw = Math.Max(1, (int)Math.Round(art.Glow.Width * art.GlowDown * gsc));
                    int gh = Math.Max(1, (int)Math.Round(art.Glow.Height * art.GlowDown * gsc));
                    int gx = (int)Math.Round(cx - (art.GlowPad + art.Width / 2.0) * gsc);
                    int gy = (int)Math.Round(cy - (art.GlowPad + art.Height / 2.0) * gsc);
                    _glowRect = new Rectangle(gx, gy, gw, gh);
                    _glow = Scaled(art.Glow, gw, gh);
                }
            }

            // ---- low-res scene: lid template (bevel gradient + diagonal sheen) ----
            int gs = h >= 600 ? 4 : (h >= 300 ? 3 : 2);
            _sceneGrid = gs;
            int cw = Math.Max(1, ClientSize.Width), chh = Math.Max(1, ClientSize.Height);
            int sw = (cw + gs - 1) / gs, sh = (chh + gs - 1) / gs;
            _scene = new LivePixels(sw, sh);
            _sceneDest = new Rectangle(0, 0, sw * gs, sh * gs);
            _template = new int[sw * sh];
            int bg = Pack(BackColor);
            for (int y = 0; y < sh; y++)
            {
                float py = (y + 0.5f) * gs;
                float t = (py - _lid.Y) / _lid.Height;
                int row = y * sw;
                for (int x = 0; x < sw; x++)
                {
                    float px = (x + 0.5f) * gs;
                    int cov = RoundRectCoverage(_lid, radius, px, py, gs);
                    if (cov == 0) { _template[row + x] = bg; continue; }
                    int shade = PlateShade(t);
                    // diagonal sheen: white 14/255 at the top-left fading to 0 at the bottom-right
                    float d = ((px - _lid.X) / _lid.Width + (py - _lid.Y) / _lid.Height) * 0.5f;
                    float a = 14f / 255f * (1f - d);
                    int r = (int)(((shade >> 16) & 255) * (1 - a) + 255 * a);
                    int g = (int)(((shade >> 8) & 255) * (1 - a) + 255 * a);
                    int b = (int)((shade & 255) * (1 - a) + 255 * a);
                    _template[row + x] = MixPacked(bg, (r << 16) | (g << 8) | b, cov, 4);
                }
            }

            // ---- bloom weights (Gaussian ellipse around the emblem, clipped to the lid; sized by the emblem, not the lid) ----
            float rx = eh * 1.2f, ry = eh * 1.1f;
            _bloomX = Math.Max(0, (int)Math.Floor((cx - rx) / gs));
            _bloomY = Math.Max(0, (int)Math.Floor((cy - ry) / gs));
            int bx1 = Math.Min(sw, (int)Math.Ceiling((cx + rx) / gs));
            int by1 = Math.Min(sh, (int)Math.Ceiling((cy + ry) / gs));
            _bloomW = Math.Max(0, bx1 - _bloomX); _bloomH = Math.Max(0, by1 - _bloomY);
            _bloomWeights = new int[_bloomW * _bloomH];
            for (int j = 0; j < _bloomH; j++)
            {
                float py = (_bloomY + j + 0.5f) * gs;
                float ny = (py - cy) / ry;
                for (int i = 0; i < _bloomW; i++)
                {
                    float px = (_bloomX + i + 0.5f) * gs;
                    float nx = (px - cx) / rx;
                    float q = nx * nx + ny * ny;
                    float wgt = q >= 1f ? 0f : (float)Math.Exp(-3.2 * q) * (1f - q);
                    if (!InRoundRect(_lid, radius, px, py)) wgt = 0f;
                    _bloomWeights[j * _bloomW + i] = (int)(wgt * 256f + 0.5f);
                }
            }
            _bloomR = _bloomG = _bloomB = -1; _bloomGlow = -1;
        }

        /// <summary>
        /// A point without a logo: a round lens in a bezel, centred, as large as the view allows with its
        /// glow around it. The glow is the lid's bloom without the lid: a Gaussian disc of the LED color over the view's
        /// background, composed in the low-res scene when the color changes.
        /// </summary>
        void LayoutLamp(Rectangle content)
        {
            float side = Math.Max(4f, Math.Min(content.Width, content.Height));
            float d = Math.Max(4f, (float)Math.Round(side * LampSizeFrac));
            float cx = content.X + content.Width / 2f, cy = content.Y + content.Height / 2f;
            RectangleF lens = new RectangleF(cx - d / 2f, cy - d / 2f, d, d);
            float bd = d * LampBezelFrac;
            RectangleF bezel = new RectangleF(cx - bd / 2f, cy - bd / 2f, bd, bd);
            _lensPath = new GraphicsPath(); _lensPath.AddEllipse(lens);
            _bezelPath = new GraphicsPath(); _bezelPath.AddEllipse(bezel);
            // the frosted highlight of the strip's squares: a soft band in the lens's upper part
            _highlightPath = new GraphicsPath(); _highlightPath.AddEllipse(new RectangleF(cx - d * 0.30f, lens.Y + d * 0.10f, d * 0.60f, d * 0.26f));
            _emblem = Rectangle.Round(bezel);
            _hit = _emblem;
            RectangleF ol = bezel; ol.Inflate(d * 0.06f, d * 0.06f);
            _outline = new GraphicsPath(); _outline.AddEllipse(ol);
            float gr = (float)(d * LampGlowRadius);
            _lampBox = Rectangle.Round(new RectangleF(cx - gr, cy - gr, gr * 2f, gr * 2f));

            // ---- low-res scene: the background, and the glow composed into it (PaintScene) ----
            int gs = side >= 600 ? 4 : (side >= 300 ? 3 : 2);
            int cw = Math.Max(1, ClientSize.Width), chh = Math.Max(1, ClientSize.Height);
            int sw = (cw + gs - 1) / gs, sh = (chh + gs - 1) / gs;
            _scene = new LivePixels(sw, sh);
            _sceneDest = new Rectangle(0, 0, sw * gs, sh * gs);
            _template = new int[sw * sh];
            int bg = Pack(BackColor);
            for (int i = 0; i < _template.Length; i++) _template[i] = bg;
            _bloomX = Math.Max(0, (int)Math.Floor((cx - gr) / gs));
            _bloomY = Math.Max(0, (int)Math.Floor((cy - gr) / gs));
            int bx1 = Math.Min(sw, (int)Math.Ceiling((cx + gr) / gs));
            int by1 = Math.Min(sh, (int)Math.Ceiling((cy + gr) / gs));
            _bloomW = Math.Max(0, bx1 - _bloomX); _bloomH = Math.Max(0, by1 - _bloomY);
            _bloomWeights = new int[_bloomW * _bloomH];
            for (int j = 0; j < _bloomH; j++)
            {
                float ny = ((_bloomY + j + 0.5f) * gs - cy) / gr;
                for (int i = 0; i < _bloomW; i++)
                {
                    float nx = ((_bloomX + i + 0.5f) * gs - cx) / gr;
                    float q = nx * nx + ny * ny;
                    float wgt = q >= 1f ? 0f : (float)Math.Exp(-3.2 * q) * (1f - q);
                    _bloomWeights[j * _bloomW + i] = (int)(wgt * 256f + 0.5f);
                }
            }
            _bloomR = _bloomG = _bloomB = -1; _bloomGlow = -1;
        }

        /// <summary>A logo's drawing in w x h pixels: its shapes, or the part the LED lights in white (the mask that is tinted).</summary>
        static Bitmap Draw(LogoDrawingData d, int w, int h, bool light)
        {
            var bmp = new Bitmap(w, h);
            float sx = w / d.Width, sy = h / d.Height;
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                if (light) Fill(g, d.Light, Color.White, sx, sy);
                else foreach (LogoDrawingData.Shape s in d.Shapes) Fill(g, s.Outline, Color.FromArgb(255, Color.FromArgb(s.Color)), sx, sy);
            }
            return bmp;
        }

        static void Fill(Graphics g, KeyboardDrawingData.PathOp[] outline, Color c, float sx, float sy)
        {
            using (GraphicsPath p = KeyboardDrawing.BuildPath(outline, 0, 0, sx, sy)) using (var b = new SolidBrush(c)) g.FillPath(b, p);
        }

        static Bitmap Scaled(Bitmap src, int w, int h)
        {
            var bmp = new Bitmap(w, h);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(src, new Rectangle(0, 0, w, h));
            }
            return bmp;
        }

        void DisposeGeometry()
        {
            GraphicsPath[] paths = { _lidPath, _lidInnerPath, _outline, _lensPath, _bezelPath, _highlightPath };
            foreach (GraphicsPath p in paths) if (p != null) p.Dispose();
            _lidPath = _lidInnerPath = _outline = _lensPath = _bezelPath = _highlightPath = null;
            Bitmap[] bitmaps = { _base, _mask, _glow };
            foreach (Bitmap b in bitmaps) if (b != null) b.Dispose();
            _base = _mask = _glow = null;
            if (_scene != null) { _scene.Dispose(); _scene = null; }
            // Reset the pixel-space state too: ComputeLayout builds the scene before the bloom bounds, so a throw
            // in between would leave the old bounds pointing into a differently sized scene buffer.
            _template = new int[0];
            _bloomWeights = new int[0];
            _bloomW = _bloomH = _bloomX = _bloomY = 0;
            _lid = RectangleF.Empty; _lampBox = Rectangle.Empty;
        }

        protected override int LedAt(Point p)
        {
            if (LedCount == 0 || _outline == null) return -1;
            return _hit.Contains(p) ? 0 : -1;
        }

        protected override RectangleF LedRect(int index)
        {
            return index == 0 ? (RectangleF)_emblem : RectangleF.Empty;
        }

        // ================================================================================================
        // Painting
        // ================================================================================================

        /// <summary>Recomposes the template + bloom into the scene when the color or glow changed, then blits it.</summary>
        void PaintScene(Graphics g, int cr, int cg, int cb, double glow)
        {
            bool changed = cr != _bloomR || cg != _bloomG || cb != _bloomB || glow != _bloomGlow;
            if (changed)
            {
                _bloomR = cr; _bloomG = cg; _bloomB = cb; _bloomGlow = glow;
                int[] px = _scene.Pixels;
                Buffer.BlockCopy(_template, 0, px, 0, Math.Min(_template.Length, px.Length) * 4);
                // the lamp's glow is stronger than the lid's bloom: its middle lies under the lens
                double amplitude = _lamp ? LampBloomAmplitude : BloomAmplitude;
                int ampQ = (int)(amplitude * glow * 256);
                if (ampQ > 0 && cr + cg + cb > 0 && _bloomW > 0)
                {
                    int ar = cr * ampQ >> 8, ag = cg * ampQ >> 8, ab = cb * ampQ >> 8;
                    int sceneW = _scene.Width;
                    for (int j = 0; j < _bloomH; j++)
                    {
                        int row = (_bloomY + j) * sceneW + _bloomX;
                        int wrow = j * _bloomW;
                        for (int i = 0; i < _bloomW; i++)
                        {
                            int w = _bloomWeights[wrow + i];
                            if (w == 0) continue;
                            int p = px[row + i];
                            int r = (p >> 16) + (ar * w >> 8); if (r > 255) r = 255;
                            int gg = ((p >> 8) & 255) + (ag * w >> 8); if (gg > 255) gg = 255;
                            int b = (p & 255) + (ab * w >> 8); if (b > 255) b = 255;
                            px[row + i] = (r << 16) | (gg << 8) | b;
                        }
                    }
                }
            }
            // the scene's pixels go to its bitmap only when they changed (ComputeLayout resets the color, so a
            // new scene is always sent once); a repaint of the same color only copies it to the screen
            if (changed) _scene.Changed();
            g.DrawImage(_scene, _sceneDest);
        }

        void SetMaskTint(int r, int g, int b)
        {
            if (r == _maskR && g == _maskG && b == _maskB) return;
            _maskR = r; _maskG = g; _maskB = b;
            _maskTint = new Tint(r / 255f, g / 255f, b / 255f, 1f);
        }

        void SetGlowTint(int r, int g, int b, int alpha)
        {
            if (r == _glowR && g == _glowG && b == _glowB && alpha == _glowA) return;
            _glowR = r; _glowG = g; _glowB = b; _glowA = alpha;
            _glowTint = new Tint(r / 255f, g / 255f, b / 255f, alpha / 255f);
        }

        protected override IEnumerable<KeyValuePair<int, GraphicsPath>> Outlines() { if (_outline != null && LedCount > 0) yield return new KeyValuePair<int, GraphicsPath>(0, _outline); }

        protected override void PaintLeds(Graphics g)
        {
            if (_lamp) { PaintLamp(g); return; }
            if (_lidPath == null) return;
            bool has = LedCount > 0;
            int cr = has ? LedChannel(0, 0) : 0, cg = has ? LedChannel(0, 1) : 0, cb = has ? LedChannel(0, 2) : 0;
            int level = cr > cg ? cr : cg; if (cb > level) level = cb;
            bool lit = level > 0;
            double glow = GlowStrength;

            // ---- lid + bloom (low-res scene) ----
            if (_scene != null) PaintScene(g, cr, cg, cb, glow);
            else { FillBrush.Color = Theme.Panel2; g.FillPath(FillBrush, _lidPath); }
            LinePen.Color = Theme.Border; LinePen.Width = 1f;
            g.DrawPath(LinePen, _lidPath);
            LinePen.Color = Color.FromArgb(70, Theme.BorderLight);
            g.DrawPath(LinePen, _lidInnerPath);

            // ---- emblem: glow spill, unlit base, tinted emblem (three 1:1 blits of the cached bitmaps) ----
            if (_base != null)
            {
                int ga = lit ? (int)Math.Round(GlowMax * glow * level) : 0;
                if (ga > 0 && _glow != null)
                {
                    SetGlowTint(cr, cg, cb, ga);
                    g.DrawImage(_glow, _glowRect, new RectangleF(0, 0, _glow.Width, _glow.Height), _glowTint, 1f);
                }
                g.DrawImage(_base, _emblem);
                Color tint = OverUnlit(UnlitEmblem, cr, cg, cb, level, LitWhiteMix);
                SetMaskTint(tint.R, tint.G, tint.B);
                if (_mask != null) g.DrawImage(_mask, _emblem, new RectangleF(0, 0, _mask.Width, _mask.Height), _maskTint, 1f);
            }

            // ---- hover / selection / the keyboard's cursor ----
            DrawOutlines(g, _emblem);
        }

        /// <summary>
        /// The light over its unlit surface: the color at its full strength (white mixed in by its share of the level), as
        /// opaque as the light is strong - a dim light was drawn darker than none at all.
        /// </summary>
        static Color OverUnlit(Color unlit, int r, int g, int b, int level, double white)
        {
            if (level == 0) return unlit;
            double l = level / 255.0, w = white * l;
            Func<int, int, int> mix = (dark, c) => { double full = c / l; return (int)Math.Round(dark + (full + (255 - full) * w - dark) * l); };
            return Color.FromArgb(mix(unlit.R, r), mix(unlit.G, g), mix(unlit.B, b));
        }

        /// <summary>
        /// The lamp: the background with the glow (the scene), the bezel in the strip's housing colors, the
        /// lens filled with the LED color like the strip's squares - their frosted highlight on top while it is lit, their
        /// unlit color while it is dark.
        /// </summary>
        void PaintLamp(Graphics g)
        {
            bool has = LedCount > 0;
            int cr = has ? LedChannel(0, 0) : 0, cg = has ? LedChannel(0, 1) : 0, cb = has ? LedChannel(0, 2) : 0;
            int level = cr > cg ? cr : cg; if (cb > level) level = cb;
            bool lit = level > 0;
            if (_scene != null) PaintScene(g, cr, cg, cb, GlowStrength);
            else { FillBrush.Color = BackColor; g.FillRectangle(FillBrush, ClientRectangle); }
            if (_bezelPath == null) return;
            FillBrush.Color = CellCanvas.HousingColor;
            g.FillPath(FillBrush, _bezelPath);
            LinePen.Color = CellCanvas.HousingEdge; LinePen.Width = 1f;
            g.DrawPath(LinePen, _bezelPath);
            FillBrush.Color = OverUnlit(CellCanvas.UnlitSquare, cr, cg, cb, level, 0);
            g.FillPath(FillBrush, _lensPath);
            if (lit)
            {
                FillBrush.Color = Color.FromArgb(CellCanvas.HighlightAlpha(level), 255, 255, 255);   // the squares' highlight
                g.FillPath(FillBrush, _highlightPath);
            }
            LinePen.Color = CellCanvas.HousingInnerLine;   // the inner line of the strip's housing
            g.DrawPath(LinePen, _lensPath);

            // ---- hover / selection / the keyboard's cursor ----
            DrawOutlines(g, _emblem);
        }

        protected override void OnRest() { base.OnRest(); if (_scene != null) _scene.Rest(); }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                DisposeGeometry();
            }
            base.Dispose(disposing);
        }

        // ================================================================================================
        // Artwork loading / analysis (once per process)
        // ================================================================================================

        /// <summary>
        /// The zone's analysed picture (loaded the first time a view of the zone asks); null when it has none that could
        /// be read, or one its rule leaves nothing of (the view is a lamp), or before the view has its zone.
        /// </summary>
        static Artwork GetArtwork(ZoneInfo zone)
        {
            if (zone == null) return null;   // the base class lays the view out once before the constructor has run
            string key = (zone.Package != null ? zone.Package.Id : "") + "\n" + zone.Id;
            lock (ArtLock)
            {
                KeyValuePair<Package, Artwork> had;
                if (_arts.TryGetValue(key, out had) && ReferenceEquals(had.Key, zone.Package)) return had.Value;
                // a package read again: its old artwork goes (the views keep scaled copies of their own, made in
                // ComputeLayout on the UI thread, which is the only thread that asks)
                if (had.Value != null) DisposeArtwork(had.Value);
                Artwork art = LoadArtwork(zone);   // (it catches what reading the picture throws)
                // no picture: no artwork (a lamp). Until then a plain shield was drawn here, the MSI emblem's outline.
                _arts[key] = new KeyValuePair<Package, Artwork>(zone.Package, art);
                return art;
            }
        }

        /// <summary>The zone's logo from its device package: its drawing (e.g. matrix-bar-logo-1st-version's: the MSI emblem), or its picture, analysed as its "lights" says; null = neither, one that cannot be read, or one its rule leaves nothing of (a lamp).</summary>
        static Artwork LoadArtwork(ZoneInfo zone)
        {
            try
            {
                // a drawing comes before a picture, as a keyboard's does
                byte[] json = DevicePackages.ReadDrawing(zone);
                if (json != null)
                {
                    string error;
                    LogoDrawingData d = LogoDrawingData.Parse(PackageJson.TextOf(json), out error);
                    if (d != null) return OfDrawing(d);
                    LogOnce("Logo view: the drawing of " + zone.Package.Id + " / " + zone.Id + " cannot be used - " + error);
                }
                byte[] png = DevicePackages.ReadImage(zone);
                if (png == null) return null;
                // with administrator rights, a picture of a package of the user's is decoded only
                // as a sound PNG file: a program of the user can write it, and the decoder runs in this process
                string refused = PngCheck.Refusal(zone.Package, png, Installer.IsElevated);
                if (refused != null)
                {
                    LogOnce("Logo view: the picture of " + (zone.Package != null ? zone.Package.Id : "?") + " / " + zone.Id + " is not decoded - " + refused + "; a lamp is shown");
                    return null;
                }
                bool light = DevicePackages.PictureLights(zone) == DevicePackages.LightsLight;
                using (var s = new MemoryStream(png))
                using (var bmp = new Bitmap(s)) return light ? AnalyseLight(bmp) : Analyse(bmp);
            }
            catch (Exception ex)
            {
                // the view is a lamp then; the log says why, once - the package checker reads only
                // the picture's header and size, and a picture whose body cannot be read made a lamp without a word
                LogOnce("Logo view: the picture of " + (zone.Package != null ? zone.Package.Id : "?") + " / " + zone.Id + " cannot be read - " + ex.GetType().Name + ": " + ex.Message + "; a lamp is shown");
                return null;
            }
        }

        /// <summary>The artwork of a drawing: its glow, made of the lit part GlowSource px large; the emblem itself is drawn at its size on the lid (LayoutLid).</summary>
        static Artwork OfDrawing(LogoDrawingData d)
        {
            double k = GlowSource / (double)Math.Max(d.Width, d.Height);
            int w = Math.Max(1, (int)Math.Round(d.Width * k)), h = Math.Max(1, (int)Math.Round(d.Height * k));
            using (Bitmap shapes = Draw(d, w, h, false)) using (Bitmap light = Draw(d, w, h, true))
            {
                Artwork art = Build(w, h, shapes.GetPixels(), light.GetPixels());
                art.Drawing = d;
                return art;
            }
        }

        /// <summary>
        /// "lights": "colorful" (the default; made on a picture of the reference machine's MSI emblem). Classifies the artwork
        /// pixels: outside (transparent or near-white), rim (neutral grey), interior (black) and emblem (saturated),
        /// floods the outside from the border so enclosed transparent seams count as interior, crops the picture to
        /// what is not outside and builds the three layers. Only the grey ring that touches the outside stays rim: grey
        /// pixels it encloses are the motif's highlights and light like the emblem. Null when nothing is left once the
        /// outside is taken away (a white logo on a transparent background: all of it is the outside) - the view is a
        /// lamp then.
        /// </summary>
        static Artwork Analyse(Bitmap src)
        {
            int w = src.Width, h = src.Height;
            if (w <= 8 || h <= 8) return null;   // Crop refuses what leaves 8 px or fewer either way: a picture this small can leave no more
            int[] px = src.GetPixels();
            const byte Outside = 0, Rim = 1, Interior = 2, Emblem = 3;
            byte[] cls = new byte[w * h];
            int[] levelHist = new int[256];
            int[] rimHist = new int[256];
            int emblemCount = 0;
            for (int i = 0; i < px.Length; i++)
            {
                int p = px[i];
                int a = (p >> 24) & 255, r = (p >> 16) & 255, gg = (p >> 8) & 255, b = p & 255;
                int mx = r > gg ? r : gg; if (b > mx) mx = b;
                int mn = r < gg ? r : gg; if (b < mn) mn = b;
                byte c;
                if (a < 8) c = Outside;
                else if (mx - mn >= 40) { c = Emblem; levelHist[mx]++; emblemCount++; }
                else if (mx >= 225) c = Outside;
                else if (mx < 70) c = Interior;
                else { c = Rim; if (a == 255) rimHist[mx]++; }
                cls[i] = c;
            }

            // outside = transparent / white pixels reachable from the bitmap border
            bool[] outside = new bool[w * h];
            int[] stack = new int[w * h];
            int sp = 0;
            for (int x = 0; x < w; x++) { PushClass(x, cls, Outside, outside, stack, ref sp); PushClass((h - 1) * w + x, cls, Outside, outside, stack, ref sp); }
            for (int y = 0; y < h; y++) { PushClass(y * w, cls, Outside, outside, stack, ref sp); PushClass(y * w + w - 1, cls, Outside, outside, stack, ref sp); }
            Flood(cls, Outside, outside, stack, ref sp, w, h);
            int rimGrey = 140, best = 0;
            for (int v = 0; v < 256; v++) if (rimHist[v] > best) { best = rimHist[v]; rimGrey = v; }
            // saturated fringe pixels on the motif's outer edge (the reference emblem's shield: chromatic anti-aliasing
            // where the rim touches the bitmap border) are rim, not emblem — tested against the immutable outside map,
            // so no cascade
            for (int i = 0; i < px.Length; i++)
            {
                if (cls[i] != Emblem) continue;
                int x = i % w, y = i / w;
                bool border = x <= 1 || y <= 1 || x >= w - 2 || y >= h - 2;
                if (!border && !NearOutside(i, w, h, outside, 2)) continue;
                int p = px[i];
                int r = (p >> 16) & 255, gg = (p >> 8) & 255, b = p & 255;
                int mx = r > gg ? r : gg; if (b > mx) mx = b;
                levelHist[mx]--; emblemCount--;
                cls[i] = Rim;
                px[i] = (p & unchecked((int)0xFF000000)) | (rimGrey << 16) | (rimGrey << 8) | rimGrey;
            }
            // the rim is the grey ring touching the outside; grey pixels enclosed by it are highlights of the motif
            // (lit on the reference machine's real lid), not rim
            bool[] ring = new bool[w * h];
            sp = 0;
            for (int i = 0; i < px.Length; i++)
                if (cls[i] == Rim && NearOutside(i, w, h, outside, 1)) PushClass(i, cls, Rim, ring, stack, ref sp);
            Flood(cls, Rim, ring, stack, ref sp, w, h);
            for (int i = 0; i < px.Length; i++)
            {
                if (cls[i] != Rim || ring[i]) continue;
                int p = px[i];
                int r = (p >> 16) & 255, gg = (p >> 8) & 255, b = p & 255;
                int mx = r > gg ? r : gg; if (b > mx) mx = b;
                cls[i] = Emblem;
                levelHist[mx]++; emblemCount++;
            }

            // the picture's crop without its outside (2 % margin); nothing left: no artwork (the view is a lamp)
            int x0, y0, cw, ch;
            if (!Crop(outside, w, h, out x0, out y0, out cw, out ch)) return null;

            // emblem coverage: full at the 10th percentile of the max channel (the reference emblem's rainbow gradient
            // is not uniformly bright, the lit plastic is), edge anti-aliasing ramps below it
            int full = 125;
            if (emblemCount > 0)
            {
                int acc = 0;
                for (int v = 0; v < 256; v++) { acc += levelHist[v]; if (acc * 10 >= emblemCount) { full = v; break; } }
            }
            if (full < 100) full = 100; if (full > 170) full = 170;
            const int zero = 28;

            int[] basePx = new int[cw * ch], maskPx = new int[cw * ch];
            int transparentBase = (rimGrey << 16) | (rimGrey << 8) | rimGrey;   // alpha 0, rim colored (clean resampling)
            int black = unchecked((int)0xFF000000);
            for (int y = 0; y < ch; y++)
            {
                for (int x = 0; x < cw; x++)
                {
                    int i = (y0 + y) * w + x0 + x, o = y * cw + x;
                    int p = px[i];
                    maskPx[o] = 0x00FFFFFF;
                    if (outside[i]) { basePx[o] = transparentBase; continue; }
                    byte c = cls[i];
                    if (c == Emblem)
                    {
                        int r = (p >> 16) & 255, gg = (p >> 8) & 255, b = p & 255;
                        int mx = r > gg ? r : gg; if (b > mx) mx = b;
                        int al = (mx - zero) * 255 / (full - zero);
                        if (al < 0) al = 0; if (al > 255) al = 255;
                        maskPx[o] = (al << 24) | 0x00FFFFFF;
                        basePx[o] = black;
                    }
                    else if (c == Rim)
                    {
                        int a = (p >> 24) & 255;
                        if (a < 255 && !NearOutside(i, w, h, outside, 1)) a = 255;   // only the outer edge keeps its anti-aliasing
                        basePx[o] = (a << 24) | (p & 0x00FFFFFF);
                    }
                    else basePx[o] = black;   // interior, enclosed seams
                }
            }
            return Build(cw, ch, basePx, maskPx);
        }

        /// <summary>
        /// "lights": "light" - a white or light logo, which the colorful rule never lit (near-white is its
        /// outside, grey its rim). Transparent pixels are outside - the lid shows through them, also inside a letter's
        /// hole -; every other pixel is the logo's: from LightFrom on it lights, fully from LightFull on (the
        /// anti-aliased edge ramps between), darker ones are the unlit interior (black). The picture's own transparency
        /// carries over, so a logo drawn on a transparent background keeps its soft edge.
        /// </summary>
        static Artwork AnalyseLight(Bitmap src)
        {
            int w = src.Width, h = src.Height;
            if (w <= 8 || h <= 8) return null;   // as in Analyse
            int[] px = src.GetPixels();
            bool[] outside = new bool[w * h];
            for (int i = 0; i < px.Length; i++) outside[i] = ((px[i] >> 24) & 255) < 8;
            int x0, y0, cw, ch;
            if (!Crop(outside, w, h, out x0, out y0, out cw, out ch)) return null;
            int[] basePx = new int[cw * ch], maskPx = new int[cw * ch];
            for (int y = 0; y < ch; y++)
            {
                for (int x = 0; x < cw; x++)
                {
                    int i = (y0 + y) * w + x0 + x, o = y * cw + x;
                    int p = px[i];
                    maskPx[o] = 0x00FFFFFF;
                    if (outside[i]) { basePx[o] = 0; continue; }
                    int a = (p >> 24) & 255, r = (p >> 16) & 255, gg = (p >> 8) & 255, b = p & 255;
                    int mx = r > gg ? r : gg; if (b > mx) mx = b;
                    int al = (mx - LightFrom) * 255 / (LightFull - LightFrom);
                    if (al < 0) al = 0; if (al > 255) al = 255;
                    maskPx[o] = ((al * a / 255) << 24) | 0x00FFFFFF;
                    basePx[o] = a << 24;   // black: the unlit logo and its inside
                }
            }
            return Build(cw, ch, basePx, maskPx);
        }

        /// <summary>The picture's box without the outside, with a 2 % margin; false when too little of it is left (8 pixels or fewer either way).</summary>
        static bool Crop(bool[] outside, int w, int h, out int x0, out int y0, out int cw, out int ch)
        {
            x0 = y0 = cw = ch = 0;
            int minx = w, maxx = -1, miny = h, maxy = -1;
            for (int i = 0; i < outside.Length; i++)
            {
                if (outside[i]) continue;
                int x = i % w, y = i / w;
                if (x < minx) minx = x; if (x > maxx) maxx = x; if (y < miny) miny = y; if (y > maxy) maxy = y;
            }
            if (maxx < 0 || maxx - minx < 8 || maxy - miny < 8) return false;
            int margin = Math.Max(2, (int)Math.Round((maxy - miny + 1) * 0.02));
            x0 = Math.Max(0, minx - margin); y0 = Math.Max(0, miny - margin);
            int x1 = Math.Min(w - 1, maxx + margin), y1 = Math.Min(h - 1, maxy + margin);
            cw = x1 - x0 + 1; ch = y1 - y0 + 1;
            return true;
        }

        /// <summary>Marks pixel i and queues it when it has class c and is not marked yet.</summary>
        static void PushClass(int i, byte[] cls, byte c, bool[] mark, int[] stack, ref int sp)
        {
            if (cls[i] != c || mark[i]) return;
            mark[i] = true;
            stack[sp++] = i;
        }

        /// <summary>4-connected flood fill through pixels of class c from the queued seeds.</summary>
        static void Flood(byte[] cls, byte c, bool[] mark, int[] stack, ref int sp, int w, int h)
        {
            int n = w * h;
            while (sp > 0)
            {
                int i = stack[--sp];
                int x = i % w;
                if (x > 0) PushClass(i - 1, cls, c, mark, stack, ref sp);
                if (x < w - 1) PushClass(i + 1, cls, c, mark, stack, ref sp);
                if (i >= w) PushClass(i - w, cls, c, mark, stack, ref sp);
                if (i + w < n) PushClass(i + w, cls, c, mark, stack, ref sp);
            }
        }

        /// <summary>true when an outside pixel lies within radius (Chebyshev) of pixel i.</summary>
        static bool NearOutside(int i, int w, int h, bool[] outside, int radius)
        {
            int x = i % w, y = i / w;
            int xa = Math.Max(0, x - radius), xb = Math.Min(w - 1, x + radius);
            int ya = Math.Max(0, y - radius), yb = Math.Min(h - 1, y + radius);
            for (int yy = ya; yy <= yb; yy++)
            {
                int row = yy * w;
                for (int xx = xa; xx <= xb; xx++) if (outside[row + xx]) return true;
            }
            return false;
        }

        /// <summary>Creates the Base / Mask bitmaps and the blurred low-res Glow from the layer pixels.</summary>
        static Artwork Build(int cw, int ch, int[] basePx, int[] maskPx)
        {
            var art = new Artwork();
            art.Width = cw; art.Height = ch;
            art.Base = Bitmap.FromPixels(basePx, cw, ch);
            art.Mask = Bitmap.FromPixels(maskPx, cw, ch);

            int down = Math.Max(2, (int)Math.Round(ch / 100.0));
            int pad = (int)Math.Round(ch * GlowPadFrac);
            int gw = (cw + 2 * pad + down - 1) / down, gh = (ch + 2 * pad + down - 1) / down;
            float[] acc = new float[gw * gh];
            float inv = 1f / (255f * down * down);
            for (int y = 0; y < ch; y++)
            {
                int gy = (y + pad) / down;
                for (int x = 0; x < cw; x++)
                {
                    int al = (maskPx[y * cw + x] >> 24) & 255;
                    if (al == 0) continue;
                    acc[gy * gw + (x + pad) / down] += al * inv;
                }
            }
            GaussianBlur(acc, gw, gh, (float)(gh * GlowSigmaFrac));
            int[] glowPx = new int[gw * gh];
            for (int i = 0; i < glowPx.Length; i++)
            {
                float v = acc[i] * GlowGain;
                if (v > 1f) v = 1f;
                glowPx[i] = ((int)Math.Round(v * 255f) << 24) | 0x00FFFFFF;
            }
            art.Glow = Bitmap.FromPixels(glowPx, gw, gh);
            art.GlowPad = pad; art.GlowDown = down;
            return art;
        }

        static void GaussianBlur(float[] a, int w, int h, float sigma)
        {
            if (sigma < 0.5f) return;
            int r = (int)Math.Ceiling(sigma * 3);
            float[] k = new float[2 * r + 1];
            float sum = 0;
            for (int i = -r; i <= r; i++) { k[i + r] = (float)Math.Exp(-(i * i) / (2.0 * sigma * sigma)); sum += k[i + r]; }
            for (int i = 0; i < k.Length; i++) k[i] /= sum;
            float[] tmp = new float[a.Length];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float s = 0;
                    for (int i = -r; i <= r; i++)
                    {
                        int xx = x + i;
                        if (xx < 0 || xx >= w) continue;
                        s += a[y * w + xx] * k[i + r];
                    }
                    tmp[y * w + x] = s;
                }
            }
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float s = 0;
                    for (int i = -r; i <= r; i++)
                    {
                        int yy = y + i;
                        if (yy < 0 || yy >= h) continue;
                        s += tmp[yy * w + x] * k[i + r];
                    }
                    a[y * w + x] = s;
                }
            }
        }

        /// <summary>Frees an artwork's three bitmaps (a package read again replaces it).</summary>
        static void DisposeArtwork(Artwork a)
        {
            foreach (Bitmap b in new[] { a.Base, a.Mask, a.Glow }) if (b != null) { try { b.Dispose(); } catch { } }
            a.Base = a.Mask = a.Glow = null;
        }

    }
}
