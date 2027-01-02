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
using System.Drawing;
using RgbManagerForMsiLaptops.Ui;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// The button of the developer's website. Its mark moves as it does on the site: a light goes up the stem of the Y into both
    /// arms and fades, and the dot swells once meanwhile. The numbers are those of the site's SVG, a drawing on 64 x 64.
    /// </summary>
    sealed class SiteButton : DarkButton
    {
        const double Round = 2.8;   // seconds
        const float Stem = 15, Arm = 22.8f, Way = Stem + Arm;   // the light's way, from the foot of the Y to the end of an arm
        static readonly Color Blue = Color.FromArgb(0x22, 0xD3, 0xEE);
        readonly Endless _motion;
        double _at;   // seconds into the round; 0 = at rest

        public SiteButton(string text) : base(text)
        {
            Picture = (g, square) => Draw(g, square, _at);
            _motion = new Endless(this, delegate(double seconds)
            {
                double at = seconds % Round;
                if (at != _at) { _at = at; Invalidate(); }
            });
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _motion.Dispose();
            base.Dispose(disposing);
        }

        /// <summary>The mark in the square b, so many seconds into its round; 0: the still mark.</summary>
        static void Draw(Graphics g, RectangleF b, double seconds)
        {
            float k = b.Width / 64;
            double part = seconds / Round;
            Func<float, float, PointF> at = (x, y) => new PointF(b.X + x * k, b.Y + y * k);
            Func<float, RectangleF> inside = d => new RectangleF(b.X + d * k, b.Y + d * k, b.Width - 2 * d * k, b.Width - 2 * d * k);
            Theme.FillRoundRect(g, inside(1), 16 * k, Color.FromArgb(0x07, 0x0B, 0x14));
            Theme.DrawRoundRect(g, inside(1.75f), 15.25f * k, Theme.WithAlpha(Blue, 77), 1.5f * k);
            Action<Color, float, float> way = delegate(Color color, float from, float to)
            {
                // one path for both arms: on the stem they lie on each other, and two strokes would show twice there while they fade
                using (var pen = new Pen(color, 4.4f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                using (var path = new GraphicsPath())
                {
                    foreach (int side in new[] { -1, 1 })
                    {
                        Func<float, PointF> point = d => d <= Stem ? at(32, 49 - d) : at(32 + side * 14 * (d - Stem) / Arm, 34 - 18 * (d - Stem) / Arm);
                        path.StartFigure();
                        path.AddLines(from < Stem && to > Stem ? new[] { point(from), point(Stem), point(to) } : new[] { point(from), point(to) });
                    }
                    g.DrawPath(pen, path);
                }
            };
            way(Color.FromArgb(0xF4, 0xF6, 0xFB), 0, Way);
            // the light: 40 % of the way long, it leaves the end at 62 % of the round; it comes up in the first 6 % and fades from 48 % on
            double head = 1.4 * part / 0.62, shown = part < 0.06 ? part / 0.06 : part < 0.48 ? 1 : (0.62 - part) / 0.14;
            if (shown > 0) way(Theme.WithAlpha(Blue, (int)Math.Round(255 * shown)), Way * (float)Math.Max(0, head - 0.4), Way * (float)Math.Min(1, head));
            // the dot: larger by 22 % and full in the middle of the round
            double swell = (1 - Math.Cos(2 * Math.PI * part)) / 2;
            float r = 3 * k * (float)(1 + 0.22 * swell);
            PointF middle = at(46, 46);
            using (var brush = new SolidBrush(Theme.WithAlpha(Blue, seconds > 0 ? (int)Math.Round(255 * (0.85 + 0.15 * swell)) : 255)))
                g.FillEllipse(brush, middle.X - r, middle.Y - r, 2 * r, 2 * r);
        }
    }
}
