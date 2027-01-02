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
using System.Text;
using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// One light of a zone that the LED mapping tool (Settings › Developers) is making: a key of a keyboard, a cell of a
    /// strip or of a matrix, the one light of a point. Its place in the zone's
    /// units, the LED id found for it (-1 = none yet) and, for a key, what the package says about the key itself.
    /// </summary>
    public sealed class MapSlot
    {
        /// <summary>The controller's LED id of this light; -1 = not found yet (a key without one is saved as a key without a LED).</summary>
        public int Led = -1;
        /// <summary>A key: its HID usage code - the physical key, which scan codes lead to; 0 = not known.</summary>
        public int Usage;
        /// <summary>
        /// A key: its printed legend in English ("Esc", "F1"), shown where the key layout the views label keys with has
        /// no character for it (KeyLabels).
        /// </summary>
        public string Label = "";
        /// <summary>The place and the size in the zone's units (a keyboard: key units, a letter key is 1 wide; a strip or a matrix: a cell is 1 × 1).</summary>
        public double X, Y, W = 1, H = 1;
        /// <summary>A key: its logical row (row based effects); a matrix cell: its grid row.</summary>
        public int Row;
        /// <summary>A matrix cell: its grid column.</summary>
        public int Column;
        /// <summary>A key: its group for the selection presets ("main", "fkeys", "arrows", "numpad", "nav").</summary>
        public string Group = "main";
        /// <summary>A key: what its own little indicator LED shows (KeyIndicators), carried over from the package it came from; null = none.</summary>
        public string Indicator;
        /// <summary>A key: its indicator LED's colors ("indicatorColor"), carried over; null = none. Immutable: a copy may share it.</summary>
        public IndicatorLight IndicatorLight;
        /// <summary>A key: what it switches with Fn (KeyFunctions: "touchpad", "performanceMode"), carried over; null = none.</summary>
        public string Fn;
        /// <summary>A key: its cap in the zone's picture (x, y, w, h in pixels), carried over from the package it came from; null = none.</summary>
        public int[] Photo;
        /// <summary>
        /// A light of a strip or a matrix the package placed itself ({led, x, y}): its place in the package's
        /// units (MapZone.PlacedWidth / PlacedHeight) - NaN = none -, the grid row the package named for it (-1 = none)
        /// and its place in the package's list (the frame's order; -1 = none).
        /// </summary>
        public double PlaceX = double.NaN, PlaceY = double.NaN;
        public int PlaceRow = -1, PlaceIndex = -1;
        /// <summary>
        /// A key of a keyboard with a drawing: the code its cap has in the drawing (the drawing's
        /// "key") and the key's place and size (x, y, w, h) when the map was made, carried over from the package; 0 / null =
        /// none (a key added in the tool). A key that keeps its code, place and size keeps its drawn cap; one added,
        /// re-coded, moved or resized gets a plain cap at its place (LedMap.DrawingOf).
        /// </summary>
        public int DrawnKey;
        public double[] DrawnPlace;

        /// <summary>The place a package gave a light, carried with its LED id when a strip or a matrix is made anew (SetStrip, SetGrid).</summary>
        internal void TakePlaceOf(MapSlot from)
        {
            PlaceX = from.PlaceX; PlaceY = from.PlaceY; PlaceRow = from.PlaceRow; PlaceIndex = from.PlaceIndex;
        }

        public bool HasLed { get { return Led >= 0; } }
        public double CenterX { get { return X + W / 2.0; } }
        public double CenterY { get { return Y + H / 2.0; } }

        public MapSlot Clone()
        {
            var s = (MapSlot)MemberwiseClone();
            if (Photo != null) s.Photo = (int[])Photo.Clone();
            if (DrawnPlace != null) s.DrawnPlace = (double[])DrawnPlace.Clone();
            return s;
        }
    }

    /// <summary>
    /// A zone the LED mapping tool is making: its id, its type and its lights (MapSlot). A keyboard is a set of keys
    /// placed freely; a strip is a row of cells from its left end; a matrix is a grid of cells, row by row from the
    /// top left; a point is one light. What the zone had in the package it came from and the tool does not edit - a
    /// picture, a color correction, the strip's look - is carried over as it was.
    /// </summary>
    public sealed class MapZone
    {
        public string Id = "", Name = "";
        public ZoneType Type = ZoneType.Keyboard;
        /// <summary>
        /// The lights: a keyboard's keys (in the package's order, which is the zone's LED order; the keys found later
        /// come last), a strip's cells from the left end, a matrix's cells row by row from the top left, a point's one light.
        /// </summary>
        public readonly List<MapSlot> Slots = new List<MapSlot>();
        /// <summary>
        /// A strip: its lights (Rows is 1); a matrix: its grid; a keyboard: Rows is the key rows its package gives it
        /// ("rows"; 0 = none - a template's are not the new keyboard's), which the package keeps while its keys use no more
        /// (saving wrote the rows the keys use, so a package of 7 rows whose keys use 6 lost one).
        /// </summary>
        public int Columns = 1, Rows = 1;
        /// <summary>The size the package it came from gives the zone, in its units (a keyboard's caps may reach a little out of it); 0 = none.</summary>
        public double Width, Height;
        /// <summary>A keyboard: the LEDs of a key sit at its logical row's centre ("snapRows"), carried over.</summary>
        public bool SnapRows;
        /// <summary>The zone's picture, carried over from the package it came from: its file name, its bytes and its size; null = none.</summary>
        public string ImageFile;
        public byte[] Image;
        public int ImageWidth, ImageHeight;
        /// <summary>
        /// A keyboard's or a lid logo's drawing file (its look as vectors), carried over with its bytes as the picture
        /// is: the zone's "drawing" field travels in Extra, the file in the package's files; null = none.
        /// </summary>
        public string DrawingFile;
        public byte[] Drawing;
        /// <summary>
        /// The drawing's keys that were keys of the zone when the map was made (by code): a key
        /// of them that the zone no longer keeps as it was leaves the drawing; the drawing's other keys - drawn keys the zone
        /// does not have, which the format allows (drawn shaded) - stay as they are.
        /// </summary>
        public HashSet<int> DrawnCodes = new HashSet<int>();
        /// <summary>The color correction the package gives the zone's LEDs ({r, g, b}), carried over; null = none.</summary>
        public Dictionary<string, object> ColorCorrection;
        /// <summary>
        /// The zone's fields the tool does not edit - its "names", its "words", any field a later format adds -,
        /// carried over as they are. Until then the tool left them out when it saved the package again.
        /// A strip's look - its "segments", the squares its view shows per light - is one of them: it holds for
        /// any number of lights, so it comes back as it went.
        /// </summary>
        public Dictionary<string, object> Extra = new Dictionary<string, object>(StringComparer.Ordinal);

        /// <summary>
        /// A keyboard's print - the layout its keys are printed in (the package's "print", carried in
        /// Extra) -, "" = none: the mapping tool labels the keys in it as every keyboard view does.
        /// </summary>
        public string Print { get { return PackageJson.GetString(Extra, "print") ?? ""; } }
        /// <summary>
        /// A zone keyboard's light zones - its package's "lightZones", carried in Extra: one LED colors every key
        /// of a zone, so the keys of a zone share its LED id (the finder gives it to every key that lit) -; 0 for a
        /// keyboard with a LED per key, and for any other zone.
        /// </summary>
        public int LightZones
        {
            get { int n; return Type == ZoneType.Keyboard && PackageJson.TryInt(PackageJson.Get(Extra, "lightZones"), out n) && n > 0 ? n : 0; }
            // the tool sets it: until then a zone keyboard could be mapped from a design of as many zones alone, and
            // one of three zones not at all. A double, as every number of a package that was read: an int there is none (TryNumber)
            set { if (value > 0) Extra["lightZones"] = (double)value; else Extra.Remove("lightZones"); }
        }
        /// <summary>
        /// The package placed the zone's lights one by one ({led, x, y}) - a ring of LEDs, a zone keyboard -
        /// instead of listing plain ids: each light keeps its place (MapSlot.PlaceX / PlaceY) in the package's size
        /// (PlacedWidth / PlacedHeight) and the package's order while the strip keeps its number of lights (PlacedCount)
        /// and the matrix its grid (PlacedColumns × PlacedRows) - KeepsPlaces. Until then a placed strip came back straight,
        /// in the order of x, and a placed matrix snapped to its cells.
        /// </summary>
        public bool Placed;
        public int PlacedCount, PlacedColumns, PlacedRows;
        public double PlacedWidth, PlacedHeight;
        /// <summary>
        /// A matrix whose package puts two lights into one cell of its grid: the tool's grid cannot hold them,
        /// so the zone's list is written back as the package has it (the tool shows one light per cell). null = none.
        /// </summary>
        public List<object> RawLeds;

        public MapZone Clone()
        {
            var z = new MapZone();
            z.Id = Id; z.Name = Name; z.Type = Type;
            foreach (MapSlot s in Slots) z.Slots.Add(s.Clone());
            z.Columns = Columns; z.Rows = Rows; z.Width = Width; z.Height = Height;
            z.SnapRows = SnapRows;
            z.ImageFile = ImageFile; z.Image = Image; z.ImageWidth = ImageWidth; z.ImageHeight = ImageHeight;   // the picture's bytes are never changed: shared
            z.DrawingFile = DrawingFile; z.Drawing = Drawing;   // the drawing's too
            z.DrawnCodes = new HashSet<int>(DrawnCodes);
            if (ColorCorrection != null) z.ColorCorrection = new Dictionary<string, object>(ColorCorrection);
            z.Extra = new Dictionary<string, object>(Extra, StringComparer.Ordinal);
            z.Placed = Placed; z.PlacedCount = PlacedCount; z.PlacedColumns = PlacedColumns; z.PlacedRows = PlacedRows;
            z.PlacedWidth = PlacedWidth; z.PlacedHeight = PlacedHeight;
            if (RawLeds != null) z.RawLeds = new List<object>(RawLeds);
            return z;
        }

        /// <summary>
        /// The zone is saved with the places its package gave its lights: it was placed, a strip still has as
        /// many lights and a matrix the same grid, and every light with a LED id has a place.
        /// </summary>
        public bool KeepsPlaces
        {
            get
            {
                if (!Placed || Slots.Count == 0) return false;
                if (Type == ZoneType.Strip && Slots.Count != PlacedCount) return false;
                if (Type == ZoneType.Matrix && (Columns != PlacedColumns || Rows != PlacedRows)) return false;
                foreach (MapSlot s in Slots) if (s.HasLed && double.IsNaN(s.PlaceX)) return false;
                return true;
            }
        }

        /// <summary>How many of its lights have a LED id.</summary>
        public int LedCount
        {
            get { int n = 0; foreach (MapSlot s in Slots) if (s.HasLed) n++; return n; }
        }

        /// <summary>How many LEDs its lights have, each id once: a zone keyboard's zones found so far (LedCount counts its keys), any other zone's lights with an id.</summary>
        public int DistinctLedCount
        {
            get { var ids = new HashSet<int>(); foreach (MapSlot s in Slots) if (s.HasLed) ids.Add(s.Led); return ids.Count; }
        }

        /// <summary>
        /// The pairs of a keyboard's keys that cover each other, by the package rules' own test
        /// (PackageValidator.KeysOverlap) and among the keys the package will have - the ones with a LED id or a key code
        /// (KeyboardManifest leaves the others out) -, so that what the mapping tool marks while a key is moved is exactly
        /// what Check and the saving refuse. Empty for a zone that is not a keyboard.
        /// </summary>
        public List<MapSlot[]> OverlappingKeys()
        {
            var pairs = new List<MapSlot[]>();
            if (Type != ZoneType.Keyboard) return pairs;
            List<MapSlot> saved = SavedKeys();
            for (int a = 0; a < saved.Count; a++)
                for (int b = a + 1; b < saved.Count; b++)
                {
                    MapSlot p = saved[a], q = saved[b];
                    if (PackageValidator.KeysOverlap(p.X, p.Y, p.W, p.H, q.X, q.Y, q.W, q.H)) pairs.Add(new[] { p, q });
                }
            return pairs;
        }

        /// <summary>
        /// A keyboard's keys the package will have: the ones with a LED id, and the ones without that have a key code (a
        /// place for key presses); the others are left out. The one copy of the rule: the saving, the
        /// overlap marks, the picture's fit and the drawing's keys each wrote it out.
        /// </summary>
        internal List<MapSlot> SavedKeys()
        {
            var saved = new List<MapSlot>();
            foreach (MapSlot s in Slots) if (s.HasLed || (s.Usage >= 1 && s.Usage <= 255)) saved.Add(s);
            return saved;
        }

        /// <summary>The light that has this LED id, or null.</summary>
        public MapSlot SlotWithLed(int led)
        {
            if (led < 0) return null;
            foreach (MapSlot s in Slots) if (s.Led == led) return s;
            return null;
        }

        /// <summary>
        /// A strip of count lights: the cells from the left end, each 1 × 1. The ids the cells had stay with their
        /// places (a longer strip adds cells without an id at the right end, a shorter one drops the last ones).
        /// 0 = an empty strip, the way a strip is found: the finder adds its lights one by one (AppendLight).
        /// </summary>
        public void SetStrip(int count)
        {
            count = Math.Max(0, Math.Min(LedMap.MaxLights, count));
            var old = new List<MapSlot>(Slots);
            Slots.Clear();
            for (int i = 0; i < count; i++)
            {
                MapSlot s = StripCell(i, i < old.Count ? old[i].Led : -1);
                if (i < old.Count) s.TakePlaceOf(old[i]);   // a light keeps its place (a placed strip)
                Slots.Add(s);
            }
            Columns = count; Rows = 1;
            Width = Math.Max(1, count); Height = 1;
        }

        static MapSlot StripCell(int index, int led)
        {
            var s = new MapSlot();
            s.X = index; s.Y = 0; s.W = 1; s.H = 1; s.Column = index;
            s.Led = led;
            return s;
        }

        /// <summary>
        /// A strip found light by light: one more light at its right end, with this LED id (the finder lit it and it
        /// was on the strip). The strip's length is what the finder found - nobody has to count the LEDs behind the
        /// bar's diffuser. Returns the new light, or null when the strip has MaxLights already (nothing added).
        /// </summary>
        public MapSlot AppendLight(int led)
        {
            if (Slots.Count >= LedMap.MaxLights) return null;   // the cap SetStrip and SetGrid keep
            MapSlot s = StripCell(Slots.Count, led);
            Slots.Add(s);
            Columns = Slots.Count; Rows = 1;
            Width = Math.Max(1, Slots.Count); Height = 1;
            return s;
        }

        /// <summary>A strip: the ids in the opposite order (the light ran from the right end to the left one).</summary>
        public void ReverseIds()
        {
            var ids = new List<int>();
            foreach (MapSlot s in Slots) ids.Add(s.Led);
            ids.Reverse();
            for (int i = 0; i < Slots.Count; i++) Slots[i].Led = ids[i];
        }

        /// <summary>A strip: the id of light from moves to light to; the ids between them move one place towards from.</summary>
        public void MoveId(int from, int to)
        {
            if (from < 0 || from >= Slots.Count || to < 0 || to >= Slots.Count || from == to) return;
            var ids = new List<int>();
            foreach (MapSlot s in Slots) ids.Add(s.Led);
            int id = ids[from];
            ids.RemoveAt(from);
            ids.Insert(to, id);
            for (int i = 0; i < Slots.Count; i++) Slots[i].Led = ids[i];
        }

        /// <summary>A strip: the light at index is taken out (a LED added by mistake); the ones after it move one place to the left.</summary>
        public void RemoveLight(int index)
        {
            if (index < 0 || index >= Slots.Count) return;
            var ids = new List<int>();
            foreach (MapSlot s in Slots) ids.Add(s.Led);
            ids.RemoveAt(index);
            SetStrip(0);
            foreach (int id in ids) AppendLight(id);
        }

        /// <summary>
        /// A matrix of columns × rows cells, row by row from the top left; the ids stay with their cells (column, row), and
        /// with them the places the package gave them: a placed matrix resized away and back keeps
        /// its places (KeepsPlaces), as a strip does - the cells were made anew with their ids only.
        /// The grid keeps the package rules' limits: a side of at most MaxGridSide cells, MaxLights cells in all.
        /// </summary>
        public void SetGrid(int columns, int rows)
        {
            columns = Math.Max(1, Math.Min(PackageValidator.MaxGridSide, columns));
            rows = Math.Max(1, Math.Min(Math.Min(PackageValidator.MaxGridSide, LedMap.MaxLights / columns), rows));
            var cells = new Dictionary<long, MapSlot>();
            foreach (MapSlot s in Slots) cells[((long)s.Row << 32) | (uint)s.Column] = s;
            Slots.Clear();
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < columns; c++)
                {
                    var s = new MapSlot();
                    s.X = c; s.Y = r; s.W = 1; s.H = 1; s.Column = c; s.Row = r;
                    MapSlot was;
                    if (cells.TryGetValue(((long)r << 32) | (uint)c, out was)) { s.Led = was.Led; s.TakePlaceOf(was); }
                    Slots.Add(s);
                }
            Columns = columns; Rows = rows;
            Width = columns; Height = rows;
        }

        /// <summary>
        /// Gives the lights ids one after another in their order (a strip from its left end, a matrix row by row):
        /// first, first + step, … An id that would leave 0..MaxLedId ends it there. Returns how many were given.
        /// </summary>
        public int FillIds(int first, int step)
        {
            int n = 0, id = first;
            foreach (MapSlot s in Slots)
            {
                if (id < 0 || id > PackageValidator.MaxLedId) break;
                s.Led = id;
                id += step;
                n++;
            }
            return n;
        }

        /// <summary>The zone's lights with a LED id in their order (what the package's LED order will be).</summary>
        public List<int> LedIds()
        {
            var ids = new List<int>();
            foreach (MapSlot s in Slots) if (s.HasLed) ids.Add(s.Led);
            return ids;
        }
    }

    /// <summary>
    /// What the LED mapping tool makes: a device package for one controller - its zones and their lights
    /// with the LED ids found for them, the driver it needs, and the machines it names (the board code and the product
    /// name of the laptop it was made on). It can start from a device package (FromPackage: its zones, ids and places)
    /// and gives package.json (ToManifest) and the package's files (Files) back - a picture it came with included.
    /// Problems says in plain sentences what is still missing before it can be saved; the package rules themselves
    /// are the validator's. Pure: nothing here talks to a device or writes a file.
    /// </summary>
    public sealed class LedMap
    {
        /// <summary>
        /// The most lights a zone of the tool may have (a strip, a matrix; a keyboard's keys): the package rules' own limit
        /// (it was 1024, and a package's strip of more LEDs - which the rules allow - came into
        /// the tool cut short, an index error on the way; saved again, its last LEDs would have been gone).
        /// </summary>
        public const int MaxLights = PackageValidator.MaxZoneLeds;

        public string PackageId = "", Name = "", Version = "1.0.0", Description = "";
        string Author = "";   // carried over from a package that is not built in (the tool does not edit it); a map that starts from one of the app's is the work of whoever makes it, and names nobody
        /// <summary>
        /// "design" for a design only (Package.IsDesign: no LED ids, no driver yet), "" for a package to use.
        /// The tool makes finished packages: a map read from a design is written without it once its LEDs are found.
        /// </summary>
        public string Status = "";
        /// <summary>The "names" the package gives itself in other languages ({ "tr": … }), carried over; null = none.</summary>
        Dictionary<string, object> Names;
        /// <summary>The light driver the package needs ("steelseries-klc") and the version it was made with.</summary>
        public string DriverId = "", DriverMinVersion = "1.0.0";
        /// <summary>The board codes and product names the package names (recognition: board 3 points, product 2).</summary>
        public readonly List<string> Boards = new List<string>();
        public readonly List<string> Products = new List<string>();
        public readonly List<MapZone> Zones = new List<MapZone>();
        /// <summary>The check LEDs of the package it came from ("keyboard:0x29"); the ones still there are kept, else the tool chooses.</summary>
        public readonly List<string> Check = new List<string>();
        /// <summary>
        /// The package's fields the tool does not edit - "families", "formerly", "$schema", any field a later
        /// format adds -, carried over as they are. Until then the tool left them out when it saved the package again.
        /// "generic" is not carried: the tool makes a package for this laptop, which names it (a generic package names none).
        /// </summary>
        readonly Dictionary<string, object> Extra = new Dictionary<string, object>(StringComparer.Ordinal);

        /// <summary>The package fields the tool edits itself (FromPackage / ToManifest) - every other one is Extra.</summary>
        static readonly string[] OwnPackageFields = { "id", "type", "status", "name", "names", "version", "author", "requires", "boards", "products", "description", "zones", "check", "generic" };

        /// <summary>The zone fields the tool edits itself - every other one is MapZone.Extra.</summary>
        static readonly string[] OwnZoneFields = { "id", "type", "name", "size", "leds", "keys", "virtualKeys", "rows", "columns", "snapRows", "image", "imageSize", "colorCorrection" };

        public LedMap Clone()
        {
            var m = new LedMap();
            m.PackageId = PackageId; m.Name = Name; m.Author = Author; m.Version = Version; m.Description = Description; m.Status = Status;
            if (Names != null) m.Names = new Dictionary<string, object>(Names);
            m.DriverId = DriverId; m.DriverMinVersion = DriverMinVersion;
            m.Boards.AddRange(Boards); m.Products.AddRange(Products); m.Check.AddRange(Check);
            foreach (KeyValuePair<string, object> kv in Extra) m.Extra[kv.Key] = kv.Value;
            foreach (MapZone z in Zones) m.Zones.Add(z.Clone());
            return m;
        }

        /// <summary>The zone with this id, or null.</summary>
        public MapZone Zone(string id)
        {
            foreach (MapZone z in Zones) if (z.Id == id) return z;
            return null;
        }

        /// <summary>No light has this LED id any more (a LED id belongs to one light of the controller).</summary>
        public void ClearLed(int id)
        {
            foreach (MapZone z in Zones) foreach (MapSlot s in z.Slots) if (s.Led == id) s.Led = -1;
        }

        /// <summary>
        /// A light of zone z is about to get this LED id: the other lights that have it lose it (ClearLed) - but
        /// the keys of a zone keyboard's zone, which share their zone's id (MapZone.LightZones): there only the other zones' lights do.
        /// </summary>
        public void TakeLed(MapZone z, int id)
        {
            if (z.LightZones == 0) { ClearLed(id); return; }
            foreach (MapZone other in Zones) if (other != z) foreach (MapSlot s in other.Slots) if (s.Led == id) s.Led = -1;
        }

        /// <summary>
        /// A light of zone z gets this LED id, and the light that had it loses it (TakeLed). On a keyboard that is
        /// one light zone every key without an id gets it too: the one LED is all of theirs.
        /// </summary>
        public void GiveLed(MapZone z, MapSlot s, int id)
        {
            TakeLed(z, id);
            s.Led = id;
            if (z.LightZones == 1) foreach (MapSlot k in z.Slots) if (!k.HasLed) k.Led = id;
        }

        /// <summary>The zone that has this LED id, or null (a LED id belongs to one light of the whole device).</summary>
        public MapZone ZoneWithLed(int led)
        {
            foreach (MapZone z in Zones) if (z.SlotWithLed(led) != null) return z;
            return null;
        }

        // ------------------------------------------------------------------ new zones

        /// <summary>
        /// The id a new zone of a type gets ("keyboard", "bar", "matrix", "logo"): all but "matrix" are standard zone ids
        /// (ZoneIds), whose designs the profiles keep - a matrix shows the bar's (ZoneIds.StandardFor).
        /// </summary>
        static string StandardId(ZoneType type)
        {
            switch (type)
            {
                case ZoneType.Keyboard: return "keyboard";
                case ZoneType.Strip: return "bar";
                case ZoneType.Matrix: return "matrix";
                default: return "logo";
            }
        }

        /// <summary>A zone id no zone of the map has yet: the type's standard id, then "-2", "-3" …</summary>
        public string FreeZoneId(ZoneType type)
        {
            string id = StandardId(type);
            for (int n = 2; Zone(id) != null; n++) id = StandardId(type) + "-" + n.ToString(CultureInfo.InvariantCulture);
            return id;
        }

        /// <summary>
        /// A new zone of a type: a strip of stripLights cells, a matrix of columns × rows cells, a point with its one
        /// light - none with a LED id yet. A keyboard comes from a template (KeyboardFrom).
        /// </summary>
        public static MapZone NewZone(ZoneType type, string id, string name, int stripLights, int columns, int rows)
        {
            var z = new MapZone();
            z.Id = id ?? StandardId(type); z.Name = name ?? ""; z.Type = type;
            switch (type)
            {
                case ZoneType.Strip: z.SetStrip(stripLights); break;
                case ZoneType.Matrix: z.SetGrid(columns, rows); break;
                case ZoneType.Point:
                    {
                        var s = new MapSlot();
                        s.X = 0; s.Y = 0; s.W = 1; s.H = 1;
                        z.Slots.Add(s);
                        z.Width = 1; z.Height = 1;
                        break;
                    }
                default:
                    z.Width = 1; z.Height = 1;
                    break;
            }
            return z;
        }

        /// <summary>
        /// A keyboard zone from the keyboard zone of a device package: its keys with their places, key codes, legends,
        /// rows and groups (and its keys without a LED); keepLeds = with the package's LED ids, else none (an empty
        /// template: the generic full-size keyboard). The picture and the color correction come along only with the
        /// LED ids (a template's keys are moved, their caps would no longer be where the picture has them). null when the
        /// package has no such keyboard zone.
        /// </summary>
        public static MapZone KeyboardFrom(Package p, string zoneId, bool keepLeds)
        {
            string err;
            KeyboardLayout layout = KeyboardLayout.FromPackage(p, zoneId, out err);
            if (layout == null) return null;
            Dictionary<string, object> zd = KeyboardLayout.FindZone(p, zoneId);
            var z = new MapZone();
            z.Id = zoneId; z.Type = ZoneType.Keyboard;
            z.Name = PackageJson.GetString(zd, "name") ?? "";
            z.Width = layout.TotalW; z.Height = layout.TotalH;
            foreach (KeyDef k in layout.Keys) z.Slots.Add(SlotOf(k, keepLeds ? k.Code : -1, keepLeds));
            foreach (KeyDef k in layout.VirtualKeys) z.Slots.Add(SlotOf(k, -1, keepLeds));
            if (keepLeds)
            {
                z.SnapRows = layout.SnapRows;
                if (layout.ImageFile.Length > 0)
                {
                    z.Image = layout.ReadImage();
                    if (z.Image != null) { z.ImageFile = layout.ImageFile; z.ImageWidth = layout.ImageWidth; z.ImageHeight = layout.ImageHeight; }
                }
                if (layout.DrawingFile.Length > 0)
                {
                    z.Drawing = layout.ReadDrawing();
                    if (z.Drawing != null) z.DrawingFile = layout.DrawingFile;
                    // each key's cap in the drawing, by the key's code, and the key's place: a key that
                    // keeps both keeps its cap (DrawingOf)
                    if (z.Drawing != null)
                        foreach (MapSlot s in z.Slots)
                        {
                            if (s.Usage <= 0) continue;
                            s.DrawnKey = s.Usage;
                            s.DrawnPlace = new[] { s.X, s.Y, s.W, s.H };
                            z.DrawnCodes.Add(s.Usage);
                        }
                }
                Dictionary<string, object> cc = PackageJson.GetObject(zd, "colorCorrection");
                if (cc != null) z.ColorCorrection = new Dictionary<string, object>(cc);
            }
            // the key rows the package gives, when the map is that package's (keepLeds): the tool does
            // not edit them, and KeyboardManifest keeps them. (A row count made from the height was set here and read by
            // nothing.) A template's rows are not the new keyboard's: 0, its keys' rows count
            int rows;
            z.Rows = keepLeds && PackageJson.TryInt(PackageJson.Get(zd, "rows"), out rows) && rows > 0 ? rows : 0;
            return z;
        }

        static MapSlot SlotOf(KeyDef k, int led, bool withPhoto)
        {
            var s = new MapSlot();
            s.Led = led; s.Usage = k.Usage; s.Label = k.Label ?? "";
            s.X = k.X; s.Y = k.Y; s.W = k.W; s.H = k.H; s.Row = k.Row;
            s.Group = string.IsNullOrEmpty(k.Group) ? "main" : k.Group;
            s.Indicator = k.Indicator;
            s.IndicatorLight = k.IndicatorLight; s.Fn = k.Fn;   // the tool dropped neither: what it does not edit comes back as it was
            if (withPhoto && k.Photo != null) s.Photo = (int[])k.Photo.Clone();
            return s;
        }

        /// <summary>
        /// A map of a device package: every zone with its lights and their LED ids (a keyboard's picture, a strip's
        /// look, color corrections carried over), the driver, the machines it names and its check LEDs. A strip whose
        /// LEDs all have a place ({led, x} or {led, x, y}) keeps their places and their order (KeepsPlaces); one placed
        /// only in part becomes a straight strip in the order of x.
        /// </summary>
        public static LedMap FromPackage(Package p)
        {
            var m = new LedMap();
            if (p == null) return m;
            m.PackageId = p.Id; m.Name = p.Name; m.Author = p.Source == PackageSource.Embedded ? "" : p.Author; m.Version = p.Version.Length > 0 ? p.Version : "1.0.0"; m.Description = p.Description;
            m.Status = p.IsDesign ? Package.DesignStatus : "";
            Dictionary<string, object> names = PackageJson.GetObject(p.Manifest, "names");
            if (names != null) m.Names = new Dictionary<string, object>(names);
            m.DriverId = p.RequiresDriver; m.DriverMinVersion = p.RequiresMinVersion.Length > 0 ? p.RequiresMinVersion : "1.0.0";
            AddTexts(m.Boards, PackageJson.GetArray(p.Manifest, "boards"));
            AddTexts(m.Products, PackageJson.GetArray(p.Manifest, "products"));
            AddTexts(m.Check, PackageJson.GetArray(p.Manifest, "check"));
            foreach (KeyValuePair<string, object> kv in p.Manifest) if (Array.IndexOf(OwnPackageFields, kv.Key) < 0) m.Extra[kv.Key] = kv.Value;
            List<object> zones = PackageJson.GetArray(p.Manifest, "zones");
            if (zones == null) return m;
            foreach (object o in zones)
            {
                var zd = o as Dictionary<string, object>;
                if (zd == null) continue;
                string id = PackageJson.GetString(zd, "id") ?? "";
                string type = PackageJson.GetString(zd, "type") ?? "";
                MapZone z;
                if (type == "keyboard") z = KeyboardFrom(p, id, true);
                else z = LineZone(p, zd, id, type);
                if (z == null) continue;
                foreach (KeyValuePair<string, object> kv in zd) if (Array.IndexOf(OwnZoneFields, kv.Key) < 0) z.Extra[kv.Key] = kv.Value;
                m.Zones.Add(z);
            }
            return m;
        }

        /// <summary>
        /// How many zones a zone keyboard of a package lights its keys in - its keyboard zone's
        /// "lightZones": one LED colors every key of a zone (MSI's 3-, 4-, 24- and 26-zone keyboards) -, 0 for none: a keyboard
        /// with a LED per key. The LED mapping tool names it in its Start from box and says how such a keyboard is mapped:
        /// zone by zone (until then it could not be, and the tool said to send a list of the zones' keys instead).
        /// </summary>
        public static int LightZonesOf(Package p)
        {
            List<object> zones = p != null ? PackageJson.GetArray(p.Manifest, "zones") : null;
            if (zones == null) return 0;
            foreach (object o in zones)
            {
                int n;
                if (PackageJson.TryInt(PackageJson.Get(o as Dictionary<string, object>, "lightZones"), out n) && n > 0) return n;
            }
            return 0;
        }

        static void AddTexts(List<string> to, List<object> list)
        {
            if (list == null) return;
            foreach (object o in list) { var s = o as string; if (!string.IsNullOrEmpty(s)) to.Add(s); }
        }

        /// <summary>A strip, a matrix or a point zone of a package.</summary>
        static MapZone LineZone(Package p, Dictionary<string, object> zd, string id, string type)
        {
            ZoneType t;
            switch (type)
            {
                case "strip": t = ZoneType.Strip; break;
                case "matrix": t = ZoneType.Matrix; break;
                case "point": t = ZoneType.Point; break;
                default: return null;
            }
            var z = new MapZone();
            z.Id = id; z.Type = t; z.Name = PackageJson.GetString(zd, "name") ?? "";
            List<object> leds = PackageJson.GetArray(zd, "leds") ?? new List<object>();
            double w = 1, h = 1;
            List<object> size = PackageJson.GetArray(zd, "size");
            if (size != null && size.Count == 2) { PackageJson.TryNumber(size[0], out w); PackageJson.TryNumber(size[1], out h); }
            if (t == ZoneType.Strip)
            {
                int count = leds.Count;
                var xs = new double[count];
                var ys = new double[count];
                var ids = new int[count];
                var order = new List<int>(count);
                bool allPlaced = count > 0;
                for (int i = 0; i < count; i++)
                {
                    var d = leds[i] as Dictionary<string, object>;
                    int led; double x, y;
                    if (!PackageJson.TryInt(d != null ? PackageJson.Get(d, "led") : leds[i], out led)) led = -1;
                    if (d == null || !PackageJson.TryNumber(PackageJson.Get(d, "x"), out x)) { x = i; allPlaced = false; }
                    if (d == null || !PackageJson.TryNumber(PackageJson.Get(d, "y"), out y)) y = double.NaN;
                    xs[i] = x; ys[i] = y; ids[i] = led;
                    order.Add(i);
                }
                // every light placed by the package ({led, x} or {led, x, y}: a ring, a zone keyboard):
                // the list's order and the places stay - the order is the frame's, and a ring goes round. Else a plain
                // list is the strip from its left end, and a strip placed only in part is put in the order of x - equal
                // places keep the list's order (the index is carried along: a stable sort in n log n, where looking the
                // index up in every comparison took seconds for a long strip)
                if (!allPlaced) order.Sort(delegate(int a, int b) { int c = xs[a].CompareTo(xs[b]); return c != 0 ? c : a.CompareTo(b); });
                z.SetStrip(Math.Max(1, count));
                for (int i = 0; i < count && i < z.Slots.Count; i++)
                {
                    z.Slots[i].Led = ids[order[i]];
                    if (allPlaced) { z.Slots[i].PlaceX = xs[i]; z.Slots[i].PlaceY = ys[i]; }
                }
                if (allPlaced) { z.Placed = true; z.PlacedCount = count; z.PlacedWidth = w; z.PlacedHeight = h; }
            }
            else if (t == ZoneType.Matrix)
            {
                int rows, columns;
                if (!PackageJson.TryInt(PackageJson.Get(zd, "rows"), out rows) || rows < 1) rows = Math.Max(1, (int)Math.Round(h));
                if (!PackageJson.TryInt(PackageJson.Get(zd, "columns"), out columns) || columns < 1) columns = Math.Max(1, (int)Math.Round(w));
                z.SetGrid(columns, rows);
                bool placed = false, twoInOne = false;
                for (int i = 0; i < leds.Count; i++)
                {
                    if (leds[i] == null) continue;   // a cell without a LED
                    var d = leds[i] as Dictionary<string, object>;
                    int led;
                    if (!PackageJson.TryInt(d != null ? PackageJson.Get(d, "led") : leds[i], out led)) continue;
                    int cell;
                    double x = 0, y = 0;
                    if (d == null) cell = i;
                    else
                    {
                        placed = true;
                        PackageJson.TryNumber(PackageJson.Get(d, "x"), out x);
                        PackageJson.TryNumber(PackageJson.Get(d, "y"), out y);
                        int c = Math.Max(0, Math.Min(columns - 1, (int)Math.Floor(x / w * columns)));
                        int r = Math.Max(0, Math.Min(rows - 1, (int)Math.Floor(y / h * rows)));
                        cell = r * columns + c;
                    }
                    if (cell < 0 || cell >= z.Slots.Count) continue;
                    MapSlot s = z.Slots[cell];
                    if (s.HasLed) twoInOne = true;   // two lights in one cell: the grid cannot hold them (RawLeds)
                    s.Led = led;
                    if (d != null)
                    {
                        // the light keeps its place, its named row and its place in the list (KeepsPlaces)
                        s.PlaceX = x; s.PlaceY = y; s.PlaceIndex = i;
                        int pr;
                        s.PlaceRow = PackageJson.TryInt(PackageJson.Get(d, "row"), out pr) ? pr : -1;
                    }
                }
                // a matrix's list is all plain ids or all placed objects (the package rules)
                if (placed) { z.Placed = true; z.PlacedColumns = columns; z.PlacedRows = rows; z.PlacedWidth = w; z.PlacedHeight = h; }
                if (twoInOne) z.RawLeds = new List<object>(leds);
            }
            else
            {
                z.Slots.Add(new MapSlot());
                z.Width = 1; z.Height = 1;
                int led;
                if (leds.Count > 0)
                {
                    var d = leds[0] as Dictionary<string, object>;
                    if (PackageJson.TryInt(d != null ? PackageJson.Get(d, "led") : leds[0], out led)) z.Slots[0].Led = led;
                }
            }
            // a lid logo's drawing: the field travels in Extra as a keyboard's does, the file with the package's files
            z.DrawingFile = PackageJson.GetString(zd, "drawing");
            if (!string.IsNullOrEmpty(z.DrawingFile)) z.Drawing = p.ReadFile(z.DrawingFile);
            string file = PackageJson.GetString(zd, "image");
            if (!string.IsNullOrEmpty(file))
            {
                byte[] img = p.ReadFile(file);
                if (img != null)
                {
                    z.ImageFile = file; z.Image = img;
                    List<object> isz = PackageJson.GetArray(zd, "imageSize");
                    if (isz != null && isz.Count == 2) { PackageJson.TryInt(isz[0], out z.ImageWidth); PackageJson.TryInt(isz[1], out z.ImageHeight); }
                }
            }
            Dictionary<string, object> cc = PackageJson.GetObject(zd, "colorCorrection");
            if (cc != null) z.ColorCorrection = new Dictionary<string, object>(cc);
            return z;
        }

        // ------------------------------------------------------------------ defaults from the machine

        /// <summary>A text as a package id part: small letters, digits and single dashes ("MS-1A2B" → "ms-1a2b").</summary>
        public static string IdPart(string text)
        {
            var sb = new StringBuilder();
            foreach (char ch in (text ?? "").ToLowerInvariant())
            {
                bool ok = (ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9');
                if (ok) sb.Append(ch);
                else if (sb.Length > 0 && sb[sb.Length - 1] != '-') sb.Append('-');
            }
            return sb.ToString().Trim('-');
        }

        /// <summary>
        /// A package id for the map on a machine: its zones' ids and the board code - "keyboard-ms-1a2b",
        /// "bar-logo-ms-1a2b" -, "custom" in place of a board Windows does not name.
        /// </summary>
        public string SuggestId(MachineIdentity machine)
        {
            var parts = new List<string>();
            foreach (MapZone z in Zones)
            {
                string part = IdPart(z.Id);
                if (part.Length > 0 && !parts.Contains(part) && parts.Count < 3) parts.Add(part);
            }
            if (parts.Count == 0) parts.Add("device");
            string board = IdPart(machine != null ? machine.Board : "");
            string id = string.Join("-", parts.ToArray()) + "-" + (board.Length > 0 ? board : "custom");
            return id.Length > PackageValidator.MaxIdLength ? id.Substring(0, PackageValidator.MaxIdLength).TrimEnd('-') : id;
        }

        /// <summary>A package name for the map on a machine: its zones' names, then the product (or the board): "Per-key keyboard - Prima 16 HX 1ABC".</summary>
        public string SuggestName(MachineIdentity machine)
        {
            var names = new List<string>();
            foreach (MapZone z in Zones) names.Add(z.Name.Trim().Length > 0 ? z.Name.Trim() : z.Id);
            string what = names.Count > 0 ? string.Join(" + ", names.ToArray()) : "Lighting";
            string where = machine == null ? "" : machine.Product.Trim().Length > 0 ? machine.Product.Trim() : machine.Board.Trim();
            return where.Length > 0 ? what + " - " + where : what;
        }

        // ------------------------------------------------------------------ checks

        /// <summary>
        /// What must change before the map can be saved, in plain sentences (empty = nothing), and in notes what the
        /// package will do differently from what the page shows (a picture left out, keys without a LED). The package
        /// rules (docs/guides/device-packages.md, section 4) are checked afterwards on the package itself (the validator;
        /// Validate). Sentences: the tool shows them in the user's language - they were English under
        /// its Turkish headings -, a count by a sentence of its own for one and for more ("1 key of …", "3 keys of …").
        /// keyText names a key as the tool's picture shows it (SlotName), null = by its English legend.
        /// </summary>
        public List<Sentence> Problems(out List<Sentence> notes, Func<MapZone, MapSlot, string> keyText)
        {
            var errors = new List<Sentence>();
            notes = new List<Sentence>();
            if (Zones.Count == 0) { errors.Add(new Sentence("Add a zone first: a keyboard, a strip, a matrix or a point.")); return errors; }
            var zoneIds = new HashSet<string>(StringComparer.Ordinal);
            var owner = new Dictionary<int, Sentence>();
            var ownerZone = new Dictionary<int, MapZone>();   // the zone of a LED id's first light
            foreach (MapZone z in Zones)
            {
                // a key code belongs to one key of a keyboard: of two keys with one code a press
                // reaches the first alone (KeyboardLayout keeps the first), and the rules refuse the package - the Key code
                // box and "Press the key" gave a code another key had without a word
                var codes = new Dictionary<int, Sentence>();
                int slotIndex = 0;
                foreach (MapSlot s in z.Slots)
                {
                    slotIndex++;
                    if (z.Type != ZoneType.Keyboard || s.Usage < 1 || s.Usage > 255) continue;
                    Sentence first;
                    if (codes.TryGetValue(s.Usage, out first)) errors.Add(new Sentence("The key code {0} is on {1} and on {2}: a key code belongs to one key.", Hex(s.Usage), first, SlotName(z, s, slotIndex, keyText, true)));
                    else codes[s.Usage] = SlotName(z, s, slotIndex, keyText, true);
                }
                string zn = "'" + z.Id + "'";
                // the package rules' own test (PackageValidator.IsZoneId), and a sentence that says
                // what is wrong: a zone id too long was told it had letters it may not have
                if (!PackageValidator.IsZoneId(z.Id))
                    errors.Add(z.Id != null && z.Id.Length > PackageValidator.MaxZoneIdLength
                               ? new Sentence("The zone id {0} is at most {1} characters long.", zn, PackageValidator.MaxZoneIdLength)
                               : new Sentence("The zone id {0} may have only small letters, digits and dashes (\"keyboard\", \"bar\").", zn));
                else if (!zoneIds.Add(z.Id)) errors.Add(new Sentence("Two zones have the id {0}.", zn));
                if (z.LedCount == 0) { errors.Add(new Sentence("The zone {0} has no LED yet: find its LEDs, or remove the zone.", zn)); continue; }
                int index = 0, noLed = 0, noCode = 0;
                foreach (MapSlot s in z.Slots)
                {
                    index++;
                    if (s.HasLed)
                    {
                        Sentence other;
                        MapZone otherZone;
                        // (the two places after a colon: a key's name carries its LED in parentheses of its own).
                        // The keys of a zone keyboard's zone share its LED id; a light of another zone may not
                        if (z.LightZones > 0 && ownerZone.TryGetValue(s.Led, out otherZone) && otherZone == z) { }
                        else if (owner.TryGetValue(s.Led, out other)) errors.Add(new Sentence("LED {0} is in two places: {1} and {2}.", Hex(s.Led), other, SlotName(z, s, index, keyText, true)));
                        else { owner[s.Led] = SlotName(z, s, index, keyText, true); ownerZone[s.Led] = z; }
                        if (z.Type == ZoneType.Keyboard && (s.Usage < 1 || s.Usage > 255)) errors.Add(new Sentence("The key {0} needs its key code (the key's HID usage code, 0x01..0xFF).", SlotName(z, s, index, keyText, true)));
                    }
                    else if (z.Type == ZoneType.Keyboard)
                    {
                        if (s.Usage >= 1 && s.Usage <= 255) noLed++;
                        else noCode++;
                    }
                    else if (z.Type == ZoneType.Strip) errors.Add(new Sentence("Light {0} of the strip {1} has no LED id: find it, or make the strip shorter.", index, zn));
                    else if (z.Type == ZoneType.Point) errors.Add(new Sentence("The point {0} has no LED id yet.", zn));
                }
                // a zone keyboard has one LED id per zone: more ids than zones are refused (the package rules
                // say so too), fewer are zones not found yet
                int zonesLit = z.LightZones, idsFound = zonesLit > 0 ? z.DistinctLedCount : 0;
                if (zonesLit > 0 && idsFound > zonesLit) errors.Add(new Sentence("The zone keyboard {0} lights its keys in {1} zones, but its keys have {2} LED ids: one id per zone.", zn, zonesLit, idsFound));
                else if (zonesLit > 0 && idsFound < zonesLit) notes.Add(new Sentence("{0} of the {1} light zones of {2} have keys so far.", idsFound, zonesLit, zn));
                if (noLed == 1) notes.Add(new Sentence("1 key of {0} without a LED will be saved as a key without a light (its place still counts for key presses). Delete the keys your keyboard does not have.", zn));
                else if (noLed > 1) notes.Add(new Sentence("{0} keys of {1} without a LED will be saved as keys without a light (their place still counts for key presses). Delete the keys your keyboard does not have.", noLed, zn));
                // the places a package gave its lights are kept while they still fit
                if (z.Placed && !z.KeepsPlaces && z.RawLeds == null)
                    notes.Add(z.Type == ZoneType.Strip
                              ? new Sentence("The lights of {0} had places of their own in the package; with lights added, removed or given a new cell they are saved as a straight strip.", zn)
                              : new Sentence("The lights of {0} had places of their own in the package; with lights added, removed or given a new cell they are saved in the cells of the grid.", zn));
                if (z.RawLeds != null) notes.Add(new Sentence("The matrix {0} puts two lights into one cell of its grid: its lights are saved as the package has them.", zn));
                if (noCode == 1) notes.Add(new Sentence("1 key of {0} without a LED and without a key code will be left out.", zn));
                else if (noCode > 1) notes.Add(new Sentence("{0} keys of {1} without a LED and without a key code will be left out.", noCode, zn));
                int holes = z.Slots.Count - z.LedCount;
                if (z.Type == ZoneType.Matrix && holes > 0 && !z.KeepsPlaces && z.RawLeds == null)
                    notes.Add(holes == 1
                              ? new Sentence("1 cell of the matrix {0} has no LED: it is saved as a cell without a light.", zn)
                              : new Sentence("{0} cells of the matrix {1} have no LED: they are saved as cells without a light.", holes, zn));
                if (z.Image != null && !PictureFits(z)) notes.Add(new Sentence("The picture of {0} is left out: some keys have no place in it. The view draws the keys instead.", zn));
            }
            // an id that is a name Windows keeps for a device is told so: "small letters, digits
            // and dashes" is what it has
            if (!PackageValidator.IsPackageId(PackageId))
                errors.Add(PackageId != null && PackageId.Length > PackageValidator.MaxIdLength
                           ? new Sentence("The package id is at most {0} characters long.", PackageValidator.MaxIdLength)
                           : PackageValidator.IsDeviceId(PackageId)
                           ? new Sentence("The package id {0} is a name Windows keeps for a device: choose another one.", PackageId)
                           : new Sentence("The package id may have only small letters, digits and dashes (\"keyboard-ms-1a2b\")."));
            if (Name.Trim().Length == 0) errors.Add(new Sentence("Give the package a name."));
            if (DriverId.Length == 0) errors.Add(new Sentence("The package needs the id of the controller's driver."));
            return errors;
        }

        // IsPackageId / IsZoneId and their pattern moved to the package rules
        // (PackageValidator.IsPackageId / IsZoneId): this file held a third copy of the pattern, and a zone id limit of 40
        // characters the rules did not know.

        /// <summary>
        /// How every text of the LED mapping tool names a light (a Sentence of its own, translated inside the one it stands
        /// in): a key by its legend in quotes - as the tool's picture draws it (keyText: the character of the zone's print
        /// or of the layout chosen, MappingCanvas.KeyText), else its English legend, else its key code - and, with withLed,
        /// its LED ("'Ğ' (LED 0x2F)"); a key with neither legend nor code by its LED alone; a matrix's cell by its column and
        /// row, a strip's light by its number (index, from 1), the point by its zone - the zone's id in quotes, as every
        /// other sentence of the tool and of the rules writes it. The one copy: the tool named a light
        /// in its live texts (the finder's line, the overlap warning) with a copy of its own - the picture's character, the
        /// zone's id without quotes - while this map's problems named the same key by its English legend ('[' for the key
        /// the Turkish picture draws as Ğ), and the language pack held both forms of the cell's and the light's names.
        /// </summary>
        public static Sentence SlotName(MapZone z, MapSlot s, int index, Func<MapZone, MapSlot, string> keyText, bool withLed)
        {
            switch (z.Type)
            {
                case ZoneType.Keyboard:
                    {
                        // a key's legend and its LED id read the same in every language
                        string name = keyText != null ? keyText(z, s) : s.Label;
                        if (string.IsNullOrEmpty(name)) name = s.Usage > 0 ? Hex(s.Usage) : "";
                        // a key with neither legend nor code is named by its LED; one without a LED either by a "?" in
                        // the legend's place - a key still being made, which reads the same in every language
                        if (name.Length == 0 && s.HasLed) return new Sentence("LED {0}", Hex(s.Led));
                        return Sentence.Plain("'" + (name.Length > 0 ? name : "?") + "'" + (withLed && s.HasLed ? " (LED " + Hex(s.Led) + ")" : ""));
                    }
                // the column and the row named: "cell 3,2" reads as a decimal number where decimals
                // are written with a comma
                case ZoneType.Matrix: return new Sentence("the cell in column {0}, row {1} of '{2}'", s.Column + 1, s.Row + 1, z.Id);
                case ZoneType.Point: return new Sentence("the point '{0}'", z.Id);
                default: return new Sentence("light {0} of '{1}'", index, z.Id);
            }
        }

        /// <summary>A LED id as the packages write it: "0x29" (two digits below 0x100, four above).</summary>
        public static string Hex(int id)
        {
            return "0x" + id.ToString(id < 0x100 ? "X2" : "X4", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Every key that will be saved with a LED (the package's "keys") has its cap in the picture (with a picture the view
        /// shows the caps, never half of them). A key without a LED - saved as a virtual key - may
        /// have none, as the package rules and the view take it: one without a cap dropped the zone's picture on saving.
        /// </summary>
        static bool PictureFits(MapZone z)
        {
            if (z.Type != ZoneType.Keyboard) return true;
            foreach (MapSlot s in z.SavedKeys()) if (s.HasLed && s.Photo == null) return false;
            return true;
        }

        /// <summary>
        /// A keyboard's drawing as the package is saved: its keys follow the zone's saved keys. A key
        /// that keeps its code, its place and its size keeps its drawn cap; any other gets a plain cap in the drawing's own
        /// style at its place (PlainCap), and its drawn cap goes - a key added in the tool or whose code was corrected (the
        /// rule), and a key moved or resized: the view takes a drawn key's place from
        /// its cap, so a cap left behind showed the key where the effects no longer have it, as a re-coded key's old cap
        /// showed the old legends under the new code. A drawn key of the zone that was deleted goes; a drawn key the zone
        /// never had (the format allows them) stays, unless a key of the zone takes its code. A cap that goes takes the
        /// marks on it along (DropMarksOf). The rest of the file as it came; the file itself while nothing of that changed.
        /// Until then the drawing travelled unchanged, and a key added or re-coded on the reference keyboard could not be
        /// saved: the rules refuse a drawing that misses a key of the zone, and the tool had no way to change it.
        /// </summary>
        static byte[] DrawingOf(MapZone z)
        {
            string text = PackageJson.TextOf(z.Drawing);   // as every reader of a package decodes its files
            string error;
            KeyboardDrawingData data = KeyboardDrawingData.Parse(text, out error);
            if (data == null) return z.Drawing;   // a lid logo's, or one the grammar refuses (the rules say why): as it came
            Dictionary<string, object> file = PackageJson.ParseObject(text);
            List<object> keys = PackageJson.GetArray(file, "keys");
            var byCode = new Dictionary<int, Dictionary<string, object>>();
            var codeOf = new Dictionary<Dictionary<string, object>, int>();
            foreach (object o in keys)
            {
                var kd = (Dictionary<string, object>)o;   // the grammar took the file: every key is an object with its code
                int code;
                PackageJson.TryInt(PackageJson.Get(kd, "key"), out code);
                codeOf[kd] = code;
                if (!byCode.ContainsKey(code)) byCode[code] = kd;
            }
            // each saved key with a code: its drawn cap while it is the key the cap was drawn for, else a plain one
            var kept = new Dictionary<Dictionary<string, object>, MapSlot>();
            var added = new List<MapSlot>();
            var takenCodes = new HashSet<int>();
            foreach (MapSlot s in z.SavedKeys())
            {
                if (s.Usage < 1 || s.Usage > 255) continue;   // no code, no drawn key (the problems ask for the code)
                Dictionary<string, object> kd;
                if (s.DrawnKey > 0 && s.Usage == s.DrawnKey && SamePlace(s))
                {
                    if (byCode.TryGetValue(s.DrawnKey, out kd) && !kept.ContainsKey(kd)) { kept[kd] = s; continue; }
                    // a key without a LED, as it was, that the drawing leaves out (the view then does not show it): left out still
                    if (!s.HasLed && !byCode.ContainsKey(s.DrawnKey)) continue;
                }
                added.Add(s);
                takenCodes.Add(s.Usage);
            }
            // the drawn keys that stay: the kept caps, and the drawn keys the zone never had whose code no key takes now
            var newKeys = new List<object>();
            foreach (object o in keys)
            {
                var kd = (Dictionary<string, object>)o;
                int code = codeOf[kd];
                if (kept.ContainsKey(kd) || (!z.DrawnCodes.Contains(code) && !takenCodes.Contains(code))) newKeys.Add(kd);
            }
            if (added.Count == 0 && newKeys.Count == keys.Count) return z.Drawing;
            DropMarksOf(data, keys, newKeys, file);
            // the drawing's units per key unit and its faces' insets, from the keys that keep their caps
            var keyX = new List<double>(); var capX = new List<double>(); var keyY = new List<double>(); var capY = new List<double>();
            var insetX = new List<double>(); var insetY = new List<double>();
            foreach (KeyValuePair<Dictionary<string, object>, MapSlot> e in kept)
            {
                KeyboardDrawingData.Key dk = data.KeyOf(e.Value.DrawnKey);
                keyX.Add(e.Value.CenterX); capX.Add(dk.X + dk.W / 2.0); keyY.Add(e.Value.CenterY); capY.Add(dk.Y + dk.H / 2.0);
            }
            double ax, bx, ay, by;
            bool fitsX = KeyboardDrawingData.Fit(keyX, capX, out ax, out bx), fitsY = KeyboardDrawingData.Fit(keyY, capY, out ay, out by);
            bool fits = fitsX && fitsY && ax > 0 && ay > 0;
            if (!fits) { ax = ay = data.Width / Math.Max(0.01, z.Width); bx = by = 0; }   // too few keys kept to fit: the zone over the drawing
            foreach (KeyValuePair<Dictionary<string, object>, MapSlot> e in kept)
            {
                KeyboardDrawingData.Key dk = data.KeyOf(e.Value.DrawnKey);
                insetX.Add(ax * e.Value.W - dk.W); insetY.Add(ay * e.Value.H - dk.H);
            }
            double ix = Median(insetX), iy = Median(insetY);
            // a new cap left of or above the drawing's edge (a key moved past the keyboard's left or
            // top, which KeyboardManifest answers by moving the whole keyboard back): the whole drawing moves right / down
            // by as much, in whole units, so that the cap - with its rim - lies inside. PlainCap put such a cap at 0 instead:
            // away from where the fit places the key, and over the cap beside it, while the view shows a drawn key where its
            // cap is
            var plain = new List<Dictionary<string, object>>();
            double shiftX = 0, shiftY = 0;
            foreach (MapSlot s in added)
            {
                Dictionary<string, object> cap = PlainCap(data, s, ax, bx, ay, by, ix, iy);
                List<object> r = (List<object>)cap["cap"];
                shiftX = Math.Max(shiftX, data.Cap.RimLeft - (double)r[0]);
                shiftY = Math.Max(shiftY, data.Cap.RimTop - (double)r[1]);
                plain.Add(cap);
            }
            shiftX = Math.Ceiling(shiftX); shiftY = Math.Ceiling(shiftY);
            if (shiftX > 0 || shiftY > 0) Shift(newKeys, file, shiftX, shiftY);
            double width = data.Width + shiftX, height = data.Height + shiftY;
            foreach (Dictionary<string, object> cap in plain)
            {
                List<object> r = (List<object>)cap["cap"];
                if (shiftX > 0 || shiftY > 0) cap["cap"] = r = new List<object> { (double)r[0] + shiftX, (double)r[1] + shiftY, r[2], r[3] };
                width = Math.Max(width, (double)r[0] + (double)r[2] + data.Cap.RimRight + data.Cap.RimRadius);
                height = Math.Max(height, (double)r[1] + (double)r[3] + data.Cap.RimBottom + data.Cap.RimRadius);
                newKeys.Add(cap);
            }
            file["keys"] = newKeys;
            // a new cap past the drawing's extent (a key added at the right of the keyboard) takes the extent with it, and
            // so does a drawing moved right or down
            if (width > data.Width || height > data.Height) file["size"] = new List<object> { Math.Ceiling(width), Math.Ceiling(height) };
            return new UTF8Encoding(false).GetBytes(PackageJson.Write(file));
        }

        /// <summary>
        /// Moves a drawing's caps (the file's key objects in keys) and its marks by dx, dy units: the
        /// only places of a drawing that are not relative to a cap or shares of the drawing (legends and dots sit on their
        /// face, the glows and the plate are shares).
        /// </summary>
        static void Shift(List<object> keys, Dictionary<string, object> file, double dx, double dy)
        {
            foreach (object o in keys)
            {
                var kd = (Dictionary<string, object>)o;   // the grammar took the file: every key has its cap of four numbers
                var r = (List<object>)kd["cap"];
                kd["cap"] = new List<object> { (double)r[0] + dx, (double)r[1] + dy, r[2], r[3] };
            }
            List<object> marks = PackageJson.GetArray(file, "marks");
            if (marks == null) return;
            foreach (object o in marks)
            {
                var md = (Dictionary<string, object>)o;   // and every mark its line of four
                var l = (List<object>)md["l"];
                md["l"] = new List<object> { (double)l[0] + dx, (double)l[1] + dy, (double)l[2] + dx, (double)l[3] + dy };
            }
        }

        /// <summary>
        /// A plain cap for a key without a drawn cap of its own (added, re-coded, moved or resized in the tool), in the
        /// drawing's own style: the cap style's rim and face (no look of its own), placed where the key is (drawing = a * key
        /// units + b, the face inset as the drawn keys' are), its label in the drawing's lettering - one character as large
        /// as the drawing's main legends, a word as its label words - centred on the face, shrunk to fit, where the lettering
        /// has every character of it (else none), and the dot of a key with an indicator LED.
        /// </summary>
        static Dictionary<string, object> PlainCap(KeyboardDrawingData data, MapSlot s, double ax, double bx, double ay, double by, double ix, double iy)
        {
            // a face at least the drawing's smallest detail (KeyboardDrawingData.MinDetail, rounded up to
            // the hundredths written here): a small key's plain cap of 1 unit was a face the grammar refuses
            double least = Math.Max(1, Math.Ceiling(data.MinDetail * 100) / 100);
            double w = Math.Max(least, ax * s.W - ix), h = Math.Max(least, ay * s.H - iy);
            // where the fit puts it, past the drawing's edge too: DrawingOf moves the drawing then
            double x = ax * s.CenterX + bx - w / 2, y = ay * s.CenterY + by - h / 2;
            var cap = new Dictionary<string, object>();
            cap["key"] = Hex(s.Usage);
            cap["cap"] = new List<object> { Round2(x), Round2(y), Round2(w), Round2(h) };
            var legends = new List<object>();
            // the label as the lettering writes it: each character by its glyph's name (its own, else its capital's)
            var text = new StringBuilder();
            foreach (char ch in (s.Label ?? "").Trim())
            {
                string name = ch.ToString();
                if (!data.Glyphs.ContainsKey(name)) name = name.ToUpperInvariant();
                if (!data.Glyphs.ContainsKey(name)) { text.Length = 0; break; }
                text.Append(name);
            }
            KeyboardDrawingData.Key rk;
            KeyboardDrawingData.Legend style = text.Length == 1 ? data.Reference("main", out rk) : data.Reference("label", out rk);
            if (style == null) style = data.Reference("main", out rk);
            if (text.Length > 0 && style != null)
            {
                float lh = Math.Min(style.H, (float)(h * 0.8)), room = (float)(w * 0.9);
                float tw = data.TextWidth(text.ToString(), lh, null);
                if (tw > room && tw > 0) lh *= room / tw;   // a long label is written smaller rather than past the face
                tw = data.TextWidth(text.ToString(), lh, null);
                // ...but not smaller than the drawing's smallest detail (KeyboardDrawingData.MinDetail),
                // which the grammar refuses: then the cap goes without its label, as a key whose label the lettering cannot write
                if (Round2(lh) >= data.MinDetail)
                {
                    var l = new Dictionary<string, object>();
                    l["t"] = text.ToString();
                    l["x"] = Round2((w - tw) / 2); l["y"] = Round2((h - lh) / 2);
                    l["h"] = Round2(lh); l["wt"] = Round2(style.Weight * lh / style.H);
                    // one character is the key's main legend - a keyboard layout the user picks puts its own there -, a word its label
                    l["slot"] = text.Length == 1 ? "main" : "label";
                    legends.Add(l);
                }
            }
            cap["legends"] = legends;
            // a key with an indicator LED of its own gets its dot where the drawing puts its dots - as
            // large and as far from the face's top right corner as on the drawing's first key with one (none in a drawing
            // that draws no dot), so that a re-coded or moved Esc key keeps showing its Fn lock light
            KeyboardDrawingData.Key dotted = data.Keys.Find(k => k.DotR > 0);
            if (s.HasLed && !string.IsNullOrEmpty(s.Indicator) && dotted != null)
            {
                double r = Math.Min(dotted.DotR, Math.Min(w, h) / 4);
                double dx = Math.Min(Math.Max(w - (dotted.W - dotted.DotX), r), w - r), dy = Math.Min(Math.Max(dotted.DotY, r), h - r);
                cap["dot"] = new List<object> { Round2(dx), Round2(dy), Round2(r) };
            }
            return cap;
        }

        /// <summary>
        /// The marks of the caps that go go with them: a mark wholly on a gone cap's outer rectangle (its
        /// face and rim) that touches no cap that stays. The reference drawing traces its caps' fine detail as marks (1,484
        /// of its 1,494 lie on one cap), so a re-coded key's plain cap still showed the old cap's light edges, and a moved
        /// key left its old outline on the deck. keys: the file's keys in its order (the parsed drawing's); stay: the ones
        /// kept.
        /// </summary>
        static void DropMarksOf(KeyboardDrawingData data, List<object> keys, List<object> stay, Dictionary<string, object> file)
        {
            List<object> marks = PackageJson.GetArray(file, "marks");
            if (marks == null || marks.Count != data.Marks.Count) return;
            var staying = new HashSet<object>(stay);
            var gone = new List<float[]>(); var kept = new List<float[]>();
            for (int i = 0; i < keys.Count && i < data.Keys.Count; i++)
            {
                KeyboardDrawingData.Key k = data.Keys[i];
                float[] rim = k.Rim ?? new[] { data.Cap.RimLeft, data.Cap.RimTop, data.Cap.RimRight, data.Cap.RimBottom };
                float[] outer = { k.X - rim[0], k.Y - rim[1], k.X + k.W + rim[2], k.Y + k.H + rim[3] };
                (staying.Contains(keys[i]) ? kept : gone).Add(outer);
            }
            if (gone.Count == 0) return;
            var left = new List<object>();
            for (int i = 0; i < marks.Count; i++)
            {
                KeyboardDrawingData.Mark m = data.Marks[i];
                float x0 = Math.Min(m.X1, m.X2), x1 = Math.Max(m.X1, m.X2), y0 = Math.Min(m.Y1, m.Y2), y1 = Math.Max(m.Y1, m.Y2);
                bool onGone = gone.Exists(o => x0 >= o[0] && x1 <= o[2] && y0 >= o[1] && y1 <= o[3]);
                bool touchesKept = kept.Exists(o => x1 >= o[0] && x0 <= o[2] && y1 >= o[1] && y0 <= o[3]);
                if (!onGone || touchesKept) left.Add(marks[i]);
            }
            file["marks"] = left;
        }

        /// <summary>A key is where it was when its cap was drawn: the same place and size, to the thousandth the package writes.</summary>
        static bool SamePlace(MapSlot s)
        {
            double[] p = s.DrawnPlace;
            return p != null && Round(s.X) == Round(p[0]) && Round(s.Y) == Round(p[1]) && Round(s.W) == Round(p[2]) && Round(s.H) == Round(p[3]);
        }

        static double Round2(double v) { return Math.Round(v, 2, MidpointRounding.AwayFromZero); }

        static double Median(List<double> v)
        {
            if (v.Count == 0) return 0;
            var s = new List<double>(v);
            s.Sort();
            return s.Count % 2 == 1 ? s[s.Count / 2] : (s[s.Count / 2 - 1] + s[s.Count / 2]) / 2;
        }

        // ------------------------------------------------------------------ output

        /// <summary>
        /// package.json of the map (a device package, docs/guides/device-packages.md): id, name, version, the driver it
        /// needs, the machines it names, its zones - a keyboard's keys in their order with hex LED ids and key codes,
        /// its keys without a LED as virtualKeys; a strip's and a matrix's LEDs as plain ids (a matrix's empty cells as
        /// null), or as {led, x, y} objects (a strip's light without a y as {led, x}) where the package placed them and
        /// the places still fit (KeepsPlaces); a point's one -, and the check LEDs. A keyboard's size is its keys'
        /// extent (the size it came with while the keys stay in it); keys that moved to the left of or above 0 move the
        /// whole keyboard back.
        /// </summary>
        public Dictionary<string, object> ToManifest()
        {
            var m = new Dictionary<string, object>();
            m["id"] = PackageId;
            m["type"] = PackageTypes.Device;
            if (Status.Length > 0) m["status"] = Status;
            m["name"] = Name.Trim();
            if (Names != null && Names.Count > 0) m["names"] = new Dictionary<string, object>(Names);
            m["version"] = Version.Length > 0 ? Version : "1.0.0";
            if (Author.Trim().Length > 0) m["author"] = Author.Trim();
            if (DriverId.Length > 0) m["requires"] = Package.RequiresManifest(DriverId, DriverMinVersion);   // one writer of the block, as the EC dump tool's
            if (Boards.Count > 0) m["boards"] = new List<object>(Boards.ToArray());
            if (Products.Count > 0) m["products"] = new List<object>(Products.ToArray());
            foreach (KeyValuePair<string, object> kv in Extra) if (!m.ContainsKey(kv.Key)) m[kv.Key] = kv.Value;   // families, formerly, …
            if (Description.Trim().Length > 0) m["description"] = Description.Trim();
            var zones = new List<object>();
            foreach (MapZone z in Zones) zones.Add(ZoneManifest(z));
            m["zones"] = zones;
            List<string> check = CheckLeds();
            if (check.Count > 0) m["check"] = new List<object>(check.ToArray());
            return m;
        }

        /// <summary>package.json as text (UTF-8 without a byte order mark when written).</summary>
        string ToJson() { return PackageJson.Write(ToManifest()); }

        /// <summary>
        /// The map is made on this controller: a package it started from that names its controllers ("controllers",
        /// kept in Extra) names this one too - without it recognition would not offer the mapped package here.
        /// </summary>
        public void MadeOn(int vid, int pid)
        {
            object named;
            List<object> l = Extra.TryGetValue("controllers", out named) ? named as List<object> : null;
            string id = Package.ControllerName(vid, pid);
            if (l == null || l.Exists(o => string.Equals(o as string, id, StringComparison.OrdinalIgnoreCase))) return;
            Extra["controllers"] = new List<object>(l) { id };
        }

        /// <summary>The package's files by name: package.json and the pictures and drawings its zones keep.</summary>
        public Dictionary<string, byte[]> Files()
        {
            var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            files["package.json"] = new UTF8Encoding(false).GetBytes(ToJson());
            foreach (MapZone z in Zones)
            {
                if (z.Image != null && z.ImageFile != null && PictureFits(z) && Package.IsPlainFileName(z.ImageFile)) files[z.ImageFile] = z.Image;
                // the drawing's file goes with the "drawing" field Extra carries: the package stays whole - its keys
                // those of the zone (DrawingOf)
                if (z.Drawing != null && z.DrawingFile != null && Package.IsPlainFileName(z.DrawingFile) && z.Extra.ContainsKey("drawing")) files[z.DrawingFile] = DrawingOf(z);
            }
            return files;
        }

        /// <summary>The map as a package (a user's), its files in memory - for the validator and an export.</summary>
        public Package ToPackage()
        {
            Dictionary<string, byte[]> files = Files();
            string json = new UTF8Encoding(false).GetString(files["package.json"]);
            Package p = Package.FromJson(json, PackageSource.User, "LED mapping tool", delegate(string name)
            {
                byte[] b;
                return name != null && files.TryGetValue(name, out b) ? b : null;
            });
            foreach (string name in files.Keys) p.AddFile(name);
            return p;
        }

        /// <summary>
        /// The package rules (PackageValidator) on the map's package, among the packages in use (the driver it needs must be
        /// there): the validator's sentences about it, empty = none.
        /// </summary>
        public List<string> Validate(PackageStore store)
        {
            Package p;
            try { p = ToPackage(); }
            catch (Exception ex) { return new List<string> { "The package could not be made: " + ex.Message }; }
            return PackageValidator.ValidateAmong(p, store != null ? store.All : null);   // one copy of "the rules among the packages in use"
        }

        Dictionary<string, object> ZoneManifest(MapZone z)
        {
            var d = new Dictionary<string, object>();
            d["id"] = z.Id;
            d["type"] = TypeName(z.Type);
            if (z.Name.Trim().Length > 0) d["name"] = z.Name.Trim();
            // what the tool does not edit - the zone's "names", "words", a later field -, as the package had it
            foreach (KeyValuePair<string, object> kv in z.Extra) if (!d.ContainsKey(kv.Key)) d[kv.Key] = kv.Value;
            bool places = z.KeepsPlaces;
            switch (z.Type)
            {
                case ZoneType.Keyboard: KeyboardManifest(z, d); break;
                case ZoneType.Strip:
                    {
                        // a placed strip keeps the package's size and each light its place; a plain one is as long as its lights
                        d["size"] = places ? Pair(z.PlacedWidth, z.PlacedHeight) : Pair(z.Slots.Count, 1);
                        var leds = new List<object>();
                        foreach (MapSlot s in z.Slots)
                        {
                            if (!places) { leds.Add(s.Led); continue; }
                            var o = new Dictionary<string, object>();
                            o["led"] = s.Led; o["x"] = s.PlaceX;
                            if (!double.IsNaN(s.PlaceY)) o["y"] = s.PlaceY;
                            leds.Add(o);
                        }
                        d["leds"] = leds;
                        Picture(z, d);
                        break;
                    }
                case ZoneType.Matrix:
                    {
                        d["size"] = places ? Pair(z.PlacedWidth, z.PlacedHeight) : Pair(z.Columns, z.Rows);
                        d["rows"] = z.Rows;
                        d["columns"] = z.Columns;
                        var leds = new List<object>();
                        if (z.RawLeds != null) leds.AddRange(z.RawLeds);   // two lights in one cell: as the package has them
                        else if (places)
                        {
                            // the placed lights in the package's order (the frame's), each at its place; lights the tool gave
                            // an id to a placed cell keep that cell's place
                            var placedSlots = new List<MapSlot>();
                            foreach (MapSlot s in z.Slots) if (s.HasLed) placedSlots.Add(s);
                            placedSlots.Sort(delegate(MapSlot a, MapSlot b) { return a.PlaceIndex.CompareTo(b.PlaceIndex); });
                            foreach (MapSlot s in placedSlots)
                            {
                                var o = new Dictionary<string, object>();
                                o["led"] = s.Led; o["x"] = s.PlaceX; o["y"] = s.PlaceY;
                                if (s.PlaceRow >= 0) o["row"] = s.PlaceRow;
                                leds.Add(o);
                            }
                        }
                        else
                        {
                            foreach (MapSlot s in z.Slots) leds.Add(s.HasLed ? (object)s.Led : null);
                            // the cells after the last LED are left out (the grid fills row by row)
                            while (leds.Count > 0 && leds[leds.Count - 1] == null) leds.RemoveAt(leds.Count - 1);
                        }
                        d["leds"] = leds;
                        Picture(z, d);
                        break;
                    }
                default:
                    {
                        d["size"] = Pair(1, 1);
                        d["leds"] = new List<object> { z.Slots.Count > 0 ? z.Slots[0].Led : -1 };
                        Picture(z, d);
                        break;
                    }
            }
            if (z.ColorCorrection != null && z.ColorCorrection.Count > 0) d["colorCorrection"] = new Dictionary<string, object>(z.ColorCorrection);
            return d;
        }

        static void Picture(MapZone z, Dictionary<string, object> d)
        {
            if (z.Image == null || z.ImageFile == null) return;
            d["image"] = z.ImageFile;
            if (z.ImageWidth > 0 && z.ImageHeight > 0) d["imageSize"] = new List<object> { z.ImageWidth, z.ImageHeight };
        }

        void KeyboardManifest(MapZone z, Dictionary<string, object> d)
        {
            // the keys that are saved: with a LED, or without one but with a key code (a place for key presses)
            List<MapSlot> saved = z.SavedKeys();
            double minX = 0, minY = 0, maxX = 0, maxY = 0;
            bool first = true;
            foreach (MapSlot s in saved)
            {
                if (first) { minX = s.X; minY = s.Y; maxX = s.X + s.W; maxY = s.Y + s.H; first = false; continue; }
                minX = Math.Min(minX, s.X); minY = Math.Min(minY, s.Y);
                maxX = Math.Max(maxX, s.X + s.W); maxY = Math.Max(maxY, s.Y + s.H);
            }
            // keys moved to the left of or above 0 move the keyboard back into positive units
            double dx = minX < 0 ? -minX : 0, dy = minY < 0 ? -minY : 0;
            maxX += dx; maxY += dy;
            // the size it came with while the keys stay within a tenth of a key of it (a cap measured a hair past it: the
            // reference keyboard's numpad Enter ended 0.06 below its 6 rows once); else the keys'
            // extent (a template whose numpad was deleted shrinks)
            double w = z.Width > 0 && Math.Abs(maxX - z.Width) <= 0.1 ? z.Width : maxX;
            double h = z.Height > 0 && Math.Abs(maxY - z.Height) <= 0.1 ? z.Height : maxY;
            if (w <= 0) w = 1;
            if (h <= 0) h = 1;
            d["size"] = Pair(Round(w), Round(h));
            int rows = 0;
            foreach (MapSlot s in saved) rows = Math.Max(rows, s.Row + 1);
            d["rows"] = Math.Max(1, Math.Max(rows, z.Rows));   // the package's own rows, or more where its keys need them
            if (z.SnapRows) d["snapRows"] = true;
            bool picture = z.Image != null && z.ImageFile != null && PictureFits(z);
            if (picture)
            {
                d["image"] = z.ImageFile;
                d["imageSize"] = new List<object> { z.ImageWidth, z.ImageHeight };
            }
            var keys = new List<object>();
            var virt = new List<object>();
            foreach (MapSlot s in saved)
            {
                var k = new Dictionary<string, object>();
                if (s.HasLed) k["led"] = Hex(s.Led);
                k["key"] = Hex(s.Usage);
                if (s.Label.Length > 0) k["label"] = s.Label;
                if (s.HasLed && !string.IsNullOrEmpty(s.Indicator))
                {
                    k["indicator"] = s.Indicator;
                    if (s.IndicatorLight != null) k["indicatorColor"] = s.IndicatorLight.ToJson();
                }
                if (s.HasLed && !string.IsNullOrEmpty(s.Fn)) k["fn"] = s.Fn;   // as "indicator": a key without a LED shows nothing
                k["x"] = Round(s.X + dx); k["y"] = Round(s.Y + dy); k["w"] = Round(s.W); k["h"] = Round(s.H);
                k["row"] = Math.Max(0, s.Row);
                if (s.HasLed) k["group"] = string.IsNullOrEmpty(s.Group) ? "main" : s.Group;
                if (picture && s.Photo != null) k["photo"] = new List<object> { s.Photo[0], s.Photo[1], s.Photo[2], s.Photo[3] };
                (s.HasLed ? keys : virt).Add(k);
            }
            d["keys"] = keys;
            if (virt.Count > 0) d["virtualKeys"] = virt;
        }

        static List<object> Pair(double a, double b) { return new List<object> { a, b }; }

        /// <summary>A place or a size as the package writes it: three decimals (a drag's 0.05 steps leave no float noise behind).</summary>
        static double Round(double v) { return Math.Round(v, 3, MidpointRounding.AwayFromZero); }

        static string TypeName(ZoneType t)
        {
            switch (t)
            {
                case ZoneType.Keyboard: return "keyboard";
                case ZoneType.Strip: return "strip";
                case ZoneType.Matrix: return "matrix";
                default: return "point";
            }
        }

        /// <summary>
        /// The check LEDs ("zone:led"): the ones of the package it came from that are still there; else per zone the
        /// keyboard's top left and bottom right key, a strip's ends, a matrix's corners, a point's LED.
        /// </summary>
        public List<string> CheckLeds()
        {
            var list = new List<string>();
            foreach (string c in Check)
            {
                int colon = c.IndexOf(':');
                int led;
                if (colon <= 0 || !PackageJson.TryInt(c.Substring(colon + 1), out led)) continue;
                MapZone z = Zone(c.Substring(0, colon));
                if (z != null && z.SlotWithLed(led) != null && !list.Contains(c)) list.Add(c);
            }
            if (list.Count > 0) return list;
            foreach (MapZone z in Zones)
            {
                var ids = new List<int>();
                if (z.Type == ZoneType.Keyboard)
                {
                    MapSlot tl = null, br = null;
                    foreach (MapSlot s in z.Slots)
                    {
                        if (!s.HasLed) continue;
                        if (tl == null || s.CenterX + s.CenterY < tl.CenterX + tl.CenterY) tl = s;
                        if (br == null || s.CenterX + s.CenterY > br.CenterX + br.CenterY) br = s;
                    }
                    if (tl != null) ids.Add(tl.Led);
                    if (br != null && br.Led != tl.Led) ids.Add(br.Led);   // by the LED: a keyboard of one zone named its one light twice
                }
                else if (z.Type == ZoneType.Matrix)
                {
                    foreach (int cell in new[] { 0, z.Columns - 1, (z.Rows - 1) * z.Columns, z.Rows * z.Columns - 1 })
                        if (cell >= 0 && cell < z.Slots.Count && z.Slots[cell].HasLed && !ids.Contains(z.Slots[cell].Led)) ids.Add(z.Slots[cell].Led);
                    if (ids.Count == 0) { List<int> all = z.LedIds(); if (all.Count > 0) ids.Add(all[0]); }
                }
                else
                {
                    List<int> all = z.LedIds();
                    if (all.Count > 0) ids.Add(all[0]);
                    if (all.Count > 1) ids.Add(all[all.Count - 1]);
                }
                foreach (int id in ids) list.Add(z.Id + ":" + (z.Type == ZoneType.Keyboard ? Hex(id) : id.ToString(CultureInfo.InvariantCulture)));
            }
            return list;
        }
    }

    /// <summary>
    /// The frames of the LED mapping tool's finder: it lights the driver's candidate LED ids one at a time,
    /// in volatile frames only. A frame carries the lit LEDs and as many others as it has room for in black - the ones
    /// lit before first, then the candidates nearest to the lit one -, so a LED lit a moment ago is dark again whether
    /// the controller keeps the LEDs a frame leaves out or not. Pure.
    /// </summary>
    public static class LedFinder
    {
        /// <summary>The LEDs a frame carries when the device names no limit (DeviceTiming.MaxFrameLeds = 0).</summary>
        public const int DefaultFrameLeds = 64;

        /// <summary>
        /// The LED ids of one frame: lit first (in their order), then the dark ones - recent before candidates, the
        /// candidates by their distance from the first lit LED - until the frame holds max (0 = DefaultFrameLeds).
        /// Every id once. rgb gets the colors: lit LEDs litColor, the rest black.
        /// </summary>
        public static int[] Frame(IList<int> lit, IList<int> recent, IList<int> candidates, int max, int[] litColor, out byte[] rgb)
        {
            if (max <= 0) max = DefaultFrameLeds;
            var ids = new List<int>();
            var seen = new HashSet<int>();
            if (lit != null) foreach (int id in lit) if (id >= 0 && ids.Count < max && seen.Add(id)) ids.Add(id);
            int litCount = ids.Count;
            if (recent != null) foreach (int id in recent) if (id >= 0 && ids.Count < max && seen.Add(id)) ids.Add(id);
            if (candidates != null && ids.Count < max)
            {
                int centre = litCount > 0 ? ids[0] : 0;
                var near = new List<int>();
                foreach (int id in candidates) if (id >= 0 && !seen.Contains(id)) near.Add(id);
                near.Sort(delegate(int a, int b)
                {
                    int c = Math.Abs(a - centre).CompareTo(Math.Abs(b - centre));
                    return c != 0 ? c : a.CompareTo(b);
                });
                foreach (int id in near) { if (ids.Count >= max) break; if (seen.Add(id)) ids.Add(id); }
            }
            rgb = new byte[ids.Count * 3];
            for (int i = 0; i < litCount; i++)
            {
                rgb[i * 3] = (byte)Math.Max(0, Math.Min(255, litColor != null && litColor.Length > 0 ? litColor[0] : 255));
                rgb[i * 3 + 1] = (byte)Math.Max(0, Math.Min(255, litColor != null && litColor.Length > 1 ? litColor[1] : 255));
                rgb[i * 3 + 2] = (byte)Math.Max(0, Math.Min(255, litColor != null && litColor.Length > 2 ? litColor[2] : 255));
            }
            return ids.ToArray();
        }

        /// <summary>The most ids a range of the finder holds: it tries them one by one, and a longer run is a mistake of the range, not a controller.</summary>
        public const int MaxRangeIds = 4096;

        /// <summary>The candidate LED ids from..to, or null for a range that is not within 0..PackageValidator.MaxLedId or has more than MaxRangeIds ids.</summary>
        public static List<int> Range(int from, int to)
        {
            if (from < 0 || to < from || to > PackageValidator.MaxLedId || to - from + 1 > MaxRangeIds) return null;
            var list = new List<int>();
            for (int i = from; i <= to; i++) list.Add(i);
            return list;
        }
    }
}
