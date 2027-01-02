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
    /// Fireworks: a rocket climbs from the bottom, then bursts into a ring of sparks that expands and drifts down
    /// under gravity while it fades. A pool of shells fire in turn from random columns. Made for a 2-D zone (a
    /// keyboard, a matrix); in-device it is approximated as festive color bursts.
    /// State per shell: A = launch time, B = column x, C = color index (its fraction: the burst height); Tag = the slot
    /// after the last launch, LastT = the time of the last launch.
    /// </summary>
    public class FireworksEffect : EffectBase, IHardwareApproximation, IOverKeys
    {
        static readonly string[] DefaultColors = { "#ff2040", "#ffd000", "#00e0ff", "#40ff60", "#ff00d0", "#ffffff" };

        /// <summary>
        /// A shell's flight in the effect's own seconds (Render: its age is the layer's seconds × the speed): the rocket's
        /// climb, then its burst's life - 2.05 s in all at speed 1. The device's program reads
        /// them too (Approximate): they were Render's own.
        /// </summary>
        const double Rise = 0.55, BurstLife = 1.5;

        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Colors", DefaultColors, "Each rocket picks one of these colors.").InGroup("Colors"),
            EffectSupport.Background("#02030a", "Color of the night sky."),
            EffectSupport.Speed(1.0, "Overall pace of the launches and bursts."),
            // with every shell in the air the next waits for the first burst to end (Render), and
            // the device's program as well (Approximate): the help said the time between two rockets was this
            ParamSpec.Number("launchRate", "Launch interval", 0.7, 0.2, 4, 0.05, "s", "Time between two rockets.").InGroup("Motion"),
            // Render measures a spark's distance in the zone's height (x × AspectX, y as it is)
            // against this: on a keyboard about three times wider than tall, 0.5 is half its height and a sixth of its width.
            // A strip's aspect was 1, so it was a fraction of the strip's LENGTH there (a burst
            // of 0.3 lit 0.75 of the reference bar's length across, the ring's width with it, where it lights 0.63 of the
            // reference keyboard's height): a strip is drawn with that keyboard's aspect now (SceneKit.AspectOf), a row of
            // it, and the burst is as many of that keyboard's key units long along the strip as across it - about a third of
            // the fraction of the strip's length. That is on a strip of 18
            // LEDs or more: one of fewer, whose LED gap is longer than such a key, takes a gap for a key (as SceneKit.Reach
            // does), and the burst is a bigger share of its length the fewer LEDs it has - 0.35 of the fraction on 17 LEDs,
            // 0.62 on 10, 5.6 times it on 2. The help said "about a third" on every strip
            ParamSpec.Number("burst", "Burst size", 0.5, 0.1, 1.2, 0.01, "", "How far the sparks fly.").InGroup("Shape"),
            ParamSpec.Number("gravity", "Gravity", 0.5, 0, 2, 0.05, "×", "How much the sparks droop as they fall.").InGroup("Shape"),
            ParamSpec.Number("shells", "Max rockets", 4, 1, 10, 1, "", "How many bursts can be in the air at once.").InGroup("Shape")
        };

        class Cfg : EffectConfig
        {
            public List<int[]> Colors; public int[] Bg;
            public double Speed, Interval, Burst, Gravity, Aspect, Ring; public int Shells;
            // per-shell scratch, filled once per frame so the LED loop stays free of trigonometry
            public int[] Phase;        // 0 = idle, 1 = rocket climbing, 2 = burst
            public int[][] Col;
            public double[] Cx, Cy, Rad, K;
            public void Alloc()
            {
                Phase = new int[Shells]; Col = new int[Shells][];
                Cx = new double[Shells]; Cy = new double[Shells]; Rad = new double[Shells]; K = new double[Shells];
            }
        }

        public override string Id { get { return "fireworks"; } }
        public override string Name { get { return "Fireworks"; } }
        public override string Description { get { return "Rockets climb and burst into showers of colored sparks."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>
        /// A flash of each color in turn, one a launch interval, scattered across the zone by the wave.
        /// The loop is the launches counted in ticks (EffectSupport.FitLoop): a flash as short as it reaches its color
        /// from the night and the night the rest of its interval - rounded one by one, a launch took 0.8 s for 0.7 (the six
        /// default colors 4.8 s for 4.2). A launch cannot be shorter than its flash there and back, four ticks for the
        /// default colors: from a speed of about 1.1 at the default Launch interval (0.7 s) the device launches every 0.64 s
        /// (the device's floor). A launch as often as the stream's on
        /// average: where every shell is still in the air when the next is due (Max rockets × Launch interval under a
        /// shell's flight, Rise + BurstLife: 2.05 s at speed 1) the stream waits for the first burst to end (Render, item
        /// 32) - each slot launched again as its burst ends, a launch every flight / Max rockets -, and the program launched
        /// every Launch interval: with one shell at the other defaults it flashed every 0.69 s where the stream launches
        /// every 2.05 s. At the defaults (four shells every 0.7 s) nothing changes.
        /// </summary>
        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            List<int[]> colors = EffectSupport.Take(p.Colors("colors", DefaultColors), DeviceProgram.MaxSteps / 2);
            int[] bg = p.Color("bg", "#02030a");
            double speed = Math.Max(0.1, p.Num("speed", 1.0));
            double interval = Math.Max(Math.Max(0.2, p.Num("launchRate", 0.7)) / speed, (Rise + BurstLife) / speed / Math.Max(1, p.Int("shells", 4)));
            var prog = new DeviceProgram();
            var steps = new List<int[]>();
            var asked = new List<double>();
            foreach (int[] col in colors)
            {
                steps.Add(col); asked.Add(DeviceProgram.TickSeconds);   // flash
                steps.Add(bg); asked.Add(0);                            // the night for the rest of the interval
            }
            int[] units = EffectSupport.FitLoop(interval * colors.Count, steps, asked.ToArray());
            for (int i = 0; i < steps.Count; i++) prog.Steps.Add(new ProgramStep(steps[i][0], steps[i][1], steps[i][2], units[i]));
            EffectSupport.StartFromLastStep(prog);
            EffectSupport.WaveToward(prog.Wave, 1, 0, 3.0);   // sparks scattered across the zone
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
                c.Colors = EffectSupport.Take(p.Colors("colors", DefaultColors), ParamSpec.MaxColors);
                c.Bg = p.Color("bg", "#02030a");
                c.Speed = Math.Max(0.1, p.Num("speed", 1.0));
                c.Interval = Math.Max(0.2, p.Num("launchRate", 0.7));
                c.Burst = Math.Max(0.1, p.Num("burst", 0.5));
                c.Gravity = Math.Max(0, p.Num("gravity", 0.5));
                c.Shells = p.Int("shells", 4);
                // along a strip the reference keyboard's aspect and key (SceneKit.AspectOf,
                // KeyHeight): the strip a row of that keyboard, the rockets and the bursts crossing it as they cross a row
                // there - its aspect of 1 and its key of a quarter of its height made the burst a share of the strip's LENGTH
                // and the ring 0.275 of the reference bar either way of it, and the bar's LEDs were lit (128 levels over the
                // night) 23.5 % of the time against the keyboard's 2.1 % (measured)
                c.Aspect = SceneKit.AspectOf(ctx.Zone);
                c.Ring = SceneKit.KeyHeight(ctx.Zone) * 1.1;   // a spark ring at least one key thick
                c.Alloc();
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            EffectState st = ctx.State;
            int shells = c.Shells;
            double t = ctx.T;
            if (st.A == null || st.A.Length != shells)
            {
                st.A = new double[shells]; st.B = new double[shells]; st.C = new double[shells];
                // -inf, not a finite sentinel: the launch time is scaled by speed below, so a finite one
                // would drift into the live burst window at low speeds and paint a shell that never flew.
                for (int i = 0; i < shells; i++) st.A[i] = double.NegativeInfinity;
                st.Tag = 0; st.LastT = -100;
            }
            // A shell's flight in the effect's own seconds (Rise, BurstLife): its age is scaled by the
            // speed below, and they were divided by it as well - the speed counted twice (at 0.5 a shell hung 8.2 s where 4.1
            // were meant)
            if (st.LastT > t) st.LastT = -100;
            double every = c.Interval / c.Speed;
            if (t - st.LastT > every)
            {
                // the next shell takes a slot that is free: a launch into the slot of a burst still in
                // the air cut that burst off in one frame ("Max rockets" 2 cut 41 of 42). With every slot in the air the
                // launch waits for the first one to end.
                int slot = -1;
                double freeAt = double.NegativeInfinity;   // when that slot's last burst ended
                for (int k = 0; k < shells && slot < 0; k++)
                {
                    int s = (st.Tag + k) % shells;
                    if (double.IsNegativeInfinity(st.A[s]) || (t - st.A[s]) * c.Speed > Rise + BurstLife)
                    {
                        slot = s;
                        if (!double.IsNegativeInfinity(st.A[s])) freeAt = st.A[s] + (Rise + BurstLife) / c.Speed;
                    }
                }
                if (slot >= 0)
                {
                    // the launch at the moment it was due - an interval after the last one,
                    // or when its slot came free if that was later (the first at once; a clock that jumped: a second ago) -
                    // not on the frame that found it due: every interval grew by up to a frame, fewer shells flew the
                    // fewer frames there were, and they were not where they are at 60 frames a second
                    double due = st.LastT < -50 ? t : Math.Max(Math.Min(Math.Max(st.LastT + every, freeAt), t), t - 1);
                    st.LastT = due;
                    st.A[slot] = due;
                    st.B[slot] = 0.1 + 0.8 * st.Rnd.NextDouble();
                    st.C[slot] = st.Rnd.Next(c.Colors.Count) + 0.25 + 0.3 * st.Rnd.NextDouble();   // int part = color, frac = burst y
                    st.Tag = slot + 1;
                }
            }
            int ncol = Math.Max(1, c.Colors.Count);
            // Per-shell pre-pass: position, color and brightness depend only on the shell, so resolving them
            // here costs O(shells) instead of O(shells x LEDs) — one Math.Sin per shell instead of one per key.
            for (int s = 0; s < shells; s++)
            {
                c.Phase[s] = 0;
                if (double.IsNegativeInfinity(st.A[s])) continue;      // slot has never launched
                double age = (t - st.A[s]) * c.Speed;
                if (age < 0) continue;
                c.Col[s] = c.Colors[((int)st.C[s]) % ncol];
                double burstY = 0.15 + 0.4 * (st.C[s] - Math.Floor(st.C[s]));   // where it bursts (upper area)
                c.Cx[s] = st.B[s];
                if (age < Rise)
                {
                    c.Phase[s] = 1;
                    c.Cy[s] = 1.0 - (age / Rise) * (1.0 - burstY);     // rocket climbing from the bottom to burstY
                }
                else
                {
                    double ba = (age - Rise) / BurstLife;
                    if (ba > 1) continue;
                    c.Phase[s] = 2;
                    c.Cy[s] = burstY + c.Gravity * ba * ba * 0.5;      // gravity droop
                    c.Rad[s] = ba * c.Burst;
                    // the sparks twinkle 40 / 2π ≈ 6.4 times a second: under half of 20 frames a second, the slowest rate the
                    // self-tests hold the effects to. At the slowest the settings allow
                    // (AppSettings.FpsMin, 10 frames a second) it is more than half: there the twinkle shows as a slower one
                    c.K[s] = (1 - ba) * (0.7 + 0.3 * Math.Sin(t * 40 + s));
                }
            }
            LedPoint[] leds = ctx.Leds;
            byte[] rgb = ctx.Rgb;
            double invTrail = 1.0 / (c.Ring * 1.6), invRing = 1.0 / c.Ring;
            for (int i = 0; i < leds.Length; i++)
            {
                double r = 0, g = 0, b = 0, cover = 0;
                double lx = leds[i].X, ly = leds[i].Y;
                for (int s = 0; s < shells; s++)
                {
                    int phase = c.Phase[s];
                    if (phase == 0) continue;
                    int[] col = c.Col[s];
                    double k;
                    if (phase == 1)
                    {
                        double d = Math.Abs(lx - c.Cx[s]) * c.Aspect + Math.Abs(ly - c.Cy[s]);
                        k = 1 - d * invTrail;
                    }
                    else
                    {
                        double dx = (lx - c.Cx[s]) * c.Aspect;         // physical distance on a wide zone
                        double dy = ly - c.Cy[s];
                        double dist = Math.Sqrt(dx * dx + dy * dy);
                        k = (1 - Math.Abs(dist - c.Rad[s]) * invRing) * c.K[s];
                    }
                    if (k <= 0) continue;
                    r += col[0] * k; g += col[1] * k; b += col[2] * k; cover += k;
                }
                // the rockets and sparks over the night sky, which gives way where they are (as the
                // device's flashes show them: the plain colors): they were added to it, so over a sky that is not black a
                // spark was brighter than its color
                ColorMath.Light(rgb, i * 3, c.Bg, r, g, b, cover);
            }
        }
    }
}
