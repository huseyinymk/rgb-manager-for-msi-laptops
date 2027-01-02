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
using System.Threading;
using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// Mirrors the keyboard's little indicator LEDs in RGB while they are on — an overlay meant to sit on top of any
    /// animation: Caps Lock, Num Lock and Scroll Lock, the sound's and the microphone's mute, the touchpad switched off
    /// and the Fn lock; and the key that switches the performance mode shows the mode's color.
    /// Polled a few times a second; no key hook, no RawInput needed.
    ///
    /// Which key shows what is the zone's package's to say: the key whose "indicator" names
    /// the state (a lock key without one: the lock key itself, a standard key), the key whose "fn" names the touchpad
    /// or the performance mode. A row the zone has no key for is not offered (IZoneParams), and each row names its key
    /// with the package's legend - "Mute" on the reference machine, from its data. Every state comes through the
    /// SignalBus under its standard name, whoever gives it. Until then the effect lit the reference laptop's keys by
    /// their codes (mute = F1, touchpad = F4, microphone = F5, Fn lock = Esc), named them so in every row, and read
    /// Windows' samplers directly (the bus for the Fn lock alone). And any other state a key of the zone's
    /// package names: the rest of the standard yes / no signals (a key that switches the fan boost), and the readings the
    /// packages bring (Readings) - a yes / no one lights its key, a choice colors it by its value, as the performance mode's.
    ///
    /// And the power button, where the package says that its LED shows which graphics chip is
    /// in use ("indicatorColor" with the signal dgpuActive - white for the integrated one and amber for the laptop's own
    /// card, as MSI's manuals have it): the key in one of two colors of the user's choice, always one of them.
    /// </summary>
    public class LockKeysEffect : EffectBase, IOverlayEffect, IFrameRateHint, IBurstAnimation, IKeysEffect, IPerKeyEffect, IZoneParams
    {
        /// <summary>The parameter key of a performance mode's color: this prefix and the value's id ("mode:extreme"); of a package's choice, its id between them ("mode:gpuMode:hybrid").</summary>
        const string ModeColorPrefix = "mode:";
        /// <summary>The switch of a package's reading: this prefix and its id ("key:usbPower").</summary>
        const string OwnPrefix = "key:";
        const string PerfGroup = "Performance mode", IndicatorGroup = "Indicators", PowerGroup = "Power button";
        /// <summary>The power button's switch and its two colors.</summary>
        const string PowerParam = "power", PowerOwn = "powerIntegrated", PowerCard = "powerDiscrete";

        /// <summary>The power button of a keyboard whose LED shows the graphics chip in use, or null.</summary>
        static KeyDef PowerKey(KeyboardLayout layout)
        {
            KeyDef k = layout != null ? layout.KeyWithIndicator(KeyIndicators.Power) : null;
            return k != null && k.IndicatorLight != null && k.IndicatorLight.Signal == SignalNames.DgpuActive ? k : null;
        }

        /// <summary>
        /// One thing the effect can show: its switch (parameter key), the signal it reads, and where its key comes from -
        /// the package's "indicator" and / or "fn"; a lock key without either lights itself (OwnUsage: the HID usage code
        /// of the standard key, the same on every keyboard, so a keyboard whose package names no indicators still shows
        /// its lock keys, as the effect always did).
        /// </summary>
        sealed class Shown
        {
            public string Param, Signal, Indicator, Fn, Named;
            public int OwnUsage;
            /// <summary>The reading of a package it shows, null for a standard signal.</summary>
            public Reading Own;
            /// <summary>Its key is colored by the value it has (the performance mode, a package's choice), not lit while it is on.</summary>
            public bool ByValue { get { return Own != null ? Own.Kind == ReadingKind.Choice : Signal == SignalNames.Scenario; } }
            /// <summary>The parameter key of one value's color.</summary>
            public string ColorKey(string value) { return ModeColorPrefix + (Own != null ? Own.Id + ":" : "") + value; }

            /// <summary>The key of this in a keyboard layout: the indicator's, else the Fn function's, else the lock key's own; null = none.</summary>
            public KeyDef KeyIn(KeyboardLayout layout)
            {
                if (layout == null) return null;
                KeyDef k = layout.KeyWithIndicator(Indicator);
                if (k == null) k = layout.KeyWithFn(Fn);
                if (k == null && OwnUsage > 0) { int i = layout.KeyIndexOfUsage(OwnUsage); if (i >= 0) k = layout.Keys[i]; }   // the key's index, not its LED's: on a zone keyboard they differ
                return k;
            }
        }

        static Shown Make(string param, string signal, string indicator, string fn, int ownUsage, string named)
        {
            var s = new Shown(); s.Param = param; s.Signal = signal; s.Indicator = indicator; s.Fn = fn; s.OwnUsage = ownUsage; s.Named = named;
            return s;
        }

        // the lock keys' HID usage codes (Caps Lock 0x39, Num Lock 0x53, Scroll Lock 0x47): the standard's, not a machine's
        const int CapsUsage = 0x39, NumLockUsage = 0x53, ScrollUsage = 0x47;
        // "Named": the row's name with its key, "{0}" = the key's legend from the package (the language pack translates the rest)
        static readonly Shown[] _shown =
        {
            Make("caps", SignalNames.CapsLock, KeyIndicators.CapsLock, null, CapsUsage, "Caps Lock ({0})"),
            Make("num", SignalNames.NumLock, KeyIndicators.NumLock, null, NumLockUsage, "Num Lock ({0})"),
            Make("scroll", SignalNames.ScrollLock, KeyIndicators.ScrollLock, null, ScrollUsage, "Scroll Lock ({0})"),
            Make("mute", SignalNames.Mute, KeyIndicators.Mute, null, 0, "Mute ({0})"),
            Make("touchpad", SignalNames.TouchpadOff, KeyIndicators.TouchpadOff, KeyFunctions.Touchpad, 0, "Touchpad off ({0})"),
            Make("mic", SignalNames.MicMute, KeyIndicators.MicMute, null, 0, "Microphone off ({0})"),
            Make("fnLock", SignalNames.FnLock, KeyIndicators.FnLock, null, 0, "Fn lock ({0})"),
            // the other standard yes / no signals, named by a key's "indicator" or "fn" as they are
            Make("fanBoost", SignalNames.CoolerBoost, SignalNames.CoolerBoost, SignalNames.CoolerBoost, 0, "Fan boost ({0})"),
            Make("micInUse", SignalNames.MicInUse, SignalNames.MicInUse, SignalNames.MicInUse, 0, "Microphone in use ({0})"),
            Make("cameraInUse", SignalNames.CameraInUse, SignalNames.CameraInUse, SignalNames.CameraInUse, 0, "Camera in use ({0})"),
            Make("charging", SignalNames.Charging, SignalNames.Charging, SignalNames.Charging, 0, "Battery charging ({0})"),
            Make("onAc", SignalNames.OnAc, SignalNames.OnAc, SignalNames.OnAc, 0, "Plugged in ({0})"),
            Make("dgpuActive", SignalNames.DgpuActive, SignalNames.DgpuActive, SignalNames.DgpuActive, 0, "Graphics chip on ({0})"),
            Make("perfMode", SignalNames.Scenario, null, KeyFunctions.PerformanceMode, 0, "Performance mode ({0})")
        };

        /// <summary>
        /// What a keyboard's keys can show: the standard states, then the packages' readings a key of it names by
        /// "indicator" or "fn" (a yes / no one, a choice; a number has no key to light).
        /// </summary>
        static List<Shown> ShownOn(KeyboardLayout layout)
        {
            var list = new List<Shown>(_shown);
            if (layout == null) return list;
            foreach (Reading r in Readings.All)
            {
                if (r.Kind == ReadingKind.Number || (layout.KeyWithIndicator(r.Id) == null && layout.KeyWithFn(r.Id) == null)) continue;
                Shown s = Make(OwnPrefix + r.Id, r.Id, r.Id, r.Id, 0, null);
                s.Own = r;
                list.Add(s);
            }
            return list;
        }

        static readonly ParamSpec[] _params =
        {
            ParamSpec.Color("onColor", "On color", "#ffffff", "Color of an indicator key while it is switched on.").InGroup("Colors"),
            ParamSpec.Color("offColor", "Off color", "#000000", "Color of an indicator key while it is off (black = leave the layer below visible).").InGroup("Colors"),
            // every state through the bus under its standard name: a row whose signal no
            // driver reads here is not offered, one whose driver lacks the rights is dimmed with that driver's reason.
            // Under a heading of their own, as the performance mode's rows are: they sat under "Shape"
            ParamSpec.Bool("caps", "Caps Lock", true, "Show Caps Lock.").NeedsSignal(SignalNames.CapsLock).InGroup(IndicatorGroup),
            ParamSpec.Bool("num", "Num Lock", true, "Show Num Lock.").NeedsSignal(SignalNames.NumLock).InGroup(IndicatorGroup),
            ParamSpec.Bool("scroll", "Scroll Lock", true, "Show Scroll Lock.").NeedsSignal(SignalNames.ScrollLock).InGroup(IndicatorGroup),
            ParamSpec.Bool("mute", "Mute", true, "Light the key of the mute indicator while the sound is muted.").NeedsSignal(SignalNames.Mute).InGroup(IndicatorGroup),
            ParamSpec.Bool("touchpad", "Touchpad off", true, "Light the key that switches the touchpad (with Fn) while the touchpad is off.").NeedsSignal(SignalNames.TouchpadOff).InGroup(IndicatorGroup),
            ParamSpec.Bool("mic", "Microphone off", true, "Light the key of the microphone indicator while the microphone is muted.").NeedsSignal(SignalNames.MicMute).InGroup(IndicatorGroup),
            ParamSpec.Bool("fnLock", "Fn lock", true, "Light the key of the Fn lock indicator while the Fn lock is on.").NeedsSignal(SignalNames.FnLock).InGroup(IndicatorGroup),
            ParamSpec.Bool("fanBoost", "Fan boost", true, "Light the fan boost's key while the fans run at full speed.").NeedsSignal(SignalNames.CoolerBoost).InGroup(IndicatorGroup),
            ParamSpec.Bool("micInUse", "Microphone in use", true, "Light its key while a program uses the microphone.").NeedsSignal(SignalNames.MicInUse).InGroup(IndicatorGroup),
            ParamSpec.Bool("cameraInUse", "Camera in use", true, "Light its key while a program uses the camera.").NeedsSignal(SignalNames.CameraInUse).InGroup(IndicatorGroup),
            ParamSpec.Bool("charging", "Battery charging", true, "Light its key while the battery is being charged.").NeedsSignal(SignalNames.Charging).InGroup(IndicatorGroup),
            ParamSpec.Bool("onAc", "Plugged in", true, "Light its key while the charger is plugged in.").NeedsSignal(SignalNames.OnAc).InGroup(IndicatorGroup),
            ParamSpec.Bool("dgpuActive", "Graphics chip on", true, "Light its key while the laptop's own graphics chip is on.").NeedsSignal(SignalNames.DgpuActive).InGroup(IndicatorGroup),
            ParamSpec.Bool(PowerParam, "Power button", true, "The power button shows the graphics chip in use.").NeedsSignal(SignalNames.DgpuActive).InGroup(PowerGroup),
            ParamSpec.Color(PowerOwn, "Integrated graphics", "#ffffff", "The power button's color while the laptop runs on the processor's own graphics.").NeedsSignal(SignalNames.DgpuActive).InGroup(PowerGroup).When(PowerParam, "true"),
            ParamSpec.Color(PowerCard, "Graphics card", "#ff6000", "The power button's color while the laptop's graphics card is on.").NeedsSignal(SignalNames.DgpuActive).InGroup(PowerGroup).When(PowerParam, "true"),
            ParamSpec.Bool("pulse", "Pulse", false, "Pulse the key slowly instead of a steady light.").InGroup("Motion"),
            // the mode's colors are rows of their own, one per mode its driver gives (ParamsFor)
            ParamSpec.Bool("perfMode", "Performance mode", true, "Its key shows the performance mode.")
                .NeedsSignal(SignalNames.Scenario).InGroup(PerfGroup)
        };

        class Cfg : EffectConfig
        {
            public int[] On, Off;
            public bool Pulse;
            public Shown[] Shown;                          // what the layer shows on its zone: switched on, and the zone has its key
            public int[] Index;                            // the LED (into ctx.Leds) of each
            public string[] Value; public int[][] ValueColor;   // the value each one colored by it had last, and its color: worked out when it changes, not in every frame
            public int Power = -1; public int[] PowerOwn, PowerCard;   // the power button's LED (into ctx.Leds) and its two colors
            public long PulseTick = Ticks.Now - 100000;   // the last frame in which something of this layer pulsed (BurstFps; Volatile: the render thread writes, the loop reads)
        }

        public override string Id { get { return "lockKeys"; } }
        // "Key indicators": it shows the sound's and the microphone's mute, the touchpad, the Fn lock
        // and the performance mode as well as the lock keys - "Lock key indicators" named a part of it (its switches stand
        // under "Indicators" already). The id stays, so the layers saved with it keep it.
        public override string Name { get { return "Key indicators"; } }
        public override string Category { get { return "Reactive"; } }
        // Scroll Lock in the list: it has a switch of its own
        public override string Description { get { return "Lights Caps Lock, Num Lock, the mutes and the other indicator keys while they are on."; } }
        public override ParamSpec[] Params { get { return _params; } }
        public double MaxFps { get { return 6; } }
        // "Pulse" is a slow sine, and six pictures a second showed it in steps of up to a fifth of the brightness
        // wherever nothing faster shared the zone - the usual case: a plain color with the indicators on top.
        // While an indicator of the layer pulses, the loop is asked for thirty.
        public double BurstFps(EffectState state)
        {
            Cfg c = state != null ? state.Extra as Cfg : null;
            return c != null && Ticks.Since(Volatile.Read(ref c.PulseTick)) < 1000 ? 30 : 0;
        }

        /// <summary>
        /// The rows for one zone: a switch only where the zone has its key, named with the
        /// key's legend from the package ("Mute"; a lock key's own legend adds nothing: "Caps Lock"); after the
        /// performance mode's switch one color row per mode its driver gives, named in the language of the pages. The
        /// colors, Pulse and the rest as Params has them.
        /// </summary>
        public ParamSpec[] ParamsFor(ZoneInfo zone, string language)
        {
            KeyboardLayout layout = zone != null ? zone.Layout : null;
            var rows = new List<ParamSpec>();
            foreach (ParamSpec p in _params)
            {
                Shown s = ShownOf(p.Key);
                if (p.Group == PowerGroup) { if (PowerKey(layout) != null) rows.Add(p); continue; }
                if (s == null) { rows.Add(p); continue; }
                KeyDef key = s.KeyIn(layout);
                if (key == null) continue;   // the zone has no such key: nothing to offer
                ParamSpec row = p.Copy();
                bool ownKey = s.OwnUsage > 0 && key.Usage == s.OwnUsage;   // Caps Lock on the Caps Lock key: the name says it
                if (!ownKey && !string.IsNullOrEmpty(key.Label)) row.Named(s.Named, key.Label);
                rows.Add(row);
                // the performance mode's switch: its color rows follow it. No driver gives the modes here: none, and the switch is
                // not offered either (its signal)
                SignalValue[] modes = s.ByValue ? SignalBus.ValuesOf(SignalNames.Scenario) : null;
                if (modes == null) continue;
                foreach (SignalValue v in modes)
                    rows.Add(ParamSpec.Color(s.ColorKey(v.Id), "{0}", DefaultColor(v), "The key's color while the laptop is in this performance mode.")
                        .NeedsSignal(SignalNames.Scenario).InGroup(PerfGroup).Named("{0}", v.NameIn(language)).When(s.Param, "true"));
            }
            // the packages' readings the zone's keys name: a switch each, named by its package with the key's
            // legend, and a choice's colors, named "Graphics mode: Hybrid"
            foreach (Shown s in ShownOn(layout))
            {
                if (s.Own == null) continue;
                KeyDef key = s.KeyIn(layout);
                string name = s.Own.NameIn(language);
                ParamSpec row = ParamSpec.Bool(s.Param, "{0}", true, s.ByValue ? "Color the key of this by the value it has." : "Light the key of this while it is on.").NeedsSignal(s.Signal).InGroup(IndicatorGroup);
                rows.Add(string.IsNullOrEmpty(key.Label) ? row.Named("{0}", name) : row.Named("{0} ({1})", name, key.Label));
                if (s.ByValue)
                    foreach (SignalValue v in SignalBus.ValuesOf(s.Signal) ?? s.Own.Values)
                        rows.Add(ParamSpec.Color(s.ColorKey(v.Id), "{0}", DefaultColor(v), "The key's color while this has the value.").NeedsSignal(s.Signal).InGroup(IndicatorGroup).Named("{0}: {1}", name, v.NameIn(language)).When(s.Param, "true"));   // shown with its switch, as the performance mode's
            }
            return rows.ToArray();
        }

        static Shown ShownOf(string param)
        {
            foreach (Shown s in _shown) if (s.Param == param) return s;
            return null;
        }

        /// <summary>A mode's color until the user picks one: its driver's ("color" in its package), else white - the On color's default.</summary>
        static string DefaultColor(SignalValue v) { return v != null && v.Color != null ? v.Color : "#ffffff"; }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            LedPoint[] leds = ctx.Leds;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                EffectParams p = ctx.Params;
                c.On = p.Color("onColor", "#ffffff");
                c.Off = p.Color("offColor", "#000000");
                c.Pulse = p.Bool("pulse", false);
                KeyboardLayout layout = ctx.Zone != null && ctx.Zone.Type == ZoneType.Keyboard ? ctx.Zone.Layout : null;
                // only what is shown is kept - and asked for: asking is wanting (a driver samples it)
                var shown = new List<Shown>();
                var index = new List<int>();
                foreach (Shown s in ShownOn(layout))
                {
                    KeyDef key = p.Bool(s.Param, true) ? s.KeyIn(layout) : null;
                    int led = key != null ? LedIndexOf(leds, key.Code) : -1;
                    if (led >= 0) { shown.Add(s); index.Add(led); }
                }
                c.Shown = shown.ToArray(); c.Index = index.ToArray();
                KeyDef power = p.Bool(PowerParam, true) ? PowerKey(layout) : null;
                if (power != null) { c.Power = LedIndexOf(leds, power.Code); c.PowerOwn = p.Color(PowerOwn, "#ffffff"); c.PowerCard = p.Color(PowerCard, "#ff6000"); }
                c.Value = new string[shown.Count]; c.ValueColor = new int[shown.Count][];
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            double k = c.Pulse ? 0.55 + 0.45 * Math.Sin(ctx.T * 3.0) : 1.0;
            byte[] rgb = ctx.Rgb;
            Array.Clear(rgb, 0, leds.Length * 3);
            // every key's "off" first, then what is on: two things on one key (an indicator and an Fn function) show it
            // on whichever is on - one drawn after the other would cover an "on" with the other's "off"
            bool pulsing = false;
            foreach (int idx in c.Index) ColorMath.Set(rgb, idx * 3, c.Off, 1.0);
            for (int i = 0; i < c.Shown.Length; i++)
            {
                int idx = c.Index[i];
                Shown s = c.Shown[i];
                if (s.ByValue)
                {
                    // the mode's color, steady: a mode is always on, and a pulse would keep the zone
                    // at thirty pictures a second for good. No reading (the rights, no driver): the key stays off.
                    string mode;
                    try { mode = SignalBus.GetChoice(s.Signal) ?? ""; } catch { mode = ""; }
                    if (mode.Length == 0) continue;
                    if (c.Value[i] != mode)
                    {
                        // the layer's color of the value (Shown.ColorKey), else its driver's, else white
                        c.ValueColor[i] = ctx.Params.Color(s.ColorKey(mode), DefaultColor(SignalValue.Find(SignalBus.ValuesOf(s.Signal), mode)));
                        c.Value[i] = mode;
                    }
                    ColorMath.Set(rgb, idx * 3, c.ValueColor[i], 1.0);
                    continue;
                }
                bool on;
                try { on = SignalBus.IsOn(s.Signal); } catch { on = false; }
                if (!on) continue;
                ColorMath.Set(rgb, idx * 3, c.On, k);
                if (c.Pulse) pulsing = true;
            }
            double card;
            if (c.Power >= 0 && SignalBus.TryGet(SignalNames.DgpuActive, out card)) ColorMath.Set(rgb, c.Power * 3, card >= 0.5 ? c.PowerCard : c.PowerOwn, 1.0);   // steady, as a mode; no reading: not lit
            if (pulsing) Volatile.Write(ref c.PulseTick, Ticks.Now);   // something pulses right now
        }

        /// <summary>The index into leds of the LED with this id, -1 when the zone has none (a zone made of other LEDs).</summary>
        static int LedIndexOf(LedPoint[] leds, int id)
        {
            for (int i = 0; i < leds.Length; i++) if (leds[i].Id == id) return i;
            return -1;
        }
    }
}
