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
    /// Base for the parsed-parameter cache an effect keeps in EffectState.Extra. Reading colors and
    /// numbers out of the JSON bag allocates, so an effect parses them once and reuses the result until
    /// the compositor bumps EffectState.ParamsVersion or hands over a different parameter dictionary
    /// (both are checked, so either signal is enough). Render thread only.
    /// </summary>
    public abstract class EffectConfig
    {
        long _version;
        Dictionary<string, object> _raw;

        /// <summary>true while the cached values still match the parameters in ctx.</summary>
        public bool IsCurrent(RenderContext ctx)
        {
            return _version == ctx.State.ParamsVersion && object.ReferenceEquals(_raw, ctx.Params.Raw);
        }

        /// <summary>Remembers which parameter dictionary / version this cache was built from.</summary>
        public void Stamp(RenderContext ctx)
        {
            _version = ctx.State.ParamsVersion;
            _raw = ctx.Params.Raw;
        }
    }

    /// <summary>Small helpers shared by the built-in effects (parameter specs, math, program fitting).</summary>
    public static class EffectSupport
    {
        public static readonly string[] AxisOptions = { "x", "y" };
        public static readonly string[] AxisLabels = { "Horizontal", "Vertical" };
        public static readonly string[] RainbowSix = { "#ff0000", "#ffff00", "#00ff00", "#00ffff", "#0000ff", "#ff00ff" };

        public static ParamSpec Speed(double def, string desc)
        {
            return ParamSpec.Number("speed", "Speed", def, 0.1, 5, 0.05, "×", desc).InGroup("Motion");
        }

        static readonly string[] Sounds = { "playing", "mic" }, SoundLabels = { "What the laptop plays", "The microphone" };

        /// <summary>The "listens to" setting of the effects that show sound.</summary>
        public static ParamSpec SoundParam() { return ParamSpec.Enum("input", "Listens to", "playing", Sounds, SoundLabels, "The sound the lights show: what the laptop plays, or what its microphone hears. Nothing of it is kept or sent.").InGroup("Reading"); }

        /// <summary>The capture that setting stands for.</summary>
        public static AudioCapture SoundOf(EffectParams p) { return p.Enum("input", "playing", Sounds) == "mic" ? AudioCapture.Microphone : AudioCapture.Playing; }

        public static ParamSpec Background(string def, string desc)
        {
            return ParamSpec.Color("bg", "Background", def, desc).InGroup("Colors");
        }

        public static ParamSpec Axis(string def)
        {
            return ParamSpec.Enum("axis", "Axis", def, AxisOptions, AxisLabels, "Whether the motion runs along the width or the height of the device.").InGroup("Motion").OnRow();
        }

        /// <summary>
        /// Horizontal scale that makes a 2-D distance physically round: the zone's width : height on a keyboard or a
        /// matrix, 1 on a strip or a single light (ZoneInfo.Aspect - a laptop keyboard is about 3 times wider than it
        /// is tall, e.g. the reference keyboard 17 × 5.6 key units, 3.04), so an effect that draws round shapes
        /// must multiply the normalised x distance by this. On a keyboard whose key units are square (as the reference
        /// one's are) it also gives one key unit the same length both ways - a key pitch across and a main
        /// row down (≈ 0.178 of the height) -, which is what stops small blobs from disappearing in the gaps between
        /// the key rows.
        /// </summary>
        public static double AspectX(ZoneInfo zone) { return zone != null ? zone.Aspect : 1.0; }

        /// <summary>
        /// The width : height of the keyboard on which a few effects' shape numbers were tuned by eye: a
        /// 16-inch laptop's per-key keyboard (the reference machine's, tools\reference-machine.cs), 17 × 5.6 key units. Those numbers
        /// are Bouncing ball's vertical pace, the widening of Pinwheel's and Radar's angle, Fan speed's turning pattern and
        /// Ripple's vertical squash (0.45). Used as they are on a square grid or a narrower keyboard they give stretched rings, a
        /// wheel and a beam turning unevenly; they scale with ShapeScale, which is exactly 1 on that keyboard. So this is always
        /// that keyboard's own size: when its places change, this changes with them, or its rings, wheel and beam are reshaped.
        /// </summary>
        public const double TunedAspect = 17.0 / 5.6;

        /// <summary>
        /// How much wider for its height a zone is than the keyboard of TunedAspect: a shape number tuned
        /// there that multiplies a normalised x distance is multiplied by this (one that multiplies a y distance is
        /// divided by it), and the zone shows the physical shape that number was chosen for. Exactly 1 on a zone of that
        /// shape - within a billionth, since the package's "5.6" is read by double.Parse, which need not give the
        /// compiler's double -, so the tuned numbers stay the very same doubles there. 1 on a strip and on a single light
        /// as well: their LEDs lie on one line, their aspect is 1 by definition (ZoneInfo.Aspect) and says nothing about
        /// a shape, so they keep the numbers they always had (on most of those effects the number does not change what
        /// such a zone shows at all).
        /// </summary>
        public static double ShapeScale(ZoneInfo zone)
        {
            if (zone == null || !zone.Is2D) return 1.0;
            double s = zone.Aspect / TunedAspect;
            return Math.Abs(s - 1.0) < 1e-9 ? 1.0 : s;
        }

        /// <summary>
        /// Smallest radius (in normalised height) that always covers at least the nearest key of a zone: one key unit
        /// (a letter key's width; on a keyboard with square key units also the distance between two main rows - but not
        /// every row of a keyboard is 1 high, the reference one's function row is 0.61 -, so for "one row" see RowStretch
        /// and RowPitch); on a matrix one cell. A strip or a single light has no key rows: a quarter of its height there.
        /// </summary>
        public static double KeyPitch(ZoneInfo zone) { return zone != null && zone.Is2D ? 1.0 / CellsDown(zone) : 0.25; }

        /// <summary>
        /// How many cells a 2-D zone is across and down: a keyboard's size in key units (its package
        /// gives it so), a matrix's grid - columns and rows. A matrix's package may give its size in any units (the
        /// devices guide: millimetres, say), which only its shape may be taken from: an effect that took the size for a
        /// count of cells drew its things ten times too thin on a grid whose size was given ten times its cells (Life's
        /// world, Eyes, Scrolling text, the binary clock; and every effect sized by KeyPitch or RowPitch).
        /// </summary>
        public static double CellsAcross(ZoneInfo zone) { return zone.Type == ZoneType.Matrix ? zone.Columns : zone.Width; }

        /// <summary>
        /// How many bands, lines or windings a
        /// pattern gets where the zone has room for `most` of them: as many as asked where that is far fewer, and never more
        /// than the room - the asked number comes nearer to it the higher it is, so the setting does something everywhere. A
        /// pattern finer than the keys is none: every key shows a piece that has nothing to do with the key beside it.
        /// </summary>
        public static double InRoom(double asked, double most) { return asked / Math.Sqrt(1 + asked * asked / (most * most)); }

        /// <summary>
        /// The share of a zone's width left of a keyboard's numpad, 0..1 - where the clock's seconds sweep along the
        /// bottom row ends, and what a number in large digits stands in the middle of: at the left edge of
        /// the keyboard's numpad (the keys its package puts in the "numpad" group), or at the right end of a keyboard
        /// without one. It ended at 0.86 on every keyboard: one 16-inch laptop's numpad edge (15.12 of its 17.64 key
        /// units, 0.857), so a keyboard without a numpad never lit the right part of its bottom row and one with a numpad
        /// elsewhere swept into it. On that laptop's keyboard the same bottom-row keys light, at the same seconds: the
        /// last key before its numpad sits at 0.83, the first one under the numpad column at 0.88.
        /// Its numpad starts at 14.5 of 17 key units (0.853): the same keys sweep.
        /// </summary>
        public static double MainWidth(ZoneInfo zone)
        {
            KeyboardLayout l = zone != null ? zone.Layout : null;
            if (l == null || l.TotalW <= 0) return 1.0;
            double left = double.MaxValue;
            foreach (KeyDef k in l.Keys) if (k.Group == "numpad" && k.X < left) left = k.X;
            // no numpad, or one at the left end (no sweep would be left): the whole width
            if (left == double.MaxValue || left <= 0) return 1.0;
            return Math.Min(1.0, left / l.TotalW);
        }

        /// <summary>See CellsAcross.</summary>
        public static double CellsDown(ZoneInfo zone) { return zone.Type == ZoneType.Matrix ? zone.Rows : zone.Height; }

        /// <summary>
        /// The part of a zone's height a LED's key row stands for, as its top and its bottom
        /// in normalised Y (0 = the top): from halfway to the centre of the row above to halfway to the centre of the row
        /// below (KeyboardLayout.RowCentre), around the LED's own Y; the top row reaches up without end, the bottom row
        /// down. An effect that marks "the row at this height" (Equalizer's and Music spectrum's peak marker) lights the
        /// LEDs whose stretch holds the height: exactly one row at every height, however far apart the rows are. They took
        /// half a key unit either way (KeyPitch / 2), which tiles the height only while every row is 1 high: on the
        /// reference keyboard, whose rows follow the real keyboard (a function row 0.61 high,
        /// main rows 1 apart within the measurement's thousandths - 1.0025 at the most), a peak between the function row
        /// and the number row lit both, and between two rows a little more than 1 apart a peak could light none. On a
        /// keyboard whose rows are 1 high it is the same stretch as before (only its end rows reach past the ends, where no
        /// peak goes). A zone without key rows (a matrix, whose rows are even; a strip; a keyboard of one row), and a row
        /// whose neighbour lies on the wrong side of it (rows out of order in a package), keep half a key unit.
        /// A keyboard made in code without a layout - the deck of a keyboard and the strips along its
        /// front edge, on which the two play one linked effect (DeckScenes) - takes its rows' centres from its LEDs
        /// (LedRowCentres): it kept half a key unit, so the deck's function row and number row overlapped again
        /// (a peak lit both at 31 of 857 heights) where the keyboard itself had them apart.
        /// </summary>
        public static void RowStretch(ZoneInfo zone, LedPoint p, out double top, out double bottom)
        {
            double half = KeyPitch(zone) * 0.5;
            KeyboardLayout l = zone != null && zone.Type == ZoneType.Keyboard ? zone.Layout : null;
            if (l == null && zone != null && zone.Type == ZoneType.Keyboard && zone.Rows >= 2)
            {
                // the rows of a keyboard without a layout, from its LEDs (a neighbour row without LEDs: NaN, half a key unit)
                double[] centres = LedRowCentres(zone);
                int row = Math.Max(0, Math.Min(zone.Rows - 1, p.Row));
                double centre = centres[row];
                double above = row > 0 ? (centre - centres[row - 1]) * 0.5 : double.PositiveInfinity;
                double below = row < zone.Rows - 1 ? (centres[row + 1] - centre) * 0.5 : double.PositiveInfinity;
                top = p.Y - (above > 0 ? above : half);
                bottom = p.Y + (below > 0 ? below : half);
                return;
            }
            if (l == null || zone.Rows < 2 || l.TotalH <= 0)
            {
                top = p.Y - half; bottom = p.Y + half;
                return;
            }
            int r = Math.Max(0, Math.Min(zone.Rows - 1, p.Row));
            double c = l.RowCentre(r);
            double up = r > 0 ? (c - l.RowCentre(r - 1)) * 0.5 / l.TotalH : double.PositiveInfinity;
            double down = r < zone.Rows - 1 ? (l.RowCentre(r + 1) - c) * 0.5 / l.TotalH : double.PositiveInfinity;
            // an edge between two rows is the middle of their centres, worked out the same way for both, and
            // moved as far as the LED stands from its row's centre (not at all where the rows are snapped: its Y is the
            // centre). From the LED's Y the two rows' edges missed each other by a hundred-millionth - the Y is a float -,
            // and on the reference keyboard's regular grid, whose edge between the function row and the number row is 0.125
            // exactly, a peak there lit both rows
            double off = l.SnapRows ? 0.0 : p.Y - c / l.TotalH;
            top = up > 0 ? (r > 0 ? (l.RowCentre(r - 1) + c) * 0.5 / l.TotalH + off : double.NegativeInfinity) : p.Y - half;
            bottom = down > 0 ? (r < zone.Rows - 1 ? (c + l.RowCentre(r + 1)) * 0.5 / l.TotalH + off : double.PositiveInfinity) : p.Y + half;
        }

        /// <summary>
        /// One key row down a zone, in normalised height: on a keyboard the largest distance
        /// between two neighbouring rows' centres (KeyboardLayout.RowCentre), so something a row high reaches from any row
        /// to the next; 1 / Height elsewhere - a matrix's cell, a key unit on a keyboard without key rows. The same as a key
        /// unit on a keyboard whose rows are 1 high; on the reference keyboard (main rows up to 1.0025 apart) a
        /// hair more (as RowStretch). A keyboard made in code without a layout
        /// (DeckScenes' deck) measures its rows from its LEDs (LedRowCentres).
        /// </summary>
        public static double RowPitch(ZoneInfo zone)
        {
            if (zone == null || !zone.Is2D) return 1.0;
            KeyboardLayout l = zone.Type == ZoneType.Keyboard ? zone.Layout : null;
            if (l == null && zone.Type == ZoneType.Keyboard && zone.Rows >= 2)
            {
                double[] centres = LedRowCentres(zone);
                double widest = 0;
                for (int r = 1; r < zone.Rows; r++)
                {
                    double step = centres[r] - centres[r - 1];
                    if (step > widest) widest = step;   // (NaN - a row without LEDs - is never larger)
                }
                return widest > 0 ? widest : 1.0 / CellsDown(zone);
            }
            if (l == null || zone.Rows < 2 || l.TotalH <= 0) return 1.0 / CellsDown(zone);
            double most = 0;
            for (int r = 1; r < zone.Rows; r++) most = Math.Max(most, l.RowCentre(r) - l.RowCentre(r - 1));
            return most > 0 ? most / l.TotalH : 1.0 / CellsDown(zone);
        }

        /// <summary>
        /// Where the key rows of a keyboard without a layout sit, in normalised height: for each row
        /// (0 .. zone.Rows - 1) the mean height (LedPoint.Y) of its LEDs; NaN for a row without any. What RowStretch and
        /// RowPitch measure the rows of DeckScenes' deck by - a keyboard's LEDs squeezed into the top of its height and a
        /// row below them for each strip along its front edge: its rows lie where the keyboard's lie, not a key unit apart.
        /// The deck - a keyboard and a strip or two - is the only keyboard of several rows without a layout the app makes
        /// (the trigger engine's stand-in zones have one row).
        /// Worked out once for each LED array, in one pass over its LEDs, and kept while the
        /// array lives (as SceneKit.SceneLeds keeps its rows): a row's centre was a pass over every LED, three for each
        /// call of RowStretch - and Equalizer and Music spectrum call it for every LED of every frame: 3 × n² steps a
        /// frame, 26.5 ms on a deck of a 64 × 16 keyboard and a strip of 4096 LEDs (the package rules allow both), past a
        /// frame of 60 a second on its own. A zone's LEDs do not move while it lives (ZoneInfo); an array whose rows count
        /// differs from the zone's - another zone over the same LEDs - is worked out for that zone and not kept.
        /// </summary>
        static double[] LedRowCentres(ZoneInfo zone)
        {
            LedPoint[] leds = zone.Leds;
            double[] centres;
            if (_rowCentres.TryGetValue(leds, out centres) && centres.Length == zone.Rows) return centres;
            var sum = new double[zone.Rows];
            var count = new int[zone.Rows];
            for (int i = 0; i < leds.Length; i++)
            {
                int r = leds[i].Row;
                if (r >= 0 && r < sum.Length) { sum[r] += leds[i].Y; count[r]++; }
            }
            centres = new double[zone.Rows];
            for (int r = 0; r < centres.Length; r++) centres[r] = count[r] > 0 ? sum[r] / count[r] : double.NaN;
            lock (_rowCentres)
            {
                double[] other;
                if (_rowCentres.TryGetValue(leds, out other)) return other.Length == zone.Rows ? other : centres;
                _rowCentres.Add(leds, centres);
            }
            return centres;
        }

        /// <summary>LedRowCentres' rows, by the zone's LED array.</summary>
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<LedPoint[], double[]> _rowCentres = new System.Runtime.CompilerServices.ConditionalWeakTable<LedPoint[], double[]>();

        /// <summary>
        /// The column count a grid effect uses when its "columns" parameter is 0 (automatic, the
        /// default): one per LED on a strip, the key columns on a keyboard, the grid's columns on a matrix. The fixed
        /// defaults of before (17, 20) were the reference keyboard's; on the reference machine's 52-LED bar they made the
        /// LEDs move two and three at a time whatever the frame rate was - the "pairs" the user kept seeing.
        /// </summary>
        public static int AutoColumns(ZoneInfo zone, LedPoint[] leds)
        {
            if (zone != null && zone.Is2D) return zone.Columns;   // a keyboard: its width in key units (the reference one's: 17); a matrix: its grid
            return Math.Max(1, leds != null ? leds.Length : 1);
        }

        /// <summary>
        /// The "columns" value of a grid effect: the parameter, or AutoColumns when it is 0 - whatever the zone's count.
        /// The automatic count was capped as well: a strip of more LEDs than that (Snake's and Stack's
        /// 64, Equalizer's 64, Fire's and Matrix rain's 200) got cells of two LEDs and more - the "pairs" AutoColumns was
        /// made to end. A typed count already lies in its setting's range (EffectParams.WithDefaults).
        /// </summary>
        public static int ColumnsOf(EffectParams p, string key, RenderContext ctx) { return ColumnsOf(p, key, ctx.Zone, ctx.Leds); }

        /// <summary>
        /// ColumnsOf for a zone and its LEDs: what an in-device program reads (Equalizer's
        /// approximation kept a cap of 64 of its own on the automatic count, so on a strip of more LEDs its program's wave
        /// had fewer bars than Render drew).
        /// </summary>
        public static int ColumnsOf(EffectParams p, string key, ZoneInfo zone, LedPoint[] leds)
        {
            int v = p.Int(key, 0);
            return v > 0 ? v : AutoColumns(zone, leds);
        }

        /// <summary>
        /// Distance between two neighbouring LEDs along an axis, in that axis's normalised units (a key width across a
        /// keyboard, a key row down it, a cell of a matrix, one LED of a strip, the whole of a single light). A moving
        /// edge narrower than this switches a LED on within one frame, which reads as a step rather than motion.
        /// </summary>
        public static double LedPitch(ZoneInfo zone, bool vertical)
        {
            if (zone == null) return 1.0;
            if (zone.Type == ZoneType.Matrix) return vertical ? 1.0 / zone.Rows : 1.0 / zone.Columns;   // one cell of the grid
            // down a keyboard its key row (RowPitch): 1 / Height is a key unit, a row only
            // while the rows are 1 high - the reference keyboard's function row is 0.61 high and its main rows up to 1.0025
            // apart
            if (zone.Is2D) return vertical ? RowPitch(zone) : 1.0 / zone.Width;
            if (zone.Type == ZoneType.Strip) return vertical ? 1.0 : 1.0 / Math.Max(1, zone.Leds.Length);
            return 1.0;
        }

        /// <summary>
        /// The share of the way to a goal an easing goes in `seconds`, by time: rate / 60 of it in a
        /// sixtieth of a second - the share one frame at 60 frames a second gave it (min(1, dt × rate), the look the effects
        /// were made with) - and compounded for any other time, so that two frames of half the time go as far as one:
        /// 1 - (1 - rate / 60)^(60 × seconds); a rate of 60 and more goes all the way at once. min(1, dt × rate) is not the
        /// same share over the same time at every frame rate: a frame of 20 a second took more than the three frames of 60 in
        /// its time, and all of the way from a rate of 20 on - most cell pictures did not melt there at all, where at 60
        /// they melted over a few frames.
        /// </summary>
        public static double EaseShare(double rate, double seconds)
        {
            if (!(seconds > 0) || !(rate > 0)) return 0;
            if (rate >= 60) return 1;
            return 1 - Math.Pow(1 - rate / 60, 60 * seconds);
        }

        /// <summary>
        /// Limits how fast the output may change: no channel moves more than a full swing per <c>seconds</c>, so a
        /// LED that an effect switches on within one frame still rises over a few frames at 60 fps
        /// (without it the LEDs seem to come on one by one). The previous output lives in state.Slew; a
        /// fresh state (a restarted layer) starts from the current frame, so nothing fades in from black.
        /// Effects call it last, on their finished frame; ledCount LEDs (three bytes each).
        /// </summary>
        public static void SlewLimit(EffectState state, byte[] rgb, int ledCount, double dt, double seconds)
        {
            int n = ledCount * 3;
            double[] prev = state.Slew;
            if (prev == null || prev.Length != n)
            {
                prev = new double[n];
                for (int i = 0; i < n; i++) prev[i] = rgb[i];
                state.Slew = prev;
                return;
            }
            if (dt <= 0 || seconds <= 0) { for (int i = 0; i < n; i++) prev[i] = rgb[i]; return; }
            double maxStep = 255.0 * dt / seconds;
            for (int i = 0; i < n; i++)
            {
                double want = rgb[i], have = prev[i];
                double d = want - have;
                if (d > maxStep) have += maxStep;
                else if (d < -maxStep) have -= maxStep;
                else have = want;
                prev[i] = have;
                rgb[i] = (byte)(have + 0.5);
            }
        }

        /// <summary>
        /// The HID usage code of every LED of a keyboard zone - the key it sits under - from the zone's
        /// layout (its keys know their LED id and their usage); -1 for a LED without a key, and for a zone
        /// keyboard's LED, which lights a zone of keys. A zone without a layout has no known keys: all -1. It
        /// used to take the LED id for the usage - one make's id scheme, kept in the engine for zones made in code; every
        /// package keyboard has a layout and every key of it a "key".
        /// </summary>
        public static int[] KeyUsages(RenderContext ctx)
        {
            LedPoint[] leds = ctx.Leds;
            var usages = new int[leds.Length];
            KeyboardLayout layout = ctx.Zone != null ? ctx.Zone.Layout : null;
            bool keyboard = ctx.Zone == null || ctx.Zone.Type == ZoneType.Keyboard;
            for (int i = 0; i < leds.Length; i++)
            {
                if (!keyboard) { usages[i] = -1; continue; }   // a matrix or a strip has LEDs, not keys: no LED id is a key code there
                if (layout == null) { usages[i] = -1; continue; }
                // a LED of one key is that key; a zone keyboard's LED lights a zone of keys and is none of them
                // (its first key's code lit the zone for a key it merely holds)
                IList<int> keys = layout.KeysOfLed(layout.LedIndexOfCode(leds[i].Id));
                usages[i] = keys.Count == 1 && layout.Keys[keys[0]].Usage > 0 ? layout.Keys[keys[0]].Usage : -1;
            }
            return usages;
        }

        /// <summary>
        /// Smallest and largest coordinate of these LEDs along an axis (0 and 1 for none). A moving thing's walls are the
        /// LEDs its layer covers: Extent(ctx, ...).
        /// </summary>
        public static void Extent(LedPoint[] leds, bool vertical, out double min, out double max)
        {
            min = 1; max = 0;
            for (int i = 0; i < leds.Length; i++)
            {
                double v = vertical ? leds[i].Y : leds[i].X;
                if (v < min) min = v;
                if (v > max) max = v;
            }
            if (max < min) { min = 0; max = 1; }
        }

        /// <summary>
        /// The walls of a moving thing along an axis, so that it never leaves the LEDs that show it: the smallest and the
        /// largest place of the LEDs its layer covers (ctx.Mask, indices into ctx.Leds; null = every LED). leds = the LEDs
        /// the effect reads - ctx.Leds, or SceneKit.SceneLeds(ctx): the same LEDs in the same order.
        /// They were every LED's, whatever the layer covered: a Juggle on the reference keyboard's main keys turned
        /// past the numpad, out of sight, and came back - the outermost key it was on showed it as an inner one.
        /// The covered LEDs are the walls only where they spread along
        /// the axis at least as wide as the moving thing is (least: Juggle's dot, Comet's head, Bouncing ball's ball - and
        /// Sweep's band, in its own loop -; one LED or key of the axis, LedPitch, for a thing that grows with its walls:
        /// Scanner's eye, Collision's pulses, Car welcome lights' sweeps; OnePlace at the least): a narrower mask has every
        /// LED's walls, as before that change, and its LEDs shine each time the thing passes them, as a single light does on
        /// its track (Track). Walls narrower than the thing kept the covered LEDs lit all the time, only their brightness
        /// wavering: a column of letter keys - the keyboard's stagger spreads Q, A and Z over three quarters of a key -, two
        /// keys side by side. A column whose keys stand straight above each other (the numpad's) does not spread at all.
        /// DeckScenes' picture of a keyboard and its front strips
        /// linked has the LEDs the layers that hold the link cover for its mask, each strip's covered LEDs spread over the
        /// keyboard's covered range: the walls are the mask's outermost keys and the strips' end LEDs at once (where the
        /// layers cover every LED the deck has no mask, and its ends are the walls). An effect works its walls out again
        /// when the mask changes (another array: the compositor keeps a layer's indices while its mask stays the same, and
        /// DeckScenes a link's).
        /// </summary>
        public static void Extent(RenderContext ctx, LedPoint[] leds, bool vertical, out double min, out double max, double least = 0)
        {
            int[] mask = ctx != null ? ctx.Mask : null;
            if (mask != null)
            {
                min = double.PositiveInfinity; max = double.NegativeInfinity;
                for (int k = 0; k < mask.Length; k++)
                {
                    int i = mask[k];
                    if (i < 0 || i >= leds.Length) continue;
                    double v = vertical ? leds[i].Y : leds[i].X;
                    if (v < min) min = v;
                    if (v > max) max = v;
                }
                if (max - min >= Math.Max(OnePlace, least)) return;   // (none covered: -infinity, every LED's)
            }
            Extent(leds, vertical, out min, out max);
        }

        /// <summary>
        /// The track a moving thing runs along an axis: its walls (Extent: the LEDs its layer covers) -
        /// or, where they all sit at one place along it (a single light), a track the width of the zone through them, so the
        /// thing passes the light as it passes a LED of a line and the light flashes as it goes by, as the device's program
        /// does. On a track as long as the light (a floor of 0.01) Comet's head and Juggle's dots never left it: a steady
        /// light, where the device flashed. Scanner's eye and Collision's pulses run their
        /// tracks here too. least = the moving thing's width along the axis (Extent: the covered LEDs are its walls where
        /// they spread at least that wide).
        /// </summary>
        public static void Track(RenderContext ctx, LedPoint[] leds, bool vertical, out double min, out double max, double least = 0)
        {
            Extent(ctx, leds, vertical, out min, out max, least);
            if (max - min < OnePlace) { double mid = 0.5 * (min + max); min = mid - 0.5; max = mid + 0.5; }
        }

        /// <summary>
        /// true where the LEDs all sit at one place along an axis - a single light, a strip
        /// swept up and down -: a moving thing's track runs the width of the zone through them there (Track), every one of
        /// them in its middle. Collision's program reads it: its pulses, bouncing back, meet there once a pass - of the LEDs
        /// as the stream lays them (SceneKit.SceneLeds).
        /// </summary>
        public static bool AtOnePlace(LedPoint[] leds, bool vertical)
        {
            double min, max;
            Extent(leds, vertical, out min, out max);
            return max - min < OnePlace;
        }

        /// <summary>
        /// How far a line across the zone - a sweep's band, a comet's head, a scanner's eye - is from
        /// a LED along the way it moves, in widths of its light: 0 while the line lies on the LED's area, so a key is lit as long as
        /// the line touches it, a wide key longer than a letter key; 1 and more out of its reach. It was measured from the key's middle: the
        /// Enter key of the numpad, two columns wide, lit as the line came to its middle, dark while it crossed its halves.
        /// lo, hi: the LED's area along the way; at: the line; width: how far its light reaches, from the middle of a letter key
        /// as it always was - measured from the key's edge it is half a key less (halfKey, HalfKey), so the light ends where it
        /// ended. A LED without an area (a strip's, a matrix's: lo = hi) is measured as before.
        /// </summary>
        public static double LineOff(double lo, double hi, double at, double width, double halfKey)
        {
            if (hi - lo < 1e-7) return Math.Abs(lo - at) / width;
            return (at < lo ? lo - at : at > hi ? at - hi : 0) / Math.Max(width - halfKey, 0.35 * halfKey);
        }

        /// <summary>LineOff for a line that moves across the zone, or (vertical) down it.</summary>
        public static double LineOff(LedPoint p, bool vertical, double at, double width, double halfKey)
        {
            return vertical ? LineOff(p.Y - p.Top, p.Y + p.Bottom, at, width, halfKey) : LineOff(p.X - p.Left, p.X + p.Right, at, width, halfKey);
        }

        /// <summary>How far outside the first and the last LED a line starts and ends whose light reaches width, so that it lights none of them then: a line narrower than a key still touches it at its edge.</summary>
        public static double LineReach(double width, double halfKey) { return Math.Max(width, 1.35 * halfKey); }

        /// <summary>Half a letter key across a keyboard, or (vertical) down it, in LedPoint units; 0 on other zones.</summary>
        public static double HalfKey(ZoneInfo zone, bool vertical)
        {
            return zone != null && zone.Type == ZoneType.Keyboard ? 0.5 / (vertical ? CellsDown(zone) : CellsAcross(zone)) : 0;
        }

        /// <summary>LEDs less than this apart along an axis - a hundredth of the zone - sit at one place on it (Extent, Track, AtOnePlace; Sweep's track).</summary>
        public const double OnePlace = 0.01;

        public static double Wrap01(double v) { return v - Math.Floor(v); }

        /// <summary>0→1→0 triangle wave with period 2.</summary>
        public static double Triangle(double v)
        {
            v = v % 2.0; if (v < 0) v += 2.0;
            return v < 1.0 ? v : 2.0 - v;
        }

        /// <summary>
        /// The place 0..1 along a there-and-back that slows down toward its ends and
        /// turns softly there, for the place tri (0 → 1 → 0) a constant pace has at the same moment: SoftTurnShare of a
        /// pendulum's place (0.5 - 0.5 cos(π tri), whose pace falls to nothing at the ends) and the rest of tri's. It keeps
        /// tri's pace and phase - it is at the ends and in the middle when tri is - and turns at 37 % of its fastest pace,
        /// which it has in the middle (a pendulum turns at none of it). The user ("they wait too long at the far right
        /// and far left of the keyboard - if they wait 1 second, make it 0.5"): Juggle's dots and Scanner's eye swung like a
        /// pendulum, and spent 11.3 % of a swing within half a key of each end of the reference keyboard (its outermost key
        /// centres 0.0215 and 0.9763: half a key is 0.031 of the way between them) - 0.63 s at speed 1 for Juggle's slowest
        /// dot, 0.45 s for Scanner's eye. Here 5.6 %, half of it; a sharp turn at a constant pace (tri alone, 3.1 %) is what
        /// the user did not want.
        /// </summary>
        public static double SoftTurn(double tri)
        {
            return SoftTurnShare * (0.5 - 0.5 * Math.Cos(Math.PI * tri)) + (1 - SoftTurnShare) * tri;
        }

        /// <summary>
        /// The pendulum's share a of SoftTurn: the one that halves a pendulum's time near the ends of the reference keyboard.
        /// A swing's share v either side of the turn takes the place to within d of the end where
        /// a sin²(π v) + 2 (1 - a) v = d; with d = 0.031 (half a key there) the pendulum (a = 1) is within it for
        /// 2v = 2 asin(√d) / π = 0.1127 of a swing, and a = 0.52 for 2v = 0.0562, half of that.
        /// </summary>
        const double SoftTurnShare = 0.52;

        public static double Clamp(double v, double min, double max) { return v < min ? min : (v > max ? max : v); }

        /// <summary>An int clamped to a color channel (0..255).</summary>
        public static byte ClampByte(int v) { return (byte)(v < 0 ? 0 : (v > 255 ? 255 : v)); }

        /// <summary>The program limits of a zone's device; a zone without any (or no zone) gets the whole program model (ProgramLimits.Model), so an in-device effect can still show on screen what it would play.</summary>
        public static ProgramLimits LimitsOf(ZoneInfo zone) { return zone != null && zone.Limits != null ? zone.Limits : ProgramLimits.Model; }

        /// <summary>
        /// Seconds → the program model's duration units (10 ms) - always a whole number of its 160 ms ticks. The
        /// controller changes a color once per tick; a step of, say, 1.0 s is six ticks (0.96 s) and then 40 ms in
        /// which nothing moves before the next step begins: a little standstill at EVERY color change, in nearly
        /// every in-device program the app wrote (55 of its 59 effects, up to 140 ms per step). Rounded to the nearest
        /// tick a step ends exactly where the next one starts. At most the longest program a device
        /// holds, DeviceProgram.MaxLoopUnits (655.2 s): the cap was a bare 655 s, a tick short of it.
        /// </summary>
        public static int Units(double seconds)
        {
            if (double.IsNaN(seconds) || seconds < 0) seconds = 0;
            return AlignUnits((int)Math.Round(Math.Min(seconds, DeviceProgram.MaxLoopUnits * DeviceProgram.UnitSeconds) / DeviceProgram.UnitSeconds));
        }

        /// <summary>
        /// The lengths (duration units, whole ticks) of `steps` steps that share one loop of `seconds`:
        /// the loop is counted in whole ticks first (the nearest, as Units rounds; at least a tick a step) and then shared
        /// out as evenly as ticks allow. Rounding every step on its own changed the loop - 16 colors in 4 s: 0.25 s a step
        /// became 0.32, a loop of 5.12 s; in 3 s, 0.1875 became 0.16, a loop of 2.56 s - where the stream kept its pace.
        /// </summary>
        public static int[] ShareLoop(double seconds, int steps)
        {
            steps = Math.Max(1, steps);
            int ticks = Math.Max(steps, Units(seconds) / DeviceProgram.TickUnits), done = 0;
            var units = new int[steps];
            for (int i = 0; i < steps; i++)
            {
                int upTo = (int)Math.Round((i + 1) * (double)ticks / steps, MidpointRounding.AwayFromZero);
                units[i] = (upTo - done) * DeviceProgram.TickUnits;
                done = upTo;
            }
            return units;
        }

        /// <summary>
        /// ShareLoop for a loop of fades through `colors` (step i fades to colors[i], the last into the first): every step
        /// first gets the ticks it needs to reach its color from the one before (DeviceProgram.ReachTicks), the rest of the
        /// loop's ticks are shared out evenly among the steps that need fewer than their share. Shared blindly, a fast loop
        /// of colors far apart gave a step that needs two ticks one, and the device lengthened the loop for it where a
        /// neighbour had a tick to spare (16 colors in 4 s played in 4.48 s instead of 4.16).
        /// </summary>
        public static int[] ShareLoop(double seconds, IList<int[]> colors)
        {
            int n = Math.Max(1, colors.Count);
            int ticks = Math.Max(n, Units(seconds) / DeviceProgram.TickUnits);
            var need = new int[n];
            for (int i = 0; i < n; i++) need[i] = DeviceProgram.ReachTicks(colors[(i + n - 1) % n], colors[i]);
            var fixedStep = new bool[n];
            int[] units = new int[n];
            for (int round = 0; round < n; round++)
            {
                // the steps not yet fixed at their need share what the fixed ones leave
                int free = ticks, open = 0;
                for (int i = 0; i < n; i++) { if (fixedStep[i]) free -= need[i]; else open++; }
                if (open == 0) break;
                double share = Math.Max(0, free) / (double)open;
                bool changed = false;
                for (int i = 0; i < n; i++) if (!fixedStep[i] && need[i] > share) { fixedStep[i] = true; changed = true; }
                if (changed) continue;
                int done = 0, k = 0;
                for (int i = 0; i < n; i++)
                {
                    if (fixedStep[i]) { units[i] = need[i] * DeviceProgram.TickUnits; continue; }
                    k++;
                    int upTo = (int)Math.Round(k * share, MidpointRounding.AwayFromZero);
                    units[i] = Math.Max(need[i], upTo - done) * DeviceProgram.TickUnits;
                    done = upTo;
                }
                return units;
            }
            for (int i = 0; i < n; i++) units[i] = need[i] * DeviceProgram.TickUnits;   // they need more than the loop has: the device's floor
            return units;
        }

        /// <summary>
        /// The lengths (duration units, whole ticks) of the steps of a loop of `seconds` through `colors`
        /// (step i fades to colors[i], the last into the first) where step i asks for asked[i] seconds - or, where that is 0,
        /// for the rest of the loop. The loop is counted in whole ticks first (the nearest to `seconds`) and shared out:
        /// every step gets at least the ticks it needs to reach its color from the one before (DeviceProgram.ReachTicks), an
        /// asked step the nearest whole number of ticks to its seconds, and the rest steps what is left, evenly. Where the
        /// asked steps take more than the loop has, the longest of them give up ticks beyond their need; where no step is a
        /// rest step, the longest takes what is left. Only where the steps need more than the loop has is it longer: the
        /// device's floor. Each step rounded on its own - and a flash too short for its color lengthened by Compile after
        /// that - moved a loop off its pass (a Comet with a long tail played 2.40 s for 2, a narrow Scanner 2.24 s, Car
        /// welcome lights 6.24 s for 5.15).
        /// </summary>
        public static int[] FitLoop(double seconds, IList<int[]> colors, double[] asked)
        {
            int n = Math.Max(1, colors.Count);
            var need = new int[n]; var ticks = new int[n];
            int needs = 0, used = 0, rests = 0;
            for (int i = 0; i < n; i++)
            {
                need[i] = DeviceProgram.ReachTicks(colors[(i + n - 1) % n], colors[i]);
                needs += need[i];
                ticks[i] = asked[i] > 0 ? Math.Max(need[i], Units(asked[i]) / DeviceProgram.TickUnits) : need[i];
                used += ticks[i];
                if (!(asked[i] > 0)) rests++;
            }
            int loop = Math.Max(needs, Units(seconds) / DeviceProgram.TickUnits);
            while (used > loop)
            {
                int longest = -1;
                for (int i = 0; i < n; i++) if (ticks[i] > need[i] && (longest < 0 || ticks[i] > ticks[longest])) longest = i;
                ticks[longest]--; used--;   // (there is one: the needs fit the loop)
            }
            int left = loop - used;
            if (rests > 0)
            {
                int k = 0, done = 0;
                for (int i = 0; i < n; i++)
                {
                    if (asked[i] > 0) continue;
                    int upTo = (int)Math.Round(++k * (double)left / rests, MidpointRounding.AwayFromZero);
                    ticks[i] += upTo - done;
                    done = upTo;
                }
            }
            else
            {
                int longest = 0;
                for (int i = 1; i < n; i++) if (ticks[i] > ticks[longest]) longest = i;
                ticks[longest] += left;
            }
            var units = new int[n];
            for (int i = 0; i < n; i++) units[i] = ticks[i] * DeviceProgram.TickUnits;
            return units;
        }

        /// <summary>
        /// The LEDs a program that follows the stream samples it at: up to `most` of them,
        /// spread evenly over the zone's list (every LED of a small zone, none without LEDs).
        /// </summary>
        public static int[] SpreadLeds(LedPoint[] leds, int most)
        {
            int n = leds == null ? 0 : Math.Min(most, leds.Length);
            var picks = new int[n];
            for (int k = 0; k < n; k++) picks[k] = n == 1 ? 0 : (int)Math.Round(k * (leds.Length - 1) / (double)(n - 1));
            return picks;
        }

        /// <summary>
        /// How far an effect's own level (0 = its background, 1 = its color at full) goes at a
        /// typical LED of the stream, for a program that is to swing as far: samples[led][moment] the level at the LEDs of
        /// SpreadLeds over time; each LED's highest (at most 1) and its lowest but for rare moments (the 5th percentile), the
        /// median of them over the LEDs. 0 and 1 without samples. A program that always went from full to nothing flashed
        /// where the stream glowed - on a single light that a lava lamp's blobs never leave, at the centre a hyperspace
        /// jump's stars come out of.
        /// </summary>
        public static void TypicalRange(double[][] samples, out double low, out double high)
        {
            low = 0; high = 1;
            if (samples == null || samples.Length == 0) return;
            var lows = new double[samples.Length]; var highs = new double[samples.Length];
            for (int i = 0; i < samples.Length; i++)
            {
                var s = (double[])samples[i].Clone();
                Array.Sort(s);
                lows[i] = Clamp(s[(int)Math.Round(0.05 * (s.Length - 1))], 0, 1);
                highs[i] = Clamp(s[s.Length - 1], 0, 1);
            }
            Array.Sort(lows); Array.Sort(highs);
            low = lows[lows.Length / 2]; high = highs[highs.Length / 2];
        }

        /// <summary>
        /// A loop round the hue circle (saturation sat, full value) in `seconds`, rising or falling at a
        /// LED, as the steps of prog: twelve hues where the loop has the ticks for them, fewer where it is faster - the
        /// program then still follows the speed. Each step needs the ticks that reach its hue from the one before
        /// (DeviceProgram.ReachTicks: one for 30 degrees, two for 60 and more at full saturation), so twelve hues take 1.92 s
        /// at the least, four 1.28, three 0.96 - the device's floor: a faster loop plays there. Until then a hue loop had
        /// twelve steps at every speed, and stopped at 1.92 s from a speed of about 2 (the stream reaches 0.8 s).
        /// </summary>
        static void AddHueLoop(DeviceProgram prog, double seconds, double sat, bool rising)
        {
            int ticks = Math.Max(1, Units(seconds) / DeviceProgram.TickUnits);
            int[] counts = { 12, 6, 4, 3 };
            int n = 3;
            var tmp = new byte[3];
            foreach (int k in counts)
            {
                int need = 0;
                for (int i = 0; i < k; i++) need += DeviceProgram.ReachTicks(HueColor(i - 1, k, sat, rising, tmp), HueColor(i, k, sat, rising, tmp));
                if (need <= ticks) { n = k; break; }
            }
            var hues = new List<int[]>(n);
            for (int i = 0; i < n; i++) hues.Add(HueColor(i, n, sat, rising, tmp));
            int[] units = ShareLoop(ticks * DeviceProgram.TickSeconds, hues);
            for (int i = 0; i < n; i++) prog.Steps.Add(new ProgramStep(hues[i][0], hues[i][1], hues[i][2], units[i]));
        }

        /// <summary>
        /// The colors of a loop of `seconds` through a color list (step i fades to colors[i], the
        /// last into the first) that the device can play at that pace: the list itself where the loop has the ticks for all
        /// of them - each step as long as it takes to reach its color from the one before (LoopTicks) -, else fewer of
        /// them, spread evenly over the list with the first kept (Spread): the most that fit, two at the least. As AddHueLoop
        /// takes fewer hues of the circle, so the device keeps the stream's pace: the six default hues of Chevron at speed 5
        /// (a loop of 0.6 s, four ticks) played in 1.92 s, every step at its floor - a third of the stream's pace; two of
        /// them (red, cyan) play in 0.64 s. Two colors of a list still show its bands moving at the stream's pace where
        /// three would be slower at the top speeds; a loop too fast even for two plays them at the device's floor.
        /// </summary>
        public static List<int[]> ThinLoop(double seconds, List<int[]> colors)
        {
            int n = colors.Count, ticks = Math.Max(1, Units(seconds) / DeviceProgram.TickUnits);
            for (int k = n; k > 2; k--)
            {
                List<int[]> kept = Spread(colors, k);
                if (LoopTicks(kept) <= ticks) return kept;
            }
            return Spread(colors, Math.Min(2, n));
        }

        /// <summary>k colors of a list, spread evenly over it with the first kept: colors i × n / k (rounded down) - the list itself for k = its length.</summary>
        public static List<int[]> Spread(List<int[]> colors, int k)
        {
            int n = colors.Count;
            if (k >= n) return colors;
            var kept = new List<int[]>(k);
            for (int i = 0; i < k; i++) kept.Add(colors[(int)((long)i * n / k)]);
            return kept;
        }

        /// <summary>The fewest ticks a loop through these colors takes: each step as long as it takes to reach its color from the one before (DeviceProgram.ReachTicks, the last into the first).</summary>
        public static int LoopTicks(IList<int[]> colors)
        {
            int n = colors.Count, ticks = 0;
            for (int i = 0; i < n; i++) ticks += DeviceProgram.ReachTicks(colors[(i + n - 1) % n], colors[i]);
            return ticks;
        }

        /// <summary>Hue i of k round the circle (from red, rising or falling), as (r, g, b).</summary>
        static int[] HueColor(int i, int k, double sat, bool rising, byte[] tmp)
        {
            i = ((i % k) + k) % k;
            double hue = rising ? i * 360.0 / k : (360.0 - i * 360.0 / k) % 360.0;
            ColorMath.HsvToRgb(hue, sat, 1.0, tmp, 0);
            return new int[] { tmp[0], tmp[1], tmp[2] };
        }

        /// <summary>
        /// A fade from one color to another over `ticks` ticks that ends ON the color: a step moves a
        /// channel by a whole number a tick (DeviceProgram.Compile rounds its change), so one slow step of 30 s from cyan
        /// to orange moved +1 / -1 / -1 a tick and ended at a dark magenta. Here each channel's change is split into its
        /// whole part a tick and the rest, the rest spread one level a tick over the first ticks: pieces between the
        /// points where a channel's extra level stops - up to four steps, every change in them a whole number.
        /// </summary>
        public static void AddExactFade(DeviceProgram prog, int[] from, int[] to, int ticks)
        {
            ticks = Math.Max(1, ticks);
            var whole = new int[3]; var extra = new int[3]; var sign = new int[3];
            var breaks = new List<int> { ticks };
            for (int c = 0; c < 3; c++)
            {
                int d = to[c] - from[c];
                whole[c] = d / ticks;                  // toward zero
                extra[c] = Math.Abs(d - whole[c] * ticks);
                sign[c] = Math.Sign(d);
                if (extra[c] > 0 && !breaks.Contains(extra[c])) breaks.Add(extra[c]);
            }
            breaks.Sort();
            int done = 0;
            var at = new int[] { from[0], from[1], from[2] };
            foreach (int b in breaks)
            {
                int len = b - done;
                for (int c = 0; c < 3; c++) at[c] += (whole[c] + (extra[c] > done ? sign[c] : 0)) * len;
                prog.Steps.Add(new ProgramStep(at[0], at[1], at[2], len * DeviceProgram.TickUnits));
                done = b;
            }
        }

        /// <summary>Duration units rounded to the nearest whole tick (at least one).</summary>
        static int AlignUnits(int units)
        {
            int ticks = (units + DeviceProgram.TickUnits / 2) / DeviceProgram.TickUnits;
            if (ticks < 1) ticks = 1;
            return ticks * DeviceProgram.TickUnits;
        }

        /// <summary>
        /// Whether a program plays its loop within `units` on the device: compiled - every step as
        /// long as it takes to reach its color (DeviceProgram.ReachTicks) - as a copy, so the program itself stays as its
        /// effect wrote it (its steps are lengthened, and its start set, where the brightness and the colors it is written
        /// with are known: the engine compiles it after scaling it). A program whose steps as written add up to more than a
        /// program may last (655 s, which Compile refuses until FitProgram has shortened it) fits: at such a pace every
        /// color is reached.
        /// </summary>
        public static bool FitsLoop(DeviceProgram prog, int units)
        {
            long written = 0;
            foreach (ProgramStep s in prog.Steps) written += s.Duration;
            return written > DeviceProgram.MaxTotalUnits || prog.Clone().TotalUnits <= units;
        }

        /// <summary>
        /// Scales step durations down so the total fits the 16-bit duration field (DeviceProgram.MaxTotalUnits, 655 s): in
        /// whole ticks, so a scaled program ends within DeviceProgram.MaxLoopUnits.
        /// </summary>
        public static void FitProgram(DeviceProgram prog)
        {
            if (prog == null || prog.Steps == null || prog.Steps.Count == 0) return;
            int total = 0;
            foreach (ProgramStep s in prog.Steps) total += s.Duration;
            if (total <= DeviceProgram.MaxTotalUnits) return;
            double k = DeviceProgram.MaxTotalUnits / (double)total;
            total = 0;
            foreach (ProgramStep s in prog.Steps)
            {
                // whole ticks, rounded down (the sum must shrink): see Units
                int d = (int)Math.Floor(s.Duration * k) / DeviceProgram.TickUnits * DeviceProgram.TickUnits;
                if (d < DeviceProgram.TickUnits) d = DeviceProgram.TickUnits;
                s.Duration = d; total += d;
            }
            // the minimum clamp can push the sum back over the limit: trim the longest steps
            int guard = 0;
            while (total > DeviceProgram.MaxTotalUnits && guard++ < 64)
            {
                ProgramStep longest = prog.Steps[0];
                foreach (ProgramStep s in prog.Steps) if (s.Duration > longest.Duration) longest = s;
                int room = longest.Duration - DeviceProgram.TickUnits;
                if (room <= 0) break;
                int over = total - DeviceProgram.MaxTotalUnits;
                int cut = Math.Min(room, (over + DeviceProgram.TickUnits - 1) / DeviceProgram.TickUnits * DeviceProgram.TickUnits);   // whole ticks
                longest.Duration -= cut; total -= cut;
            }
        }

        /// <summary>
        /// The colors of a thing that had one color until then: a
        /// list, that one color by default, whose colors it takes in turn.
        /// </summary>
        public static ParamSpec OneColorOrMore(string label, string def, string desc) { return ParamSpec.Colors("colors", label, new[] { def }, desc).InGroup("Colors"); }

        /// <summary>(IUpgradesParams) The one color of a layer of old as a list of that color (OneColorOrMore).</summary>
        public static void ColorToColors(Dictionary<string, object> p)
        {
            object v;
            if (p == null || !p.TryGetValue("color", out v)) return;
            p.Remove("color");
            if (!p.ContainsKey("colors") && v is string) p["colors"] = new List<object> { v };
        }

        /// <summary>Color number i of an endless run through the list (any i: -1 is the last one).</summary>
        public static int[] InTurn(List<int[]> colors, long i)
        {
            int n = colors.Count, k = (int)(i % n);
            return colors[k < 0 ? k + n : k];
        }

        /// <summary>The greatest whole number that divides both (both above 0).</summary>
        static int Gcd(int a, int b) { while (b != 0) { int r = a % b; a = b; b = r; } return a; }

        /// <summary>
        /// After how many steps a picture is the same again whose things wear n colors in turn: `things` of them
        /// at once, each taking the color `things` further on at its next step.
        /// </summary>
        public static int StepsOfColors(int n, int things) { return n / Gcd(n, things); }

        /// <summary>
        /// A loop of `seconds` through a color list at a LED, rising or falling through it, as the steps of prog:
        /// the six rainbow colors as the hue circle (AddHueLoop), any others as many as the pace has the ticks for
        /// (ThinLoop). sat: how far the colors are from white (Pale).
        /// </summary>
        public static void AddColorLoop(DeviceProgram prog, double seconds, List<int[]> colors, double sat, bool rising)
        {
            bool rainbow = colors.Count == RainbowSix.Length;
            for (int i = 0; i < RainbowSix.Length && rainbow; i++) rainbow = EffectParams.ToHex(colors[i]) == RainbowSix[i];
            if (rainbow) { AddHueLoop(prog, seconds, sat, rising); return; }
            List<int[]> kept = ThinLoop(seconds, Take(Pale(colors, sat), DeviceProgram.MaxSteps));
            int n = kept.Count;
            var order = new List<int[]>(n);
            for (int i = 0; i < n; i++) order.Add(kept[rising ? i : (n - i) % n]);
            int[] units = ShareLoop(seconds, order);
            for (int i = 0; i < n; i++) prog.Steps.Add(new ProgramStep(order[i][0], order[i][1], order[i][2], units[i]));
        }

        /// <summary>The colors at a saturation: 1 = as they are, 0 = white, as the hue circle's (HsvToRgb at full value).</summary>
        public static List<int[]> Pale(List<int[]> colors, double sat)
        {
            return sat >= 1 ? colors : colors.ConvertAll(c => Toward(new[] { 255, 255, 255 }, c, sat));
        }

        /// <summary>
        /// At most max colors of a list: the list itself when it is not longer (the caller's own list, handed back - every
        /// caller passes one EffectParams.Colors has just built, and none changes it), otherwise a new list of its first
        /// max; the source list is never changed. An empty or missing list is white alone. A stream's
        /// cap is the list's own, ParamSpec.MaxColors; a program's is what its steps hold (DeviceProgram.MaxSteps and parts
        /// of it). EffectParams.WithDefaults cuts a stored list to its spec's Max before any effect
        /// reads it, so a stream's list is within its cap whether or not its effect takes it here.
        /// </summary>
        public static List<int[]> Take(List<int[]> colors, int max)
        {
            if (colors == null || colors.Count == 0) return new List<int[]> { new int[] { 255, 255, 255 } };
            if (colors.Count <= max) return colors;
            return colors.GetRange(0, max);
        }

        // ---- helpers for hardware approximations of software effects ----

        /// <summary>color * k, clamped (new array).</summary>
        public static int[] Scaled(int[] c, double k)
        {
            return new int[] { ClampByte((int)Math.Round(c[0] * k)), ClampByte((int)Math.Round(c[1] * k)), ClampByte((int)Math.Round(c[2] * k)) };
        }

        /// <summary>
        /// from + (to - from) × k per channel, rounded (new array): a color at a level over a
        /// background, as the effects mix them in the stream (ColorMath.Mix). Over black it is Scaled(to, k).
        /// </summary>
        public static int[] Toward(int[] from, int[] to, double k)
        {
            return new int[] { ClampByte((int)Math.Round(from[0] + (to[0] - from[0]) * k)), ClampByte((int)Math.Round(from[1] + (to[1] - from[1]) * k)), ClampByte((int)Math.Round(from[2] + (to[2] - from[2]) * k)) };
        }

        /// <summary>Loop start color = the color of the last step (seamless loop).</summary>
        public static void StartFromLastStep(DeviceProgram prog)
        {
            if (prog.Steps.Count == 0) return;
            ProgramStep s = prog.Steps[prog.Steps.Count - 1];
            prog.StartR = s.R; prog.StartG = s.G; prog.StartB = s.B;
        }

        /// <summary>
        /// The wave of a pattern that travels towards an edge of the zone: one that runs toward its center, which lies at that
        /// edge. towardX / towardY: +1 = right / down, -1 = left /
        /// up, 0 = axis unused.
        /// </summary>
        public static void WaveToward(WaveSettings w, int towardX, int towardY, double cyclesAcross)
        {
            w.Enabled = true;
            w.Outward = false;
            w.AxisX = towardX != 0;
            w.AxisY = towardY != 0;
            if (!w.AxisX && !w.AxisY) { w.AxisX = true; towardX = 1; }
            w.OriginX = w.AxisX ? (towardX > 0 ? 1.0 : 0.0) : 0.5;
            w.OriginY = w.AxisY ? (towardY > 0 ? 1.0 : 0.0) : 0.5;
            w.Repeats = cyclesAcross;
        }

        /// <summary>Wave block for a pattern travelling along the (ca, sa) direction (nearest axis), reversed when asked.</summary>
        public static void WaveAlong(WaveSettings w, double ca, double sa, bool reverse, double cyclesAcross)
        {
            bool x = Math.Abs(ca) >= Math.Abs(sa);
            double sign = (x ? ca : sa) * (reverse ? -1.0 : 1.0);
            int dir = sign >= 0 ? 1 : -1;
            WaveToward(w, x ? dir : 0, x ? 0 : dir, cyclesAcross);
        }
    }
}
