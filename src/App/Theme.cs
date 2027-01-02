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
    /// <summary>
    /// Dark theme palette, fonts and DPI helpers shared by every custom-painted control.
    /// All sizes in code are "logical pixels" at 96 dpi; multiply with Theme.S() before drawing.
    /// </summary>
    public static class Theme
    {
        // ---- palette ----
        public static readonly Color Bg = Color.FromArgb(14, 16, 21);          // window background
        public static readonly Color Panel = Color.FromArgb(23, 26, 33);       // cards / panels
        public static readonly Color Panel2 = Color.FromArgb(30, 34, 43);      // nested panels, inputs
        public static readonly Color Panel3 = Color.FromArgb(38, 43, 54);      // hover
        public static readonly Color Border = Color.FromArgb(46, 52, 64);
        public static readonly Color BorderLight = Color.FromArgb(70, 78, 94);
        public static readonly Color Text = Color.FromArgb(232, 235, 240);
        public static readonly Color TextDim = Color.FromArgb(150, 158, 172);
        public static readonly Color TextMuted = Color.FromArgb(100, 108, 122);
        public static readonly Color Accent = Color.FromArgb(240, 50, 60);       // the app's red: primary buttons, marks, drop lines
        public static readonly Color AccentHover = Color.FromArgb(255, 80, 88);
        public static readonly Color AccentDim = Color.FromArgb(120, 34, 40);
        public static readonly Color Accent2 = Color.FromArgb(61, 139, 255);     // secondary (selection, links)
        public static readonly Color Ok = Color.FromArgb(60, 200, 120);
        public static readonly Color Warn = Color.FromArgb(255, 180, 60);
        public static readonly Color Danger = Color.FromArgb(255, 90, 90);
        public static readonly Color Selection = Color.FromArgb(255, 255, 255);

        /// <summary>The app's typeface: every text it draws - the key legends of a keyboard picture and the recorder's notes too (they wrote it out again).</summary>
        public const string FontFamily = "Segoe UI";
        const string FontFamilyMono = "Consolas";   // the numbers in columns (Mono)

        /// <summary>Current DPI scale (1.0 = 96 dpi). Set at start-up (Program, MainForm: its own screen's once it has a handle) and when it changes (OnScaleChanged of MainForm and InstallerForm).</summary>
        public static double Scale = 1.0;

        public static int S(double logicalPx) { return (int)Math.Round(logicalPx * Scale); }
        public static float SF(double logicalPx) { return (float)(logicalPx * Scale); }
        public static Size SZ(int w, int h) { return new Size(S(w), S(h)); }
        public static Padding PD(int all) { return new Padding(S(all)); }

        // ---- fonts (cached per size/style; re-created when Scale changes) ----
        // Keyed by a packed number, not a formatted string: Theme.Body and friends are called from paint paths
        // (labels, measurement) many times per second, and a string key would allocate on every one of those calls.
        static readonly Dictionary<long, Font> _fonts = new Dictionary<long, Font>();
        static double _fontScale = -1;

        static long FontKey(double logicalPx, FontStyle style, bool mono)
        {
            return ((long)Math.Round(logicalPx * 10.0) << 8) | ((long)style & 0x7F) | (mono ? 0x80L : 0L);
        }

        static Font Cached(double logicalPx, FontStyle style, bool mono)
        {
            lock (_fonts)
            {
                if (_fontScale != Scale) { _fonts.Clear(); _fontScale = Scale; }   // do not dispose: live controls still reference the old fonts
                long key = FontKey(logicalPx, style, mono);
                Font font;
                if (!_fonts.TryGetValue(key, out font))
                {
                    font = new Font(mono ? FontFamilyMono : FontFamily, (float)Math.Round(SF(logicalPx), MidpointRounding.AwayFromZero), style);
                    _fonts[key] = font;
                }
                return font;
            }
        }

        /// <summary>Font of a size in logical pixels: times Scale, in whole pixels of the screen (the letters sit on them).</summary>
        public static Font Font(double logicalPx, FontStyle style) { return Cached(logicalPx, style, false); }

        public static Font Font(double logicalPx) { return Cached(logicalPx, FontStyle.Regular, false); }
        public static Font Bold(double logicalPx) { return Cached(logicalPx, FontStyle.Bold, false); }
        public static Font Mono(double logicalPx) { return Cached(logicalPx, FontStyle.Regular, true); }

        public static Font Body { get { return Font(13); } }
        public static Font Small { get { return Font(11.5); } }
        public static Font Heading { get { return Bold(15); } }

        // ---- drawing helpers ----
        public static GraphicsPath RoundRect(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            if (radius <= 0 || r.Width <= 0 || r.Height <= 0) { path.AddRectangle(r); return path; }
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            // a corner of almost no size is a square one: GDI+ refused an arc whose box is that small
            // (ArgumentException) - a keyboard drawing's tiny cap face threw in the keyboard's view
            if (d < 0.001f) { path.AddRectangle(r); return path; }
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void FillRoundRect(Graphics g, RectangleF r, float radius, Color fill)
        {
            using (GraphicsPath p = RoundRect(r, radius))
            using (var b = new SolidBrush(fill)) g.FillPath(b, p);
        }

        public static void DrawRoundRect(Graphics g, RectangleF r, float radius, Color stroke, float width)
        {
            using (GraphicsPath p = RoundRect(r, radius))
            using (var pen = new Pen(stroke, width)) g.DrawPath(pen, p);
        }

        public static Color Mix(Color a, Color b, double f)
        {
            if (!(f > 0)) f = 0;   // also NaN: Color.FromArgb throws on the int.MinValue a NaN turns into
            if (f > 1) f = 1;
            return Color.FromArgb(
                (int)(a.A + (b.A - a.A) * f), (int)(a.R + (b.R - a.R) * f), (int)(a.G + (b.G - a.G) * f), (int)(a.B + (b.B - a.B) * f));
        }

        public static Color WithAlpha(Color c, int alpha) { return Color.FromArgb(alpha, c.R, c.G, c.B); }

        public static Color FromHex(string hex, Color fallback)
        {
            // the effects' one strict reader of "#rrggbb": six hexadecimal digits and nothing
            // between them (pair by pair, a parser may let white space through)
            int[] c = global::RgbManagerForMsiLaptops.Engine.EffectParams.ParseHex(hex);
            return c != null ? Color.FromArgb(c[0], c[1], c[2]) : fallback;
        }

        public static string ToHex(Color c) { return "#" + c.R.ToString("x2") + c.G.ToString("x2") + c.B.ToString("x2"); }
    }
}
