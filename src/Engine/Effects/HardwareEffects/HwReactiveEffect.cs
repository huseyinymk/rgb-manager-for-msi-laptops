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
using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// Device-side reactive typing (keyboard only): every key rests at the idle color and switches to its press
    /// color for a moment when it is pressed - the device's own key reaction (LightCaps.Reactive; on the built-in
    /// SteelSeries controllers, for example, table records of mode 8 with the reactive color and duration fields (the
    /// driver's SsProtocol) -, on every key there including Win / AltGr / Right Ctrl / Fn). The record carries one
    /// press color PER KEY, so the press color can follow the key's position (a rainbow across the board) or be a
    /// fixed random hue per key; what such a device cannot do is change the color from press to press, hold while
    /// pressed, or spill onto the neighbours - that is what the software "Key glow" is for; how long a press lasts is
    /// the device's range (ProgramLimits.ClampReactiveMs). The texts do not promise that the
    /// reaction outlasts the app: only a device that keeps its memory does that
    /// (LightCaps.PersistentTable), and the page says so where it is true (DevicePage's H text).
    /// Render() plays the same thing from the app's own key events (IInputEffect): where the app streams the
    /// keyboard - Software mode, or Auto mode with anything in the design the device cannot play - the device's
    /// table is black and nothing in the controller reacts, and until then a streamed "Reactive typing" showed the
    /// idle color and nothing else. The still evaluation (T = 0: the base colors of the table) never shows a press.
    /// The presses fading in the stream go on through a parameter edit (IKeepsStateOnEdit): an
    /// edit wiped them, as it did every key effect's.
    /// </summary>
    public class HwReactiveEffect : EffectBase, IReactivePerKey, IInputEffect, IPerKeyEffect, IZoneParams, IKeepsStateOnEdit
    {
        static readonly string[] Modes = { "single", "position", "random" };
        static readonly string[] ModeLabels = { "One press color", "Rainbow by key position", "Random hue per key" };

        static readonly ParamSpec[] _params =
        {
            ParamSpec.Enum("colorMode", "Color choice", "single", Modes, ModeLabels, "Where the press color comes from.").InGroup("Colors"),
            ParamSpec.Color("pressColor", "Press color", "#ffffff", "Color a key switches to when it is pressed (with \"One press color\").").InGroup("Colors").When("colorMode", "single"),
            ParamSpec.Color("idleColor", "Idle color", "#000000", "Color of the keys while nothing is pressed.").InGroup("Colors"),
            // the range a keyboard holds a press is its own (ProgramLimits).
            // So the effect puts none of its own on it: a zone's row is its device's range
            // (ParamsFor), and the device keeps what it gets within it (ProgramLimits.ClampReactiveMs). The row said
            // 100..1000 ms - the model's range - and EffectParams.WithDefaults kept every layer's time within the row
            // before the device's range was looked at: a device of 50..2000 ms could get neither 50 nor 2000.
            ParamSpec.Number("durationMs", "Duration", DefaultMs, 1, int.MaxValue, 10, "ms", "How long the press color stays.").InGroup("Motion")
        };

        const int DefaultMs = 500;

        /// <summary>
        /// The rows a zone offers: the duration within its device's key-reaction range
        /// (ProgramLimits.ReactiveMinMs..ReactiveMaxMs; the model's 100..1000 ms where the zone has no device), its
        /// default the nearest time in it; the other rows as they are.
        /// </summary>
        public ParamSpec[] ParamsFor(ZoneInfo zone, string language)
        {
            ProgramLimits limits = EffectSupport.LimitsOf(zone);
            var rows = new ParamSpec[_params.Length];
            for (int i = 0; i < rows.Length; i++)
            {
                rows[i] = _params[i];
                if (_params[i].Key != "durationMs") continue;
                ParamSpec row = _params[i].Copy();
                row.Min = limits.ReactiveMinMs; row.Max = limits.ReactiveMaxMs;
                row.Default = (double)limits.ClampReactiveMs(DefaultMs);
                rows[i] = row;
            }
            return rows;
        }

        class Cfg : EffectConfig { public int[] Idle; public byte[] Press; public double Seconds; }

        /// <summary>
        /// What the layer keeps between frames in EffectState.Extra: the parameter cache and,
        /// beside it, the color every key took when it was pressed last. The fading presses read their color from the cache,
        /// which an edit rebuilds: a key fading in white switched half-way to the new press color - against
        /// IKeepsStateOnEdit's promise that what is under way keeps what it was born with (Key glow keeps its press colors
        /// so). The duration is the cache's: a press under way fades on at the edited pace, as Key glow's fade does.
        /// </summary>
        sealed class Live
        {
            public Cfg Cfg;          // the parameter cache
            public byte[] LedCol;    // per LED: the press color of its last press (r, g, b)
        }

        public override string Id { get { return "hwReactive"; } }
        public override string Name { get { return "Reactive typing"; } }
        public override string Category { get { return "Hardware"; } }
        // no "also with the app closed" (see the summary)
        public override string Description { get { return "A pressed key switches to its press color and returns to the idle color."; } }
        public override EffectCaps Caps { get { return EffectCaps.Hardware | EffectCaps.Software; } }
        public override ParamSpec[] Params { get { return _params; } }

        public int[] ReactiveColor(EffectParams p) { return p.Color("pressColor", "#ffffff"); }

        // the layer's own time; the device's range is its ProgramLimits' (StillBuilder, Render) - it was
        // 100..1000 ms here, one controller's range for every device. Read as a whole number within int's range.
        public int ReactiveMs(EffectParams p) { return p.Int("durationMs", DefaultMs); }

        public void ReactiveColors(EffectParams p, LedPoint[] leds, byte[] rgbOut)
        {
            string mode = p.Enum("colorMode", "single", Modes);
            int[] press = p.Color("pressColor", "#ffffff");
            var tmp = new byte[3];
            for (int i = 0; i < leds.Length; i++)
            {
                int o = i * 3;
                if (mode == "position") ColorMath.HsvToRgb(leds[i].X * 360.0, 1, 1, tmp, 0);
                else if (mode == "random") ColorMath.HsvToRgb(Hash(i) * 360.0, 1, 1, tmp, 0);
                else { tmp[0] = EffectSupport.ClampByte(press[0]); tmp[1] = EffectSupport.ClampByte(press[1]); tmp[2] = EffectSupport.ClampByte(press[2]); }
                rgbOut[o] = tmp[0]; rgbOut[o + 1] = tmp[1]; rgbOut[o + 2] = tmp[2];
            }
        }

        /// <summary>A fixed pseudo-random 0..1 per LED index (the same every time, so the table never changes on its own).</summary>
        static double Hash(int i)
        {
            double v = Math.Sin(i * 12.9898 + 78.233) * 43758.5453;
            return v - Math.Floor(v);
        }

        /// <summary>
        /// The idle color everywhere; a pressed key jumps to its press color and returns to the idle color over
        /// the duration (State.A = how much of the press color is left, per LED). A key without a LED (the reference
        /// keyboard's space bar, for example) shows nothing, as on the device. Held keys do not stay lit: the controller
        /// does not hold them either.
        /// </summary>
        public override void Render(RenderContext ctx)
        {
            LedPoint[] leds = ctx.Leds;
            int n = leds.Length;
            // the press colors under way outlast a rebuilt parameter cache (Live)
            Live live = ctx.State.Extra as Live;
            if (live == null) { live = new Live(); ctx.State.Extra = live; }
            Cfg c = live.Cfg;
            if (c == null || !c.IsCurrent(ctx) || c.Press.Length != n * 3)
            {
                c = new Cfg();
                c.Idle = ctx.Params.Color("idleColor", "#000000");
                c.Press = new byte[n * 3];
                ReactiveColors(ctx.Params, leds, c.Press);
                c.Seconds = EffectSupport.LimitsOf(ctx.Zone).ClampReactiveMs(ReactiveMs(ctx.Params)) / 1000.0;   // as the device would hold it
                c.Stamp(ctx);
                live.Cfg = c;
            }
            EffectState st = ctx.State;
            if (st.A == null || st.A.Length != n) st.A = new double[n];
            // follows the LED set as A does (a press under way in another set has no LED here)
            if (live.LedCol == null || live.LedCol.Length != n * 3) live.LedCol = new byte[n * 3];
            double[] a = st.A;
            byte[] col = live.LedCol;
            byte[] rgb = ctx.Rgb;
            // T = 0 is the still evaluation - the base colors the device's table gets: no key is "pressed" in it,
            // and the presses that are fading in the stream are left as they are
            bool still = ctx.T <= 0;
            if (!still)
            {
                double decay = ctx.Dt / c.Seconds;
                for (int i = 0; i < n; i++)
                    if (a[i] > 0) { a[i] -= decay; if (a[i] < 0) a[i] = 0; }
                InputFrame input = ctx.Input;
                if (input != null)
                    for (int e = 0; e < input.Count; e++)
                    {
                        if (!input.Down[e]) continue;
                        int li = input.Led[e];
                        if (li < 0 || li >= n) continue;
                        double left = 1.0 - input.Age[e] / c.Seconds;   // the stroke may be a frame old
                        if (left > a[li])
                        {
                            a[li] = left;
                            int p = li * 3;   // the press takes the key's press color of this moment
                            col[p] = c.Press[p]; col[p + 1] = c.Press[p + 1]; col[p + 2] = c.Press[p + 2];
                        }
                    }
            }
            for (int i = 0; i < n; i++)
            {
                int o = i * 3;
                double k = still ? 0 : a[i];
                if (k <= 0) { ColorMath.Set(rgb, o, c.Idle, 1.0); continue; }
                rgb[o] = EffectSupport.ClampByte((int)Math.Round(c.Idle[0] + (col[o] - c.Idle[0]) * k));
                rgb[o + 1] = EffectSupport.ClampByte((int)Math.Round(c.Idle[1] + (col[o + 1] - c.Idle[1]) * k));
                rgb[o + 2] = EffectSupport.ClampByte((int)Math.Round(c.Idle[2] + (col[o + 2] - c.Idle[2]) * k));
            }
        }
    }
}
