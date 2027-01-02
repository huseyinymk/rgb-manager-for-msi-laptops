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
    /// The keyboard and the strips along the laptop's front edge as one picture - the
    /// deck, as the laptop is seen from above: an animated effect that the keyboard and such a strip both show with the
    /// same settings plays ONCE across both, the strips as rows below the keyboard's last row, and each zone shows its
    /// part of it. "Matrix rain": a drop that leaves the keyboard's bottom row goes on into the bar LEDs under its column,
    /// and the two never drift apart. Until then every zone played its own copy - its own clock, its own drops -, and
    /// the same effect on the keyboard and the bar ran side by side, each out of step with the other.
    ///
    /// Which strips: a strip whose device package says it runs along the front edge (DevicePackages.OnFrontEdge, the
    /// zone's "edge": "front"; the reference machine's RGB Matrix Bar) - the app knows no laptop of its own. Which
    /// layers: a layer at the top level of the keyboard's design (not inside a trigger or a sequence, whose passes
    /// restart their layers) and one at the top level of such a strip's, with the same effect and the same settings
    /// (Json.ValueEquals, the defaults filled in), both switched on and painting a LED of their zones (Candidates), in
    /// designs that are on and not in Hardware mode (there the devices play from their own memories). The effect moves
    /// (not Static), and it is the zone's picture alone: an effect that reacts to keys or lights particular keys is the
    /// keyboard's, a reading of the machine (a gauge, the clock) and an effect of the device's own programs are not an
    /// animation of this kind, and frames or per-LED colors are one zone's content (Linkable).
    ///
    /// A link is made when both designs have the layer, and it holds while either still has it, whether the layer shows
    /// at the moment or not: a trigger that covers the keyboard's rain for a while - or another design, an edit, Hardware
    /// mode on the keyboard - leaves the bar's going on, and when the keyboard has the rain again it comes back into the
    /// rain the bar is in: the bar is not disturbed, the keyboard is in step with it again. The
    /// link's own clock and state render the effect for the deck once a frame - at the first request of a render time -
    /// and every compositor of a zone of the deck takes its zone's LEDs from that one picture (its mask, opacity, blend
    /// and entrance or exit are applied on its own, as for any layer). A link that no zone of the deck has any more goes,
    /// its clock and state with it - and so does one whose effect threw on the deck, at the next change of the designs
    /// (its message is LastError, reported by the render loop).
    ///
    /// The deck's geometry: the keyboard's LEDs where they are, the strips' one key row each below its last row (a row
    /// is the keyboard's height over its rows), each from the keyboard's outermost key centre on the left to the one on
    /// the right (across the keyboard's whole width until then); a zone of the keyboard's
    /// kind (Keyboard: an effect draws it as it draws a keyboard, in key units), with the keyboard's columns and one row
    /// more per strip, no layout (the strips' LEDs are no keys), and LED ids of its own for the strips' LEDs (theirs may
    /// be the keyboard's). A link whose layers leave LEDs out (a mask) is drawn on a
    /// deck of its own: each strip's covered LEDs from the keyboard's outermost covered key centre on the left to the one
    /// on the right, the covered LEDs the picture's mask (Shape) - a moving effect turns on the mask's outermost keys and
    /// the strips' end LEDs at once, and the two stay in step.
    /// Render thread only: the render loop's compositors call it, and the loop updates the links (Update) between frames.
    /// </summary>
    public sealed class DeckScenes
    {
        /// <summary>One effect both the keyboard and a front strip show: its settings, and the clock and state it plays with.</summary>
        sealed class Link
        {
            public string EffectId;
            public IEffect Effect;
            public Dictionary<string, object> Params;   // the layers' settings with their defaults (EffectParams.WithDefaults)
            public RenderContext Ctx;                   // its Leds and Zone: the deck's, or the deck of its own (Shape)
            public byte[] Rgb;                          // the deck's picture of this render time
            public double Start;                        // its clock's origin (the render time of its first picture)
            public double LastNow = double.NaN;         // the render time of its last picture, NaN = none yet
            public bool Failed;                         // the effect threw on the deck (LastError): the zones play it on their own again, and Update drops the link
            // the deck's LEDs the layers that hold it cover - each zone's as its holding
            // layers last had it -, and as the picture's mask (ctx.Mask: their indices, null = every LED)
            public bool[] Cover;
            public int[] Mask;
            public WideKeys.Drawing Wide;               // the picture over the keyboard's wide keys (IOverKeys), null = the LEDs as they are
        }

        /// <summary>A layer of a deck zone's design that could be linked (see Update).</summary>
        struct Candidate
        {
            public string ZoneId;                       // the zone whose design has it
            public string EffectId;
            public IEffect Effect;
            public Dictionary<string, object> Params;
            public List<int> Mask;                      // the layer's mask - the LED ids it covers -, null = every LED (Shape)
        }

        readonly ZoneInfo _deck;
        readonly string _keyboard;                                     // the keyboard zone's id
        readonly List<string> _strips = new List<string>();           // the front strips' ids
        readonly Dictionary<string, int> _first = new Dictionary<string, int>(StringComparer.Ordinal);   // zone id: its first LED in the deck
        readonly Dictionary<string, int> _count = new Dictionary<string, int>(StringComparer.Ordinal);   // zone id: its LEDs
        readonly Dictionary<string, HashSet<int>> _ids = new Dictionary<string, HashSet<int>>(StringComparer.Ordinal);   // zone id: its own LED ids (a layer's mask names them)
        readonly Dictionary<string, Dictionary<int, int>> _index = new Dictionary<string, Dictionary<int, int>>(StringComparer.Ordinal);   // zone id: its LED ids' places in the deck (Shape)
        List<Link> _links = new List<Link>();
        int _version;
        volatile string _lastError;
        static long _paramsVersions;   // each link's state its own ParamsVersion (EffectConfig.IsCurrent)

        DeckScenes(ZoneInfo keyboard, List<ZoneInfo> strips)
        {
            _keyboard = keyboard.Id;
            int rows = Math.Max(1, keyboard.Rows), deckRows = rows + strips.Count;
            double squeeze = (double)rows / deckRows;   // the keyboard's part of the deck's height
            var leds = new List<LedPoint>();
            _first[keyboard.Id] = 0; _count[keyboard.Id] = keyboard.Leds.Length; _ids[keyboard.Id] = IdsOf(keyboard); _index[keyboard.Id] = IndexOf(keyboard, 0);
            foreach (LedPoint p in keyboard.Leds)
            {
                leds.Add(p.Copy(squeeze));
            }
            int nextId = PackageValidator.MaxLedId + 1;   // the strips' LEDs: ids no package gives (a strip's may be a keyboard's)
            // a strip runs from the keyboard's outermost key centre on the left to the one on
            // the right: its first and last LEDs are the deck's ends with them, and a linked effect that moves - Juggle, Comet,
            // Scanner, Collision, Sweep, Bouncing ball, whose walls are the outermost LEDs (EffectSupport.Extent) - turns on
            // the keyboard's outermost keys and the strip's end LEDs at once. The strips spread across the keyboard's whole
            // width (the reference bar's LEDs from 0 to 1, the keyboard's key centres from 0.0215 to 0.9763), so the deck's
            // walls were the bar's ends, and on the keyboard a dot went 0.36 of a key past its outermost key on the left and
            // 0.40 on the right before it turned. Matrix rain's drops that fall from a key column into the bar find their
            // LEDs by x: those under a column move by at most 0.024 of the width (about a LED of the bar at its ends).
            double kMin, kMax;
            EffectSupport.Extent(keyboard.Leds, false, out kMin, out kMax);
            for (int j = 0; j < strips.Count; j++)
            {
                ZoneInfo s = strips[j];
                _strips.Add(s.Id);
                _first[s.Id] = leds.Count; _count[s.Id] = s.Leds.Length; _ids[s.Id] = IdsOf(s); _index[s.Id] = IndexOf(s, leds.Count);
                float y = (float)((rows + j + 0.5) / deckRows);   // one key row below the last one
                double sMin, sMax;
                EffectSupport.Extent(s.Leds, false, out sMin, out sMax);
                foreach (LedPoint p in s.Leds)
                {
                    var q = new LedPoint();
                    // (a strip whose LEDs all stand at one x - one LED - in the middle of the keyboard's)
                    double along = sMax > sMin ? (p.X - sMin) / (sMax - sMin) : 0.5;
                    q.Id = nextId++; q.X = (float)(kMin + along * (kMax - kMin)); q.Y = y; q.PY = y; q.Row = rows + j;
                    leds.Add(q);
                }
            }
            _deck = new ZoneInfo(keyboard.Id + "+deck", ZoneType.Keyboard, leds.ToArray(), keyboard.Width, keyboard.Height / squeeze, deckRows,
                                 keyboard.Columns, keyboard.Limits, null, "", null);
        }

        /// <summary>
        /// The deck of a machine's zones: its first keyboard and the strips that run along its front edge - null when it
        /// has no keyboard or no such strip (nothing is linked then).
        /// </summary>
        public static DeckScenes For(IEnumerable<ZoneInfo> zones)
        {
            ZoneInfo keyboard = null;
            var strips = new List<ZoneInfo>();
            if (zones != null)
                foreach (ZoneInfo z in zones)
                {
                    if (z == null) continue;
                    if (keyboard == null && z.Type == ZoneType.Keyboard) keyboard = z;
                    else if (DevicePackages.OnFrontEdge(z)) strips.Add(z);
                }
            return keyboard != null && strips.Count > 0 ? new DeckScenes(keyboard, strips) : null;
        }

        /// <summary>The deck as one zone (the keyboard's LEDs, then the strips' rows): what the linked effects draw on.</summary>
        public ZoneInfo Zone { get { return _deck; } }

        /// <summary>Goes up whenever the links change: a compositor asks for a layer's link again (LinkOf) when it has moved on.</summary>
        public int Version { get { return _version; } }

        /// <summary>
        /// The message of the last effect that threw on the deck ("&lt;effect id&gt; on the keyboard and
        /// front strip's picture: …"), or null: the render loop reports a new one (NoteEffectErrors), as a compositor's. It
        /// was swallowed - the link was dropped and the zones played their own copies again, out of step, with nothing said.
        /// </summary>
        public string LastError { get { return _lastError; } }

        /// <summary>true for a zone of the deck (its compositors are handed this object).</summary>
        public bool Has(string zoneId) { return zoneId != null && _first.ContainsKey(zoneId); }

        /// <summary>
        /// An effect the deck can play for its zones: it moves, and it is a picture of the zone alone - not a key
        /// reaction, particular keys, a reading of the machine, the device's own program or one zone's content (frames,
        /// per-LED colors: a parameter with LEDs in it).
        /// </summary>
        static bool Linkable(IEffect fx)
        {
            if (fx == null || (fx.Caps & EffectCaps.Static) != 0) return false;
            if (fx is IInputEffect || fx is IKeysEffect || fx is IReactiveEffect || fx is IHardwareEffect) return false;
            if (fx is INeedsSignals || fx is IDynamicStatic || fx is ISelfShowing || fx is IBurstAnimation) return false;
            if (fx.Category == "System") return false;   // the clock, the timer, the sound, the screen: readings too
            ParamSpec[] specs = fx.Params;
            if (specs != null) foreach (ParamSpec s in specs) if (s != null && (s.Type == ParamType.KeyMap || s.Type == ParamType.Frames)) return false;
            return true;
        }

        /// <summary>
        /// Between frames, when the design of a zone of the deck changed: a link is made for a layer the keyboard's design
        /// and a front strip's both have (see the class summary), and it stays - with its clock and state - while either
        /// of them still has it: the zone that went on with it is not disturbed, and the one that played something else
        /// for a while (another design, an edit, Hardware mode) comes back into that running picture. A link that no zone
        /// of the deck has any more goes. design = a zone's design in use (null: none); resolve = the zone's effect lookup
        /// (an effect the zone cannot show is none).
        /// </summary>
        public void Update(Func<string, DeviceDesign> design, Func<string, Func<string, IEffect>> resolve)
        {
            var kb = new List<Candidate>();
            Candidates(_keyboard, design(_keyboard), resolve(_keyboard), _ids[_keyboard], kb);
            var strips = new List<Candidate>();
            foreach (string s in _strips) Candidates(s, design(s), resolve(s), _ids[s], strips);
            var links = new List<Link>();
            // a link whose effect threw on the deck goes too, so that a change of the designs can make
            // it anew; it stayed, and as Find saw it no new link was made for the session - the zones apart for good
            foreach (Link k in _links)
                if (!k.Failed && (Holds(kb, k) || Holds(strips, k))) links.Add(k);
            // a new one only where both have the layer: a zone alone plays its own picture, in its own shape (a centred
            // or a vertical effect of the keyboard would move by the bar's row below it)
            foreach (Candidate c in kb)
            {
                if (Find(links, c) != null) continue;
                foreach (Candidate s in strips)
                    if (s.EffectId == c.EffectId && Json.ValueEquals(s.Params, c.Params)) { links.Add(NewLink(c)); break; }
            }
            // every link's picture on the LEDs its layers cover - worked out again with
            // the masks, which may change while the links stay
            foreach (Link k in links) Shape(k, kb, strips);
            bool same = links.Count == _links.Count;
            for (int i = 0; same && i < links.Count; i++) same = ReferenceEquals(links[i], _links[i]);
            if (same) return;
            _links = links;
            _version++;
        }

        /// <summary>true when one of a zone's layers (candidates) is the link's effect with its settings.</summary>
        static bool Holds(List<Candidate> candidates, Link k)
        {
            foreach (Candidate c in candidates) if (c.EffectId == k.EffectId && Json.ValueEquals(c.Params, k.Params)) return true;
            return false;
        }

        /// <summary>
        /// The layers of a zone's design that could be linked (see the class summary): at the top level, switched on, with
        /// a LED of the zone (ids: the zone's own LED ids) - a layer on no key, or whose mask names none of the zone's LEDs
        /// (another zone's design taken for it), paints nothing there, as the compositor has it.
        /// </summary>
        static void Candidates(string zoneId, DeviceDesign d, Func<string, IEffect> resolve, HashSet<int> ids, List<Candidate> into)
        {
            if (d == null || !d.Enabled || d.Mode == RenderMode.Hardware || d.Layers == null || resolve == null) return;
            foreach (Layer l in d.Layers)
            {
                if (l == null || !l.Enabled || l.IsGroup || l.PaintsNothing || !Meets(l.Mask, ids)) continue;
                IEffect fx = null;
                try { fx = resolve(l.EffectId); } catch { }
                if (!Linkable(fx)) continue;
                var c = new Candidate();
                c.ZoneId = zoneId; c.EffectId = l.EffectId; c.Effect = fx; c.Params = EffectParams.WithDefaults(l.Params, fx.Params); c.Mask = l.Mask;
                into.Add(c);
            }
        }

        /// <summary>A zone's own LED ids.</summary>
        static HashSet<int> IdsOf(ZoneInfo zone)
        {
            var ids = new HashSet<int>();
            foreach (LedPoint p in zone.Leds) ids.Add(p.Id);
            return ids;
        }

        /// <summary>A zone's LED ids and their places in the deck (its first LED at first; an id given twice keeps its first place).</summary>
        static Dictionary<int, int> IndexOf(ZoneInfo zone, int first)
        {
            var index = new Dictionary<int, int>();
            for (int i = 0; i < zone.Leds.Length; i++) if (!index.ContainsKey(zone.Leds[i].Id)) index.Add(zone.Leds[i].Id, first + i);
            return index;
        }

        /// <summary>
        /// What a link's picture is drawn on, by the masks of the layers
        /// that hold it. Where they cover every LED of their zones it is the deck itself (no mask), as before. Where a mask
        /// leaves LEDs out, the link has a deck of its own, made again when the masks change: the keyboard's LEDs where they
        /// are, and each strip's covered LEDs spread over the range of the keyboard's covered ones - the spread, for
        /// the covered LEDs -, the covered LEDs its mask (ctx.Mask): a moving effect's walls (EffectSupport.Extent) are then
        /// the mask's outermost keys and the strips' end LEDs at once, and the keyboard and the bar stay in step. The
        /// picture was drawn on the whole deck: a dot of a layer on the keys left of the numpad turned past the numpad,
        /// out of sight, where the bar's end LED turned it. A zone whose layers hold the link no more keeps what they
        /// covered - the zone that goes on with the picture is not disturbed when the other plays something else for a while.
        /// A keyboard mask at one place across (a column of keys straight above each other) spreads the strips over the
        /// keyboard's whole range. The other strip LEDs - a strip's mask leaves them out - follow the same
        /// spread, kept on the deck (0 .. 1); Matrix rain's drops find their bar LEDs by that x.
        /// </summary>
        void Shape(Link k, List<Candidate> kb, List<Candidate> strips)
        {
            LedPoint[] deck = _deck.Leds;
            var cover = new bool[deck.Length];
            if (k.Cover != null) Array.Copy(k.Cover, cover, cover.Length);
            else for (int i = 0; i < cover.Length; i++) cover[i] = true;
            CoverZone(_keyboard, kb, k, cover);
            foreach (string s in _strips) CoverZone(s, strips, k, cover);
            int covered = 0;
            for (int i = 0; i < cover.Length; i++) if (cover[i]) covered++;
            int[] mask = null;
            if (covered < cover.Length)
            {
                mask = new int[covered];
                for (int i = 0, m = 0; i < cover.Length; i++) if (cover[i]) mask[m++] = i;
            }
            k.Cover = cover;
            if (SameMask(mask, k.Mask) && k.Ctx.Leds != null) return;   // (the same LEDs: the arrays the effect knows stay)
            k.Mask = mask;
            if (mask == null) { k.Ctx.Leds = deck; k.Ctx.Zone = _deck; k.Wide = WideKeys.Drawing.For(k.Effect, deck); return; }
            // the keyboard's LEDs where they are; the range across of its covered ones (and of all of them)
            int kbCount = _count[_keyboard];
            var leds = new LedPoint[deck.Length];
            double lo = double.PositiveInfinity, hi = double.NegativeInfinity, allLo = double.PositiveInfinity, allHi = double.NegativeInfinity;
            for (int i = 0; i < kbCount; i++)
            {
                leds[i] = deck[i];
                allLo = Math.Min(allLo, deck[i].X); allHi = Math.Max(allHi, deck[i].X);
                if (cover[i]) { lo = Math.Min(lo, deck[i].X); hi = Math.Max(hi, deck[i].X); }
            }
            if (!(hi - lo >= EffectSupport.OnePlace)) { lo = allLo; hi = allHi; }
            if (!(hi >= lo)) { lo = 0; hi = 1; }   // (a keyboard without LEDs)
            // each strip's covered LEDs over that range: their own spread on the deck (the same order) stretched
            foreach (string s in _strips)
            {
                int first = _first[s], count = _count[s];
                double sLo = double.PositiveInfinity, sHi = double.NegativeInfinity;
                for (int j = 0; j < count; j++) if (cover[first + j]) { sLo = Math.Min(sLo, deck[first + j].X); sHi = Math.Max(sHi, deck[first + j].X); }
                if (!(sHi >= sLo)) for (int j = 0; j < count; j++) { sLo = Math.Min(sLo, deck[first + j].X); sHi = Math.Max(sHi, deck[first + j].X); }
                for (int j = 0; j < count; j++)
                {
                    LedPoint p = deck[first + j];
                    double along = sHi > sLo ? (p.X - sLo) / (sHi - sLo) : 0.5;   // (a strip's covered LEDs at one x: the middle)
                    var q = new LedPoint();
                    q.Id = p.Id; q.X = (float)EffectSupport.Clamp(lo + along * (hi - lo), 0, 1); q.Y = p.Y; q.PY = p.PY; q.Row = p.Row;
                    leds[first + j] = q;
                }
            }
            k.Ctx.Leds = leds;
            k.Ctx.Zone = _deck.WithLeds(leds);
            k.Wide = WideKeys.Drawing.For(k.Effect, leds);
        }

        /// <summary>
        /// A zone's part of a link's cover (Shape): the LEDs of the zone's layers that
        /// hold the link - every LED where one of them has no mask -, and as it was where none of them holds it now.
        /// </summary>
        void CoverZone(string zoneId, List<Candidate> candidates, Link k, bool[] cover)
        {
            bool holds = false, all = false;
            var ids = new List<int>();
            foreach (Candidate c in candidates)
            {
                if (c.ZoneId != zoneId || c.EffectId != k.EffectId || !Json.ValueEquals(c.Params, k.Params)) continue;
                holds = true;
                if (c.Mask == null) all = true;
                else ids.AddRange(c.Mask);
            }
            if (!holds) return;
            int first = _first[zoneId], count = _count[zoneId];
            for (int j = 0; j < count; j++) cover[first + j] = all;
            if (all) return;
            Dictionary<int, int> index = _index[zoneId];
            foreach (int id in ids)
            {
                int at;
                if (index.TryGetValue(id, out at)) cover[at] = true;
            }
        }

        /// <summary>Two masks the same: both none (every LED), or the same indices in the same order.</summary>
        static bool SameMask(int[] a, int[] b)
        {
            if (a == null || b == null) return a == null && b == null;
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        /// <summary>A layer's mask meets the zone: every LED (null), or one of the zone's ids among its own.</summary>
        static bool Meets(List<int> mask, HashSet<int> ids)
        {
            if (mask == null) return true;
            foreach (int id in mask) if (ids.Contains(id)) return true;
            return false;
        }

        static Link Find(List<Link> links, Candidate c)
        {
            foreach (Link k in links) if (k.EffectId == c.EffectId && Json.ValueEquals(k.Params, c.Params)) return k;
            return null;
        }

        Link NewLink(Candidate c)
        {
            var k = new Link();
            k.EffectId = c.EffectId; k.Effect = c.Effect; k.Params = c.Params;
            k.Rgb = new byte[_deck.Leds.Length * 3];
            var st = new EffectState();
            st.ParamsVersion = System.Threading.Interlocked.Increment(ref _paramsVersions);
            var ctx = new RenderContext();
            ctx.Leds = _deck.Leds; ctx.Rgb = k.Rgb; ctx.Zone = _deck; ctx.State = st; ctx.Params = new EffectParams(k.Params);
            k.Ctx = ctx;
            return k;
        }

        /// <summary>
        /// A compositor's layer: its link, or null when the zone plays it on its own. topLevel = the layer sits in no
        /// trigger or sequence; prm = its settings with their defaults (the compositor's own for the layer).
        /// </summary>
        public object LinkOf(string zoneId, string effectId, Dictionary<string, object> prm, bool topLevel)
        {
            if (!topLevel || !Has(zoneId)) return null;
            foreach (Link k in _links) if (!k.Failed && k.EffectId == effectId && Json.ValueEquals(k.Params, prm)) return k;
            return null;
        }

        /// <summary>
        /// The zone's part of the linked effect's picture at render time now, into dst (the zone's LEDs × 3): the first
        /// request of a render time draws the deck, the others take the same picture. false when the link is gone or the
        /// effect failed on the deck - the compositor then draws the layer itself. Its clock starts at its first picture;
        /// a step between two pictures counts 0.25 s at the most, as a layer's does.
        /// </summary>
        public bool Render(object link, string zoneId, double now, byte[] dst)
        {
            var k = link as Link;
            int first, count;
            if (k == null || k.Failed || !_first.TryGetValue(zoneId, out first) || !_count.TryGetValue(zoneId, out count) || dst == null || dst.Length < count * 3) return false;
            if (!(k.LastNow == now))
            {
                RenderContext ctx = k.Ctx;
                double dt = 0;
                if (double.IsNaN(k.LastNow)) k.Start = now;
                else { dt = now - k.LastNow; if (dt < 0) dt = 0; if (dt > 0.25) dt = 0.25; }
                // the LEDs the layers that hold the link cover, on the deck
                // Shape made for them (null: every LED, the deck itself): a moving effect's walls (EffectSupport.Extent) are
                // the mask's outermost keys and the strips' end LEDs at once; each compositor still lays its own layer's mask
                // over its part. The picture was drawn with no mask, its walls the deck's ends - past a mask's edge
                ctx.T = Math.Max(0, now - k.Start); ctx.Dt = dt; ctx.Show = 1.0; ctx.Input = null; ctx.Mask = k.Mask;
                Array.Clear(k.Rgb, 0, k.Rgb.Length);
                try { if (k.Wide != null) k.Wide.Render(k.Effect, ctx); else k.Effect.Render(ctx); }
                catch (Exception ex) { k.Failed = true; _lastError = k.EffectId + " on the keyboard and front strip's picture: " + ex.Message; return false; }
                k.LastNow = now;
            }
            Buffer.BlockCopy(k.Rgb, first * 3, dst, 0, count * 3);
            return true;
        }
    }
}
