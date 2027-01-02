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
    /// The volume and the screen brightness as a meter across the LEDs of the layer - what the volume and
    /// brightness keys do, shown on the keys next to them or on a light strip. The layer's LEDs share the level
    /// evenly (GaugeSteps: five LEDs = 20 % each), filling in the layer's direction - or all of them show it as their
    /// brightness (GaugeDisplay: the one-color style of before, and what a single light shows), or all of
    /// them in the level's color of the scale (the volume and the brightness have color scales, and
    /// every gauge with one offers Color). By default the meter is only there while the level changes and
    /// for a moment after: the effect lowers RenderContext.Show to 0 the rest of the time, so the layers under it
    /// show as if it were not there - one layer on top of any design is the whole set-up. "Always" makes it a
    /// standing meter. Streamed only (the app has to be running): the static evaluation (T = 0, the tables of
    /// Hardware mode) shows a standing meter as it is and a "while it changes" meter not at all.
    /// State: A[0] the shown level, A[1] / A[2] the last volume / brightness seen (-2 = none yet), A[3] layer time
    /// until which the meter stays, A[4] the source it shows (0 volume, 1 brightness), A[5] the last mute state, A[6] the
    /// layer time of the last look at the levels (-1 = none yet), A[7] layer time until which a level that moves is only
    /// taken in. A change counts where it is seen: the lights were off - a dark zone is not
    /// drawn - while the screen was dimmed, and ten hours later the meter came up for it before the animation. After a
    /// pause longer than the meter stays there is nothing to show of what was turned meanwhile; and for SettleSeconds the
    /// readings may still be the old ones (SystemLevels' reader ends while nobody asks, and gives its last values until
    /// the new one has read), so that what comes in then is no change either.
    /// </summary>
    public class LevelMeterEffect : EffectBase, IFrameRateHint, IBurstAnimation, ISelfShowing, INeedsSignals, IUpgradesParams
    {
        static readonly string[] Sources = { "both", "volume", "brightness" };
        static readonly string[] SourceLabels = { "Volume and screen brightness (the one that changed last)", "Volume", "Screen brightness" };
        static readonly string[] Shows = { "change", "always" };
        static readonly string[] ShowLabels = { "Only while it changes", "Always" };
        static readonly string[] VolumeColors = { "#0090ff", "#80e0ff", "#ffffff" };
        static readonly string[] BrightColors = { "#ff7000", "#ffc040", "#fff0b0" };
        const double FadeSeconds = 0.35;
        const double SettleSeconds = 1;   // the readings of now are there after some 50 ms (measured); a busy machine takes longer

        static readonly ParamSpec[] _params =
        {
            ParamSpec.Enum("source", "Shows", "both", Sources, SourceLabels, "Which level the meter shows.").InGroup("Shape"),
            ParamSpec.Enum("show", "Visible", "change", Shows, ShowLabels, "Only while the level changes, or always.").InGroup("Shape"),
            ParamSpec.Number("hold", "Stays for", 2, 0.5, 10, 0.5, "s", "How long the meter stays after the last change.").InGroup("Shape").When("show", "change"),
            GaugeDisplay.DisplayParam(GaugeDisplay.Fill),
            GaugeDisplay.DirectionParam(),
            ParamSpec.Colors("colors", "Volume colors", VolumeColors, "Color of the volume meter from quiet to loud.").InGroup("Colors").When("source", "both", "volume"),
            ParamSpec.Color("muteColor", "Muted color", "#ff2020", "Color of the volume meter while the sound is muted.").InGroup("Colors").When("source", "both", "volume"),
            ParamSpec.Colors("brightColors", "Brightness colors", BrightColors, "Color of the brightness meter from dim to bright.").InGroup("Colors").When("source", "both", "brightness"),
            EffectSupport.Background("#000000", "Color of the part of the meter that is not filled."),
            GaugeDisplay.PeakParam("#000000"),
            GaugeDisplay.GradientParam(true),
            ParamSpec.Number("smooth", "Smoothing", 0.08, 0.02, 1, 0.02, "s", "How slowly the meter follows the level.").InGroup("Motion")
        };

        class Cfg : EffectConfig
        {
            public int Source; public GaugeLook Look; public bool Always; public double Hold, Smooth;
            public List<int[]> Colors, Bright; public int[] Mute, Bg;
            public long VisibleTick = Ticks.Now - 60000;   // the last frame in which this layer's meter was showing (BurstFps; Volatile: the render thread writes, the loop reads)
        }

        public override string Id { get { return "levelMeter"; } }
        static readonly string[] _signals = { SignalNames.Volume, SignalNames.ScreenBrightness };
        public string[] Signals { get { return _signals; } }
        public override string Name { get { return "Volume and brightness meter"; } }
        public override string Category { get { return "System"; } }
        // "select the LEDs": the meter works on every zone - "the keys (or the part of the light bar)"
        // were one laptop's two zones
        public override string Description { get { return "Shows the volume and the screen brightness on the LEDs of the layer while you change them."; } }
        public override ParamSpec[] Params { get { return _params; } }
        public double MaxFps { get { return 12; } }   // a hidden meter only has to notice that a level moved
        /// <summary>Frames while this layer's meter showed within the last second; else it only has to notice a change (MaxFps).</summary>
        public double BurstFps(EffectState state)
        {
            Cfg c = state != null ? state.Extra as Cfg : null;
            return c != null && Ticks.Since(Volatile.Read(ref c.VisibleTick)) < 1000 ? 40 : 0;
        }

        /// <summary>IUpgradesParams: the "style" of old as the display - a meter across the width or up the rows = a fill from the left or the bottom, the one color brighter with the level = Brightness.</summary>
        public void Upgrade(Dictionary<string, object> p) { GaugeDisplay.UpgradeStyle(p, "style", GaugeDisplay.Brightness); }

        /// <summary>ISelfShowing: a "while it changes" meter is not part of the still picture of a design.</summary>
        public bool ShowsWhenStill(EffectParams p) { return p != null && p.Enum("show", "change", Shows) == "always"; }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                EffectParams p = ctx.Params;
                c.Source = Math.Max(0, Array.IndexOf(Sources, p.Enum("source", "both", Sources)));
                c.Always = p.Enum("show", "change", Shows) == "always";
                c.Hold = p.Num("hold", 2);
                c.Look = new GaugeLook(p, _params, ctx.Zone);
                c.Colors = EffectSupport.Take(p.Colors("colors", VolumeColors), ParamSpec.MaxColors);
                c.Bright = EffectSupport.Take(p.Colors("brightColors", BrightColors), ParamSpec.MaxColors);
                c.Mute = p.Color("muteColor", "#ff2020");
                c.Bg = p.Color("bg", "#000000");
                c.Smooth = p.Num("smooth", 0.08);
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            EffectState st = ctx.State;
            if (st.A == null || st.A.Length < 8) { st.A = new double[8]; st.A[6] = -1; }
            double[] A = st.A;
            bool still = ctx.T <= 0 && ctx.Dt <= 0;   // the static evaluation (and the very first frame of a stream)
            // the levels through the signal bus, from whichever driver gives them (Windows' first), as the
            // pages decide what is offered: they were read from Windows' sampler past the bus. The mute switch stays the one
            // of the very sound output whose volume Windows gives (SystemLevels reads both from it in one pass): the standard "mute"
            // signal is the indicator LEDs' reading of it, four times a second
            double vol = c.Source != 2 ? SignalBus.GetFraction(SignalNames.Volume) : -1, bright = c.Source != 1 ? SignalBus.GetFraction(SignalNames.ScreenBrightness) : -1;
            bool muted = c.Source != 2 && SystemLevels.Muted;
            if (!still)
            {
                double pause = ctx.T - A[6];
                if (A[6] < 0 || pause < 0 || pause > Math.Max(1, c.Hold)) { A[1] = -2; A[2] = -2; A[3] = 0; A[7] = ctx.T + SettleSeconds; }
                A[6] = ctx.T;
                bool settled = ctx.T >= A[7];
                // a level that moved (not the first one seen) brings the meter up and decides which one it shows
                if (vol >= 0)
                {
                    if (settled && A[1] > -1.5 && (Math.Abs(vol - A[1]) > 0.004 || (muted ? 1 : 0) != (int)A[5])) { A[3] = ctx.T + c.Hold; A[4] = 0; }
                    A[1] = vol; A[5] = muted ? 1 : 0;
                }
                if (bright >= 0)
                {
                    if (settled && A[2] > -1.5 && Math.Abs(bright - A[2]) > 0.004) { A[3] = ctx.T + c.Hold; A[4] = 1; }
                    A[2] = bright;
                }
            }
            if (c.Source == 1) A[4] = 0; else if (c.Source == 2) A[4] = 1;
            else if (A[4] < 0.5 && vol < 0 && bright >= 0) A[4] = 1;   // no sound device: the brightness is what there is
            else if (A[4] > 0.5 && bright < 0 && vol >= 0) A[4] = 0;   // and the other way: a standing meter that had shown the brightness was gone with the lid closed on an outside screen, until the volume was turned
            bool showBright = A[4] > 0.5;
            double target = showBright ? bright : vol;
            double show = 1.0;
            if (!c.Always)
            {
                double left = A[3] - ctx.T;
                show = still || left <= 0 ? 0 : Math.Min(1.0, left / FadeSeconds);
            }
            if (target < 0) show = 0;   // nothing to read: not there
            ctx.Show = show;
            if (show <= 0) { A[0] = target < 0 ? 0 : target; return; }
            Volatile.Write(ref c.VisibleTick, Ticks.Now);
            if (still || ctx.Dt <= 0) A[0] = target;
            else A[0] += (target - A[0]) * (1.0 - Math.Exp(-ctx.Dt / c.Smooth));   // by time, not a step of dt / Smooth a frame
            double level = A[0] < 0 ? 0 : A[0] > 1 ? 1 : A[0];
            if (Math.Abs(level - target) < 0.002) level = target;

            // a fill across the LEDs of the layer in its direction, all of them brighter with the level (a single light
            // shows every display so) or all of them in the level's color; the muted volume in the muted color
            bool mute = !showBright && muted;
            List<int[]> scale = showBright ? c.Bright : c.Colors;
            c.Look.Paint(ctx, level, level * 100, scale, mute ? c.Mute : null, c.Bg, true);
        }
    }
}
