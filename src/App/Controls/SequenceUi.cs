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
    /// The settings of a SEQUENCE layer and the "step" rows of a layer that sits inside one, as ordinary
    /// ParamPanel rows - the same lists, sliders and explanations as an effect's parameters (see TransitionUi).
    /// Their keys start with "@seq." / "@step.", so they never meet an effect parameter; the page routes them here.
    /// </summary>
    static class SequenceUi
    {
        // the keys the page asks about (the seconds' sliders, which change the layer while they move; the play button); the
        // others are the rows' own (private)
        public const string StepSecs = "@seq.seconds", Play = "@seq.play", OwnSecs = "@step.seconds";
        const string StepMode = "@seq.mode", Order = "@seq.order", End = "@seq.end", OwnMode = "@step.mode";
        const string RoundNote = "@seq.note", ModeNote = "@seq.hw";
        const string ModeSeconds = "seconds", ModeOnce = "once", OrderListed = "listed", OrderRandom = "random", EndRepeat = "repeat", EndStop = "stop", OwnNo = "sequence", OwnYes = "own";
        const double MinSeconds = TriggerRun.MinStepSeconds, MaxSeconds = TriggerRun.MaxStepSeconds, DefaultSeconds = TriggerRun.DefaultStepSeconds;   // the engine keeps a loaded design to them too

        // the sequence's own rows are its playback: the page's heading says "Sequence" right above
        // them, and the group's header said it a second time ("Sıra" under "Sıra")
        static string Group { get { return L.T("Playback"); } }
        static string StepGroup { get { return L.T("Step in the sequence"); } }

        public static bool IsKey(string key) { return key != null && (key.StartsWith("@seq.", StringComparison.Ordinal) || key.StartsWith("@step.", StringComparison.Ordinal)); }

        /// <summary>What a sequence is, in a sentence (the page under its name, the explain mode on its row).</summary>
        public static string WhatItIs { get { return L.T("Shows the layers inside it one at a time, each for a step, with their entrance and exit animations in between."); } }

        /// <summary>The label of a sequence for its row and the status texts: its name, else "Sequence" in the app's language.</summary>
        public static string Label(Layer s) { return s != null && !string.IsNullOrEmpty(s.Name) ? s.Name : L.T("Sequence"); }

        /// <summary>
        /// "10 s each" / "one pass each" - how long a step of the sequence takes, for its row. One
        /// phrase with the seconds as the language writes them ("adım başına 10 sn"): it was the number with a dot, an
        /// untranslated "s" and the translated "each" after it ("10 s adım başına"). A minute and more in minutes and
        /// seconds (TriggerEditor.Duration).
        /// </summary>
        public static string StepText(Layer s)
        {
            if (s == null) return "";
            return s.Run == TriggerRun.Seconds ? L.F("{0} each", TriggerEditor.Duration(s.RunValue, "0.#")) : L.T("one pass each");
        }

        /// <summary>
        /// The rows of a selected sequence. stepsMove = the zone's mode lets the steps move (not Hardware mode): otherwise
        /// the sequence stands on its first step, and a note says why. resolve = the zone's effect lookup
        /// (RenderLoop.ResolverOf), which the engine times the steps with (a layer the zone cannot
        /// show has no pass there - the note counted it with the unfiltered registry). caps = what the zone's device can
        /// do: the page offers no sequence on a device that takes no stream, but one copied
        /// from another zone or in a profile of another laptop stays - there the steps do not move in any mode
        /// (the trigger engine treats such a zone as Hardware mode, ZoneStreams; they moved in Auto
        /// mode, each step written into the device's memory), and there is no Software mode; a device without a memory has
        /// no Hardware mode (ModeNote).
        /// </summary>
        public static ParamSpec[] Specs(Layer s, ZoneInfo zone, Func<string, IEffect> resolve, bool stepsMove, LightCaps caps)
        {
            var list = new List<ParamSpec>();
            bool stream = (caps & LightCaps.Stream) != 0, memory = (caps & (LightCaps.PersistentTable | LightCaps.DevicePrograms)) != 0;
            // the state alone: why it is so is in the explanation of the zone's Mode
            if (!stream || !stepsMove) list.Add(ParamSpec.Note(ModeNote, stream ? L.T("In this mode only the first step is shown.") : L.T("On this device only the first step is shown.")).InGroup(Group));
            bool seconds = s == null || s.Run == TriggerRun.Seconds;
            // a step's pass counts as a trigger's does, up to TriggerEngine.EndlessPassSeconds (the
            // number from there): "an effect without an end gets 5 seconds" until then, and a pass of any length whole
            list.Add(ParamSpec.Enum(StepMode, L.T("Each step plays"), ModeSeconds, new[] { ModeSeconds, ModeOnce },
                new[] { L.T("For a number of seconds"), L.T("One pass of its animation") },
                L.F("How long this layer shows before the next one. One pass: the animation once, {0} seconds at the most.", L.Num(TriggerEngine.EndlessPassSeconds, "0"))).InGroup(Group));
            if (seconds)
                list.Add(ParamSpec.Number(StepSecs, L.T("Seconds per step"), DefaultSeconds, MinSeconds, MaxSeconds, 0.5, "s",
                    // the exit no longer plays inside the step, with the next one waiting for it: it
                    // plays with the next step's entrance
                    L.T("How many seconds every step takes: the steps follow each other at exactly this pace. When a step is over, its layer's exit and the next layer's entrance play together.")).InGroup(Group));
            list.Add(ParamSpec.Enum(Order, L.T("Order"), OrderListed, new[] { OrderListed, OrderRandom },
                new[] { L.T("As listed, from the top"), L.T("Random") },
                L.T("As listed: the layers play in the order of the list, the topmost row first. Random: every round plays all of them once in a new random order.")).InGroup(Group));
            list.Add(ParamSpec.Enum(End, L.T("After the last step"), EndRepeat, new[] { EndRepeat, EndStop },
                new[] { L.T("Start over"), L.T("Stop") },
                L.T("Start over: round after round. Stop: once, then what lies under it shows.")).InGroup(Group));
            int n = TriggerEngine.PlayOrder(s).Count;
            string note;
            if (n == 0) note = L.T("The sequence is empty: drag layers onto it.");
            else
            {
                double round = TriggerEngine.RoundSeconds(s, zone, resolve);
                // a sequence of one layer has a text of its own: it read "1 steps"
                note = n == 1 ? L.F("1 step, {1}", n, TriggerEditor.Duration(round, "0.#"))
                              : L.F("{0} steps, {1}", n, TriggerEditor.Duration(round, "0.#"));
            }
            list.Add(ParamSpec.Note(RoundNote, note).InGroup(Group));
            // the test plays entrances and exits only where the zone plays them, as
            // the engine and the loop have it (DevicePage.ShowSequenceTestStep): the text said so of every zone
            list.Add(ParamSpec.Action(Play, L.T("Play the steps"), L.T("Plays the steps one after the other.")).InGroup(Group).AsDisabled(n == 0));
            return list.ToArray();
        }

        public static void FillValues(Layer s, Dictionary<string, object> values)
        {
            bool seconds = s == null || s.Run == TriggerRun.Seconds;
            values[StepMode] = seconds ? ModeSeconds : ModeOnce;
            if (seconds) values[StepSecs] = s != null ? Clamp(s.RunValue) : DefaultSeconds;
            values[Order] = s != null && s.Shuffle ? OrderRandom : OrderListed;
            values[End] = s != null && s.PlayOnce ? EndStop : EndRepeat;
        }

        /// <summary>The rows a layer inside a sequence gets on top of its own settings: the length of its step (timed with the zone's effect lookup, resolve, as in Specs).</summary>
        public static ParamSpec[] StepSpecs(Layer child, Layer sequence, ZoneInfo zone, Func<string, IEffect> resolve)
        {
            var list = new List<ParamSpec>();
            bool own = child != null && child.StepSeconds > 0;
            // what the sequence would give this layer: asked without the layer's own length (the page's working copy, UI thread)
            double keep = child != null ? child.StepSeconds : 0, says;
            if (child != null) child.StepSeconds = 0;
            try { says = TriggerEngine.StepSeconds(sequence, child, zone, resolve); }
            finally { if (child != null) child.StepSeconds = keep; }
            list.Add(ParamSpec.Enum(OwnMode, L.T("Length of this step"), OwnNo, new[] { OwnNo, OwnYes },
                new[] { L.F("As the sequence says ({0})", TriggerEditor.Duration(says, "0.#")), L.T("A length of its own") },
                L.T("How long this layer shows when it is its turn in the sequence.")).InGroup(StepGroup));
            if (own)
                list.Add(ParamSpec.Number(OwnSecs, L.T("Seconds"), DefaultSeconds, MinSeconds, MaxSeconds, 0.5, "s", L.T("How many seconds this step takes.")).InGroup(StepGroup));
            return list.ToArray();
        }

        public static void FillStepValues(Layer child, Dictionary<string, object> values)
        {
            bool own = child != null && child.StepSeconds > 0;
            values[OwnMode] = own ? OwnYes : OwnNo;
            if (own) values[OwnSecs] = Clamp(child.StepSeconds);
        }

        static double Clamp(double s)
        {
            if (double.IsNaN(s) || s <= 0) return DefaultSeconds;
            return Math.Max(MinSeconds, Math.Min(MaxSeconds, s));
        }

        /// <summary>Stores a changed row in the layer (a sequence's own rows, or the step rows of a layer inside one). true = the set of rows changes with it: the page rebuilds the panel.</summary>
        public static bool Apply(Layer l, string key, object value)
        {
            if (l == null || !IsKey(key)) return false;
            string text = value as string;
            switch (key)
            {
                case StepMode:
                    {
                        string before = l.Run;
                        l.Run = text == ModeOnce ? TriggerRun.Once : TriggerRun.Seconds;
                        if (l.Run == TriggerRun.Seconds && (double.IsNaN(l.RunValue) || l.RunValue < MinSeconds)) l.RunValue = DefaultSeconds;
                        return before != l.Run;
                    }
                case StepSecs: l.RunValue = Clamp(ToDouble(value)); return false;
                case Order: l.Shuffle = text == OrderRandom; return false;
                case End: l.PlayOnce = text == EndStop; return false;
                case OwnMode:
                    {
                        bool was = l.StepSeconds > 0;
                        bool own = text == OwnYes;
                        if (own && !was) l.StepSeconds = DefaultSeconds;
                        if (!own) l.StepSeconds = 0;
                        return was != own;
                    }
                // a length of its own only while the step has one: "Reset to defaults" hands over the
                // mode ("as the sequence says") and then the seconds' default, and the seconds gave the step a length of its own
                // again - 10 s, with "A length of its own" back in the list
                case OwnSecs: if (l.StepSeconds > 0) l.StepSeconds = Clamp(ToDouble(value)); return false;
            }
            return false;
        }

        static double ToDouble(object v)
        {
            try { return Convert.ToDouble(v, CultureInfo.InvariantCulture); } catch { return DefaultSeconds; }
        }
    }
}
