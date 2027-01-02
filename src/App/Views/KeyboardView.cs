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
using RgbManagerForMsiLaptops.Ui;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// Live virtual copy of a keyboard zone, in one of three ways, the first the zone's device package allows:
    ///  1. its drawing: the keyboard's look as vectors (KeyboardDrawing) - caps, the keyboard's
    ///     own lettering, icons, indicator dots - rendered at the size the view shows it, sharp at every size; each key's
    ///     legend and dot come straight from it;
    ///  2. its picture: each key's rectangle in it is the key's "photo" in the package (measured offline, once), and
    ///     Analyse finds the legend strokes in it;
    ///  3. a picture the view draws itself from the keys' places (DrawPicture: dark caps on a black plate, each with its
    ///     legend in the chosen print - KeyLabels.LegendSource - else the package's label).
    /// In each of them every key's legend (the strokes of the letters / symbols) is lit in the key's LED color on top
    /// of the unlit keyboard. (The key's side faces of a picture stay as they are; nothing
    /// tints them.)
    ///
    /// Performance: the artwork is scaled once per layout (a drawing rendered once per size and print, and kept: Render)
    /// into an opaque composite - the artwork and the lit legends - (LivePixels); a color change
    /// rewrites only the sparse legend and dot pixels of that key, and a paint puts the composite at its place, 1:1, with the
    /// hover / selection outlines over it. UI thread only.
    /// </summary>
    public class KeyboardView : LedViewBase
    {
        const int CapThreshold = 30;      // artwork luminance at/above which a pixel is cap material
        // around a cap, in key units (ArtSet.Pitch turns them into the artwork's units): the room
        // added for hit-testing, how far out the hover / selection outline runs and its corner radius. They were render
        // pixels of the reference keyboard's (6, 2.5 and 8 at its pitch of about 90 per key) - a drawing in other units (the
        // format allows any) got outlines and hit pads of another size, 225 / 540 px wide in key units.
        const float HitPadKeys = 0.0667f, OutlineOutKeys = 0.0278f, OutlineRadiusKeys = 0.089f;

        // ---------- the picture and its keys (loaded and analysed once per process and keyboard layout) ----------
        sealed class KeyArt
        {
            public KeyDef Def;                              // the key (of the zone's package)
            public bool Virtual;                            // a key without a LED (e.g. the reference keyboard's space bar): shown, never lit
            public Rectangle Rect;                          // cap rectangle (artwork px)
            public int[] LegendX, LegendY; public byte[] LegendA;
            public int[] DotX = new int[0], DotY = new int[0]; public byte[] DotA = new byte[0];   // the indicator dot of a key that has one
            public KeyboardDrawingData.Key Drawn;                   // the key in the package's drawing (then the masks come from it, not from Analyse)
        }

        /// <summary>A keyboard layout's picture and its analysed keys.</summary>
        sealed class ArtSet
        {
            public Bitmap Art;                              // the picture (the package's, or drawn from the keys)
            public int W, H;
            public KeyArt[] Keys = new KeyArt[0];           // the keys with a LED, then the ones without
            public bool Drawn;                              // true = the app drew it (the package's drawing, or the plain keys), false = the package's picture
            /// <summary>
            /// The package's drawing, or null. With one there is no Art: the view renders the drawing
            /// at the size it shows it (ComputeLayout), sharp at every size, and takes each key's legend and dot straight
            /// from it; W / H are the drawing's extent.
            /// </summary>
            public KeyboardDrawing Drawing;
            /// <summary>A drawing's keys without a LED, by code: the package's answer (every drawn key that is not a key with a LED), which the drawing shades.</summary>
            public readonly HashSet<int> Dead = new HashSet<int>();
            /// <summary>The artwork's units per key unit (PitchOf): the outline and the hit pad are key units.</summary>
            public float Pitch = 1f;
            /// <summary>The legends a plain picture (DrawPicture) carries (PlainLegendsKey), null for a package's picture or drawing: GetArtSet draws it anew when they changed.</summary>
            public string Legends;
            /// <summary>What the set was made from: the zone's package (or, for a zone made in code without one, its layout) - GetArtSet makes it anew when that changed.</summary>
            public object Source;
        }

        // ---------- indicator dots (from the device package) ----------
        // Some keys carry a little indicator LED in the top right corner of the cap (the package's "indicator": the Fn
        // lock, the sound or the microphone muted, Caps Lock, Num Lock, a power key's LED ...). On the laptop those LEDs
        // have their own light and have nothing to do with the RGB lighting; in the artwork each is a small dark hole
        // like the lettering, so the view used to light it in the key's color. The dot is taken out of the legend and
        // shows the real state: lit in the package's color (its "indicatorColor", white without one) or dark.
        // Every state through the bus (the windows source's mute, micMute, capsLock ... - asking
        // makes it read, so the view's own 300 ms poll of Windows' samplers went), and the colors are the package's: the
        // power LED amber while the discrete GPU is on was one laptop family's rule this view applied to every package.
        const int DotWhite = 0xF4F4F4;
        readonly Timer _indicatorTimer = new Timer();   // UI thread, 250 ms: reads the states and repaints when a dot changed
        int _indicatorSignature = -1;

        /// <summary>The color of a key's indicator dot right now (0xRRGGBB), or -1 while it is dark. UI thread.</summary>
        static int IndicatorColor(KeyDef key)
        {
            if (key == null || key.Indicator == null) return -1;
            // "power" is lit whenever the machine runs; any other indicator while its standard signal reads on
            string signal = KeyIndicators.SignalOf(key.Indicator);
            if (key.Indicator != KeyIndicators.Power && (signal == null || !SignalBus.IsOn(signal))) return -1;
            return key.IndicatorLight != null ? key.IndicatorLight.Now(DotWhite) : DotWhite;
        }

        void OnIndicatorTick()
        {
            int sig = 17;
            for (int k = 0; k < _keyCount; k++)
            {
                if (_keys[k].Def == null || _keys[k].Def.Indicator == null || _keys[k].DotOff.Length == 0) continue;
                sig = unchecked(sig * 31 + IndicatorColor(_keys[k].Def) + 2);   // every dot's color (-1 = dark) in one number
            }
            if (sig == _indicatorSignature) return;
            _indicatorSignature = sig;
            Invalidate();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            UpdateIndicatorTimer();
            if (Visible) FollowLegends();   // a view shown again after the legends changed
        }

        // the handle's life too: a view added to a window already on the screen (a page that
        // builds its view again) gets its handle then, and no VisibleChanged - its visibility did not change - so its
        // timer never ran: its indicator dots stood at the state of the moment it was made
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            UpdateIndicatorTimer();
        }

        /// <summary>The dots' timer runs while the view is on the screen: visible, with a handle, not disposed.</summary>
        void UpdateIndicatorTimer()
        {
            try { _indicatorTimer.Enabled = Visible && IsHandleCreated && !IsDisposed; } catch { }
        }

        /// <summary>UI shots: the dots' timer runs (a view added to a window on the screen has it too).</summary>
        internal bool TestIndicatorTimerOn { get { try { return _indicatorTimer.Enabled; } catch { return false; } } }

        /// <summary>
        /// UI shots: the keys with an indicator dot in the picture as laid out now, by their labels
        /// and what they show ("Esc=fnLock F1=mute* ..."; * = lit when last painted), "none" without one.
        /// </summary>
        internal string TestDots
        {
            get
            {
                var parts = new List<string>();
                for (int k = 0; k < _keyCount; k++)
                {
                    KeyGeom kg = _keys[k];
                    if (kg == null || kg.Def == null || kg.DotOff.Length == 0) continue;
                    parts.Add((string.IsNullOrEmpty(kg.Def.Label) ? "?" : kg.Def.Label) + "=" + kg.Def.Indicator + (kg.LastDot >= 0 ? "*" : ""));
                }
                return parts.Count > 0 ? string.Join(" ", parts.ToArray()) : "none";
            }
        }

        static readonly object ArtLock = new object();
        /// <summary>
        /// The pictures, one per package id and zone id - "id\nzone", or the layout object of a zone made in code without a
        /// package (GetArtSet) -, each with what it was made from (ArtSet.Source): a set made from another package object (a
        /// package read again) or with other legends replaces the old one, whose picture is disposed.
        /// The key was the layout object, and every "Choose another" made new layouts for its cards (DevicePackages.Zone):
        /// each opening added a set for good - a plain picture of about 3 MB and the reference keyboard's drawing -, the
        /// renders of the drawings stayed with them (Keep never found a drawing unused), and a plain picture drawn anew
        /// left the old one to the finalizer.
        /// </summary>
        static readonly Dictionary<object, ArtSet> _artSets = new Dictionary<object, ArtSet>();
        readonly KeyboardLayout _layout;                // the zone's keys; null = nothing to show
        readonly Package _package;                      // the zone's package (null: a zone made in code): what its picture is made from
        ArtSet _set;                                    // its picture (taken at every layout: GetArtSet)

        // ---------- per-layout geometry ----------
        sealed class KeyGeom
        {
            public KeyDef Def;
            public int LedIndex = -1;
            public RectangleF Rect, HitRect;
            public GraphicsPath Outline;
            public int[] LegendOff; public byte[] LegendA;   // dest layer offsets + alpha
            public byte[] LegendW;                           // how far each of them is white instead of the key's color; null = none is
            public int LastR = -1, LastG = -1, LastB = -1;        // color currently painted into the legends
            public int[] DotOff = new int[0]; public byte[] DotA = new byte[0];   // the indicator dot (dest layer offsets + alpha)
            public int LastDot = -2;                              // color currently painted into the dot (-1 = dark, -2 = not painted yet)
        }

        KeyGeom[] _keys = new KeyGeom[0];
        int _keyCount;                   // entries of _keys that are fully built (a throw mid-layout leaves the rest unused)
        // each LED's place on the screen: its key's cap - on a zone keyboard the caps of its zone's keys
        // together (LedRect); empty for a LED no key shows
        RectangleF[] _ledRect = new RectangleF[0];
        LivePixels _comp;                // opaque composite (artwork + lit legends) at 1:1
        int[] _basePx = new int[0];      // scaled artwork pixels (0x00RRGGBB)
        int[] _compPx = new int[0];      // composite pixels (= _comp.Pixels)
        Rectangle _dest;

        public KeyboardView(ZoneInfo zone)
        {
            _layout = zone.Layout;
            _package = zone.Package;   // (before Leds: setting them lays the view out)
            Leds = zone.CopyLeds();
            _indicatorTimer.Interval = 250;
            _indicatorTimer.Tick += delegate { OnIndicatorTick(); };
            // a resize has settled: the drawing's exact render replaces the scaled one (DrawnAt)
            _settle.Interval = SettleMs;
            _settle.Tick += delegate
            {
                _settle.Stop();
                _settling = true;
                try { RecomputeLayout(); } finally { _settling = false; }
                Invalidate();
            };
        }

        /// <summary>true when the app drew the keyboard - from its package's drawing (PackageDrawing tells that one apart) or plainly from its keys; false for its package's picture.</summary>
        public bool DrawnPicture { get { return _set != null && _set.Drawn; } }

        /// <summary>
        /// The print a drawing's legends are drawn in now: null = the drawing's own, else a built-in layout's id or
        /// KeyLayouts.Windows. The drawing's own legends ARE its keyboard's print: they are drawn for the keyboard's print
        /// and for a layout chosen that is that print - English (US) chosen on the reference keyboard
        /// (printed en-US) put the layout's legends on it, and the € the keyboard has on its 5 key went.
        /// </summary>
        string DrawnSource()
        {
            string print = _layout != null ? _layout.Print : "";
            string src = KeyLabels.SourceFor(print);
            return src == print ? null : src;   // SourceFor gives the print itself for a known print only
        }

        /// <summary>
        /// The name of the legends a plain picture (DrawPicture) of the layout carries now: the source
        /// it is labelled from, Windows' layout with the handle of the layout Windows types in.
        /// </summary>
        static string PlainLegendsKey(KeyboardLayout layout)
        {
            string src = KeyLabels.SourceFor(layout.Print);
            return src == KeyLayouts.Windows ? src + ":" + KeyLabels.CurrentLayout().ToInt64().ToString("X") : src;
        }

        /// <summary>The legends the view's picture shows now as laid out (a drawing's DrawnLegendsKey, a plain picture's PlainLegendsKey), null for a package's picture.</summary>
        string _legendsShown;

        /// <summary>
        /// The view shows the legends of now: when the Key legends choice or Windows' input language
        /// changed since its layout, it builds its picture again. Asked when Windows says the input language changed
        /// (WM_INPUTLANGCHANGE, which reaches every child window of the form, the hidden pages' too; on Linux MainForm.FollowLayout) and when the view is
        /// shown; until then a picture kept the layout it was first built with until the app restarted, and a drawn one
        /// changed only at its next resize.
        /// </summary>
        void FollowLegends()
        {
            ArtSet set = _set;
            if (set == null || _layout == null) return;
            string now = set.Drawing != null ? DrawnLegendsKey() : set.Legends != null ? PlainLegendsKey(_layout) : null;
            if (now != _legendsShown) ReloadArt();
        }

        protected override void OnInputLanguageChanged(EventArgs e) { base.OnInputLanguageChanged(e); FollowLegends(); }

        /// <summary>
        /// The name of the legends a drawing is drawn with now, for its renders (Renders): "" = its own,
        /// a layout's id, Windows' layout with the handle of the layout Windows types in.
        /// </summary>
        string DrawnLegendsKey()
        {
            string src = DrawnSource();
            if (src == null) return "";
            return src == KeyLayouts.Windows ? src + ":" + KeyLabels.CurrentLayout().ToInt64().ToString("X") : src;
        }

        /// <summary>A drawing's legends in the chosen print: null = its own (LegendsFor places another layout's characters).</summary>
        Func<KeyboardDrawingData.Key, IList<KeyboardDrawingData.Legend>> DrawnLegends(KeyboardDrawing d)
        {
            string src = DrawnSource();
            if (src == null) return null;
            IntPtr hkl = KeyLabels.CurrentLayout();
            return delegate(KeyboardDrawingData.Key k)
            {
                KeyLayouts.Legends chars;
                bool has = KeyLayouts.TryGet(src, k.Code, hkl, out chars);
                return d.LegendsFor(k, has, chars);
            };
        }

        /// <summary>true when the view shows its package's drawing.</summary>
        public bool PackageDrawing { get { return _set != null && _set.Drawing != null; } }

        /// <summary>A drawn keyboard's outlines are its keys' frames: they are filled, white (KeyboardDrawing.Frame).</summary>
        protected override bool OutlinesAreFrames { get { return PackageDrawing; } }

        /// <summary>
        /// Lays the keyboard's picture out again with the legends of now (after KeyLabels.LegendSource or Windows' input
        /// language changed): a plain picture drawn in other legends is drawn anew (GetArtSet), a drawing rendered anew.
        /// </summary>
        public void ReloadArt()
        {
            RecomputeLayout();
            Invalidate();
        }

        protected override bool OwnsBackground { get { return true; } }

        public override Rectangle HeroRect { get { return _comp != null ? _dest : ClientRectangle; } }

        // ================================================================================================
        // Artwork loading / analysis
        // ================================================================================================

        /// <summary>
        /// The picture of a keyboard zone and its analysed keys (built the first time a view of it asks, and again when it
        /// was made from another package object or a plain picture's legends are no longer the ones of now); null
        /// without a layout. One set per zone of a package (_artSets): the one it replaces gives its picture back at once.
        /// </summary>
        static ArtSet GetArtSet(KeyboardLayout layout, Package package)
        {
            if (layout == null) return null;
            object key = package != null ? (object)(package.Id + "\n" + layout.ZoneId) : layout;
            object source = (object)package ?? layout;
            lock (ArtLock)
            {
                ArtSet set, old;
                if (_artSets.TryGetValue(key, out old) && ReferenceEquals(old.Source, source) && (old.Legends == null || old.Legends == PlainLegendsKey(layout))) return old;
                try { set = BuildArtSet(layout, package); }
                catch (Exception ex)
                {
                    // an empty set: the view says "No keyboard to show" - and the log says why
                    LogOnce("Keyboard view: the picture of " + layout.PackageId + " / " + layout.ZoneId + " could not be made - " + ex.GetType().Name + ": " + ex.Message);
                    set = new ArtSet();
                }
                set.Source = source;
                _artSets[key] = set;
                // the views keep scaled pixels of their own (ComputeLayout, on the UI thread - the only thread that asks), and a
                // view still holding the old set asks here before it lays out again
                if (old != null && old.Art != null) { try { old.Art.Dispose(); } catch { } }
                return set;
            }
        }

        /// <summary>
        /// The keyboard zone's picture from its device package (its "image"; no built-in package has one),
        /// or null. package: the zone's (PngCheck.Refusal asks where the picture comes from).
        /// </summary>
        static Bitmap LoadBitmap(KeyboardLayout layout, Package package)
        {
            try
            {
                byte[] png = layout.ReadImage();
                if (png == null) return null;
                // with administrator rights, a picture of a package of the user's is decoded only
                // as a sound PNG file: a program of the user can write it, and the decoder runs in this process
                string refused = PngCheck.Refusal(package, png, Installer.IsElevated);
                if (refused != null)
                {
                    LogOnce("Keyboard view: the picture \"" + layout.ImageFile + "\" of " + layout.PackageId + " / " + layout.ZoneId + " is not decoded - " + refused + "; the keyboard is drawn from its keys");
                    return null;
                }
                using (var s = new MemoryStream(png))
                return new Bitmap(s);
            }
            catch (Exception ex)
            {
                // the keyboard is drawn from its keys then; the log says why, as for a drawing that
                // cannot be used - the package checker reads only the picture's header and size
                LogOnce("Keyboard view: the picture \"" + layout.ImageFile + "\" of " + layout.PackageId + " / " + layout.ZoneId + " cannot be read - " + ex.GetType().Name + ": " + ex.Message + "; the keyboard is drawn from its keys");
                return null;
            }
        }

        // ---- a drawn picture (a keyboard package without one) ----
        const float DrawnPxPerUnit = 88f;       // picture px per key unit
        const float DrawnGap = 0.07f;           // black gap between the caps (key units, each side)
        const float DrawnMargin = 0.22f;        // plate around the keys (key units)
        // an indicator key's dot: its size and how far its centre sits from the cap's top and right
        // edges (key units; at most a share of a small cap's width / height, see DrawPicture)
        const float DrawnDot = 0.065f, DrawnDotInset = 0.1f;
        static readonly Color DrawnPlate = Color.FromArgb(9, 10, 13);    // luminance < CapThreshold: not cap material
        static readonly Color DrawnCapTop = Color.FromArgb(62, 65, 73), DrawnCapBottom = Color.FromArgb(50, 53, 60);

        /// <summary>
        /// Draws a picture of a keyboard whose package has none: a black plate with a dark cap at every key's place
        /// (the keys with a LED and the ones without) and the key's legend on it in black - dark strokes enclosed by
        /// cap material, exactly what Analyse looks for in a photo, so the legends light up the same way. caps gets
        /// every key's cap rectangle in the picture. The legend is the key's character in the chosen print
        /// (KeyLabels.For: the keyboard's print, what the Windows keyboard layout of this moment types - a
        /// Turkish Q keyboard shows Ğ Ü Ş İ, a key that types a space nothing - or a built-in layout), else the
        /// package's label (Esc, F1, Shift); a key's AltGr character stands small in its bottom right corner
        /// (Turkish Q's @ on Q). A key with an indicator LED of its own (the
        /// package's "indicator") gets its dot: a small dark hole at the top right corner of the cap, where Analyse
        /// finds a picture's - so the view lights it with the state it shows. Until then only a package
        /// picture had dots, no package has one any more, and no keyboard showed a dot although its package names its
        /// indicator keys.
        /// </summary>
        static Bitmap DrawPicture(KeyboardLayout layout, Dictionary<KeyDef, Rectangle> caps)
        {
            var all = new List<KeyDef>(layout.Keys);
            all.AddRange(layout.VirtualKeys);
            if (all.Count == 0) return null;
            // the picture covers the zone and every key (a cap may reach a little out of the zone: the rules ask only for its
            // centre inside - the reference keyboard's numpad Enter did once)
            double minX = 0, minY = 0, maxX = layout.TotalW, maxY = layout.TotalH;
            foreach (KeyDef k in all)
            {
                minX = Math.Min(minX, k.X); minY = Math.Min(minY, k.Y);
                maxX = Math.Max(maxX, k.X + k.W); maxY = Math.Max(maxY, k.Y + k.H);
            }
            float ppu = DrawnPxPerUnit;
            int w = (int)Math.Ceiling((maxX - minX + 2 * DrawnMargin) * ppu), h = (int)Math.Ceiling((maxY - minY + 2 * DrawnMargin) * ppu);
            if (w < 8 || h < 8 || w > 8000 || h > 4000) return null;
            var bmp = new Bitmap(w, h);
            IntPtr hkl = KeyLabels.CurrentLayout();
            using (Graphics g = Graphics.FromImage(bmp))
            using (var plate = new SolidBrush(DrawnPlate))
            using (var ink = new SolidBrush(Color.Black))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.FillRectangle(plate, 0, 0, w, h);
                float gap = DrawnGap * ppu, round = 0.11f * ppu;
                foreach (KeyDef k in all)
                {
                    float x = (float)((k.X - minX + DrawnMargin) * ppu) + gap, y = (float)((k.Y - minY + DrawnMargin) * ppu) + gap;
                    float kw = (float)(k.W * ppu) - 2 * gap, kh = (float)(k.H * ppu) - 2 * gap;
                    if (kw < 4 || kh < 4) continue;
                    var r = new RectangleF(x, y, kw, kh);
                    using (GraphicsPath p = Theme.RoundRect(r, round))
                    using (var cap = new LinearGradientBrush(new PointF(0, y - 1), new PointF(0, y + kh + 1), DrawnCapTop, DrawnCapBottom))
                        g.FillPath(cap, p);
                    caps[k] = Rectangle.Round(r);
                    // the indicator's dot, enclosed by the cap: Analyse takes a dark blob wholly right
                    // of 80 % of the cap's width and above 30 % of its height for the dot - the inset stays within a share
                    // of a small cap so that the dot does, and inside the cap's rounded corner
                    if (k.Indicator != null && !layout.VirtualKeys.Contains(k))
                    {
                        float dot = DrawnDot * ppu;
                        float dx = Math.Min(DrawnDotInset * ppu, 0.12f * kw), dy = Math.Min(DrawnDotInset * ppu, 0.2f * kh);
                        g.FillEllipse(ink, x + kw - dx - dot / 2f, y + dy - dot / 2f, dot, dot);
                    }
                    string label = KeyLabels.For(k, layout.Print, hkl);
                    // the key's AltGr character, small in the cap's bottom right corner - as a Turkish or
                    // German keyboard prints its @ and € - and inside the cap, so that Analyse takes it for legend and it
                    // lights with the key; the picture showed the main character alone
                    string altGr = layout.VirtualKeys.Contains(k) ? "" : KeyLabels.AltGrOf(k, layout.Print, hkl);
                    if (altGr.Length > 0)
                    {
                        float asz = Math.Min(0.17f * ppu, kh * 0.3f), am = Math.Min(0.1f * ppu, 0.15f * kw);
                        using (var small = new Font(Theme.FontFamily, asz, FontStyle.Bold))
                            g.DrawString(altGr, small, ink, new RectangleF(x, y, kw - am, kh - am), StringAlignment.Far, StringAlignment.Far);
                    }
                    if (string.IsNullOrEmpty(label))
                    {
                        // a key with a LED but no legend (a space bar): a short bar in the middle, so its color shows
                        if (layout.VirtualKeys.Contains(k)) continue;
                        float bw = Math.Min(kw * 0.34f, 1.6f * ppu), bh = Math.Max(3f, 0.07f * ppu);
                        using (GraphicsPath bar = Theme.RoundRect(new RectangleF(x + (kw - bw) / 2f, y + (kh - bh) / 2f, bw, bh), bh / 2f)) g.FillPath(ink, bar);
                        continue;
                    }
                    // one character large, a word smaller and shrunk until it fits with a margin (it must not touch the
                    // cap's edge: a stroke that reaches the black gap counts as outside, not as legend)
                    float size = label.Length == 1 ? 0.36f * ppu : 0.21f * ppu;
                    size = Math.Min(size, kh * 0.62f);
                    float room = kw - 0.16f * ppu;
                    using (var probe = new Font(Theme.FontFamily, size, FontStyle.Bold))
                    {
                        float wide = probe.Width(label);
                        if (wide > room && wide > 0) size = Math.Max(6f, size * room / wide);
                    }
                    using (var font = new Font(Theme.FontFamily, size, FontStyle.Bold))
                        g.DrawString(label, font, ink, new RectangleF(x, y, kw, kh), StringAlignment.Center, StringAlignment.Center);
                }
            }
            return bmp;
        }

        /// <summary>
        /// The keyboard drawn from its package's drawing: every key of the zone must be in it, by its physical key
        /// (its HID usage - as the package rules match them: no longer else by its LED id, the scheme of
        /// one controller's ids an earlier change took out of the engine) - a drawing that misses one is not used, the plain drawing
        /// follows. Null without one.
        /// A drawing that cannot be used is logged once, with the reason (the package checker refuses
        /// such a package; one that reached the app anyway - a hand-made copy - no longer falls back without a word).
        /// </summary>
        static ArtSet BuildDrawnSet(KeyboardLayout layout)
        {
            byte[] json = layout.ReadDrawing();
            if (json == null) return null;
            string error;
            // decoded as the package rules decode it (PackageJson.TextOf: UTF-8, or the encoding its
            // byte order mark says): a drawing the rules take is one the view reads
            KeyboardDrawingData f = KeyboardDrawingData.Parse(PackageJson.TextOf(json), out error);
            string what = "Keyboard view: the drawing \"" + layout.DrawingFile + "\" of " + layout.PackageId + " / " + layout.ZoneId;
            if (f == null) { LogOnce(what + " cannot be used - " + error + "; the keyboard is drawn from its keys"); return null; }
            var d = new KeyboardDrawing(f);
            var arts = new List<KeyArt>();
            foreach (KeyDef k in layout.Keys)
            {
                KeyboardDrawingData.Key dk = d.KeyOf(k.Usage);
                if (dk == null) { LogOnce(what + " has no key " + LedMap.Hex(k.Usage) + " (LED " + LedMap.Hex(k.Code) + "); the keyboard is drawn from its keys"); return null; }
                var a = new KeyArt(); a.Def = k; a.Drawn = dk; a.Rect = Rectangle.Round(new RectangleF(dk.X, dk.Y, dk.W, dk.H));
                arts.Add(a);
            }
            foreach (KeyDef k in layout.VirtualKeys)
            {
                KeyboardDrawingData.Key dk = d.KeyOf(k.Usage);
                if (dk == null) continue;   // a key without a LED the drawing leaves out is simply not shown
                var a = new KeyArt(); a.Def = k; a.Virtual = true; a.Drawn = dk; a.Rect = Rectangle.Round(new RectangleF(dk.X, dk.Y, dk.W, dk.H));
                arts.Add(a);
            }
            var set = new ArtSet();
            set.Drawing = d; set.Drawn = true;
            set.W = (int)Math.Ceiling(d.Width); set.H = (int)Math.Ceiling(d.Height);
            set.Keys = arts.ToArray();
            // the keys the drawing shades as keys without a LED: the package says which - every drawn
            // key that is not one of its keys with a LED (the drawing's own "virtual" flag, a second answer, went)
            var live = new HashSet<int>();
            foreach (KeyArt a in arts) if (!a.Virtual) live.Add(a.Drawn.Code);
            foreach (KeyboardDrawingData.Key dk in d.Keys) if (!live.Contains(dk.Code)) set.Dead.Add(dk.Code);
            set.Pitch = PitchOf(layout, arts, set.W);
            return set;
        }

        /// <summary>
        /// The artwork's units per key unit: the slope of the caps' centres over their keys' centres
        /// (least squares, across the keyboard) - about 90 on the reference drawing, DrawnPxPerUnit on a drawn picture;
        /// the artwork's width over the zone's where the keys give no slope.
        /// </summary>
        static float PitchOf(KeyboardLayout layout, List<KeyArt> arts, int artW)
        {
            var keyX = new List<double>(); var capX = new List<double>();
            foreach (KeyArt a in arts)
            {
                if (a.Virtual) continue;
                keyX.Add(a.Def.CenterX);
                capX.Add(a.Drawn != null ? a.Drawn.X + a.Drawn.W / 2.0 : a.Rect.X + a.Rect.Width / 2.0);
            }
            double slope, offset;
            if (KeyboardDrawingData.Fit(keyX, capX, out slope, out offset) && slope > 0) return (float)slope;
            return (float)(artW / Math.Max(0.01, layout.TotalW));
        }

        static ArtSet BuildArtSet(KeyboardLayout layout, Package package)
        {
            // the package's drawing first, then its picture, else the keyboard drawn plainly from its keys
            ArtSet drawn = BuildDrawnSet(layout);
            if (drawn != null) return drawn;
            var set = new ArtSet();
            // the package's picture when every key has its cap in it (the validator asks for all or none), else a drawn one
            bool photos = layout.ImageFile.Length > 0 && layout.Keys.Count > 0;
            foreach (KeyDef k in layout.Keys) if (k.Photo == null) photos = false;
            Bitmap bmp = photos ? LoadBitmap(layout, package) : null;
            var caps = new Dictionary<KeyDef, Rectangle>();
            if (bmp != null)
            {
                foreach (KeyDef k in layout.Keys) caps[k] = new Rectangle(k.Photo[0], k.Photo[1], k.Photo[2], k.Photo[3]);
                foreach (KeyDef k in layout.VirtualKeys) if (k.Photo != null) caps[k] = new Rectangle(k.Photo[0], k.Photo[1], k.Photo[2], k.Photo[3]);
            }
            else
            {
                set.Legends = PlainLegendsKey(layout);
                bmp = DrawPicture(layout, caps);
                set.Drawn = true;
            }
            if (bmp == null) return set;
            int w = bmp.Width, h = bmp.Height;
            byte[] lum = new byte[w * h];
            int[] px = bmp.GetPixels();
            for (int i = 0; i < px.Length; i++) lum[i] = (byte)(0.114 * (px[i] & 255) + 0.587 * ((px[i] >> 8) & 255) + 0.299 * ((px[i] >> 16) & 255));

            // every key cap in the picture: the keys with a LED, then the ones without (e.g. the reference keyboard's
            // space bar)
            var arts = new List<KeyArt>();
            Rectangle cap;
            foreach (KeyDef k in layout.Keys) if (caps.TryGetValue(k, out cap)) arts.Add(Analyse(lum, w, h, k, false, cap));
            foreach (KeyDef k in layout.VirtualKeys) if (caps.TryGetValue(k, out cap)) arts.Add(Analyse(lum, w, h, k, true, cap));
            set.Art = bmp; set.W = w; set.H = h;
            set.Keys = arts.ToArray();
            set.Pitch = PitchOf(layout, arts, w);
            return set;
        }

        /// <summary>Finds the legend strokes (dark holes enclosed by cap material) and the indicator dot of one key.</summary>
        static KeyArt Analyse(byte[] lum, int w, int h, KeyDef def, bool isVirtual, Rectangle r)
        {
            var a = new KeyArt(); a.Def = def; a.Virtual = isVirtual; a.Rect = r;
            int x0 = Math.Max(0, r.X), y0 = Math.Max(0, r.Y), x1 = Math.Min(w - 1, r.Right - 1), y1 = Math.Min(h - 1, r.Bottom - 1);
            int rw = x1 - x0 + 1, rh = y1 - y0 + 1;
            var lx = new List<int>(); var ly = new List<int>(); var la = new List<byte>();
            if (rw > 2 && rh > 2)
            {
                // 0 = cap material, 1 = dark (legend candidate), 2 = dark connected to the rectangle border (exterior)
                byte[] cls = new byte[rw * rh];
                for (int j = 0; j < rh; j++)
                    for (int i = 0; i < rw; i++)
                        cls[j * rw + i] = lum[(y0 + j) * w + x0 + i] >= CapThreshold ? (byte)0 : (byte)1;
                var stack = new Stack<int>();
                for (int i = 0; i < rw; i++) { Seed(cls, rw, i, 0, stack); Seed(cls, rw, i, rh - 1, stack); }
                for (int j = 0; j < rh; j++) { Seed(cls, rw, 0, j, stack); Seed(cls, rw, rw - 1, j, stack); }
                while (stack.Count > 0)
                {
                    int p = stack.Pop();
                    int i = p % rw, j = p / rw;
                    if (i > 0) Seed(cls, rw, i - 1, j, stack);
                    if (i < rw - 1) Seed(cls, rw, i + 1, j, stack);
                    if (j > 0) Seed(cls, rw, i, j - 1, stack);
                    if (j < rh - 1) Seed(cls, rw, i, j + 1, stack);
                }
                // the indicator dot: a small blob (5 × 6 px in the artwork) that lies wholly in the top right corner of
                // the cap - right of 80 % of its width, above 30 % of its height, where no lettering comes near
                // (DrawPicture puts its dots there too). Its pixels become class 3.
                if (!isVirtual && def.Indicator != null)
                {
                    for (int j = 0; j < rh * 3 / 10; j++)
                        for (int i = rw * 8 / 10; i < rw; i++)
                        {
                            if (cls[j * rw + i] != 1) continue;
                            var blob = new List<int>();
                            stack.Push(j * rw + i); cls[j * rw + i] = 4;
                            bool inside = true;
                            while (stack.Count > 0)
                            {
                                int bp = stack.Pop(); blob.Add(bp);
                                int bi = bp % rw, bj = bp / rw;
                                if (bi < rw * 8 / 10 || bj >= rh * 3 / 10) inside = false;
                                for (int dj = -1; dj <= 1; dj++)
                                    for (int di = -1; di <= 1; di++)
                                    {
                                        int ni = bi + di, nj = bj + dj;
                                        if (ni < 0 || nj < 0 || ni >= rw || nj >= rh) continue;
                                        int q = nj * rw + ni;
                                        if (cls[q] == 1) { cls[q] = 4; stack.Push(q); }
                                    }
                            }
                            // 3 = the dot; 5 = lettering that merely reaches into the corner (back to legend below)
                            byte mark = inside && blob.Count <= 80 ? (byte)3 : (byte)5;
                            foreach (int q in blob) cls[q] = mark;
                        }
                    for (int q = 0; q < cls.Length; q++) if (cls[q] == 5) cls[q] = 1;
                }
                var dx = new List<int>(); var dy = new List<int>(); var da = new List<byte>();
                for (int j = 0; j < rh; j++)
                    for (int i = 0; i < rw; i++)
                    {
                        byte c = cls[j * rw + i];
                        if (c != 1 && c != 3) continue;
                        int l = lum[(y0 + j) * w + x0 + i];
                        int alpha = (CapThreshold - l) * 255 / CapThreshold;
                        if (alpha <= 0) continue;
                        if (c == 3) { dx.Add(x0 + i); dy.Add(y0 + j); da.Add((byte)Math.Min(255, alpha)); }
                        else { lx.Add(x0 + i); ly.Add(y0 + j); la.Add((byte)Math.Min(255, alpha)); }
                    }
                a.DotX = dx.ToArray(); a.DotY = dy.ToArray(); a.DotA = da.ToArray();
            }
            a.LegendX = lx.ToArray(); a.LegendY = ly.ToArray(); a.LegendA = la.ToArray();
            return a;
        }

        static void Seed(byte[] cls, int rw, int i, int j, Stack<int> stack)
        {
            int p = j * rw + i;
            if (cls[p] != 1) return;
            cls[p] = 2;
            stack.Push(p);
        }

        // ================================================================================================
        // Layout
        // ================================================================================================

        protected override void OnLedsChanged()
        {
            _ledRect = new RectangleF[LedCount];
        }

        protected override void ComputeLayout(Rectangle content)
        {
            // the picture of now: a plain one carrying other legends is drawn anew (GetArtSet); null without a layout -
            // also while the base class lays out once before the constructor has run
            _set = GetArtSet(_layout, _package);
            _legendsShown = _set == null ? null : _set.Drawing != null ? DrawnLegendsKey() : _set.Legends;   // what FollowLegends compares
            DisposeGeometry();
            // Clear the LEDs' places together with the geometry they come from. DisposeGeometry empties _keys, so an early
            // return (or a throw inside the key loop below, which RecomputeLayout swallows) would otherwise leave the old
            // layout's places behind for LedRect on the next drag.
            for (int i = 0; i < _ledRect.Length; i++) _ledRect[i] = RectangleF.Empty;
            ArtSet set = _set;
            if (set == null || (set.Art == null && set.Drawing == null) || set.W <= 0 || set.H <= 0) return;
            int artW = set.W, artH = set.H;
            float scale = Math.Min(content.Width / (float)artW, content.Height / (float)artH);
            if (scale <= 0.01f) return;
            int dw = Math.Max(1, (int)Math.Round(artW * scale)), dh = Math.Max(1, (int)Math.Round(artH * scale));
            _dest = new Rectangle(content.X + (content.Width - dw) / 2, content.Y + (content.Height - dh) / 2, dw, dh);

            // ---- scaled artwork → pixel buffer ----
            // a drawing is rendered right at this size - sharp at every size -, a picture is scaled. A drawing's
            // base pixels are shared with its kept render (DrawnAt) and never written after this; a picture's are its own
            // (its keys without a LED are toned down in them below)
            Render drawn = null;
            if (set.Drawing != null)
            {
                drawn = DrawnAt(set, scale, dw, dh);
                _basePx = drawn.Base;
            }
            else
            {
                Bitmap art = set.Art;
                _basePx = Pixels(dw, dh, scale, delegate(Graphics g) { g.DrawImage(art, new Rectangle(0, 0, dw, dh)); });
            }

            // a key without a LED (e.g. the reference keyboard's space bar): tone its glossy cap down so it reads as a
            // dead key
            foreach (KeyArt vk in set.Keys)
            {
                if (!vk.Virtual || vk.Drawn != null) continue;   // a drawing shades it itself (its cap style's virtualShade; ArtSet.Dead)
                int sx = vk.Rect.X, sy = vk.Rect.Y, sw = vk.Rect.Width, sh = vk.Rect.Height;
                int x0 = Math.Max(0, (int)(sx * scale)), y0 = Math.Max(0, (int)(sy * scale));
                int x1 = Math.Min(dw, (int)Math.Ceiling((sx + sw) * scale)), y1 = Math.Min(dh, (int)Math.Ceiling((sy + sh) * scale));
                for (int y = y0; y < y1; y++)
                    for (int x = x0; x < x1; x++)
                    {
                        int p = _basePx[y * dw + x];
                        int r = ((p >> 16) & 255) * 68 / 100, g = ((p >> 8) & 255) * 68 / 100, b = (p & 255) * 68 / 100;
                        _basePx[y * dw + x] = (r << 16) | (g << 8) | b;
                    }
            }

            // ---- composite: artwork + lit legends in one block of pixels, 1:1 ----
            _comp = new LivePixels(dw, dh);
            _compPx = _comp.Pixels;
            Buffer.BlockCopy(_basePx, 0, _compPx, 0, dw * dh * 4);

            // ---- keys ----
            // Filled in place rather than through a local list: a throw part way through would otherwise orphan the
            // GraphicsPath objects already built, where DisposeGeometry can never reach them.
            _keys = new KeyGeom[set.Keys.Length];
            _keyCount = 0;
            float unit = set.Pitch * scale;                // screen px per key unit: the outline and the hit pad are key units
            float outlineRadius = Math.Max(2f, OutlineRadiusKeys * unit), pad = HitPadKeys * unit, outlineOut = OutlineOutKeys * unit;
            for (int i = 0; i < set.Keys.Length; i++)
            {
                KeyArt ka = set.Keys[i];
                var kg = new KeyGeom();
                kg.Def = ka.Def;
                kg.LedIndex = ka.Virtual ? -1 : IndexOf(ka.Def.Code);   // a key without a LED is shown, never lit or selected
                RectangleF cap = ka.Drawn != null ? new RectangleF(ka.Drawn.X, ka.Drawn.Y, ka.Drawn.W, ka.Drawn.H) : new RectangleF(ka.Rect.X, ka.Rect.Y, ka.Rect.Width, ka.Rect.Height);
                kg.Rect = new RectangleF(_dest.X + cap.X * scale, _dest.Y + cap.Y * scale, cap.Width * scale, cap.Height * scale);
                kg.HitRect = kg.Rect; kg.HitRect.Inflate(pad, pad);
                RectangleF o = kg.Rect; o.Inflate(outlineOut, outlineOut);
                // a drawn key's own frame turns white, not a line beside it (OutlinesAreFrames)
                kg.Outline = ka.Drawn != null && set.Drawing != null ? set.Drawing.Frame(ka.Drawn, scale, _dest.X, _dest.Y) : Theme.RoundRect(o, outlineRadius);
                if (ka.Drawn != null) { kg.LegendOff = drawn.LegendOff[i]; kg.LegendA = drawn.LegendA[i]; kg.LegendW = drawn.LegendW[i]; kg.DotOff = drawn.DotOff[i]; kg.DotA = drawn.DotA[i]; }
                else Rasterise(kg, ka, scale, dw, dh);
                if (kg.LedIndex >= 0 && kg.LedIndex < _ledRect.Length)
                    _ledRect[kg.LedIndex] = _ledRect[kg.LedIndex].IsEmpty ? kg.Rect : RectangleF.Union(_ledRect[kg.LedIndex], kg.Rect);   // (a zone keyboard's LED: all its keys)
                _keys[_keyCount++] = kg;                // published only once it is complete
            }
        }

        /// <summary>The pixels (0x00RRGGBB) of a dw × dh picture that draw paints, with the view's scaling settings (the scale picks the filter).</summary>
        static int[] Pixels(int dw, int dh, float scale, Action<Graphics> draw)
        {
            using (var scaled = new Bitmap(dw, dh))
            {
                using (Graphics g = Graphics.FromImage(scaled))
                {
                    g.InterpolationMode = scale < 1f ? InterpolationMode.HighQualityBicubic : InterpolationMode.HighQualityBilinear;
                    g.CompositingMode = CompositingMode.SourceCopy;
                    draw(g);
                }
                return scaled.GetPixels();
            }
        }

        // ---------- a drawing's renders ----------
        // A drawing is rendered at the size the view shows it (sharp at every size) - 30 ms at 0.75 of the reference
        // drawing, 45 at 1, 60 at 1.21, 121 at 1.9 (RenderArt and the keys' masks). At first that ran on EVERY
        // layout: each step of a window's edge dragged, each re-layout at the same size (a handle made, a color or the
        // labels changed), in every view of the keyboard (the home card, the device page, the frame editor), where the
        // picture it replaced was only scaled (12-29 ms). Now a render is kept per drawing, size and print (Renders, the
        // views share them), and a resize under way scales the view's last exact render instead (Approximate: the base
        // picture scaled, the masks exact) until it settles, SettleMs after the last step: then the exact render follows.
        // A resize under way (IsResizing) is a step of a view on the screen whose exact render has been painted, close to
        // that render's size and soon after the last layout - a window's edge or a splitter dragged. A view laid out
        // anew is not: a page or a card built at its default size and then placed in the window within ResizeBurstMs
        // scaled the render of that size, 60-110 px wide, up 11 to 17 times (measured) until its
        // settle timer fired, and then jumped sharp - possibly during the page's flight.

        /// <summary>A drawing rendered at one size in one print: the unlit keyboard's pixels and each key's masks (in ArtSet.Keys' order).</summary>
        sealed class Render
        {
            public KeyboardDrawing Drawing;
            public int W, H;
            public string Legends;                          // DrawnLegendsKey of the render
            public int[] Base;                              // 0x00RRGGBB, W × H; never written after the render
            public int[][] LegendOff, DotOff;               // per key: the offsets and alphas of its legend and dot pixels
            public byte[][] LegendA, LegendW, DotA;
            public bool Exact;                              // false: Approximate's (never kept)
            public long Used;                               // the kept renders' last use (the least used goes first)
        }

        const int MaxRenders = 4;                           // kept renders, all views together (the base of 1.9 of the reference drawing: 12.8 MB)
        const int ResizeBurstMs = 250;                      // layouts closer together than this: a resize under way
        const int SettleMs = 150;                           // after the last step of a resize, the exact render
        const float NearShare = 1.5f;                       // a scaled render: at most this much larger, or its inverse smaller, than the exact one
        static readonly List<Render> _renders = new List<Render>();   // under ArtLock
        static long _renderUse;
        Render _exactRender;                                // the view's last exact render (what a resize scales)
        bool _exactShown;                                   // _exactRender has been painted (on the screen or into a picture)
        long _layoutTick;                                   // Ticks.Now of the view's last drawing layout
        bool _settling;                                     // the settle timer's layout: exact, whatever the pace
        readonly Timer _settle = new Timer();

        /// <summary>The drawing at this size in the print of now: a kept render, a scaled one while a resize is under way (IsResizing), else rendered anew (and kept).</summary>
        Render DrawnAt(ArtSet set, float scale, int dw, int dh)
        {
            string legends = DrawnLegendsKey();
            Render r = null;
            lock (ArtLock)
                foreach (Render k in _renders)
                    if (k.Drawing == set.Drawing && k.W == dw && k.H == dh && k.Legends == legends) { r = k; k.Used = ++_renderUse; break; }
            if (r == null)
            {
                Func<KeyboardDrawingData.Key, IList<KeyboardDrawingData.Legend>> legendsOf = DrawnLegends(set.Drawing);
                Render near = _exactRender != null && _exactRender.Drawing == set.Drawing && _exactRender.Legends == legends ? _exactRender : null;
                if (IsResizing(near, dw))
                {
                    r = Approximate(near, set, scale, dw, dh, legendsOf);
                    _settle.Stop(); _settle.Start();
                }
                else
                {
                    r = RenderExact(set, scale, dw, dh, legendsOf, legends);
                    lock (ArtLock) Keep(r);
                }
            }
            if (r.Exact)
            {
                if (r != _exactRender) _exactShown = false;   // a render not painted yet: the next step renders exactly again
                _exactRender = r;
                _settle.Stop();
            }
            _layoutTick = RgbManagerForMsiLaptops.Core.Ticks.Now;
            return r;
        }

        /// <summary>
        /// A layout that is a step of a resize under way, which may scale the view's last exact render
        /// (near, null = none of this drawing and print): the view is on the screen, that render has been painted, the new
        /// width is within NearShare of it, and the last layout was less than ResizeBurstMs ago - not the settle timer's.
        /// </summary>
        bool IsResizing(Render near, int dw)
        {
            if (near == null || _settling || !_exactShown || !Visible) return false;
            if (dw > near.W * NearShare || dw * NearShare < near.W) return false;
            // Ticks.Since, the project's rule for a stamp that may be old: the plain difference went
            // negative for a layout 24.9 to 49.7 days ago, and a view drawn that long ago counted as "being resized"
            return RgbManagerForMsiLaptops.Core.Ticks.Since(_layoutTick) < ResizeBurstMs;
        }

        /// <summary>Keeps a render; drops the least used beyond MaxRenders and the renders of drawings no picture uses any more. Under ArtLock.</summary>
        static void Keep(Render r)
        {
            r.Used = ++_renderUse;
            _renders.Add(r);
            _renders.RemoveAll(delegate(Render k)
            {
                foreach (ArtSet s in _artSets.Values) if (s.Drawing == k.Drawing) return false;
                return true;
            });
            while (_renders.Count > MaxRenders)
            {
                Render least = _renders[0];
                foreach (Render k in _renders) if (k.Used < least.Used) least = k;
                _renders.Remove(least);
            }
        }

        static Render NewRender(ArtSet set, int dw, int dh, string legends, bool exact)
        {
            var r = new Render();
            r.Drawing = set.Drawing; r.W = dw; r.H = dh; r.Legends = legends; r.Exact = exact;
            return r;
        }

        /// <summary>The drawing rendered at this size: the unlit keyboard (its keys without a LED shaded) and every key's masks.</summary>
        static Render RenderExact(ArtSet set, float scale, int dw, int dh, Func<KeyboardDrawingData.Key, IList<KeyboardDrawingData.Legend>> legendsOf, string legends)
        {
            Render r = NewRender(set, dw, dh, legends, true);
            r.Base = Pixels(dw, dh, scale, delegate(Graphics g)
            {
                using (Bitmap art = set.Drawing.RenderArt(scale, legendsOf, set.Dead)) g.DrawImageUnscaled(art, 0, 0);
            });
            MasksInto(r, set, scale, legendsOf);
            return r;
        }

        static int[] Opaque(int[] px)
        {
            var o = new int[px.Length];
            for (int i = 0; i < px.Length; i++) o[i] = px[i] | unchecked((int)0xFF000000);
            return o;
        }

        /// <summary>A resize under way: the base picture of the view's last exact render scaled to this size (like a picture), the masks exact.</summary>
        static Render Approximate(Render near, ArtSet set, float scale, int dw, int dh, Func<KeyboardDrawingData.Key, IList<KeyboardDrawingData.Legend>> legendsOf)
        {
            Render r = NewRender(set, dw, dh, near.Legends, false);
            using (Bitmap src = Bitmap.FromPixels(Opaque(near.Base), near.W, near.H))
                r.Base = Pixels(dw, dh, dw / (float)near.W, delegate(Graphics g) { g.DrawImage(src, new Rectangle(0, 0, dw, dh)); });
            MasksInto(r, set, scale, legendsOf);
            return r;
        }

        /// <summary>
        /// Every drawn key's legend and indicator-dot masks at the destination resolution, straight from the drawing:
        /// what the key's legends cover is lit in its color - nothing to find in pixels, as Analyse must in a photo.
        /// </summary>
        static void MasksInto(Render r, ArtSet set, float scale, Func<KeyboardDrawingData.Key, IList<KeyboardDrawingData.Legend>> legendsOf)
        {
            int n = set.Keys.Length, dw = r.W, dh = r.H;
            r.LegendOff = new int[n][]; r.LegendA = new byte[n][]; r.LegendW = new byte[n][]; r.DotOff = new int[n][]; r.DotA = new byte[n][];
            for (int i = 0; i < n; i++)
            {
                KeyboardDrawingData.Key dk = set.Keys[i].Drawn;
                if (dk == null) continue;
                Rectangle area; byte[] legend, white, dot;
                set.Drawing.Masks(dk, scale, legendsOf, out area, out legend, out white, out dot);
                List<byte> legendW = white != null ? new List<byte>() : null;
                var legendOff = new List<int>(); var legendA = new List<byte>();
                var dotOff = new List<int>(); var dotA = new List<byte>();
                for (int y = 0; y < area.Height; y++)
                {
                    int py = area.Y + y;
                    if (py < 0 || py >= dh) continue;
                    for (int x = 0; x < area.Width; x++)
                    {
                        int px = area.X + x;
                        if (px < 0 || px >= dw) continue;
                        int q = y * area.Width + x, off = py * dw + px;
                        if (legend[q] > 8) { legendOff.Add(off); legendA.Add(legend[q]); if (white != null) legendW.Add(white[q]); }
                        if (dot[q] > 8) { dotOff.Add(off); dotA.Add(dot[q]); }
                    }
                }
                r.LegendOff[i] = legendOff.ToArray(); r.LegendA[i] = legendA.ToArray();
                if (white != null) r.LegendW[i] = legendW.ToArray();
                r.DotOff[i] = dotOff.ToArray(); r.DotA[i] = dotA.ToArray();
            }
        }

        /// <summary>
        /// Scales a key's legend and indicator-dot masks to the destination resolution (R channel = legend alpha,
        /// B channel = dot alpha, drawn with bilinear filtering) and stores them as sparse pixel lists of the layer.
        /// </summary>
        static void Rasterise(KeyGeom kg, KeyArt ka, float scale, int dw, int dh)
        {
            // artwork-space bounds of everything this key paints: its cap
            int minX = ka.Rect.X, minY = ka.Rect.Y, maxX = ka.Rect.Right - 1, maxY = ka.Rect.Bottom - 1;
            int sw = maxX - minX + 1, sh = maxY - minY + 1;
            if (sw <= 0 || sh <= 0) { kg.LegendOff = new int[0]; kg.LegendA = new byte[0]; return; }
            int[] src = new int[sw * sh];
            for (int i = 0; i < ka.LegendX.Length; i++)
            {
                int p = (ka.LegendY[i] - minY) * sw + (ka.LegendX[i] - minX);
                src[p] = unchecked((int)0xFF000000) | (ka.LegendA[i] << 16);
            }
            for (int i = 0; i < ka.DotX.Length; i++)   // the indicator dot travels in the blue channel
            {
                int p = (ka.DotY[i] - minY) * sw + (ka.DotX[i] - minX);
                src[p] = (src[p] == 0 ? unchecked((int)0xFF000000) : src[p]) | ka.DotA[i];
            }
            // fill the remaining pixels opaque black so the filter does not fade at edges
            for (int i = 0; i < src.Length; i++) if (src[i] == 0) src[i] = unchecked((int)0xFF000000);

            int dx0 = (int)Math.Floor(minX * scale), dy0 = (int)Math.Floor(minY * scale);
            int dx1 = (int)Math.Ceiling((maxX + 1) * scale), dy1 = (int)Math.Ceiling((maxY + 1) * scale);
            if (dx1 > dw) dx1 = dw; if (dy1 > dh) dy1 = dh;
            int ddw = dx1 - dx0, ddh = dy1 - dy0;
            if (ddw <= 0 || ddh <= 0) { kg.LegendOff = new int[0]; kg.LegendA = new byte[0]; return; }

            var legendOff = new List<int>(); var legendA = new List<byte>();
            var dotOff = new List<int>(); var dotA = new List<byte>();
            {
                using (Bitmap srcBmp = Bitmap.FromPixels(src, sw, sh))
                using (var dst = new Bitmap(ddw, ddh))
                {
                    using (Graphics g = Graphics.FromImage(dst))
                    {
                        g.Clear(Color.Black);
                        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                        g.CompositingMode = CompositingMode.SourceCopy;
                        // destination rectangle of the artwork region (sub-pixel exact)
                        var dr = new RectangleF(minX * scale - dx0, minY * scale - dy0, sw * scale, sh * scale);
                        g.DrawImage(srcBmp, dr);
                    }
                    int[] px = dst.GetPixels();
                    for (int y = 0; y < ddh; y++)
                    {
                        int off = (dy0 + y) * dw + dx0;
                        for (int x = 0; x < ddw; x++)
                        {
                            int v = px[y * ddw + x], la = (v >> 16) & 255, dota = v & 255;
                            if (la > 8) { legendOff.Add(off + x); legendA.Add((byte)la); }
                            if (dota > 8) { dotOff.Add(off + x); dotA.Add((byte)dota); }
                        }
                    }
                }
            }
            kg.LegendOff = legendOff.ToArray(); kg.LegendA = legendA.ToArray();
            kg.DotOff = dotOff.ToArray(); kg.DotA = dotA.ToArray();
        }

        void DisposeGeometry()
        {
            for (int i = 0; i < _keyCount; i++) if (_keys[i] != null && _keys[i].Outline != null) _keys[i].Outline.Dispose();
            _keys = new KeyGeom[0];
            _keyCount = 0;
            if (_comp != null) { _comp.Dispose(); _comp = null; }
            _compPx = new int[0];
            _basePx = new int[0];
        }

        /// <summary>
        /// base + (color - base) * alpha / 255 per channel, written as opaque 0xFFRRGGBB. The mix is
        /// the views' one (LivePixels.Blend, which the cell canvas uses too); this view keeps its pixels opaque.
        /// </summary>
        static int Blend(int basePx, int r, int g, int b, int a) { return unchecked((int)0xFF000000) | LivePixels.Blend(basePx, r, g, b, a); }

        // ================================================================================================
        // Hit testing
        // ================================================================================================

        protected override int LedAt(Point p)
        {
            for (int i = 0; i < _keyCount; i++)
            {
                KeyGeom kg = _keys[i];
                if (kg.LedIndex >= 0 && kg.HitRect.Contains(p.X, p.Y)) return kg.LedIndex;
            }
            return -1;
        }

        protected override RectangleF LedRect(int index)
        {
            return index >= 0 && index < _ledRect.Length ? _ledRect[index] : RectangleF.Empty;
        }

        // ================================================================================================
        // Painting
        // ================================================================================================

        protected override IEnumerable<KeyValuePair<int, GraphicsPath>> Outlines()
        {
            for (int i = 0; i < _keyCount; i++) if (_keys[i].LedIndex >= 0) yield return new KeyValuePair<int, GraphicsPath>(_keys[i].LedIndex, _keys[i].Outline);
        }

        protected override void PaintLeds(Graphics g)
        {
            FillBrush.Color = BackColor;
            g.FillRectangle(FillBrush, ClientRectangle);
            if (_comp == null)
            {
                FillBrush.Color = Theme.TextDim;
                g.DrawString(L.T("No keyboard to show"), Theme.Body, FillBrush, ContentRect, StringAlignment.Center, StringAlignment.Center);   // through the language pack like every text on screen
                return;
            }
            // a drawing's exact render is on the screen now: a resize from here may scale it (IsResizing)
            if (_exactRender != null && ReferenceEquals(_basePx, _exactRender.Base)) _exactShown = true;
            // ---- update the composite for keys whose color changed ----
            // Legends are updated on every change (cheap: a key's legend is a few hundred pixels).
            bool changed = false;
            int[] comp = _compPx, basePx = _basePx;
            for (int k = 0; k < _keyCount; k++)
            {
                KeyGeom kg = _keys[k];
                if (kg.LedIndex < 0) continue;
                int r = LedChannel(kg.LedIndex, 0), gg = LedChannel(kg.LedIndex, 1), b = LedChannel(kg.LedIndex, 2);
                int level = Math.Max(r, Math.Max(gg, b));
                int[] lo = kg.LegendOff; byte[] la = kg.LegendA;
                // the indicator dot: its own little LED on the real key - in the package's color while the state it
                // shows is on, the dark artwork while it is off; never the key's color
                if (kg.DotOff.Length > 0)
                {
                    int want = IndicatorColor(kg.Def);
                    if (want != kg.LastDot)
                    {
                        kg.LastDot = want; changed = true;
                        int[] dof = kg.DotOff; byte[] dal = kg.DotA;
                        if (want < 0) { for (int i = 0; i < dof.Length; i++) comp[dof[i]] = basePx[dof[i]]; }
                        else
                        {
                            int wr = (want >> 16) & 255, wg = (want >> 8) & 255, wb = want & 255;
                            for (int i = 0; i < dof.Length; i++) comp[dof[i]] = Blend(basePx[dof[i]], wr, wg, wb, dal[i]);
                        }
                    }
                }
                if (r != kg.LastR || gg != kg.LastG || b != kg.LastB)
                {
                    kg.LastR = r; kg.LastG = gg; kg.LastB = b; changed = true;
                    if (level == 0)
                    {
                        for (int i = 0; i < lo.Length; i++) comp[lo[i]] = basePx[lo[i]];
                    }
                    else
                    {
                        // legends: the LED's color at its full strength, as opaque over the unlit print as the light is strong - so
                        // it only ever gets darker as it goes out -, brightened a little (in proportion to its level) so
                        // saturated colors stay readable on the dark cap while dim colors stay dim: a fixed offset made the faint
                        // tail of a comet look like a grey wave that the real keys never show
                        int boost = 12 * level / 255, fr = r * 255 / level, fg = gg * 255 / level, fb = b * 255 / level;
                        int lr = fr + (255 - fr) * boost / 100, lg = fg + (255 - fg) * boost / 100, lb = fb + (255 - fb) * boost / 100;
                        byte[] lw = kg.LegendW;
                        if (lw == null) for (int i = 0; i < lo.Length; i++) comp[lo[i]] = Blend(basePx[lo[i]], lr, lg, lb, la[i] * level / 255);
                        else for (int i = 0; i < lo.Length; i++)
                        {
                            int w = lw[i];   // toward white
                            comp[lo[i]] = Blend(basePx[lo[i]], lr + (255 - lr) * w / 255, lg + (255 - lg) * w / 255, lb + (255 - lb) * w / 255, la[i] * level / 255);
                        }
                    }
                }
            }

            // ---- the composite, and the hover / selection outlines over it ----
            if (changed) _comp.Changed();
            g.DrawImage(_comp, _dest);
            DrawOutlines(g, _dest);
        }

        /// <summary>
        /// A key's name for a screen reader: as the texts name keys (KeyLabels.NameOf: its legend now,
        /// else the package's label), else "LED n". A zone keyboard's LED: the names of its zone's keys.
        /// </summary>
        internal override string LedName(int index)
        {
            var names = new List<string>();
            IntPtr hkl = KeyLabels.CurrentLayout();
            for (int k = 0; k < _keyCount; k++)
            {
                if (index < 0 || _keys[k].LedIndex != index || _keys[k].Def == null) continue;
                string name = KeyLabels.NameOf(_keys[k].Def, _layout != null ? _layout.Print : "", hkl);
                if (name.Length > 0) names.Add(name);
            }
            return names.Count > 0 ? string.Join(", ", names.ToArray()) : base.LedName(index);
        }

        protected override void OnRest() { base.OnRest(); if (_comp != null) _comp.Rest(); }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { DisposeGeometry(); try { _indicatorTimer.Stop(); _indicatorTimer.Dispose(); _settle.Stop(); _settle.Dispose(); } catch { } }
            base.Dispose(disposing);
        }
    }
}
