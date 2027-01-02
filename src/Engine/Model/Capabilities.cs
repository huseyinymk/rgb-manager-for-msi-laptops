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

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>What the app does with an effect, an option or a condition on this laptop: offers it, dims it or hides it.</summary>
    public enum Availability
    {
        /// <summary>Every need is met: offered as usual.</summary>
        Usable = 0,
        /// <summary>It could work here but something blocks it (a signal's driver is there, the rights are not): shown dimmed, with the reason and the way out.</summary>
        Dimmed = 1,
        /// <summary>It cannot work on this laptop: not offered at all.</summary>
        Hidden = 2
    }

    /// <summary>
    /// The decision rule of the capabilities: from what an item needs (derived from the effect interfaces, declared by
    /// INeedsSignals, ParamSpec.NeedsSignal and TriggerKinds.Signals) and what the laptop has (the capabilities of
    /// the device that drives a zone, the zone's shape, the signals the drivers can read), whether the item is
    /// usable, dimmed or hidden. Pure except for the signal lookups (SignalBus). Any thread.
    ///
    /// The pages follow its decisions, and the render loop and the trigger engine resolve a zone's effects through it
    /// (ResolverFor).
    /// </summary>
    public static class Capabilities
    {
        // ------------------------------------------------------------------ effects

        /// <summary>The effect lights particular keys or reacts to them: it needs a keyboard zone.</summary>
        public static bool NeedsKeys(IEffect fx) { return fx is IReactiveEffect || fx is IInputEffect || fx is IKeysEffect; }

        /// <summary>The effect draws in rows and columns (a game, text, an icon): a keyboard or a matrix zone.</summary>
        public static bool NeedsRows(IEffect fx) { return fx is IRowsEffect; }

        /// <summary>
        /// The effect shows what it shows key by key (IPerKeyEffect: a pressed key's light, a lock key's; and
        /// a picture in rows and columns, a cell for every key): on a keyboard it needs a LED for every key.
        /// </summary>
        static bool NeedsKeyLeds(IEffect fx) { return fx is IPerKeyEffect || fx is IRowsEffect; }

        /// <summary>The zone is a keyboard whose LEDs each light a zone of keys (KeyboardLayout.SharesLeds): it has no LED of every key.</summary>
        static bool LightsInZones(ZoneInfo zone) { return zone != null && zone.Type == ZoneType.Keyboard && zone.Layout != null && zone.Layout.SharesLeds; }

        /// <summary>
        /// The effect list shows the effect grayed out on this zone, and it cannot be chosen: it is drawn key by
        /// key (NeedsKeyLeds), the zone's keys light in zones, and everything else it needs is there. Such
        /// an effect is not played as far as a zone of keys allows, nor hidden - seen, and not offered. OfEffectDevice
        /// answers it Hidden, so a layer of it that a profile has is kept, marked and not drawn.
        /// </summary>
        public static bool GrayedOut(IEffect fx, ZoneInfo zone, LightCaps caps)
        {
            string why;
            return fx != null && NeedsKeyLeds(fx) && LightsInZones(zone) && OfShapeAndDevice(fx, zone, caps, out why) == Availability.Usable;
        }

        /// <summary>
        /// An effect on a zone whose device can do caps:
        ///   a software effect needs Stream;
        ///   an exact hardware effect needs DevicePrograms, or Stream (the stream plays its emulation);
        ///   a static effect needs Stream or PersistentTable;
        ///   an in-device reactive effect needs Reactive, or Stream on a keyboard zone;
        ///   a key-input effect needs Stream on a keyboard zone; key lights a keyboard zone; rows a keyboard or matrix zone;
        ///   an effect drawn key by key needs a LED for every key (not a keyboard whose keys light in zones);
        ///   an effect that shows readings needs one of its signals.
        /// </summary>
        public static Availability OfEffect(IEffect fx, ZoneInfo zone, LightCaps caps, out string reason)
        {
            Availability a = OfEffectDevice(fx, zone, caps, out reason);
            if (a != Availability.Usable) return a;
            var needs = fx as INeedsSignals;
            if (needs != null) return OfSignals(needs.Signals, out reason);
            return Availability.Usable;
        }

        /// <summary>The effect shows readings, and none of them can be read for want of rights now: it would show its background alone. why: the reason of the signal's driver.</summary>
        public static bool WantsRights(IEffect fx, out string why)
        {
            why = "";
            var needs = fx as INeedsSignals;
            return needs != null && OfSignals(needs.Signals, out why) == Availability.Dimmed;
        }

        /// <summary>
        /// The part of OfEffect that depends on the zone and its device only - its shape and what the device can do,
        /// not the signals. It never changes while the app runs (a device's caps are fixed), so the render loop uses
        /// it on its thread: a layer whose effect is Hidden here is neither drawn nor sent to the device ("not
        /// supported on this device"). Usable or Hidden, never Dimmed. An effect drawn key by key is Hidden on a
        /// keyboard whose keys light in zones (GrayedOut: the effect list shows it grayed out).
        /// </summary>
        public static Availability OfEffectDevice(IEffect fx, ZoneInfo zone, LightCaps caps, out string reason)
        {
            Availability a = OfShapeAndDevice(fx, zone, caps, out reason);
            if (a == Availability.Usable && NeedsKeyLeds(fx) && LightsInZones(zone)) { reason = "needs per-key RGB, and this keyboard lights its keys in zones"; return Availability.Hidden; }
            return a;
        }

        /// <summary>OfEffectDevice without its last rule (a keyboard whose keys light in zones): the zone's shape and what its device can do.</summary>
        static Availability OfShapeAndDevice(IEffect fx, ZoneInfo zone, LightCaps caps, out string reason)
        {
            reason = "";
            if (fx == null) return Availability.Hidden;   // (no caller passes one; a page shows no reason for it)
            ZoneType type = zone != null ? zone.Type : ZoneType.Keyboard;
            bool keyboard = type == ZoneType.Keyboard, rows = keyboard || type == ZoneType.Matrix;
            bool stream = Has(caps, LightCaps.Stream), table = Has(caps, LightCaps.PersistentTable);
            bool programs = Has(caps, LightCaps.DevicePrograms), reactive = Has(caps, LightCaps.Reactive);

            if (NeedsKeys(fx) && !keyboard) { reason = "needs the keys of a keyboard"; return Availability.Hidden; }
            if (NeedsRows(fx) && !rows) { reason = "needs rows and columns: a keyboard or a matrix"; return Availability.Hidden; }
            if (fx is IReactiveEffect)
            {
                if (!reactive && !(stream && keyboard)) { reason = "the device reacts to no key and takes no stream"; return Availability.Hidden; }
            }
            else if (fx is IInputEffect)
            {
                if (!stream) { reason = "key presses are shown by streaming, and the device takes no stream"; return Availability.Hidden; }
            }
            else if ((fx.Caps & EffectCaps.Static) != 0)
            {
                if (!stream && !table) { reason = "the device keeps no colors and takes no stream"; return Availability.Hidden; }
            }
            else if (fx is IHardwareEffect && (fx.Caps & EffectCaps.Hardware) != 0)
            {
                if (!programs && !stream) { reason = "the device plays no programs and takes no stream"; return Availability.Hidden; }
            }
            else if (!stream) { reason = "an animation of the app needs a device that takes a stream"; return Availability.Hidden; }
            return Availability.Usable;
        }

        /// <summary>The effect can be drawn on the zone (OfEffectDevice is not Hidden).</summary>
        public static bool Fits(IEffect fx, ZoneInfo zone, LightCaps caps)
        {
            string why;
            return OfEffectDevice(fx, zone, caps, out why) != Availability.Hidden;
        }

        /// <summary>
        /// An effect lookup for one zone: the inner lookup, with every effect that cannot be drawn on the zone
        /// answered as unknown (null). The zone's compositors resolve through it - "a null result skips the layer",
        /// so an unsupported layer shows nothing, covers nothing, has no exit to play and never reaches the
        /// device's memory - and so do the trigger engine and the device page when they work out what a zone shows,
        /// so their timings agree with what is drawn. The answers are cached per effect id (the rule is fixed).
        /// </summary>
        public static Func<string, IEffect> ResolverFor(ZoneInfo zone, LightCaps caps, Func<string, IEffect> inner)
        {
            if (inner == null) return null;
            var fits = new Dictionary<string, bool>(StringComparer.Ordinal);
            var gate = new object();
            return delegate (string id)
            {
                if (id == null) return null;   // a layer without an effect id (a trigger, a sequence, a broken file) draws nothing
                IEffect fx = inner(id);
                if (fx == null) return null;
                bool ok;
                lock (gate)
                {
                    // keyed by the effect's own id too: a lookup may answer several ids with one effect (merged effects)
                    string key = id + "\n" + fx.Id;
                    if (!fits.TryGetValue(key, out ok)) { ok = Fits(fx, zone, caps); fits[key] = ok; }
                }
                return ok ? fx : null;
            };
        }

        /// <summary>
        /// The effect carries the H mark - the device plays it by itself, completely and exactly as shown - where the
        /// device has what that takes: an in-device animation (IHardwareEffect) needs DevicePrograms, an
        /// in-device key reaction (IReactiveEffect) needs Reactive, and still colors (the Static effects, also the
        /// ones the app keeps up to date) need a memory that keeps colors, PersistentTable. On the reference machine's
        /// controllers that is the H - its keyboard's has all three, its bar and logo's all but Reactive, which
        /// changes nothing there: a key reaction needs a keyboard zone (NeedsKeys) -; a device that only takes a stream
        /// shows none.
        /// </summary>
        public static bool ShowsHardwareMark(IEffect fx, LightCaps caps)
        {
            if (fx == null) return false;
            if ((fx.Caps & EffectCaps.Static) != 0) return Has(caps, LightCaps.PersistentTable);
            if ((fx.Caps & EffectCaps.Hardware) == 0) return false;
            if (fx is IHardwareEffect) return Has(caps, LightCaps.DevicePrograms);
            if (fx is IReactiveEffect) return Has(caps, LightCaps.Reactive);
            return false;
        }

        /// <summary>
        /// Entrance and exit animations, and triggers that change often, need frames: a device that takes a stream.
        /// Without a reason: where there is none the rows are simply not there, and the reason this
        /// and OfMode gave (translated, too) was never shown.
        /// </summary>
        public static Availability OfTransitions(LightCaps caps)
        {
            return Has(caps, LightCaps.Stream) ? Availability.Usable : Availability.Hidden;
        }

        /// <summary>The zone mode selector: Software needs Stream, Hardware needs DevicePrograms or PersistentTable; Auto is always there.</summary>
        public static Availability OfMode(RenderMode mode, LightCaps caps)
        {
            switch (mode)
            {
                case RenderMode.Software:
                    return Has(caps, LightCaps.Stream) ? Availability.Usable : Availability.Hidden;
                case RenderMode.Hardware:
                    return Has(caps, LightCaps.DevicePrograms) || Has(caps, LightCaps.PersistentTable) ? Availability.Usable : Availability.Hidden;
                default:
                    return Availability.Usable;
            }
        }

        // ------------------------------------------------------------------ options and conditions

        /// <summary>
        /// An effect option (ParamSpec.NeedsSignal): usable, dimmed while its signal is blocked, hidden where no driver
        /// reads it - with the reason of the signal's driver. The option's own sentence (ParamSpec.SignalReason,
        /// gone) used to replace it: the Fn lock and the gauges said "the laptop's embedded controller … MSI's driver"
        /// whichever driver gave the signal.
        /// </summary>
        public static Availability OfParam(ParamSpec spec, out string reason)
        {
            reason = "";
            if (spec == null || spec.Signals == null || spec.Signals.Length == 0) return Availability.Usable;
            return OfSignals(spec.Signals, out reason);
        }

        /// <summary>A trigger condition (TriggerKinds.Signals): the same rule.</summary>
        public static Availability OfCondition(string kind, out string reason)
        {
            return OfSignals(TriggerKinds.Signals(kind), out reason);
        }

        // ------------------------------------------------------------------ signals

        /// <summary>One reading a package brings (Readings): whether a driver can read it on this machine - the same rule.</summary>
        public static Availability OfReading(string id, out string reason) { return OfSignal(id, out reason); }

        /// <summary>
        /// ANY of the signals: Usable when one can be read here; Dimmed when one could be but is blocked (its driver
        /// says NeedsAdmin); Hidden when no driver can read any of them on this machine. No signals = Usable.
        /// </summary>
        static Availability OfSignals(string[] anyOf, out string reason)
        {
            reason = "";
            if (anyOf == null || anyOf.Length == 0) return Availability.Usable;
            Availability best = Availability.Hidden;
            string why = null;
            foreach (string s in anyOf)
            {
                string r;
                Availability a = OfSignal(s, out r);
                if (a == Availability.Usable) { reason = ""; return a; }
                if (why == null || a < best) { best = a; why = r; }   // Dimmed before Hidden: the reason of the one that comes closest
            }
            reason = why ?? "";
            return best;
        }

        /// <summary>
        /// One signal. The drivers that provide it are asked in order: one whose access is fine and that has the
        /// signal here (or could not look yet) makes it Usable; one that needs administrator rights makes it
        /// Dimmed; otherwise it is Hidden (no driver, a driver that cannot read here, a machine without it).
        /// </summary>
        static Availability OfSignal(string signal, out string reason)
        {
            Availability best = Availability.Hidden;
            reason = "no driver reads " + signal + " on this machine";
            foreach (ISignalDriver d in SignalBus.Drivers)
            {
                string[] provides;
                try { provides = d.Signals; } catch { continue; }
                if (provides == null || Array.IndexOf(provides, signal) < 0) continue;
                string r;
                SignalAccess access = SignalDrivers.AccessOf(d, out r);   // guarded, the reason in the pages' language where the driver's package gives it
                if (access == SignalAccess.NeedsAdmin)
                {
                    if (best == Availability.Hidden) { best = Availability.Dimmed; reason = r; }
                    continue;
                }
                if (access != SignalAccess.Available) { if (best == Availability.Hidden) reason = r; continue; }
                SignalInfo[] here = SignalBus.ProbeOf(d);
                if (here == null) { reason = ""; return Availability.Usable; }   // it could not look yet: its first reading will tell
                foreach (SignalInfo info in here) if (info != null && info.Name == signal) { reason = ""; return Availability.Usable; }
                if (best == Availability.Hidden) reason = "this machine has no " + signal;
            }
            return best;
        }

        static bool Has(LightCaps caps, LightCaps flag) { return (caps & flag) == flag; }
    }
}
