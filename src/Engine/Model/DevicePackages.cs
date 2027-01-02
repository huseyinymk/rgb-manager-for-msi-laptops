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
using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// The zones of device packages (docs/guides/device-packages.md) as the engine uses them: ZoneInfo with LED positions normalised to 0..1.
    ///   keyboard  from its keys (KeyboardLayout): the centre of each key over the zone's size; Y the logical row
    ///             centre when the zone snaps rows
    ///   strip     "leds" as plain ids = evenly spaced from the left end to the right end; objects {led, x, y}
    ///             place each LED in the zone's size (y defaults to the middle)
    ///   matrix    "columns" × "rows" cells; its size is in cells (normally [columns, rows]). "leds" as plain ids =
    ///             row by row from the top left, each LED in the middle of its cell, null = a cell without a LED;
    ///             objects {led, x, y, row} = in the zone's size, row defaulting to the grid row y falls in
    ///   point     one LED in the middle
    /// Pure; read the package once (the zones are immutable).
    /// </summary>
    public static class DevicePackages
    {
        /// <summary>
        /// A generic keyboard package - a standard layout ("generic": true) with a keyboard zone -: the given
        /// driver's when there is one, else the first of the store; null when it has none. The LED mapping tool starts a
        /// new keyboard zone from it (its keys, legends, key codes and rows, never its LED ids); until then it asked for
        /// the package "keyboard-generic" by name. Another driver's is one with a LED per key: how many zones a
        /// keyboard lights in is its own controller's.
        /// </summary>
        public static Package GenericKeyboard(PackageStore store, string driverId)
        {
            if (store == null) return null;
            Package any = null;
            foreach (Package p in store.OfType(PackageTypes.Device))
            {
                if (!p.IsGeneric || KeyboardZoneId(p) == null) continue;   // Package.IsGeneric: the one reading of "generic"
                if (!string.IsNullOrEmpty(driverId) && p.RequiresDriver == driverId) return p;
                if (any == null && LedMap.LightZonesOf(p) == 0) any = p;
            }
            return any;
        }

        /// <summary>The id of a package's first keyboard zone; null when it has none.</summary>
        public static string KeyboardZoneId(Package p)
        {
            List<object> zones = p != null ? PackageJson.GetArray(p.Manifest, "zones") : null;
            if (zones == null) return null;
            foreach (object o in zones)
            {
                var z = o as Dictionary<string, object>;
                if (z != null && PackageJson.GetString(z, "type") == "keyboard") return PackageJson.GetString(z, "id");
            }
            return null;
        }

        /// <summary>A zone of a device package; null with the reason when the package has no such zone.</summary>
        public static ZoneInfo Zone(Package p, string zoneId, ProgramLimits limits, out string error)
        {
            error = null;
            if (p == null) { error = "the package is not there"; return null; }
            Dictionary<string, object> z = KeyboardLayout.FindZone(p, zoneId);
            if (z == null) { error = p.Id + " has no zone '" + zoneId + "'"; return null; }
            string type = PackageJson.GetString(z, "type") ?? "";
            string name = PackageJson.GetString(z, "name") ?? "";
            double w = 1, h = 1;
            List<object> size = PackageJson.GetArray(z, "size");
            if (size != null && size.Count == 2) { PackageJson.TryNumber(size[0], out w); PackageJson.TryNumber(size[1], out h); }
            int rows, columns;
            switch (type)
            {
                case "keyboard":
                    {
                        KeyboardLayout layout = KeyboardLayout.FromPackage(p, zoneId, out error);
                        if (layout == null) return null;
                        // the key rows: the zone's "rows", else as many as its keys use (the height rounded down left a
                        // 5.7 key units high keyboard's sixth row out) - within the rules' limit either way: the effects
                        // make arrays of them
                        if (!PackageJson.TryInt(PackageJson.Get(z, "rows"), out rows) || rows < 1)
                        {
                            rows = 1;
                            foreach (KeyDef k in layout.Keys) rows = Math.Max(rows, k.Row + 1);
                            foreach (KeyDef k in layout.VirtualKeys) rows = Math.Max(rows, k.Row + 1);
                        }
                        rows = Math.Min(rows, PackageValidator.MaxKeyboardHeight);
                        return new ZoneInfo(zoneId, ZoneType.Keyboard, layout.Leds(), layout.TotalW, layout.TotalH, rows, 0, limits, layout, name, p);
                    }
                case "strip":
                    return new ZoneInfo(zoneId, ZoneType.Strip, LineLeds(PackageJson.GetArray(z, "leds"), w, h), w, h, 1, 0, limits, null, name, p);
                case "point":
                    {
                        List<object> leds = PackageJson.GetArray(z, "leds");
                        int id = 0;
                        if (leds != null && leds.Count > 0)
                        {
                            var d = leds[0] as Dictionary<string, object>;
                            PackageJson.TryInt(d != null ? PackageJson.Get(d, "led") : leds[0], out id);
                        }
                        var lp = new LedPoint();
                        lp.Id = id;
                        lp.X = 0.5f; lp.Y = 0.5f; lp.PY = 0.5f;
                        return new ZoneInfo(zoneId, ZoneType.Point, new[] { lp }, w, h, 1, 0, limits, null, name, p);
                    }
                case "matrix":
                    if (!PackageJson.TryInt(PackageJson.Get(z, "rows"), out rows) || rows < 1) rows = Math.Max(1, (int)Math.Round(h));
                    if (!PackageJson.TryInt(PackageJson.Get(z, "columns"), out columns) || columns < 1) columns = Math.Max(1, (int)Math.Round(w));
                    return new ZoneInfo(zoneId, ZoneType.Matrix, GridLeds(PackageJson.GetArray(z, "leds"), w, h, rows, columns), w, h, rows, columns, limits, null, name, p);
                default:
                    error = p.Id + ": the zone '" + zoneId + "' has the type \"" + type + "\"";
                    return null;
            }
        }

        /// <summary>
        /// A zone's own entry in its device package, found by the id the package gives it
        /// (ZoneIds.PackageZoneId: a second zone of one id, "keyboard#2", is the package's "keyboard"); null for a zone
        /// made in code or one its package does not have. The lookups below asked for the app's id as it was, and a second
        /// zone of one id found nothing: a second logo was drawn as a lamp, a second keyboard got no color
        /// correction, a second bar one square per LED and no place beside the keyboard.
        /// </summary>
        static Dictionary<string, object> PackageZone(ZoneInfo zone)
        {
            return zone != null && zone.Package != null ? KeyboardLayout.FindZone(zone.Package, ZoneIds.PackageZoneId(zone.Id)) : null;
        }

        /// <summary>The picture a zone's package gives it ("image": a keyboard's render, a lid's emblem), or null.</summary>
        public static byte[] ReadImage(ZoneInfo zone) { return ReadZoneFile(zone, "image"); }

        /// <summary>The drawing a zone's package gives it ("drawing": a lid logo's, LogoDrawingData), or null.</summary>
        public static byte[] ReadDrawing(ZoneInfo zone) { return ReadZoneFile(zone, "drawing"); }

        static byte[] ReadZoneFile(ZoneInfo zone, string field)
        {
            if (zone == null || zone.Package == null) return null;
            Dictionary<string, object> z = PackageZone(zone);
            string file = z != null ? PackageJson.GetString(z, field) : null;
            return string.IsNullOrEmpty(file) ? null : zone.Package.ReadFile(file);
        }

        /// <summary>A point's picture lights its saturated pixels (a colored emblem): the default.</summary>
        const string LightsColorful = "colorful";
        /// <summary>A point's picture lights its bright pixels (a white or light logo).</summary>
        public const string LightsLight = "light";

        /// <summary>
        /// Which pixels of a point zone's picture light up in the LED's color - the zone's "lights" in its
        /// package: LightsLight, else LightsColorful (also for a zone without the word, or without a package). Until
        /// then the logo view knew one recipe, the MSI emblem's (only saturated pixels light): a white logo never lit.
        /// </summary>
        public static string PictureLights(ZoneInfo zone)
        {
            if (zone == null || zone.Package == null) return LightsColorful;
            Dictionary<string, object> z = PackageZone(zone);
            return z != null && PackageJson.GetString(z, "lights") == LightsLight ? LightsLight : LightsColorful;
        }

        /// <summary>Where a point's picture sits on the lid and how high it is ("lid", shares of the lid); false: the package does not say.</summary>
        public static bool LidPlace(ZoneInfo zone, out double x, out double y, out double height)
        {
            x = y = height = 0;
            Dictionary<string, object> z = PackageZone(zone);
            return z != null && PackageValidator.LidPlace(z, out x, out y, out height);
        }

        /// <summary>The zone's "look" in its package ("smooth", PackageValidator.LookTouchPad), or null: a strip's squares, a point's lamp or lid.</summary>
        public static string Look(ZoneInfo zone)
        {
            Dictionary<string, object> z = PackageZone(zone);
            return z != null ? PackageJson.GetString(z, "look") : null;
        }

        /// <summary>The heights of the lit lines above a smooth strip ("slats", 0..1 from the left); empty where it has none.</summary>
        public static float[] Slats(ZoneInfo zone)
        {
            Dictionary<string, object> z = PackageZone(zone);
            List<object> list = z != null ? PackageJson.GetArray(z, "slats") : null;
            if (list == null) return new float[0];
            return list.ConvertAll(o => { double v; return PackageJson.TryNumber(o, out v) ? (float)Math.Max(0, Math.Min(1, v)) : 0f; }).ToArray();
        }

        /// <summary>A strip's "edge" that runs along the laptop's front edge (PackageValidator.StripEdges).</summary>
        const string EdgeFront = "front";

        /// <summary>
        /// A strip that runs along the laptop's front edge - below the keyboard, as the
        /// laptop is seen from above - says so in its device package ("edge": "front"; the reference machine's RGB Matrix
        /// Bar). An effect the keyboard and such a strip both play with the same settings is then one picture across both,
        /// the strip a row below the keyboard (DeckScenes). false for any other zone, for a strip without the word and for a
        /// zone made in code.
        /// </summary>
        public static bool OnFrontEdge(ZoneInfo zone)
        {
            if (zone == null || zone.Package == null || zone.Type != ZoneType.Strip) return false;
            Dictionary<string, object> z = PackageZone(zone);
            return z != null && PackageJson.GetString(z, "edge") == EdgeFront;
        }

        /// <summary>A strip's LEDs: plain ids evenly spaced from end to end (e.g. the reference bar), objects placed where they say.</summary>
        static LedPoint[] LineLeds(List<object> leds, double w, double h)
        {
            if (leds == null) return new LedPoint[0];
            int count = leds.Count;
            var pts = new LedPoint[count];
            for (int i = 0; i < count; i++)
            {
                var lp = new LedPoint();
                var d = leds[i] as Dictionary<string, object>;
                int id;
                PackageJson.TryInt(d != null ? PackageJson.Get(d, "led") : leds[i], out id);
                lp.Id = id;
                double x, y;
                if (d != null && PackageJson.TryNumber(PackageJson.Get(d, "x"), out x)) lp.X = (float)(x / w);
                else lp.X = count > 1 ? (float)i / (count - 1) : 0.5f;   // even steps over 0..1
                if (d != null && PackageJson.TryNumber(PackageJson.Get(d, "y"), out y)) { lp.PY = (float)(y / h); lp.Y = lp.PY; }
                else { lp.Y = 0.5f; lp.PY = 0.5f; }
                pts[i] = lp;
            }
            return pts;
        }

        /// <summary>
        /// A matrix's LEDs. Plain ids fill the grid row by row from the top left, each LED in the middle of its cell
        /// (null = a cell without a LED); an object {led, x, y, row} sits at its x / y in the zone's size, its row
        /// from "row" or the grid row y falls in. In the order of the list (the order of the frame).
        /// </summary>
        static LedPoint[] GridLeds(List<object> leds, double w, double h, int rows, int columns)
        {
            var pts = new List<LedPoint>();
            if (leds == null) return pts.ToArray();
            for (int i = 0; i < leds.Count; i++)
            {
                if (leds[i] == null) continue;   // a hole in the grid
                var lp = new LedPoint();
                var d = leds[i] as Dictionary<string, object>;
                int id, row;
                PackageJson.TryInt(d != null ? PackageJson.Get(d, "led") : leds[i], out id);
                lp.Id = id;
                if (d == null)
                {
                    int r = i / columns, c = i % columns;
                    lp.X = (float)((c + 0.5) / columns);
                    lp.PY = (float)((r + 0.5) / rows);
                    lp.Row = r;
                }
                else
                {
                    double x = 0, y = 0;
                    PackageJson.TryNumber(PackageJson.Get(d, "x"), out x);
                    PackageJson.TryNumber(PackageJson.Get(d, "y"), out y);
                    lp.X = (float)(x / w);
                    lp.PY = (float)(y / h);
                    lp.Row = Math.Max(0, Math.Min(rows - 1, PackageJson.TryInt(PackageJson.Get(d, "row"), out row) ? row : (int)Math.Floor(y / h * rows)));   // one of the grid's rows
                }
                lp.Y = lp.PY;
                pts.Add(lp);
            }
            return pts.ToArray();
        }

        /// <summary>
        /// The color correction a zone's device package gives its LEDs ("colorCorrection": {r, g, b}, each
        /// AppSettings.GainMin..1, a missing channel 1) - its maker's values, e.g. the reference machine's keyboard: 0.4, 0.63, 1 -, or null when it
        /// gives none. One package is several laptops' keyboard, and its maker's values can differ between them: an
        /// entry of "colorCorrectionOn" that names this laptop or controller comes first. The zone's first correction, when the app first shows it (AppSettings.SeeZone), and what a double-click
        /// on one of the zone's gain sliders brings back (SettingsPage.GainRange).
        /// </summary>
        public static ZoneGain DefaultGain(ZoneInfo zone)
        {
            if (zone == null || zone.Package == null) return null;
            Dictionary<string, object> z = PackageZone(zone);
            Dictionary<string, object> cc = z != null ? PackageJson.GetObject(z, "colorCorrection") : null;
            List<object> others = z != null ? PackageJson.GetArray(z, "colorCorrectionOn") : null;
            if (others != null)
                foreach (object o in others)
                {
                    var other = o as Dictionary<string, object>;
                    if (!Recognition.Names(other, zone.Laptop, zone.Controller)) continue;
                    cc = other;
                    break;
                }
            if (cc == null) return null;
            var g = new ZoneGain();
            double v;
            if (PackageJson.TryNumber(PackageJson.Get(cc, "r"), out v)) g.R = Math.Max(AppSettings.GainMin, Math.Min(1, v));
            if (PackageJson.TryNumber(PackageJson.Get(cc, "g"), out v)) g.G = Math.Max(AppSettings.GainMin, Math.Min(1, v));
            if (PackageJson.TryNumber(PackageJson.Get(cc, "b"), out v)) g.B = Math.Max(AppSettings.GainMin, Math.Min(1, v));
            return g;
        }

        /// <summary>
        /// The lowest level of a color, of 255, that lights this zone's LEDs at all ("dimmest": 5 on the reference
        /// keyboard, 22 on its bar); 0 where its package names none. The brightness ends there instead of below it (Dimmer).
        /// </summary>
        public static int Dimmest(ZoneInfo zone)
        {
            if (zone == null || zone.Package == null) return 0;
            Dictionary<string, object> z = PackageZone(zone);
            int level;
            return z != null && PackageJson.TryInt(PackageJson.Get(z, "dimmest"), out level) && level >= 1 && level <= PackageValidator.MaxDimmest ? level : 0;
        }

        /// <summary>
        /// The one color this zone's lights have by themselves ("fixedColor": a keyboard with a white light), R G B; null
        /// for lights whose color can be chosen. Such a zone has no layers and no effects: it is lit or dark, brighter or darker.
        /// </summary>
        public static int[] FixedColor(ZoneInfo zone)
        {
            Dictionary<string, object> z = PackageZone(zone);
            string hex = z != null ? PackageJson.GetString(z, "fixedColor") : null;
            return hex != null ? EffectParams.ParseHex(hex) : null;
        }

        /// <summary>
        /// How many squares a strip's view shows for each LED ("segments": e.g. 3 stacked squares per LED on the reference
        /// machine's bar; default 1). Back in the place of "cells", a grid of 78 columns over the
        /// bar's 52 LEDs - the glass in front of them: the user wants the view to show a column per LED.
        /// </summary>
        public static int Segments(ZoneInfo zone)
        {
            if (zone == null || zone.Package == null) return 1;
            Dictionary<string, object> z = PackageZone(zone);
            int s;
            return z != null && PackageJson.TryInt(PackageJson.Get(z, "segments"), out s) && s >= 1 && s <= PackageValidator.MaxStripSegments ? s : 1;
        }

        /// <summary>
        /// How much of the step from one square of a strip's view
        /// to the next is square, the rest the gap ("squareSize": 0.625 on the reference machine's bar, as its glass looks);
        /// 0.78 where its package says nothing - the look every strip had.
        /// </summary>
        public static double SquareSize(ZoneInfo zone)
        {
            const double usual = 1 / 1.28;
            if (zone == null || zone.Package == null) return usual;
            Dictionary<string, object> z = PackageZone(zone);
            double s;
            return z != null && PackageJson.TryNumber(PackageJson.Get(z, "squareSize"), out s) && s >= PackageValidator.MinSquareSize && s <= PackageValidator.MaxSquareSize ? s : usual;
        }
    }
}
