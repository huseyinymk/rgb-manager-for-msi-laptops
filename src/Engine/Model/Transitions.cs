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

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// How a layer comes into view (Layer.Enter) or leaves it (Layer.Exit). A transition lights nothing by
    /// itself: the layer's effect plays on every LED it paints as always, and the transition decides how much of
    /// it each LED shows (0..1) while it runs - the whole layer at once (fade), from the middle outwards (wave,
    /// curtain), from one side to the other (wipe) or LED by LED in no order (sparkle). The compositor multiplies
    /// that visibility into the layer's opacity, so what is below the layer shows through in the meantime.
    /// </summary>
    public class LayerTransition
    {
        public string Kind { get; set; }        // TransitionKinds.*
        public double Seconds { get; set; }     // how long it takes (TransitionKinds.MinSeconds .. MaxSeconds)
        public string Direction { get; set; }   // TransitionKinds.Dir* by kind; null / "" = the kind's default for an entrance or an exit

        public LayerTransition() { Kind = TransitionKinds.None; Seconds = TransitionKinds.DefaultSeconds; Direction = ""; }

        public LayerTransition(string kind, double seconds, string direction) { Kind = kind; Seconds = seconds; Direction = direction ?? ""; }

        public LayerTransition Clone() { return new LayerTransition(Kind, Seconds, Direction); }

        /// <summary>true when the transition does something: a known kind other than "none" with a duration.</summary>
        [NotSaved]
        public bool IsSet { get { return Kind != null && Kind != TransitionKinds.None && TransitionKinds.IsKnown(Kind) && Seconds > 0; } }

        /// <summary>The duration the engine uses: clamped to the allowed range (NaN → the default).</summary>
        [NotSaved]
        public double EffectiveSeconds
        {
            get
            {
                double s = Seconds;
                if (double.IsNaN(s) || double.IsInfinity(s)) s = TransitionKinds.DefaultSeconds;
                if (s < TransitionKinds.MinSeconds) s = TransitionKinds.MinSeconds;
                if (s > TransitionKinds.MaxSeconds) s = TransitionKinds.MaxSeconds;
                return s;
            }
        }

        public static bool Same(LayerTransition a, LayerTransition b)
        {
            bool sa = a != null && a.IsSet, sb = b != null && b.IsSet;
            if (!sa || !sb) return sa == sb;
            return a.Kind == b.Kind && a.EffectiveSeconds == b.EffectiveSeconds && (a.Direction ?? "") == (b.Direction ?? "");
        }
    }

    /// <summary>The catalogue of entrance / exit animations. Kinds and directions are stored by name in the profile files, so they never change meaning.</summary>
    public static class TransitionKinds
    {
        public const string None = "none";
        /// <summary>The whole layer at once: its brightness goes from 1 % to full (entrance) or from full to 1 % (exit).</summary>
        public const string Fade = "fade";
        /// <summary>
        /// A circle around the middle of the zone that grows (or shrinks). The middle is the one Description names: on a
        /// keyboard layer that covers every key the J key, where the hands rest (Compositor.MiddleKeyIndex), else the
        /// middle of the LEDs the layer paints.
        /// </summary>
        public const string Wave = "wave";
        /// <summary>A curtain: from the column of the same middle as the wave's to the left and to the right (or back).</summary>
        public const string Curtain = "curtain";
        /// <summary>From one side of the zone to the other.</summary>
        const string Wipe = "wipe";
        /// <summary>LED by LED in no particular order.</summary>
        public const string Sparkle = "sparkle";

        public static readonly string[] All = { None, Fade, Wave, Curtain, Wipe, Sparkle };

        // directions: where the moving edge travels
        public const string DirOut = "out";       // wave / curtain: from the middle outwards
        public const string DirIn = "in";         // wave / curtain: from the edges to the middle
        const string DirRight = "right";   // wipe: left → right
        public const string DirLeft = "left";
        public const string DirDown = "down";     // wipe: top → bottom
        public const string DirUp = "up";

        public const double MinSeconds = 0.1, MaxSeconds = 10.0, DefaultSeconds = 1.0;

        public static bool IsKnown(string kind) { return kind != null && Array.IndexOf(All, kind) >= 0; }

        /// <summary>The kinds a zone can show: a point zone is a single light, so only the fade means anything there.</summary>
        public static string[] For(ZoneType zone)
        {
            return zone == ZoneType.Point ? new string[] { None, Fade } : All;
        }

        /// <summary>English label for the UI (translated there); the fade is named by what it does at that end.</summary>
        public static string Name(string kind, bool exit)
        {
            switch (kind)
            {
                case Fade: return exit ? "Fade out" : "Fade in";
                case Wave: return "Wave";
                case Curtain: return "Curtain";
                case Wipe: return "Wipe";
                case Sparkle: return "Sparkle";
                default: return "None";
            }
        }

        /// <summary>The directions a kind offers on a zone (empty = the kind has none). A strip is one row: no up / down there.</summary>
        public static string[] Directions(string kind, ZoneType zone)
        {
            switch (kind)
            {
                case Wave: case Curtain: return new string[] { DirOut, DirIn };
                case Wipe: return zone == ZoneType.Keyboard || zone == ZoneType.Matrix ? new string[] { DirRight, DirLeft, DirDown, DirUp } : new string[] { DirRight, DirLeft };
                default: return new string[0];
            }
        }

        /// <summary>English label of a direction (the UI translates it).</summary>
        public static string DirectionName(string dir)
        {
            switch (dir)
            {
                case DirOut: return "From the middle (on a keyboard the J key) outwards";
                case DirIn: return "From the edges to the middle (on a keyboard the J key)";
                case DirRight: return "Left to right";
                case DirLeft: return "Right to left";
                case DirDown: return "Top to bottom";
                case DirUp: return "Bottom to top";
                default: return dir ?? "";
            }
        }

        /// <summary>
        /// The direction used when none is stored: an entrance opens from the middle (or from the left); an exit is
        /// its mirror image - it closes towards the middle, a wipe keeps its direction (what came first goes first).
        /// </summary>
        public static string DefaultDirection(string kind, bool exit)
        {
            switch (kind)
            {
                case Wave: case Curtain: return exit ? DirIn : DirOut;
                case Wipe: return DirRight;
                default: return "";
            }
        }

        /// <summary>The direction the engine uses for a transition on a zone: the stored one when the kind offers it there, else the default.</summary>
        public static string EffectiveDirection(LayerTransition t, bool exit, ZoneType zone)
        {
            if (t == null) return "";
            string[] dirs = Directions(t.Kind, zone);
            if (dirs.Length == 0) return "";
            if (!string.IsNullOrEmpty(t.Direction) && Array.IndexOf(dirs, t.Direction) >= 0) return t.Direction;
            return DefaultDirection(t.Kind, exit);
        }

        /// <summary>
        /// English explanation of a kind for the explain mode (the UI translates it). The wave and the curtain start at the
        /// middle of the zone - and on a keyboard, where the layer covers every key, at the J key, where the hands rest
        /// (Compositor.MiddleKeyIndex): near the middle of a laptop keyboard, not at it. The texts
        /// say so, as they did before that change made them say only "the middle of the zone" while the code kept the J key.
        /// </summary>
        public static string Description(string kind, bool exit)
        {
            switch (kind)
            {
                case Fade: return exit ? "The whole effect dims evenly, from its brightness down to 1%, and is gone." : "The whole effect brightens evenly, from 1% up to its brightness.";
                case Wave: return "The effect shows inside a circle that grows from the middle.";
                case Curtain: return "Like a curtain: from the column of the middle of the zone (on a keyboard the J key's, where the hands rest) to the left and to the right at once (or back towards it).";
                case Wipe: return "From one side of the zone to the other.";
                case Sparkle: return "LED by LED, in no particular order.";
                default: return exit ? "The effect is gone at once." : "The effect is there at once.";
            }
        }
    }
}
