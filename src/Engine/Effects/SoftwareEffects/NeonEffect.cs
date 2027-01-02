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
    /// Neon sign: a tired gas tube. It stutters through a few false starts, catches, then burns steadily with a
    /// faint mains hum, and every so often drops out for a moment before catching again. Distinct from Strobe
    /// (regular flashes) and Candle (continuous warm noise): the character here is the irregular start-up
    /// sequence and the long steady burn between failures.
    /// State: A[0] = phase (0 = starting, 1 = burning), A[1] = starting: when the current attempt began, burning: when
    /// the burn ends, A[2] = when the next dropout is due, A[3] = when the dropout under way ends, A[4] = the number of
    /// the current attempt since the layer began, A[5..6] = how the frames showed the strikes (SceneKit.FrameFlash), Tag =
    /// starts left in this start-up.
    /// The same at every frame rate: an attempt, a dropout and the next start-up are each
    /// planned from when the one before was due, not from the frame that saw it end (every gap grew by up to a frame, so
    /// the tube caught later at 20 frames a second); a strike no frame fell into shows on the next frame of its attempt,
    /// and two strikes never run into one (SceneKit.FrameFlash: at 20 frames a second, 50 ms apart, most 45 ms strikes fell
    /// between two frames and were never seen); a dropout shows on the frame that finds it due however short it is; and
    /// the strike's and a dropout's levels change FlickerRate times a second, where they were drawn anew every frame -
    /// three times as busy at 60 frames a second as at 20.
    /// </summary>
    public class NeonEffect : EffectBase, IHardwareApproximation
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Color("color", "Tube color", "#ff2ec8", "Color of the lit tube.").InGroup("Colors"),
            EffectSupport.Background("#0a0010", "Color of the tube when it is out."),
            EffectSupport.Speed(1.0, "How quickly the whole sequence runs."),
            ParamSpec.Number("onTime", "Burn time", 9, 1, 120, 0.5, "s", "Average time the sign stays lit before it stutters again.").InGroup("Motion"),
            // the device's program holds six of them (Approximate: two steps a start beside the
            // catch, the hold and the moment out): a setting of 7 to 12 plays as 6 in Hardware mode
            ParamSpec.Number("starts", "False starts", 4, 0, 12, 1, "", "How many times it tries before it catches.").InGroup("Motion"),
            ParamSpec.Number("hum", "Mains hum", 0.12, 0, 0.6, 0.01, "", "Depth of the faint flicker while it burns.").InGroup("Colors"),
            ParamSpec.Number("glow", "Residual glow", 0.18, 0, 1, 0.02, "", "How much the tube still glows between flashes.").InGroup("Colors")
        };

        class Cfg : EffectConfig
        {
            public int[] Color, Bg, Delta; public double Speed, OnTime, Hum, Glow; public int Starts;
        }

        /// <summary>
        /// How many times a second the hum's flicker, a strike's and a dropout's level change: under half of 20 frames a
        /// second, the slowest rate the self-tests hold the effects to (FrameRateTests), so every level shows on two frames
        /// or more there. It took 20 frames a second for the slowest there is: the settings go down
        /// to AppSettings.FpsMin, 10 frames a second, where a level lasts a frame and a quarter and shows on one or two.
        /// </summary>
        const double FlickerRate = 8;
        /// <summary>The salts of the strike's and the dropout's levels (SceneKit.Hash) and of the hum (SceneKit.Noise).</summary>
        const int StrikeSalt = 31, DropSalt = 43, HumSalt = 17;

        public override string Id { get { return "neon"; } }
        public override string Name { get { return "Neon sign"; } }
        public override string Description { get { return "A tired neon tube stutters, catches, burns, and drops out again."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>
        /// In-device version: a few short false starts, then a long steady burn, then out. Every step of a
        /// program is a fade to its color, so the steady burn takes two steps - the tube catches, then holds. As one
        /// step the tube brightened slowly across the whole burn (9 s at the defaults), where the stream lights at once.
        /// </summary>
        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            int[] col = p.Color("color", "#ff2ec8"), bg = p.Color("bg", "#0a0010");
            double speed = p.Num("speed", 1.0);
            double on = Math.Max(1, p.Num("onTime", 9)) / speed;
            // "out" is the residual glow, as in the stream (Render never lets the level drop below Glow):
            // the off steps were the bare background, so at the default 0.18 the device's tube went fully dark where
            // the streamed one still glows
            double glow = EffectSupport.Clamp(p.Num("glow", 0.18), 0, 1);
            int[] dark = new int[3];
            for (int k = 0; k < 3; k++) dark[k] = bg[k] + (int)Math.Round((col[k] - bg[k]) * glow);
            // as many false starts as the program holds, not a fixed 6: a start is two steps (strike, gap),
            // and the catch, the hold and the moment out take three - six starts in 16 steps. The loop below stops there.
            int starts = (int)EffectSupport.Clamp(p.Int("starts", 4), 0, 12);
            var prog = new DeviceProgram();
            // The strike and the gap are Render's own lengths at speed 1 (0.045 s, 0.10 s + 0.035 s an attempt), and
            // they do NOT follow the speed: every step of a program is a straight fade to its color, so a
            // strike of three ticks would ramp up and a long gap ramp down - a sawtooth where the stream flashes square.
            // At a slow speed the stream's flickers are longer; the device's stay the quickest flicker it can show.
            for (int i = 0; i < starts && prog.Steps.Count + 2 <= DeviceProgram.MaxSteps - 3; i++)
            {
                prog.Steps.Add(new ProgramStep(col[0], col[1], col[2], EffectSupport.Units(0.045)));
                prog.Steps.Add(new ProgramStep(dark[0], dark[1], dark[2], EffectSupport.Units(0.10 + 0.035 * i)));
            }
            // the catch and the moment out: the device moves a channel by at most 127 a tick, so a swing between the
            // glow and the full color takes as many ticks as that needs (DeviceProgram.ReachTicks: one or two) - fewer,
            // and the hold would creep the rest of the way up, or the next start-up would begin half lit instead of out. No
            // longer: the stream drops straight to the glow, and a longer step would be a slow linear fade.
            // The engine's count now: this one gave a full swing a third tick for its last level.
            int swing = DeviceProgram.ReachTicks(dark, col) * DeviceProgram.TickUnits;
            int burn = EffectSupport.Units(on);
            prog.Steps.Add(new ProgramStep(col[0], col[1], col[2], swing));
            prog.Steps.Add(new ProgramStep(col[0], col[1], col[2], Math.Max(DeviceProgram.TickUnits, burn - swing)));
            prog.Steps.Add(new ProgramStep(dark[0], dark[1], dark[2], swing));
            EffectSupport.StartFromLastStep(prog);
            prog.Wave.Enabled = false;                      // a sign lights as one piece
            EffectSupport.FitProgram(prog);
            return prog;
        }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                EffectParams p = ctx.Params;
                c.Color = p.Color("color", "#ff2ec8");
                c.Bg = p.Color("bg", "#0a0010");
                c.Speed = p.Num("speed", 1.0);
                c.OnTime = p.Num("onTime", 9);
                c.Hum = EffectSupport.Clamp(p.Num("hum", 0.12), 0, 0.6);
                c.Glow = EffectSupport.Clamp(p.Num("glow", 0.18), 0, 1);
                c.Starts = (int)EffectSupport.Clamp(p.Int("starts", 4), 0, 12);
                c.Delta = new int[] { c.Color[0] - c.Bg[0], c.Color[1] - c.Bg[1], c.Color[2] - c.Bg[2] };
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            EffectState st = ctx.State;
            Random rnd = st.Rnd;
            double t = ctx.T * c.Speed;
            if (st.A == null || st.A.Length < 7) { st.A = new double[7]; st.A[0] = 0; st.A[1] = t; st.Tag = c.Starts; st.A[2] = double.MaxValue; st.A[3] = 0; st.A[4] = 0; st.A[5] = -1; st.A[6] = 0; }
            if (st.A[1] > t + 300) { st.A[0] = 0; st.A[1] = t; st.Tag = c.Starts; st.A[4] = 0; }    // the layer clock restarted (FrameFlash starts over by itself)

            // Start-up: attempts one after another, each a short strike and a dark gap that grows a little each attempt;
            // the last one catches and the tube burns until the burn's end, when a new start-up begins. With
            // no false starts there is no strike: the tube is out for the one gap and catches. A start-up always struck
            // once before, so "False starts" 0 played exactly like 1 (and the device's program, rightly, plays none).
            // Every step is planned from when the one before was due (a clock that jumped: from a second ago); a frame
            // moves on over at most a start-up's attempts (Starts, 12) and a burn.
            double strike = c.Starts > 0 ? 0.045 : 0;
            for (int step = 0; step <= 13; step++)
            {
                if (st.A[0] < 0.5)
                {
                    double end = st.A[1] + strike + 0.10 + 0.035 * Math.Max(0, c.Starts - st.Tag);
                    if (t < end) break;
                    double due = Math.Max(end, t - 1);
                    st.Tag--;
                    st.A[4]++;
                    if (st.Tag <= 0) { st.A[0] = 1; st.A[1] = due + c.OnTime * (0.6 + 0.8 * rnd.NextDouble()); st.A[2] = due + 1.0 + rnd.NextDouble() * c.OnTime * 0.5; st.A[3] = 0; }
                    else st.A[1] = due;
                }
                else
                {
                    if (t < st.A[1]) break;
                    // the burn is over: a new start-up, whose first strike may follow the lit tube at once
                    st.A[0] = 0; st.A[1] = Math.Max(st.A[1], t - 1); st.Tag = c.Starts; st.A[4]++; st.A[6] = 0;
                }
            }

            double level;
            if (st.A[0] < 0.5)
            {
                // the strike as the frames show it (SceneKit.FrameFlash): one that fell between two frames shows on the next
                // frame of its attempt, and two strikes never run into one
                double into = t - st.A[1], strikeLevel = 0.75 + 0.25 * SceneKit.Hash(StrikeSalt, (int)Math.Floor(t * FlickerRate));
                level = SceneKit.FrameFlash(st.A, 5, (long)st.A[4], strike > 0, into >= strike, into < strike ? strikeLevel : 0, strikeLevel);
            }
            else
            {
                // burning: steady with a faint hum, plus the occasional brief dropout - which shows on the frame that finds it
                // due however short it is, the next one planned from when this one was due
                bool dropout = t < st.A[3];
                if (t >= st.A[2] && t >= st.A[3])
                {
                    double due = Math.Max(st.A[2], t - 1);
                    st.A[3] = t + 0.04 + rnd.NextDouble() * 0.10;
                    st.A[2] = due + (st.A[3] - t) + 0.6 + rnd.NextDouble() * c.OnTime * 0.6;
                    dropout = true;
                }
                // the hum as a faint flicker of about eight a second, the same at every frame rate: it
                // was a 100 Hz sine, which no frame rate can show - sampled 60 times a second it flickered at 20 Hz,
                // sampled 20 times it stood still
                level = dropout ? 0.10 * SceneKit.Hash(DropSalt, (int)Math.Floor(t * FlickerRate)) : 1.0 - c.Hum * SceneKit.Noise(t * FlickerRate, HumSalt);
            }
            if (level < c.Glow) level = c.Glow;
            level = ColorMath.Clamp01(level);
            LedPoint[] leds = ctx.Leds;
            byte[] rgb = ctx.Rgb;
            for (int i = 0; i < leds.Length; i++) ColorMath.Blend(rgb, i * 3, c.Bg, c.Delta, level);
        }
    }
}
