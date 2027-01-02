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
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using RgbManagerForMsiLaptops.Ui;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>How the new content takes the place of the old one.</summary>
    public enum PageMove
    {
        /// <summary>The new page slides in from that side over the old one, which gives way a quarter of the distance.</summary>
        FromRight, FromBottom, FromTop,
        /// <summary>The same movement backwards: the old page slides away to that side and uncovers the new one, which comes back the quarter it had given way.</summary>
        ToRight, ToBottom,
        /// <summary>The old picture melts into the new one.</summary>
        Fade,
        /// <summary>...while the new one rises a little into its place (a dialog opens) / the old one sinks away (it closes).</summary>
        FadeRise, FadeSink,
        /// <summary>The live picture of a zone travels from its old place and size to its new ones; the old page fades away under it and the new one comes up as it lands.</summary>
        Hero
    }

    /// <summary>
    /// A transition between two states of an area of the window: two pages of the main window, a dialog page and the
    /// page under it, two pages of the settings. Begin() keeps what the area shows now and lays itself over the area; the caller
    /// then changes what is underneath, and Play() moves from the one to the other.
    /// What is kept is a Frame - what the controls drew, not its pixels -, and the new content is asked for its frame at
    /// every step: both play on while they move (the lights of a zone, a list being filled), and a step costs the graphics card
    /// a picture at another place. Until then both were bitmaps, with the live parts photographed again and again by the processor
    /// (1400 lines of them: GdiSurface, BandPool, LivePatch).
    /// </summary>
    sealed class PageTransition : Control
    {
        static readonly List<PageTransition> Running = new List<PageTransition>();

        readonly Control _host;
        readonly Stopwatch _prep = Stopwatch.StartNew();
        Frame _old;
        Control _area;
        Color _ground = Theme.Bg;          // what shows while neither page does
        PageMove _move;
        Tween _tween;
        Ui.Timer _guard;
        Action _finished;
        bool _playing, _done;
        double _p;                         // how far it is, 0 to 1
        LedViewBase _heroFromView, _heroToView;
        Rectangle _heroFrom, _heroTo, _heroFromPart, _heroToPart;   // where the picture starts and lands; where it is inside the two views
        Color _heroFill;
        int _steps; double _gapMax, _lastAt = -1, _prepMs;

        /// <summary>How the last one went, for the copied diagnostics, the log and the UI shots.</summary>
        public static string LastReport = "";
        public static bool IsRunning { get { return Running.Count > 0; } }
        /// <summary>It is over: nothing can be played with it any more.</summary>
        public bool Ended { get { return _done; } }
        public static PageTransition TestCurrent { get { return Running.Count > 0 ? Running[Running.Count - 1] : null; } }
        /// <summary>A shorter movement (a small area).</summary>
        public bool Quick;
        /// <summary>The zone's newest lights, straight from the render loop, for the two views of a travelling picture.</summary>
        public Func<byte[]> HeroLights;

        PageTransition(Control host) { _host = host; TabStop = false; }

        /// <summary>
        /// Covers `area` (a child of host, or host itself) with a picture of what it shows now. Returns null when no transition
        /// can or should be shown; the caller goes on as if there were none.
        /// </summary>
        public static PageTransition Begin(Control host, Control area)
        {
            if (!Motion.Enabled || host == null || area == null || host.IsDisposed || area.IsDisposed) { FinishAll(host); return null; }
            if (area == host && host.Parent != null) host = host.Parent;   // an area that is its own host: the cover becomes its sibling
            FinishAll(host);
            if (!host.IsHandleCreated || !host.Visible || !area.Visible) return null;
            Form f = host.FindForm();
            if (f == null || f.WindowState == FormWindowState.Minimized) return null;
            Rectangle r = area == host ? host.ClientRectangle : area.Bounds;
            if (r.Width < 8 || r.Height < 8) return null;
            var t = new PageTransition(host) { _old = Frame.Of(area), Bounds = r };
            t._ground = area.BackColor.A == 255 ? area.BackColor : Theme.Bg;
            host.Controls.Add(t);
            t.BringToFront();
            Running.Add(t);
            t.Arm(3000);   // Play() never came (the change underneath failed): the cover still comes off
            return t;
        }

        void Arm(int ms)
        {
            if (_guard == null) { _guard = new Ui.Timer(); _guard.Tick += delegate { Finish(); }; }
            _guard.Stop(); _guard.Interval = Math.Max(100, ms); _guard.Start();
        }

        /// <summary>In front of everything in the host again, after something was added to it or brought to the front.</summary>
        public void Cover() { if (!_done) BringToFront(); }

        /// <summary>Ends what runs in the host (null = everything): the new content simply shows.</summary>
        public static void FinishAll(Control host) { foreach (PageTransition t in Running.ToArray()) if (host == null || t._host == host) t.Finish(); }

        /// <summary>The place of a view's picture - the keyboard, the lid's emblem - in an area.</summary>
        public static Rectangle HeroRectIn(Control area, LedViewBase view)
        {
            if (area == null || view == null || view.IsDisposed || !view.IsHandleCreated) return Rectangle.Empty;
            return area.RectangleToClient(view.RectangleToScreen(view.HeroRect));
        }

        /// <summary>Moves from the kept picture to `area` as it is now. heroFrom, heroFromRect, heroTo: the zone's picture that travels (PageMove.Hero).</summary>
        public void Play(Control area, PageMove move, LedViewBase heroFrom, Rectangle heroFromRect, LedViewBase heroTo, Action finished)
        {
            if (_done) { if (finished != null) finished(); return; }
            _finished = finished; _area = area; _move = move;
            Rectangle r = area == _host ? _host.ClientRectangle : area.Bounds;
            if (r != Bounds) { Finish(); return; }
            Cover();
            if (move == PageMove.Hero && !PlanHero(heroFrom, heroFromRect, heroTo)) _move = PageMove.Fade;
            double seconds = (_move == PageMove.Hero ? Motion.Hero : IsSlide(_move) ? Motion.Page : Motion.Tab) * (Quick ? 0.65 : 1.0);
            _prepMs = _prep.Elapsed.TotalMilliseconds;
            _playing = true;
            Arm((int)(1000 * Motion.Seconds(seconds)) + 700);
            _tween = Tween.Run(_host, seconds, Step, Finish);
            if (_tween == null) { Finish(); return; }
            Step(0);
        }

        bool PlanHero(LedViewBase from, Rectangle fromRect, LedViewBase to)
        {
            if (to == null || fromRect.Width < 4 || fromRect.Height < 4) return false;
            var all = new Rectangle(Point.Empty, Size);
            _heroFrom = fromRect; _heroToPart = to.HeroRect;
            _heroTo = RectangleToClient(to.RectangleToScreen(_heroToPart));
            if (Rectangle.Intersect(_heroFrom, all) != _heroFrom || Rectangle.Intersect(_heroTo, all) != _heroTo || _heroTo.Width < 4 || _heroTo.Height < 4) return false;
            _heroToView = to;
            _heroFromView = from != null && !from.IsDisposed && from.HeroRect.Size == fromRect.Size ? from : null;
            if (_heroFromView != null) _heroFromPart = from.HeroRect;
            _heroFill = from != null ? from.BackColor : _ground;
            return true;
        }

        static bool IsSlide(PageMove m) { return m <= PageMove.ToBottom; }
        static bool AtRight(PageMove m) { return m == PageMove.FromRight || m == PageMove.ToRight; }
        static bool AtBottom(PageMove m) { return m == PageMove.FromBottom || m == PageMove.ToBottom; }
        static double Part(double p, double from, double to) { return Math.Max(0.0, Math.Min(1.0, (p - from) / (to - from))); }
        static Rectangle Lerp(Rectangle a, Rectangle b, double k)
        {
            return new Rectangle((int)Math.Round(a.X + (b.X - a.X) * k), (int)Math.Round(a.Y + (b.Y - a.Y) * k), (int)Math.Round(a.Width + (b.Width - a.Width) * k), (int)Math.Round(a.Height + (b.Height - a.Height) * k));
        }

        void Step(double p)
        {
            if (_done) return;
            _p = p; _steps++;
            double now = Motion.Now;
            if (_lastAt >= 0) _gapMax = Math.Max(_gapMax, (now - _lastAt) * 1000);
            _lastAt = now;
            if (_move == PageMove.Hero)
            {
                // both views play the zone's newest lights: the page under way gets none of its own
                byte[] lights = HeroLights != null ? HeroLights() : null;
                if (lights != null) _heroToView.SetFrame(lights);
                if (_heroFromView != null) { if (lights != null) _heroFromView.SetFrame(lights); else _heroFromView.CopyFrameFrom(_heroToView); }
            }
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            if (_area == null) { g.DrawFrame(_old, 0, 0, 1); return; }   // the change underneath is under way
            bool settled = Motion.Settled;
            Motion.Settled = true;   // the new page as it is going to be: no button of it half-way to its hover color
            Frame fresh;
            try { fresh = Frame.Of(_area); } finally { Motion.Settled = settled; }
            using (fresh) Draw(g, fresh);
        }

        void Draw(Graphics g, Frame fresh)
        {
            switch (_move)
            {
                case PageMove.FromRight: case PageMove.FromBottom: case PageMove.FromTop: Slide(g, _old, fresh, Motion.EaseOutStrong(_p)); break;
                case PageMove.ToRight: case PageMove.ToBottom: Slide(g, fresh, _old, 1 - Motion.EaseOutStrong(_p)); break;
                case PageMove.FadeRise: { double k = Motion.EaseOut(_p); g.DrawFrame(_old, 0, 0, 1); g.DrawFrame(fresh, 0, (float)(Theme.S(18) * (1 - k)), k); break; }
                case PageMove.FadeSink: { double k = Motion.EaseOut(_p); g.DrawFrame(fresh, 0, 0, 1); g.DrawFrame(_old, 0, (float)(Theme.S(18) * k), 1 - k); break; }
                case PageMove.Hero:
                    {
                        g.Clear(_ground);
                        // the pages without the picture that travels: its place in each is the view's own ground
                        Page(g, _old, _heroFrom, _heroFill, 1 - Motion.EaseInOut(Part(_p, 0, 0.38)));
                        Page(g, fresh, _heroTo, _heroToView.BackColor, Motion.EaseInOut(Part(_p, 0.42, 1.0)));
                        Rectangle at = Lerp(_heroFrom, _heroTo, Motion.EaseInOut(_p));
                        double mix = _heroFromView != null ? Motion.EaseInOut(Part(_p, 0.10, 0.90)) : Motion.EaseInOut(Part(_p, 0.0, 0.30));
                        if (mix < 0.998) { if (_heroFromView != null) View(g, _heroFromView, _heroFromPart, at, 1); else g.DrawFrame(_old, _heroFrom, at, 1); }
                        if (mix > 0.002) View(g, _heroToView, _heroToPart, at, mix);
                        break;
                    }
                default:
                    {
                        double k = Motion.EaseInOut(_p);
                        g.DrawFrame(_old, 0, 0, 1); g.DrawFrame(fresh, 0, 0, k);
                        break;
                    }
            }
        }

        static void View(Graphics g, LedViewBase v, Rectangle part, Rectangle at, double opacity) { using (Frame f = Frame.Of(v)) g.DrawFrame(f, v.AsDrawn(part), at, opacity); }

        static void Page(Graphics g, Frame page, Rectangle without, Color fill, double opacity)
        {
            if (opacity < 0.004) return;
            GraphicsState was = g.Save();
            g.SetClip(without, CombineMode.Exclude);
            g.DrawFrame(page, 0, 0, opacity);
            g.Restore(was);
            using (var b = new SolidBrush(Theme.WithAlpha(fill, (int)Math.Round(255 * opacity)))) g.FillRectangle(b, without);
        }

        /// <summary>The moving page covers that much of the still one, which gives way a quarter of it and has a shadow along the edge.</summary>
        void Slide(Graphics g, Frame still, Frame moving, double covered)
        {
            int w = Width, h = Height, n = Math.Max(4, Theme.S(22));
            double shade = Math.Min(1.0, 4 * covered * (1 - covered) * 1.4);
            float dx = 0, dy = 0, gx = 0, gy = 0;
            PointF a, b;   // the shadow, from nothing to its darkest
            if (AtRight(_move)) { dx = (float)(w * (1 - covered)); gx = (float)(-w * 0.25 * covered); a = new PointF(dx - n, 0); b = new PointF(dx, 0); }
            else if (AtBottom(_move)) { dy = (float)(h * (1 - covered)); gy = (float)(-h * 0.25 * covered); a = new PointF(0, dy - n); b = new PointF(0, dy); }
            else { dy = (float)(-h * (1 - covered)); gy = (float)(h * 0.25 * covered); a = new PointF(0, dy + h + n); b = new PointF(0, dy + h); }
            g.DrawFrame(still, gx, gy, 1);
            if (shade > 0.01)
                using (var br = new LinearGradientBrush(a, b, Color.FromArgb(0, 0, 0, 0), Color.FromArgb((int)(110 * shade), 0, 0, 0)))
                    g.FillRectangle(br, AtRight(_move) ? new RectangleF(a.X, 0, n, h) : new RectangleF(0, Math.Min(a.Y, b.Y), w, n));
            g.DrawFrame(moving, dx, dy, 1);
        }

        /// <summary>UI shots: the picture a part of the way.</summary>
        public Bitmap TestFrame(double p)
        {
            double was = _p; _p = p;
            var bmp = new Bitmap(Width, Height);
            Invalidate();
            DrawToBitmap(bmp, ClientRectangle);
            _p = was;
            return bmp;
        }

        public void Finish()
        {
            if (_done) return;
            _done = true;
            Running.Remove(this);
            if (_guard != null) { _guard.Dispose(); _guard = null; }
            if (_tween != null && !_tween.Ended) { Tween t = _tween; _tween = null; t.Finish(); }
            if (_playing) LastReport = _move + ": " + _steps + " steps, longest gap " + _gapMax.ToString("0.0", CultureInfo.InvariantCulture) + " ms, begun after " + _prepMs.ToString("0", CultureInfo.InvariantCulture) + " ms";
            if (Parent != null) Parent.Controls.Remove(this);
            Action done = _finished; _finished = null;
            _old.Dispose();
            Dispose();
            if (done != null) done();
        }
    }
}
