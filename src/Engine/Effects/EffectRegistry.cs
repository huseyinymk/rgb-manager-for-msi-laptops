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
using System.Collections.ObjectModel;
using System.Reflection;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// Catalogue of every effect the app can run: discovered by reflection over this assembly (any public,
    /// non-abstract IEffect with a parameterless constructor). Effects come compiled into the exe only,
    /// as the drivers do: the plug-ins (Plugins\*.dll loaded from the data folder) are gone. Effects are stateless
    /// singletons — per-layer state lives in EffectState — so one instance can serve every layer and every thread.
    /// Thread safety: every member takes an internal lock; returned lists are snapshots / read-only.
    /// </summary>
    public static class EffectRegistry
    {
        const string DefaultId = "static";   // GetOrDefault's effect

        static readonly object _lock = new object();
        static readonly Dictionary<string, IEffect> _byId = new Dictionary<string, IEffect>(StringComparer.Ordinal);
        static ReadOnlyCollection<IEffect> _sorted;
        static bool _builtInsLoaded;
        static string _discoveryError = "";

        /// <summary>The last problem the discovery of the effects met (a type that failed to load or to be made; empty when none).</summary>
        public static string DiscoveryError { get { lock (_lock) { EnsureBuiltIns(); return _discoveryError; } } }

        // ------------------------------------------------------------------ lookup

        /// <summary>The effect with this id, or null when unknown.</summary>
        public static IEffect Get(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            lock (_lock)
            {
                EnsureBuiltIns();
                IEffect e;
                return _byId.TryGetValue(id, out e) ? e : null;
            }
        }

        /// <summary>The effect with this id, or the "static" effect when unknown.</summary>
        public static IEffect GetOrDefault(string id)
        {
            IEffect e = Get(id);
            if (e != null) return e;
            return Get(DefaultId);
        }

        /// <summary>Every effect, sorted by CategoryRank (static, animated and hardware effects together, then reactive, system, custom) and then by name. Read-only snapshot.</summary>
        public static IList<IEffect> All
        {
            get
            {
                lock (_lock)
                {
                    EnsureBuiltIns();
                    if (_sorted == null)
                    {
                        var list = new List<IEffect>(_byId.Values);
                        list.Sort(CompareEffects);
                        _sorted = new ReadOnlyCollection<IEffect>(list);
                    }
                    return _sorted;
                }
            }
        }

        /// <summary>
        /// The effects a zone of this shape offers. Key presses and the lock-key lights need a keyboard, a picture in
        /// rows and columns (a game, text, an icon) a keyboard or a matrix; everything else runs on every zone -
        /// statics and exact hardware effects from the device's memory where it has one, the rest streamed or, in
        /// Hardware mode, as an in-device approximation. What the zone's DEVICE can do narrows this further
        /// (Capabilities.OfEffect). The frame animation is among them: its editor paints whichever zone it is opened from.
        /// </summary>
        public static IEnumerable<IEffect> For(ZoneType type)
        {
            IList<IEffect> all = All;
            var list = new List<IEffect>(all.Count);
            bool keys = type == ZoneType.Keyboard, rows = type == ZoneType.Keyboard || type == ZoneType.Matrix;
            foreach (IEffect e in all)
            {
                // key presses and lock-key lights need keys; IRowsEffect: a picture in rows and columns - a game,
                // an icon, a trace, scrolling text - has no stage on one row of LEDs or on one light (Capabilities: the
                // same rule, with what the zone's device can do)
                if (!keys && Capabilities.NeedsKeys(e)) continue;
                if (!rows && Capabilities.NeedsRows(e)) continue;
                list.Add(e);
            }
            return list;
        }

        /// <summary>
        /// The settings an effect offers on a zone - the rows of its settings panel: an
        /// IZoneParams effect's rows for that zone (only what the zone has, named with its words and in the language of
        /// the pages), any other effect's Params. A broken ParamsFor falls back on Params: the panel still has rows.
        /// Less the settings that do nothing on a zone of this kind (ParamSpec.OnRow, OnArea) and the choices it has no room for
        /// (OnDigits): a single light offered the direction of a fill, the number of a pinwheel's arms and an axis.
        /// </summary>
        public static ParamSpec[] ParamsFor(IEffect fx, ZoneInfo zone, string language)
        {
            if (fx == null) return new ParamSpec[0];
            ParamSpec[] all = AllParamsFor(fx, zone, language);
            int has = zone == null || zone.Is2D ? ParamSpec.Area : zone.Type == ZoneType.Point ? 0 : ParamSpec.Row;
            return Array.ConvertAll(has == ParamSpec.Area ? all : Array.FindAll(all, p => p == null || p.Zone <= has), p => p != null ? p.For(zone) : null);
        }

        static ParamSpec[] AllParamsFor(IEffect fx, ZoneInfo zone, string language)
        {
            var zoned = fx as IZoneParams;
            if (zoned != null)
            {
                try { ParamSpec[] rows = zoned.ParamsFor(zone, language ?? ""); if (rows != null) return rows; }
                catch { }
            }
            return fx.Params ?? new ParamSpec[0];
        }

        /// <summary>Sort rank of a category name: Static, Animated and Hardware 1 (one heading in the effect list, by name), Reactive 2, System 3, Custom 5, anything else 6.</summary>
        static int CategoryRank(string category)
        {
            switch (category)
            {
                case "Static": return 1;     // the list's "Static" heading went the way of "Hardware"
                case "Animated": return 1;
                case "Reactive": return 2;
                case "System": return 3;
                case "Hardware": return 1;   // among the other effects, by name (the list no longer has a "Hardware" heading)
                case "Custom": return 5;
                default: return 6;
            }
        }

        /// <summary>
        /// Optional translation of effect names for the UI (set by the app: L.T). Summarize() runs names through it;
        /// the engine itself stays language-neutral.
        /// </summary>
        public static Func<string, string> NameTranslator;

        static string Tr(string name)
        {
            Func<string, string> t = NameTranslator;
            if (t == null || name == null) return name;
            try { return t(name) ?? name; } catch { return name; }
        }

        static int CompareEffects(IEffect a, IEffect b)
        {
            int ra = CategoryRank(a.Category), rb = CategoryRank(b.Category);
            if (ra != rb) return ra.CompareTo(rb);
            int n = string.Compare(a.Name ?? "", b.Name ?? "", StringComparison.OrdinalIgnoreCase);
            if (n != 0) return n;
            return string.Compare(a.Id ?? "", b.Id ?? "", StringComparison.Ordinal);
        }

        // ------------------------------------------------------------------ discovery

        // called under _lock
        static void EnsureBuiltIns()
        {
            if (_builtInsLoaded) return;
            _builtInsLoaded = true;
            try { DiscoverEffects(); }
            catch (Exception ex) { _discoveryError = "discovery: " + ex.Message; }
        }

        /// <summary>
        /// Makes one of every effect this assembly declares (see the class summary). Called under _lock.
        /// It took the assembly and returned how many it made - for the plug-ins' loader and a public wrapper,
        /// both gone: the one caller passed this assembly and dropped the count.
        /// </summary>
        static void DiscoverEffects()
        {
            Assembly asm = typeof(EffectRegistry).Assembly;
            Type[] types;
            try { types = asm.GetTypes(); }
            catch (ReflectionTypeLoadException ex) { types = ex.Types; _discoveryError = asm.GetName().Name + ": some types failed to load"; }
            catch (Exception ex) { _discoveryError = asm.GetName().Name + ": " + ex.Message; return; }
            if (types == null) return;
            Type iface = typeof(IEffect);
            foreach (Type t in types)
            {
                try
                {
                    if (t == null || !t.IsClass || t.IsAbstract || !t.IsPublic && !t.IsNestedPublic) continue;
                    if (!iface.IsAssignableFrom(t)) continue;
                    if (t.ContainsGenericParameters) continue;
                    ConstructorInfo ctor = t.GetConstructor(Type.EmptyTypes);
                    if (ctor == null || !ctor.IsPublic) continue;
                    IEffect e = Activator.CreateInstance(t) as IEffect;
                    if (e == null || string.IsNullOrEmpty(e.Id)) continue;
                    _byId[e.Id] = e;
                    _sorted = null;
                }
                catch (Exception ex)
                {
                    _discoveryError = (t != null ? t.FullName : "?") + ": " + ex.Message;
                }
            }
        }

        // ------------------------------------------------------------------ UI helpers

        /// <summary>
        /// Short description of a layer for lists: "Rainbow wave", "Static color #ff0000", "Frame animation (3 frames)" - its
        /// words in the language of the pages where the app has set NameTranslator, in English where not.
        /// Each summary is one text with its values in it (Fill: "{0} ({1})" - contributing.md: no
        /// text stands beside a value by hand), and the layer's parameters are read with their defaults
        /// (EffectParams.WithDefaults), as the effect reads them: a Scrolling text layer without its "text" showed empty
        /// quotes where the effect scrolls its default, and the static color's default was a copy of the effect's own.
        /// </summary>
        public static string Summarize(Layer layer)
        {
            if (layer == null) return "";
            IEffect e = Get(layer.EffectId);
            if (e == null) return Fill(Tr("Unknown effect ({0})"), layer.EffectId ?? "");
            var p = new EffectParams(EffectParams.WithDefaults(layer.Params, e.Params));
            string name = Tr(e.Name);
            switch (e.Id)
            {
                case "static":
                    return Fill(Tr("{0} {1}"), name, EffectParams.ToHex(p.Color("color", DefaultOf(e, "color"))));
                case "frames":
                    {
                        List<object> frames = p.List("frames");
                        int n = frames == null ? 0 : frames.Count;
                        return Fill(Tr("{0} ({1})"), name, n == 1 ? Tr("1 frame") : Fill(Tr("{0} frames"), n.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                    }
                case "textScroll":
                    return Fill(Tr("{0} \"{1}\""), name, p.Str("text", DefaultOf(e, "text")));
                default:
                    return name;
            }
        }

        /// <summary>
        /// A text of the language of the pages (Tr: the texts stay literals of Tr's calls, which the
        /// language check reads) with its {0}, {1} ... filled in, in order - a value is put in after the ones before it, so
        /// a value that holds "{1}" itself (a message of Scrolling text, which comes last) is not filled in again.
        /// </summary>
        static string Fill(string text, params string[] values)
        {
            for (int i = 0; i < values.Length; i++) text = text.Replace("{" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}", values[i]);
            return text;
        }

        /// <summary>The default of an effect's text setting (a color, a message): what the effect falls back on.</summary>
        static string DefaultOf(IEffect e, string key)
        {
            ParamSpec[] specs = e.Params;
            if (specs != null) foreach (ParamSpec s in specs) if (s != null && s.Key == key) return s.Default as string ?? "";
            return "";
        }
    }
}
