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
using RgbManagerForMsiLaptops.Core;
using RgbManagerForMsiLaptops.Engine;
using RgbManagerForMsiLaptops.Ui;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// Lights
    /// behind one frosted surface, where nobody sees a single LED: their colors run into each other. Two shapes, by the zone's "look":
    ///
    /// "smooth" - a light bar that shines as one unbroken strip. With "slats", the thin lit lines of
    /// different heights that stand on the deck above the strip.
    /// "touchPad" - a lit touch pad, its lights one below the other or side by side as the zone is shaped.
    ///
    /// A picture of the surface is kept - how much of each pixel is lit, and how white its middle shines - and filled with the colors at
    /// each place along it when they change. Clicking a place selects the LED that shines there. UI thread only.
    /// </summary>
    public class SmoothView : LedViewBase
    {
        const float Pad = 0.45f, SlatRoom = 0.5f, SlatGap = 0.15f;    // a bar's housing, in heights of its strip: around it, the tallest line, the gap under the lines
        // A bar is drawn as it is seen from the seat, a keyboard from above. The strip faces who sits there; the lines lie on the deck,
        // which is seen flat from there: half as high as they are long toward the back. They lean to the left, about 45 degrees on the deck
        const float SlatLean = 0.82f;                                 // how far to the left a line's top stands, in its height here
        const float Reflection = 1.3f;                                // ...and what the reflection below takes
        const float SlatShare = 0.58f;                                // a line's width, of the step from one to the next
        const float PadAspect = 1.585f;                               // a touch pad's width / height
        static readonly Color UnlitSlat = Color.FromArgb(25, 27, 32);

        readonly ZoneInfo _zone;
        readonly bool _pad;
        readonly float[] _slats;
        bool _down;                          // the lights stand one below the other
        int[] _order = new int[0];           // the LEDs along the surface, from the left or from above
        RectangleF _box, _lit;               // what stands in the view (a bar's housing, the pad), and the surface the LEDs share
        Bitmap _housing;
        LivePixels _scene, _reflection;
        Rectangle _sceneAt, _reflectionAt;
        int _grid = 1;                       // view pixels per pixel of the scene
        byte[] _cover = new byte[0], _core = new byte[0];   // per scene pixel: how much of it is lit, and how white it shines
        int[] _dark = new int[0];            // ...and its color without light
        int[] _from = new int[0], _to = new int[0], _mix = new int[0];   // per place along the scene: the two LEDs there and their mixture, of 256
        int[] _r = new int[0], _g = new int[0], _b = new int[0];
        readonly List<KeyValuePair<int, GraphicsPath>> _outlines = new List<KeyValuePair<int, GraphicsPath>>();

        public SmoothView(ZoneInfo zone)
        {
            _zone = zone;
            _pad = DevicePackages.Look(zone) == PackageValidator.LookTouchPad;
            _slats = DevicePackages.Slats(zone);
            Leds = zone.CopyLeds();
        }

        protected override bool OwnsBackground { get { return true; } }
        public override Rectangle HeroRect { get { return _box.Width > 0 ? Rectangle.Round(_box) : ClientRectangle; } }

        protected override void ComputeLayout(Rectangle content)
        {
            DisposeGeometry();
            int n = LedCount;
            _order = new int[n];
            for (int i = 0; i < n; i++) _order[i] = i;
            _down = _pad && _zone.Height > _zone.Width;
            if (_pad) LayoutPad(content); else LayoutBar(content);
            for (int i = 0; i < n; i++) _outlines.Add(new KeyValuePair<int, GraphicsPath>(_order[i], Theme.RoundRect(Part(i), Math.Min(Part(i).Width, Part(i).Height) * 0.12f)));
        }

        /// <summary>The share of the surface the i-th LED along it shines through.</summary>
        RectangleF Part(int i)
        {
            float n = Math.Max(1, LedCount);
            return _down ? new RectangleF(_lit.X, _lit.Y + _lit.Height * i / n, _lit.Width, _lit.Height / n) : new RectangleF(_lit.X + _lit.Width * i / n, _lit.Y, _lit.Width / n, _lit.Height);
        }

        void LayoutBar(Rectangle content)
        {
            // the LEDs as the effects run along the strip (BarView)
            LedPoint[] along = SceneKit.SceneLeds(_zone, Leds);
            Unrolled = !ReferenceEquals(along, Leds);
            Array.Sort(_order, (a, b) => along[a].X != along[b].X ? along[a].X.CompareTo(along[b].X) : a.CompareTo(b));
            float lines = _slats.Length > 0 ? SlatRoom + SlatGap : 0, tall = 1 + 2 * Pad + lines, want = content.Width / 38f;
            bool reflects = content.Height >= want * (tall + Reflection) * 0.8f;
            float s = Math.Max(3f, Math.Min(want, content.Height / (tall + (reflects ? Reflection : 0.1f))));   // the strip's height
            float w = Math.Max(8, content.Width), top = (float)Math.Floor(content.Y + (content.Height - s * (tall + (reflects ? Reflection : 0))) / 2);
            _box = new RectangleF(content.X, top, w, s * tall);
            var strip = new RectangleF(_box.X + s * Pad, _box.Bottom - s * (1 + Pad), w - 2 * s * Pad, s);
            _lit = RectangleF.FromLTRB(strip.X, strip.Y - s * lines, strip.Right, strip.Bottom);
            _housing = new Bitmap(Math.Max(1, (int)Math.Ceiling(w)), Math.Max(1, (int)Math.Ceiling(_box.Height)));
            using (Graphics g = Graphics.FromImage(_housing)) CellCanvas.DrawHousing(g, w, _box.Height, s * 0.5f);

            Scene(Rectangle.FromLTRB((int)Math.Floor(Math.Max(_box.X + 3, _lit.Left - (_slats.Length > 0 ? s * SlatRoom * SlatLean : 0))), (int)Math.Floor(_lit.Top), (int)Math.Ceiling(_lit.Right), (int)Math.Ceiling(_lit.Bottom)), 1);
            int housing = Pack(CellCanvas.HousingColor), unlit = Pack(CellCanvas.UnlitSquare), slat = Pack(UnlitSlat);
            float step = _slats.Length > 0 ? strip.Width / _slats.Length : 1, foot = strip.Y - s * SlatGap;
            for (int y = 0; y < _scene.Height; y++)
            {
                float py = _sceneAt.Y + y + 0.5f, v = (py - strip.Y) / s;
                for (int x = 0; x < _scene.Width; x++)
                {
                    int i = y * _scene.Width + x;
                    float px = _sceneAt.X + x + 0.5f;
                    _dark[i] = housing;
                    int c = RoundRectCoverage(strip, s * 0.3f, px, py, 1) * 255 / 4;
                    if (c > 0) { _dark[i] = unlit; _cover[i] = (byte)c; _core[i] = (byte)(150 * Math.Exp(-(v - 0.42) * (v - 0.42) / 0.1)); continue; }
                    if (_slats.Length == 0 || py > foot + 1) continue;
                    float at = px + (foot - py) * SlatLean - strip.X;   // where the line through this place stands on the strip
                    int k = Math.Max(0, Math.Min(_slats.Length - 1, (int)(at / step)));
                    // a line whose top would stand beyond the strip's end is left out
                    if ((k + 0.5f) * step - _slats[k] * s * SlatRoom * SlatLean < -step * 0.3f) continue;
                    float side = step * SlatShare / 2 - Math.Abs(at - (k + 0.5f) * step) + 0.5f, end = Math.Min(py - (foot - _slats[k] * s * SlatRoom), foot - py) + 0.5f;
                    float cover = Math.Max(0, Math.Min(1, side)) * Math.Max(0, Math.Min(1, end));
                    if (cover > 0) { _dark[i] = slat; _cover[i] = (byte)(cover * 225); }
                }
            }
            Along(_scene.Width, x => (_sceneAt.X + x + 0.5f - strip.X) / strip.Width);
            if (!reflects) return;
            _reflectionAt = new Rectangle((int)strip.X, (int)(_box.Bottom + s * 0.1f), Math.Max(1, (int)strip.Width), Math.Max(1, (int)(s * 1.0f)));
            _reflection = new LivePixels(Math.Max(1, _reflectionAt.Width / 4), Math.Max(1, _reflectionAt.Height / 3));
        }

        void LayoutPad(Rectangle content)
        {
            Array.Sort(_order, (a, b) => { float p = _down ? Leds[a].PY : Leds[a].X, q = _down ? Leds[b].PY : Leds[b].X; return p != q ? p.CompareTo(q) : a.CompareTo(b); });
            float h = Math.Max(6f, Math.Min(content.Height * 0.8f, content.Width * 0.8f / PadAspect)), w = h * PadAspect, glow = h * 0.12f;
            _lit = _box = new RectangleF((float)Math.Round(content.X + (content.Width - w) / 2), (float)Math.Round(content.Y + (content.Height - h) / 2), w, h);
            var around = Rectangle.Round(_box); around.Inflate((int)glow, (int)glow);
            Scene(around, h >= 300 ? 3 : h >= 120 ? 2 : 1);
            int back = Pack(BackColor), unlit = Pack(UnlitSlat);
            float r = h * 0.035f;
            for (int y = 0; y < _scene.Height; y++)
                for (int x = 0; x < _scene.Width; x++)
                {
                    int i = y * _scene.Width + x;
                    float px = _sceneAt.X + (x + 0.5f) * _grid, py = _sceneAt.Y + (y + 0.5f) * _grid;
                    // the distance from the pad's edge, below 0 inside it
                    float dx = Math.Abs(px - _box.X - w / 2) - w / 2 + r, dy = Math.Abs(py - _box.Y - h / 2) - h / 2 + r;
                    float d = (float)Math.Sqrt(Math.Max(dx, 0) * Math.Max(dx, 0) + Math.Max(dy, 0) * Math.Max(dy, 0)) + Math.Min(Math.Max(dx, dy), 0) - r;
                    _dark[i] = d < 0 ? unlit : back;
                    float q = d / (glow * 0.6f);
                    _cover[i] = (byte)(d < 0 ? 235 : 110 * Math.Exp(-q * q));
                }
            Along(_down ? _scene.Height : _scene.Width, p => _down ? (_sceneAt.Y + (p + 0.5f) * _grid - _box.Y) / h : (_sceneAt.X + (p + 0.5f) * _grid - _box.X) / w);
        }

        void Scene(Rectangle at, int grid)
        {
            _grid = grid;
            int w = Math.Max(1, (at.Width + grid - 1) / grid), h = Math.Max(1, (at.Height + grid - 1) / grid);
            _sceneAt = new Rectangle(at.X, at.Y, w * grid, h * grid);
            _scene = new LivePixels(w, h);
            _cover = new byte[w * h]; _core = new byte[w * h]; _dark = new int[w * h];
        }

        /// <summary>Which LEDs shine at each place along the surface (at: 0 its beginning, 1 its end): one alone in the middle of its part, two where the parts meet.</summary>
        void Along(int count, Func<int, float> at)
        {
            _from = new int[count]; _to = new int[count]; _mix = new int[count]; _r = new int[count]; _g = new int[count]; _b = new int[count];
            int n = _order.Length;
            for (int p = 0; p < count && n > 0; p++)
            {
                float place = at(p) * n - 0.5f; int i = (int)Math.Floor(place);
                float t = Math.Max(0, Math.Min(1, (place - i - 0.5f) / (_pad ? 1f : 0.7f) + 0.5f));   // (a pad's colors flow into each other all the way)
                _from[p] = _order[Math.Max(0, Math.Min(n - 1, i))]; _to[p] = _order[Math.Max(0, Math.Min(n - 1, i + 1))];
                _mix[p] = (int)(256 * t * t * (3 - 2 * t));
            }
        }

        protected override int LedAt(Point p)
        {
            if (_order.Length == 0 || !_lit.Contains(p.X, p.Y)) return -1;
            float u = _down ? (p.Y - _lit.Y) / _lit.Height : (p.X - _lit.X) / _lit.Width;
            return _order[Math.Max(0, Math.Min(_order.Length - 1, (int)(u * _order.Length)))];
        }

        protected override RectangleF LedRect(int index) { int i = Array.IndexOf(_order, index); return i < 0 ? RectangleF.Empty : Part(i); }
        protected override IEnumerable<KeyValuePair<int, GraphicsPath>> Outlines() { return _outlines; }

        protected override void PaintLeds(Graphics g)
        {
            FillBrush.Color = BackColor;
            g.FillRectangle(FillBrush, ClientRectangle);
            if (_scene == null) return;
            if (_housing != null) g.DrawImage(_housing, new Rectangle((int)_box.X, (int)_box.Y, _housing.Width, _housing.Height));
            bool changed = false;
            for (int p = 0; p < _mix.Length && LedCount > 0; p++)
            {
                int a = _from[p], b = _to[p], m = _mix[p];
                int r = (LedChannel(a, 0) * (256 - m) + LedChannel(b, 0) * m) >> 8, gg = (LedChannel(a, 1) * (256 - m) + LedChannel(b, 1) * m) >> 8, bb = (LedChannel(a, 2) * (256 - m) + LedChannel(b, 2) * m) >> 8;
                if (r == _r[p] && gg == _g[p] && bb == _b[p]) continue;
                _r[p] = r; _g[p] = gg; _b[p] = bb; changed = true;
            }
            if (changed || _fresh) { _fresh = false; Compose(); }
            g.DrawImage(_scene, _sceneAt);
            if (_reflection != null) g.DrawImage(_reflection, _reflectionAt);
            if (_pad)
            {
                LinePen.Color = CellCanvas.HousingEdge; LinePen.Width = Math.Max(1f, Theme.SF(1));
                using (GraphicsPath edge = Theme.RoundRect(_box, _box.Height * 0.035f)) g.DrawPath(LinePen, edge);
            }
            DrawOutlines(g, Rectangle.Round(_lit));
        }
        bool _fresh = true;   // the scene was laid out anew and holds no picture yet

        void Compose()
        {
            int w = _scene.Width, h = _scene.Height; int[] px = _scene.Pixels;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x, c = _cover[i], dark = _dark[i];
                    if (c == 0) { px[i] = dark; continue; }
                    int p = _down ? y : x, r = _r[p], g = _g[p], b = _b[p];
                    int white = _core[i] * Math.Max(r, Math.Max(g, b)) / 255;
                    r += (255 - r) * white / 400; g += (255 - g) * white / 400; b += (255 - b) * white / 400;
                    // the unlit surface is there under the light; a pixel at the edge is the housing's in part
                    int back = _pad ? dark : Pack(CellCanvas.HousingColor), dr = dark >> 16 & 255, dg = dark >> 8 & 255, db = dark & 255;
                    px[i] = LivePixels.Blend(back, dr + r * (255 - dr) / 255, dg + g * (255 - dg) / 255, db + b * (255 - db) / 255, c);
                }
            _scene.Changed();
            if (_reflection == null) return;
            int under = Pack(BackColor);
            for (int y = 0; y < _reflection.Height; y++)
            {
                double t = (y + 0.5) / _reflection.Height; int fade = (int)(140 * (1 - t) * (1 - t));
                for (int x = 0; x < _reflection.Width; x++)
                {
                    int p = Math.Min(_r.Length - 1, (int)((x + 0.5) / _reflection.Width * _r.Length)), level = Math.Max(_r[p], Math.Max(_g[p], _b[p]));
                    _reflection.Pixels[y * _reflection.Width + x] = LivePixels.Blend(under, _r[p], _g[p], _b[p], fade * level / 255);
                }
            }
            _reflection.Changed();
        }

        void DisposeGeometry()
        {
            if (_housing != null) { _housing.Dispose(); _housing = null; }
            if (_scene != null) { _scene.Dispose(); _scene = null; }
            if (_reflection != null) { _reflection.Dispose(); _reflection = null; }
            foreach (KeyValuePair<int, GraphicsPath> o in _outlines) o.Value.Dispose();
            _outlines.Clear();
            _fresh = true; _mix = new int[0]; _box = _lit = RectangleF.Empty;
        }

        protected override void OnRest() { base.OnRest(); if (_scene != null) _scene.Rest(); if (_reflection != null) _reflection.Rest(); }

        protected override void Dispose(bool disposing)
        {
            if (disposing) DisposeGeometry();
            base.Dispose(disposing);
        }
    }
}
