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
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// The "Entrance animations" and "Exit animations" rows a device page shows under an effect's own settings.
    /// They are ordinary ParamPanel rows - the same sliders, lists and explanations as the effect's
    /// parameters - built from the layer's Layer.Enter / Layer.Exit; their keys start with "@" so they never meet an
    /// effect parameter, and the page routes them here instead of into Layer.Params.
    /// </summary>
    static class TransitionUi
    {
        const string EnterPrefix = "@enter.", ExitPrefix = "@exit.";
        // the duration sliders' keys the page asks about (they change the layer while they move); the others are the rows' own
        // (private)
        public const string EnterSeconds = "@enter.seconds", ExitSeconds = "@exit.seconds";
        const string EnterKind = "@enter.kind", EnterDir = "@enter.dir", EnterPlay = "@enter.play";
        const string ExitKind = "@exit.kind", ExitDir = "@exit.dir", ExitPlay = "@exit.play";
        const string ModeNote = "@enter.mode";
        // translated here (the panel's own L.T then finds nothing to do): the texts are put together from parts
        // beside an effect the device plays by itself the heading says that this is not the device's
        static string Group(bool exit, bool deviceEffect)
        {
            string name = exit ? L.T("Exit animations") : L.T("Entrance animations");
            return deviceEffect ? name + " (" + L.T("works only in Software mode") + ")" : name;
        }
        /// <summary>
        /// The end of both rows' explanation (a note under both headings before): an entrance or an exit is frames of the app. The
        /// device's own memory plays an effect, never its entrance - so an effect with the H mark is streamed in
        /// Auto mode as soon as it has one (Compositor.HasTransitions), and Hardware mode has none (ModeNote).
        /// memory = the zone's device keeps or plays anything by itself: one that does not
        /// (it only takes the app's pictures) has no Hardware mode, no H and nothing that plays with the app closed, so
        /// its note says that the app plays all of its lighting, the entrances and exits among it.
        /// </summary>
        static string StreamNote(bool memory)
        {
            return memory
                ? L.T("Works only while the app streams this zone: not in Hardware mode, and not while the app is closed.")
                : L.T("The app plays an entrance and an exit picture by picture, as it plays all the lighting of this zone: this device keeps nothing of its own, so it shows the lighting only while the app runs.");
        }

        /// <summary>
        /// true for the keys of these rows. By their own two prefixes: "@" alone took every row of the panel
        /// with an "@" key - the layer options' (LayerOptionsUi) came after it.
        /// </summary>
        public static bool IsKey(string key) { return key != null && (key.StartsWith(EnterPrefix, StringComparison.Ordinal) || key.StartsWith(ExitPrefix, StringComparison.Ordinal)); }

        /// <summary>true when the key is one of the two "play" buttons; exit = which one.</summary>
        public static bool IsPlay(string key, out bool exit)
        {
            exit = key == ExitPlay;
            return key == EnterPlay || key == ExitPlay;
        }

        /// <summary>true when a change of this key is worth a look: the page plays the transition once. exit = which one.</summary>
        public static bool IsPreviewed(string key, out bool exit)
        {
            exit = key != null && key.StartsWith(ExitPrefix, StringComparison.Ordinal);
            return key == EnterKind || key == EnterSeconds || key == EnterDir || key == ExitKind || key == ExitSeconds || key == ExitDir;
        }

        /// <summary>
        /// The rows for a layer on a zone. available = the zone plays transitions at all (not in Hardware mode):
        /// otherwise the rows are shown dimmed under a note that says so. caps = what the zone's device can do: the page
        /// shows these rows only where it takes a stream (Capabilities.OfTransitions), and
        /// the explanation speaks of Hardware mode and the H only where the device keeps or plays anything by itself.
        /// deviceEffect = the layer's effect is one the device plays by itself (the H mark).
        /// </summary>
        public static ParamSpec[] Specs(Layer l, ZoneType zone, bool available, LightCaps caps, bool deviceEffect)
        {
            bool memory = (caps & (LightCaps.PersistentTable | LightCaps.DevicePrograms)) != 0;
            var list = new List<ParamSpec>();
            if (!available)
                list.Add(ParamSpec.Note(ModeNote, L.T("Not available in this mode.")).InGroup(Group(false, deviceEffect)));
            AddRows(list, l != null ? l.Enter : null, Group(false, deviceEffect), false, zone, available, memory);
            AddRows(list, l != null ? l.Exit : null, Group(true, deviceEffect), true, zone, available, memory);
            return list.ToArray();
        }

        static void AddRows(List<ParamSpec> list, LayerTransition t, string group, bool exit, ZoneType zone, bool available, bool memory)
        {
            string[] kinds = TransitionKinds.For(zone);
            var kindLabels = new string[kinds.Length];
            for (int i = 0; i < kinds.Length; i++) kindLabels[i] = L.T(TransitionKinds.Name(kinds[i], exit));
            string kind = t != null && t.IsSet && Array.IndexOf(kinds, t.Kind) >= 0 ? t.Kind : TransitionKinds.None;
            // an uncovered effect enters too, and each plays at the same time as the other side's
            string what = exit
                ? L.T("How the effect leaves when it stops showing.")
                : L.T("How the effect comes into view when it starts to show.");
            list.Add(ParamSpec.Enum(exit ? ExitKind : EnterKind, L.T("Animation"), TransitionKinds.None, kinds, kindLabels, what + " " + L.T(TransitionKinds.Description(kind, exit)) + " " + StreamNote(memory)).InGroup(group).AsDisabled(!available));
            if (kind == TransitionKinds.None) return;
            list.Add(ParamSpec.Number(exit ? ExitSeconds : EnterSeconds, L.T("Duration"), TransitionKinds.DefaultSeconds, TransitionKinds.MinSeconds, TransitionKinds.MaxSeconds, 0.1, "s",
                exit ? L.T("How long the exit takes. What comes next enters meanwhile: nothing waits for it.")
                     : L.T("How long the entrance takes.")).InGroup(group).AsDisabled(!available));
            string[] dirs = TransitionKinds.Directions(kind, zone);
            if (dirs.Length > 0)
            {
                var dirLabels = new string[dirs.Length];
                for (int i = 0; i < dirs.Length; i++) dirLabels[i] = L.T(TransitionKinds.DirectionName(dirs[i]));
                list.Add(ParamSpec.Enum(exit ? ExitDir : EnterDir, L.T("Direction"), TransitionKinds.DefaultDirection(kind, exit), dirs, dirLabels,
                    exit ? L.T("Which way the effect disappears.") : L.T("Which way the effect appears.")).InGroup(group).AsDisabled(!available));
            }
            list.Add(ParamSpec.Action(exit ? ExitPlay : EnterPlay, exit ? L.T("Play the exit") : L.T("Play the entrance"),
                exit ? L.T("Plays the exit once in the picture - and on the device with Live Preview on; the effect comes back afterwards.")
                     : L.T("Plays the entrance once in the picture - and on the device with Live Preview on.")).InGroup(group).AsDisabled(!available));
        }

        /// <summary>Adds the rows' current values (by their keys) to the dictionary the panel is bound to.</summary>
        public static void FillValues(Layer l, ZoneType zone, Dictionary<string, object> values)
        {
            Fill(values, l != null ? l.Enter : null, false, zone);
            Fill(values, l != null ? l.Exit : null, true, zone);
        }

        static void Fill(Dictionary<string, object> values, LayerTransition t, bool exit, ZoneType zone)
        {
            string[] kinds = TransitionKinds.For(zone);
            bool set = t != null && t.IsSet && Array.IndexOf(kinds, t.Kind) >= 0;
            values[exit ? ExitKind : EnterKind] = set ? t.Kind : TransitionKinds.None;
            if (!set) return;
            values[exit ? ExitSeconds : EnterSeconds] = t.EffectiveSeconds;
            values[exit ? ExitDir : EnterDir] = TransitionKinds.EffectiveDirection(t, exit, zone);
        }

        /// <summary>
        /// Stores a changed row in the layer. Returns true when the set of rows changes with it (another animation:
        /// the duration, direction and play rows come and go), so the page rebuilds the panel.
        /// </summary>
        public static bool Apply(Layer l, ZoneType zone, string key, object value)
        {
            if (l == null || !IsKey(key)) return false;
            bool exit = key.StartsWith(ExitPrefix, StringComparison.Ordinal);
            LayerTransition t = exit ? l.Exit : l.Enter;
            bool rows = false;
            if (key == EnterKind || key == ExitKind)
            {
                string kind = value as string;
                if (!TransitionKinds.IsKnown(kind)) kind = TransitionKinds.None;
                string before = t != null && t.IsSet ? t.Kind : TransitionKinds.None;
                if (kind == TransitionKinds.None) t = null;
                else
                {
                    if (t == null || !t.IsSet) t = new LayerTransition(kind, t != null && t.Seconds > 0 ? t.EffectiveSeconds : TransitionKinds.DefaultSeconds, "");
                    t.Kind = kind;
                    if (Array.IndexOf(TransitionKinds.Directions(kind, zone), t.Direction ?? "") < 0) t.Direction = "";   // the new kind's default
                }
                rows = before != kind;
            }
            else if (t != null)
            {
                if (key == EnterSeconds || key == ExitSeconds)
                {
                    double s;
                    try { s = Convert.ToDouble(value, CultureInfo.InvariantCulture); } catch { s = TransitionKinds.DefaultSeconds; }
                    t.Seconds = Math.Max(TransitionKinds.MinSeconds, Math.Min(TransitionKinds.MaxSeconds, s));
                }
                else if (key == EnterDir || key == ExitDir) t.Direction = value as string ?? "";
            }
            if (exit) l.Exit = t; else l.Enter = t;
            return rows;
        }

        /// <summary>
        /// true when any enabled effect layer of the design has an entrance or an exit - inside enabled triggers and sequences
        /// only. The layers of a switched-off trigger counted too, and a trigger's test run took the
        /// animated way (a 450 ms "before") for an exit that never plays. Not as the compositor
        /// counts them, as this said: Compositor.HasTransitionsIn counts a layer that paints on the zone alone (its effect
        /// known there, a LED of the zone in its mask) and a sequence of more than one step that can show; this
        /// counts the entrance or exit of every enabled layer - one the zone cannot show too - and no sequence's steps, so
        /// the test run of DevicePage, its one caller, may take the animated way for a layer the zone does not show.
        /// </summary>
        public static bool Any(DeviceDesign d) { return d != null && AnyIn(d.Layers); }

        static bool AnyIn(List<Layer> list)
        {
            if (list == null) return false;
            foreach (Layer l in list)
            {
                if (l == null || !l.Enabled) continue;   // a switched-off group shows nothing of what it holds
                if (l.IsGroup) { if (AnyIn(l.Children)) return true; continue; }
                if ((l.Enter != null && l.Enter.IsSet) || (l.Exit != null && l.Exit.IsSet)) return true;
            }
            return false;
        }
    }
}
