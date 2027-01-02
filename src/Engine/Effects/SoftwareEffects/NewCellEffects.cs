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
    // Pictures made of cells. Their state lives in the Cfg object and starts afresh when a setting changes. All
    // but Stained glass draw on a Canvas (SceneKit.CanvasFor: 17 x 6 on the reference keyboard) and put it on the LEDs
    // (SceneKit.Present); Stained glass colors every LED from its panes directly. Sand, Frost, Paint splatter, Cell rows,
    // Sorting, Cube shift and Light cycles advance in steps (CellCfg.Due: each at its own moment, at most sixteen a
    // frame), and all but Frost melt from one step into the next by time (CellCfg.BeforeStep, Show, Melted); Binary
    // counter and Fuse are functions of the time, and Circuit board's pulses run at their pace between two frames: the
    // three melt through a fixed grid of moments (CellCfg.MeltThrough); Rain on glass moves on in ticks of a fixed length
    // (CellCfg.Ticks); Frost, Slot machine and Thunderstorm, which change by time, are shown as they are.

    /// <summary>
    /// Shared frame of the cell effects in this file (all but Stained glass) and of the six pictures in rows of
    /// NewGameEffects (Muncher, Paddle ball, Invaders, Pixel icons, Screensaver, Heart monitor): the picture the effect
    /// works out (Target), what the LEDs show of it (Shown: the picture melting in), the step clock (Due) of the ones
    /// that advance in steps - seven here, and Invaders' march - and the tick clock (Ticks) of the games' simulations.
    /// The melt goes by time, the same at every frame rate: Shown moves toward Target by the share
    /// the effect's rate gives a sixtieth of a second, compounded over the time (EffectSupport.EaseShare), and from the
    /// moment the picture changed - a step melts in from its own moment (BeforeStep), not from the frame that found it due;
    /// a picture that is a function of the time melts through the moments of a fixed grid (MeltThrough). What moves by
    /// time between the steps is drawn over the melted picture as it is at the frame's moment (Melted), and a picture that
    /// changes only by time, with no steps, is shown as it is: a melt of the frames' pictures would differ with the moments
    /// the frames sample. The melt went min(1, dt × rate) of the way a frame until then, from the frame that found a change:
    /// not the same share over the same time at every frame rate - at 20 frames a second most pictures did not melt at all
    /// (a share of 1 from a rate of 20 on) where at 60 they melted over a few frames.
    /// </summary>
    abstract class CellCfg : EffectConfig
    {
        /// <summary>The effect's picture - of its steps, where it has them.</summary>
        public Canvas Target;
        /// <summary>The step clock (Due): the seconds since the last step taken was due.</summary>
        public double Acc;
        Canvas Shown, Frame;          // what the LEDs show of Target (melting in); Shown with what moves over it (Melted)
        bool Started;
        double MeltedTo;              // the layer's moment Shown has melted up to
        double LastStep, StepLength;  // Due: the moment of this frame's last due step, and one step's seconds,
        int StepsDue, StepsTaken;     // and how many are due and taken (StepAt)
        bool Ticking;                 // Ticks: whether the tick clock has started,
        long TickNow, NextTick;       // the last tick taken and the next one of this frame (counted from the layer's 0),
        double TickRate;              // and the ticks a second

        /// <summary>
        /// The most steps a frame takes: a frame holds 0.1 s at the most (SceneKit.Dt), and the fastest step clock - Sorting's
        /// 0.009 s at speed 5 - takes 12 in it. It was four: Sorting above speed 3.6 lost steps at
        /// 20 frames a second (six fall due in a frame there), and with them its pace, where 60 frames a second took them all.
        /// </summary>
        const int MostSteps = 16;

        /// <summary>How far (in seconds) the rounding of the frames' added times may leave a step short of due (Due).</summary>
        const double StepSlack = 1e-9;

        /// <summary>
        /// How many steps are due this frame, given the seconds one step takes; each one's own moment is kept for StepAt.
        /// A step due at the frame's own moment is taken in that frame (StepSlack): the frames'
        /// times, added up, round - 20 a second add 0.05 s and 60 add a sixtieth - and such a step fell into the frame at
        /// the one rate and into the next at the other, so the two showed another picture at a moment they share.
        /// </summary>
        public int Due(RenderContext ctx, double stepSeconds) { return Due(SceneKit.Dt(ctx), ctx.T, stepSeconds); }

        /// <summary>
        /// The step clock over a time span of `seconds` that ends at the moment `at`: a tick of a
        /// simulation (Ticks), whose steps are taken between its other moves in the order of their moments.
        /// </summary>
        public int Due(double seconds, double at, double stepSeconds)
        {
            Acc += seconds;
            int n = 0;
            while (Acc >= stepSeconds - StepSlack && n < MostSteps) { Acc -= stepSeconds; n++; }
            if (Math.Abs(Acc) < StepSlack) Acc = 0;   // the last step due at the moment `at` itself: at it, at every frame rate
            StepLength = stepSeconds;
            LastStep = at - Acc; StepsDue = n; StepsTaken = 0;
            if (Acc > stepSeconds) Acc = 0;
            return n;
        }

        /// <summary>
        /// The simulation's ticks due this frame: the moments of a fixed grid of the layer's time
        /// (perSecond a second) since the frame before, up to this frame's - the same moments at every frame rate whose
        /// frames lie on the grid (20 and 60 a second on the games' 60 and the heart monitor's 240), so that a simulation
        /// that moves on a tick's time at a time is in the same state at a moment both show, whatever it tests, stamps or
        /// draws at random on the way. It moved on by the frames' time steps: a shot passed over a row within a frame, a
        /// corner was two edges in one frame, a trail was stamped once a frame. A frame takes the ticks up to the one
        /// nearest its moment: the render loop starts a frame up to a millisecond or so after its planned moment, and a
        /// frame a hair before a tick would take none and the next frame two (the games stood still and jumped in 2 of 5
        /// frames at 60 frames a second). At a frame rate that is no divisor of the ticks a second (50, 45, 40...) a frame
        /// takes one tick or two, a jerk of a tick. The first frame takes none (the start is its state); a frame long after
        /// the one before takes the last tenth of a second (SceneKit.Dt's cap), and a clock that went back starts there.
        /// </summary>
        public int Ticks(RenderContext ctx, double perSecond)
        {
            long to = (long)Math.Floor(ctx.T * perSecond + 0.5);   // the tick nearest the frame's moment
            TickRate = perSecond;
            if (!Ticking || to < TickNow) { Ticking = true; TickNow = to; NextTick = to + 1; return 0; }
            long n = Math.Min(to - TickNow, (long)Math.Ceiling(0.1 * perSecond));
            NextTick = to - n + 1;
            TickNow = to;
            return (int)n;
        }

        /// <summary>The moment of the next tick of this frame (Ticks), in the order they are taken.</summary>
        public double TickAt() { return NextTick++ / TickRate; }

        /// <summary>
        /// The ticks a second of the games' simulations (Muncher, Paddle ball, Invaders, Screensaver,
        /// Rain on glass): a frame at 60 frames a second is one tick - the moves the effects were made with, so that they
        /// look there as they did - and the frames of 20 and 30 a second lie on them.
        /// </summary>
        public const double GameTicks = 60;

        /// <summary>
        /// The moment of the next due step of this frame (Due), in the order they are taken: counted
        /// back from the last one's, so that a step due at the frame's own moment is at it exactly, at every frame rate (a
        /// sum of step lengths from the first one rounds, and a melt at once - a rate of 60 - melted a step a hair before
        /// the frame at the one rate and not at the other).
        /// </summary>
        public double StepAt()
        {
            StepsTaken++;
            return LastStep - (StepsDue - StepsTaken) * StepLength;
        }

        /// <summary>
        /// Before a due step changes the picture: Shown melts toward the picture of before it up to
        /// the step's own moment (StepAt, returned).
        /// </summary>
        public double BeforeStep(double rate)
        {
            double at = StepAt();
            MeltTo(at, rate);
            return at;
        }

        /// <summary>
        /// A pause on the step clock: the next step comes `seconds` after the one just taken (not a
        /// step's time after it), and the steps of this frame not taken - stepsLeft, after the one that began the pause - go
        /// back to the clock. A wait that counted down by the frames' time began a frame late and gave the next step a
        /// frame's time of its own.
        /// </summary>
        public void Rest(double seconds, int stepsLeft) { Acc += (stepsLeft + 1) * StepLength - seconds; }

        public void Prepare(RenderContext ctx)
        {
            Target = SceneKit.CanvasFor(ctx, Target);
            if (Shown != null && (Shown.W != Target.W || Shown.H != Target.H)) { Shown = null; Frame = null; Started = false; }
        }

        /// <summary>
        /// Shown melts toward the picture as it is (Target), up to a moment of the layer; a moment it
        /// has melted past already (a change in a simulation's tick that began before the last frame) melts nothing more.
        /// </summary>
        public void MeltTo(double moment, double rate)
        {
            if (!Started || !(moment > MeltedTo)) return;   // (the first frame shows its picture at once: Melt)
            Shown.Toward(Target, EffectSupport.EaseShare(rate, moment - MeltedTo));
            MeltedTo = moment;
        }

        /// <summary>
        /// For a picture that is a function of the time (PaintAt): Shown melts toward it through the
        /// moments of a fixed grid of the layer's time (every 1/120 s), the picture painted at the middle of each piece and
        /// held over it - the same pieces at 20 frames a second as at 60 (their frames' moments lie on the grid), so the same
        /// picture. Target is left painted at the frame's moment.
        /// </summary>
        public void MeltThrough(RenderContext ctx, double rate) { MeltThrough(ctx.T, rate); }

        /// <summary>
        /// MeltThrough up to a moment of the frame (`until`): a picture that changes within the
        /// frame in a way PaintAt cannot tell (a new board) melts through the moments before the change first.
        /// </summary>
        public void MeltThrough(double until, double rate)
        {
            if (Started)
            {
                // a frame long after the one before (the laptop slept, the app stalled): the melt toward the picture of a
                // second ago is whole by now, and only that last second is walked through
                if (until - MeltedTo > WalkSeconds) { PaintAt(until - WalkSeconds); MeltTo(until - WalkSeconds, rate); }
                // the grid's moments are counted as whole numbers - the k-th is k / 120 s - from the
                // first one after the moment melted up to. Each was worked out from the one before as Floor(from × 120 +
                // 1e-9) + 1, and from about three days of a layer's time on (2^18 s) a moment of the grid, k / 120 as a
                // double, times 120 lies a hair under k now and then - more than the 1e-9 of slack, which is under half a
                // step of a double there -, so the next moment came out as the same one and the walk never ended: the render
                // thread turned in this loop for good (Binary counter, Circuit board, Fuse, Pixel icons), no device got a
                // frame and stopping the app waited for it. A moment of the grid that lies at or before the one walked from
                // (the same rounding) is passed by; below those times the pieces are the very ones the walk made before.
                long k = (long)Math.Floor(MeltedTo * GridPerSecond + 1e-9) + 1;
                for (double from = MeltedTo; from < until; k++)
                {
                    double to = Math.Min(until, k / GridPerSecond);
                    if (!(to > from)) continue;
                    PaintAt((from + to) / 2);
                    MeltTo(to, rate);
                    from = to;
                }
            }
            PaintAt(until);
        }

        /// <summary>The moments a second MeltThrough melts through (120: the frames of 60, 40, 30, 24, 20, 15, 12 and 10 a second lie on them).</summary>
        const double GridPerSecond = 120;

        /// <summary>The most seconds MeltThrough walks through in a frame (the slowest melt, Pixel icons' 7, is whole to 0.1 % in one).</summary>
        const double WalkSeconds = 1;

        /// <summary>Paints Target as the picture is at a moment of the layer (MeltThrough's effects override it).</summary>
        protected virtual void PaintAt(double moment) { }

        /// <summary>Shown melts on up to the frame's moment and goes on the LEDs.</summary>
        public void Show(RenderContext ctx, double rate, bool mean)
        {
            Melt(ctx, rate);
            SceneKit.Present(Shown, ctx, mean);
        }

        /// <summary>
        /// Shown melted up to the frame's moment, as a copy for the effect to draw what moves by time
        /// on - where it is at this moment, unmelted - before it puts the copy on the LEDs (SceneKit.Present).
        /// </summary>
        public Canvas Melted(RenderContext ctx, double rate)
        {
            Melt(ctx, rate);
            if (Frame == null) Frame = new Canvas(Target.W, Target.H);
            Frame.CopyFrom(Shown);
            return Frame;
        }

        void Melt(RenderContext ctx, double rate)
        {
            if (Shown == null) { Shown = new Canvas(Target.W, Target.H); Started = false; }
            if (Started)
            {
                if (ctx.T < MeltedTo) MeltedTo = ctx.T;   // a clock that went back: from there on
                MeltTo(ctx.T, rate);
                return;
            }
            Shown.CopyFrom(Target);   // the first picture at once
            Started = true;
            MeltedTo = ctx.T;
        }
    }

    /// <summary>Sand: grains pour from a spout that wanders along the top edge, pile up in slopes, and when the pile reaches the top the floor opens and it all runs out.</summary>
    public class SandEffect : EffectBase
    {
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(new[] { "#ffd27a", "#ff9a3c", "#ff5a5a", "#b070ff", "#60c0ff" }),
            EffectSupport.Background("#05030a", "Color of the empty air."),
            EffectSupport.Speed(1.0, "How fast the sand pours.")
        };
        class Cfg : CellCfg { public List<int[]> Colors; public int[] Bg; public double Speed; public int[] Grid; public int Poured; public bool Draining; }
        public override string Id { get { return "sand"; } }
        public override string Name { get { return "Sand"; } }
        public override string Description { get { return "Grains pour from a wandering spout and pile up in slopes; when the pile reaches the top, the floor opens and it all runs out."; } }
        public override ParamSpec[] Params { get { return _params; } }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", new[] { "#ffd27a", "#ff9a3c", "#ff5a5a", "#b070ff", "#60c0ff" }), ParamSpec.MaxColors);
                c.Bg = p.Color("bg", "#05030a"); c.Speed = p.Num("speed", 1.0);
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            c.Prepare(ctx);
            int w = c.Target.W, h = c.Target.H;
            if (c.Grid == null || c.Grid.Length != w * h) { c.Grid = new int[w * h]; c.Draining = false; }
            Random rnd = ctx.State.Rnd;
            double rate = 22 * c.Speed;
            // each step melts in from its own moment: the picture of before it melts on up to
            // then, and a second step of the frame melts in from the picture the first one left
            for (int n = c.Due(ctx, 0.11 / c.Speed); n > 0; n--)
            {
                c.BeforeStep(rate);
                Step(c, w, h, rnd);
                if (n > 1) Paint(c, w);
            }
            Paint(c, w);
            c.Show(ctx, rate, true);
        }

        /// <summary>One step: the grains fall or slide, or the drained well empties a row; then the spout pours a grain.</summary>
        static void Step(Cfg c, int w, int h, Random rnd)
        {
            if (c.Draining)
            {
                bool any = false;
                for (int y = h - 1; y >= 0; y--) for (int x = 0; x < w; x++) { c.Grid[y * w + x] = y == 0 ? 0 : c.Grid[(y - 1) * w + x]; if (c.Grid[y * w + x] != 0) any = true; }
                if (!any) c.Draining = false;
                return;
            }
            for (int y = h - 2; y >= 0; y--)
                for (int xi = 0; xi < w; xi++)
                {
                    int x = (y + c.Poured) % 2 == 0 ? xi : w - 1 - xi, i = y * w + x, v = c.Grid[i];
                    if (v == 0) continue;
                    if (c.Grid[i + w] == 0) { c.Grid[i + w] = v; c.Grid[i] = 0; continue; }
                    int side = rnd.Next(2) == 0 ? -1 : 1;
                    for (int s = 0; s < 2; s++, side = -side)
                    {
                        int nx = x + side;
                        if (nx < 0 || nx >= w || c.Grid[i + w + side] != 0 || c.Grid[i + side] != 0) continue;
                        c.Grid[i + w + side] = v; c.Grid[i] = 0; break;
                    }
                }
            int spout = (int)((0.5 + 0.47 * Math.Sin(c.Poured * 0.19)) * (w - 1) + 0.5);          // the spout sweeps the whole width several times while the well fills
            if (c.Grid[spout] != 0) { c.Draining = true; return; }                      // the pile has reached the spout
            c.Grid[spout] = 1 + (c.Poured / 14) % c.Colors.Count;                       // fourteen grains of a color, then the next
            c.Poured++;
        }

        /// <summary>The grains as they lie (Target).</summary>
        static void Paint(Cfg c, int w)
        {
            c.Target.Clear(c.Bg);
            for (int i = 0; i < c.Grid.Length; i++) if (c.Grid[i] != 0) c.Target.Set(i % w, i / w, c.Colors[(c.Grid[i] - 1) % c.Colors.Count], 1);
        }
    }

    /// <summary>Frost: ice crystals grow in from the edges, branch, and close over the whole zone; then the ice thaws and the growth begins again somewhere else.</summary>
    public class FrostEffect : EffectBase
    {
        static readonly ParamSpec[] _params =
        {
            SceneKit.Color("#dff6ff"),
            EffectSupport.Background("#021430", "Color of the glass before it freezes."),
            EffectSupport.Speed(1.0, "How fast the ice grows.")
        };
        class Cfg : CellCfg { public int[] Ice, Bg; public double Speed; public double[] Level; public bool[] Frozen; public int Count; public double HoldFrom, LevelAt; public readonly List<int> Grow = new List<int>(); }
        public override string Id { get { return "frost"; } }
        public override string Name { get { return "Frost"; } }
        public override string Description { get { return "Ice crystals grow in from the edges and close over the device; then the ice thaws and the growth begins somewhere else."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>The seconds (at speed 1) the ice holds once it is whole: it brightens for the first 2, thaws after them, and a new round begins.</summary>
        const double HoldSeconds = 4.2, BrightenSeconds = 2.0;

        /// <summary>
        /// The ice's levels brought on from the moment they were last brought up to (Cfg.LevelAt) to `to`, by time: every
        /// frozen cell brightens toward full ice - a full ice in about half a second at speed 1 - while the ice grows and for
        /// the first seconds of the hold, and every cell thaws after them. The frames' time steps did
        /// it: a cell frozen by a step brightened a whole frame's time in that frame, and the hold began on the frame after
        /// the ice was whole - the ice was another at 20 frames a second than at 60 (by up to 16 levels).
        /// </summary>
        static void Advance(Cfg c, int total, double to)
        {
            double from = c.LevelAt;
            c.LevelAt = to;
            if (!(to > from)) return;
            double grow = 2.2 * c.Speed, thaw = 0.6 * c.Speed;
            if (c.Count < total) { Brighten(c, total, (to - from) * grow); return; }
            // the cells that froze last grow to full ice during the hold too: they were raised only
            // while the ice was growing, and the last one to freeze stayed at a frame's worth of ice (0.04) for the whole
            // hold, every round
            double turn = c.HoldFrom + BrightenSeconds / c.Speed;
            if (from < turn) Brighten(c, total, (Math.Min(to, turn) - from) * grow);
            if (to > turn)
            {
                double k = (to - Math.Max(from, turn)) * thaw;
                for (int i = 0; i < total; i++) c.Level[i] = Math.Max(0, c.Level[i] - k);
            }
        }

        /// <summary>A frozen cell's ice grows toward full by `amount`.</summary>
        static void Brighten(Cfg c, int total, double amount)
        {
            for (int i = 0; i < total; i++) if (c.Frozen[i] && c.Level[i] < 1) c.Level[i] = Math.Min(1, c.Level[i] + amount);
        }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Ice = p.Color("color", "#dff6ff"); c.Bg = p.Color("bg", "#021430"); c.Speed = p.Num("speed", 1.0);
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            c.Prepare(ctx);
            int w = c.Target.W, h = c.Target.H, total = w * h;
            Random rnd = ctx.State.Rnd;
            if (c.Frozen == null || c.Frozen.Length != total) { c.Frozen = new bool[total]; c.Level = new double[total]; c.Count = 0; c.LevelAt = ctx.T; c.Grow.Capacity = Math.Max(c.Grow.Capacity, total); }
            // every step at its own moment: the levels are brought up to it first; the hold is a
            // pause on the step clock, and the step at its end begins a new round
            for (int n = c.Due(ctx, 0.16 / c.Speed); n > 0; n--)
            {
                double at = c.StepAt();
                Advance(c, total, at);
                if (c.Count >= total) { Array.Clear(c.Frozen, 0, total); Array.Clear(c.Level, 0, total); c.Count = 0; continue; }   // the hold is over (the ice has thawed)
                if (c.Count == 0) for (int s = 0; s < 3; s++) { int e = rnd.Next(2) == 0 ? rnd.Next(w) + (rnd.Next(2) == 0 ? 0 : (h - 1) * w) : (rnd.Next(h) * w + (rnd.Next(2) == 0 ? 0 : w - 1)); if (!c.Frozen[e]) { c.Frozen[e] = true; c.Count++; } }
                List<int> grow = c.Grow; grow.Clear();   // one list for every step, not a new one each
                for (int i = 0; i < total; i++)
                {
                    if (c.Frozen[i]) continue;
                    int x = i % w, y = i / w, near = 0;
                    if (x > 0 && c.Frozen[i - 1]) near++; if (x < w - 1 && c.Frozen[i + 1]) near++; if (y > 0 && c.Frozen[i - w]) near++; if (y < h - 1 && c.Frozen[i + w]) near++;
                    // a cell with exactly one frozen neighbour is the tip of a branch and grows readily; one hemmed in fills more slowly
                    if (near > 0 && rnd.NextDouble() < (near == 1 ? 0.16 : 0.06)) grow.Add(i);
                }
                foreach (int i in grow) { c.Frozen[i] = true; c.Count++; }
                // all ice: it holds from this step's moment, and the step at the end of the hold begins a new round
                if (c.Count >= total) { c.HoldFrom = at; c.Rest(HoldSeconds / c.Speed, n - 1); break; }
            }
            Advance(c, total, ctx.T);
            c.Target.Clear(c.Bg);
            for (int i = 0; i < total; i++)
            {
                if (c.Level[i] <= 0) continue;
                double glint = 0.72 + 0.28 * SceneKit.Noise(i * 0.7, ctx.T * 1.3 + i);
                c.Target.Set(i % w, i / w, c.Ice, c.Level[i] * glint);
            }
            // shown as it is: the ice comes and goes by time (it brightens and thaws), and its
            // glint drifts - nothing jumps that a melt would soften, and a melt of the frames' pictures differed with the
            // frame rate
            SceneKit.Present(c.Target, ctx, true);
        }
    }

    /// <summary>Paint splatter: blobs of paint land one after another, each with its droplets, and cover what was there; the picture never stops changing.</summary>
    public class SplatterEffect : EffectBase
    {
        static readonly string[] Palette = { "#ff2d95", "#ffd500", "#00e5ff", "#7a3cff", "#40ff80", "#ff6a00" };   // the spec's default colors, and the fallback when a layer has none
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(Palette),
            EffectSupport.Background("#08080c", "Color of the bare canvas at the start."),
            ParamSpec.Number("rate", "Blobs per second", 1.2, 0.2, 6, 0.1, "/s", "How often a blob of paint lands.").InGroup("Motion"),   // (the unit every count a second shows)
            SceneKit.Size(1.6, 0.6, 4)
        };
        class Cfg : CellCfg { public List<int[]> Colors; public int[] Bg; public double Rate, Size; public int Blobs; public bool Cleared; }
        public override string Id { get { return "splatter"; } }
        public override string Name { get { return "Paint splatter"; } }
        public override string Description { get { return "Blobs of paint land one after another with their droplets and cover what was there."; } }
        public override ParamSpec[] Params { get { return _params; } }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", Palette), ParamSpec.MaxColors);
                c.Bg = p.Color("bg", "#08080c"); c.Rate = p.Num("rate", 1.2); c.Size = p.Num("size", 1.6);
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            c.Prepare(ctx);
            if (!c.Cleared) { c.Target.Clear(c.Bg); c.Cleared = true; c.Acc = 1.0 / c.Rate; }                 // the first blob lands at once
            Random rnd = ctx.State.Rnd;
            for (int n = c.Due(ctx, 1.0 / c.Rate); n > 0; n--)
            {
                c.BeforeStep(14);   // the blob melts in from the moment it lands
                int w = c.Target.W, h = c.Target.H;
                // the first blob lands in the middle (a zone with a single light shows it), the rest anywhere
                double bx = c.Blobs == 0 ? (w - 1) * 0.5 : rnd.NextDouble() * (w - 1), by = c.Blobs == 0 ? (h - 1) * 0.5 : rnd.NextDouble() * (h - 1);
                double rad = c.Size * (0.6 + 0.8 * rnd.NextDouble());
                int[] col = c.Colors[c.Blobs % c.Colors.Count];
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                {
                    double dx = x - bx, dy = (y - by) * 1.15, d = Math.Sqrt(dx * dx + dy * dy) / rad;
                    if (d < 1.15) c.Target.Set(x, y, col, ColorMath.Clamp01((1.15 - d) * 4));
                }
                for (int k = 0; k < 4; k++) { double a = rnd.NextDouble() * 6.28, far = rad * (1.3 + rnd.NextDouble() * 1.2); c.Target.Set((int)Math.Round(bx + Math.Cos(a) * far), (int)Math.Round(by + Math.Sin(a) * far * 0.8), col, 0.9); }
                c.Blobs++;
            }
            c.Show(ctx, 14, false);
        }
    }

    /// <summary>Stained glass: panes of colored glass with dark lead between them; the panes slowly change shape as the points they grow from wander.</summary>
    public class StainedGlassEffect : EffectBase
    {
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(new[] { "#d81e3a", "#f2b01e", "#1e7ad8", "#1ea85a", "#8a2ed8", "#f06a1e" }),
            ParamSpec.Color("lead", "Lead", "#050505", "Color of the lines between the panes.").InGroup("Colors").OnRow(),
            EffectSupport.Speed(1.0, "How fast the panes change shape."),
            ParamSpec.Number("panes", "Panes", 12, 3, 30, 1, "", "How many panes of glass there are.").InGroup("Shape"),
            ParamSpec.Number("line", "Line width", 0.035, 0, 0.12, 0.005, "", "How wide the lead lines are.").InGroup("Shape").OnRow()
        };
        class Cfg : EffectConfig { public List<int[]> Colors; public int[] Lead; public double Speed, Line, Aspect; public int Panes; public double[] Px, Py; }
        public override string Id { get { return "stainedGlass"; } }
        public override string Name { get { return "Stained glass"; } }
        public override string Description { get { return "Panes of colored glass with dark lead between them; they slowly change shape, and the light behind them wavers."; } }
        public override ParamSpec[] Params { get { return _params; } }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", new[] { "#d81e3a", "#f2b01e", "#1e7ad8", "#1ea85a", "#8a2ed8", "#f06a1e" }), ParamSpec.MaxColors);
                c.Lead = p.Color("lead", "#050505"); c.Speed = p.Num("speed", 1.0);
                c.Panes = p.Int("panes", 12); c.Line = p.Num("line", 0.035); c.Aspect = EffectSupport.AspectX(ctx.Zone);
                c.Px = new double[c.Panes]; c.Py = new double[c.Panes];
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            double t = ctx.T * c.Speed;
            for (int k = 0; k < c.Panes; k++)
            {
                c.Px[k] = SceneKit.Hash(k, 11) + 0.10 * Math.Sin(t * (0.10 + 0.08 * SceneKit.Hash(k, 12)) + k);
                c.Py[k] = SceneKit.Hash(k, 13) + 0.16 * Math.Cos(t * (0.09 + 0.07 * SceneKit.Hash(k, 14)) + k * 1.7);
            }
            LedPoint[] leds = ctx.Leds;
            for (int i = 0; i < leds.Length; i++)
            {
                double d1 = 1e9, d2 = 1e9; int best = 0;
                for (int k = 0; k < c.Panes; k++)
                {
                    double dx = (leds[i].X - c.Px[k]) * c.Aspect, dy = leds[i].Y - c.Py[k], d = Math.Sqrt(dx * dx + dy * dy);
                    if (d < d1) { d2 = d1; d1 = d; best = k; } else if (d < d2) d2 = d;
                }
                int[] col = c.Colors[best % c.Colors.Count];
                double glass = 0.62 + 0.38 * SceneKit.Noise(best * 3.1 + t * 0.25, best * 1.7);                  // the light behind each pane wavers a little
                double lead = c.Line <= 0 ? 0 : 1 - ColorMath.SmoothStep((d2 - d1) / c.Line);
                if (leds.Length == 1) lead = 0;
                SceneKit.Put(ctx.Rgb, i, col[0] * glass + (c.Lead[0] - col[0] * glass) * lead, col[1] * glass + (c.Lead[1] - col[1] * glass) * lead, col[2] * glass + (c.Lead[2] - col[2] * glass) * lead);
            }
        }
    }

    /// <summary>Cell rows: every new row is worked out from the one before it by a simple rule - and out come triangles, lace and chaos, scrolling down the zone.</summary>
    public class CellRowsEffect : EffectBase
    {
        static readonly string[] Rules = { "30", "90", "110", "150", "184" };
        static readonly string[] RuleLabels = { "Rule 30 (chaos)", "Rule 90 (triangles)", "Rule 110 (structures)", "Rule 150 (lace)", "Rule 184 (traffic)" };
        static readonly string[] Palette = { "#00e5ff", "#7a3cff", "#ff2d95" };   // the spec's default colors, and the fallback when a layer has none
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(Palette),
            EffectSupport.Background("#020208", "Color of the empty cells."),
            ParamSpec.Enum("rule", "Rule", "90", Rules, RuleLabels, "The rule a cell follows.").InGroup("Shape")
                .Explains("A pattern without any order grows out of the rows.",
                          "A cell is lit when exactly one of its two neighbors was: triangles within triangles.",
                          "Shapes that travel across a regular background and meet each other.",
                          "A cell is lit when one or all three of itself and its two neighbors were: a lace of triangles.",
                          "A lit cell moves on one place where the place ahead of it is free, as cars do in a queue."),
            EffectSupport.Speed(1.0, "How fast new rows come.")
        };
        class Cfg : CellCfg { public List<int[]> Colors; public int[] Bg; public double Speed; public int Rule; public bool[] Cells, Next; public int Rows, Same; public readonly int[] RowColor = new int[3]; }
        public override string Id { get { return "cellRows"; } }
        public override string Name { get { return "Cell rows"; } }
        public override string Description { get { return "Each new row is worked out from the one before by a simple rule - triangles, lace and chaos scroll down the device."; } }
        public override ParamSpec[] Params { get { return _params; } }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", Palette), ParamSpec.MaxColors);
                c.Bg = p.Color("bg", "#020208"); c.Speed = p.Num("speed", 1.0);
                // one of the rules of the list, as the panel shows it (EffectParams.Enum: a stored
                // value that is not one of them is the default, Rule 90), read in no culture: the value was parsed as it
                // stood, so a hand-edited "45" played rule 45 while the panel showed "Rule 90"
                c.Rule = int.Parse(p.Enum("rule", "90", Rules), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            c.Prepare(ctx);
            int w = c.Target.W, h = c.Target.H;
            Random rnd = ctx.State.Rnd;
            if (c.Cells == null || c.Cells.Length != w * h) { c.Cells = new bool[w * h]; c.Next = new bool[w]; c.Cells[w / 2] = true; c.Rows = 0; }
            double rate = 16 * c.Speed;
            for (int n = c.Due(ctx, 0.22 / c.Speed); n > 0; n--)
            {
                c.BeforeStep(rate);   // the new row melts in from its own moment
                bool[] next = c.Next; int lit = 0; bool same = true;   // the new row's array is kept, not made every step
                for (int x = 0; x < w; x++)
                {
                    int idx = (c.Cells[(x + w - 1) % w] ? 4 : 0) | (c.Cells[x] ? 2 : 0) | (c.Cells[(x + 1) % w] ? 1 : 0);
                    next[x] = ((c.Rule >> idx) & 1) != 0;
                    if (next[x]) lit++; if (next[x] != c.Cells[x]) same = false;
                }
                c.Same = same ? c.Same + 1 : 0;
                if (lit == 0 || lit == w || c.Same > 3) { for (int x = 0; x < w; x++) next[x] = rnd.Next(100) < 35; if (lit == 0 && c.Rows % 2 == 0) { Array.Clear(next, 0, w); next[rnd.Next(w)] = true; } c.Same = 0; }   // a dead or frozen row: sow again
                Array.Copy(c.Cells, 0, c.Cells, w, w * (h - 1));                                                  // the older rows move down
                Array.Copy(next, 0, c.Cells, 0, w);
                c.Rows++;
                if (n > 1) Paint(c, w, h);   // a second step of the frame melts in from this picture
            }
            Paint(c, w, h);
            c.Show(ctx, rate, false);
        }

        /// <summary>The rows as they are (Target), each in its color of the list, dimmer further down.</summary>
        static void Paint(Cfg c, int w, int h)
        {
            c.Target.Clear(c.Bg);
            for (int y = 0; y < h; y++)
            {
                int[] col = SceneKit.FromList(c.Colors, (y / (double)h) * 0.999 * (c.Colors.Count - 1) / c.Colors.Count, c.RowColor);
                for (int x = 0; x < w; x++) if (c.Cells[y * w + x]) c.Target.Set(x, y, col, 1 - 0.55 * y / h);
            }
        }
    }

    /// <summary>Binary counter: every row counts up in binary at its own pace - the right-hand bits flicker, the left-hand ones turn over once in a long while.</summary>
    public class BinaryCounterEffect : EffectBase
    {
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(new[] { "#40ff80", "#00e5ff" }),
            EffectSupport.Background("#010503", "Color of a bit that is 0."),
            EffectSupport.Speed(1.0, "How fast the counters count.")
        };
        class Cfg : CellCfg
        {
            public List<int[]> Colors; public int[] Bg; public double Speed; public bool Single;
            readonly int[] Light = new int[3], RowColor = new int[3];   // the colors PaintAt works out, made once

            /// <summary>
            /// The counters at a moment of the layer (CellCfg.MeltThrough). A single light: the
            /// brightest cell of the counters was always a lit bit - one color for good. It counts itself: the first
            /// counter's three lowest bits as eight steps of brightness, climbing with every count and turning over after
            /// the eighth.
            /// </summary>
            protected override void PaintAt(double moment)
            {
                int w = Target.W, h = Target.H;
                if (Single)
                {
                    long first = (long)(Math.Abs(moment * Speed) * 6) + 0x2B5 * 3;
                    double k = ((first & 7) + 1) / 8.0;
                    int[] col0 = Colors[0];
                    for (int ch = 0; ch < 3; ch++) Light[ch] = (int)(Bg[ch] + (col0[ch] - Bg[ch]) * k);
                    Target.Clear(Light);
                    return;
                }
                Target.Clear(Bg);
                for (int y = 0; y < h; y++)
                {
                    // row y counts (y + 1) times as fast as the first, and starts from a number of its own so that no row is empty at the start
                    long count = (long)(Math.Abs(moment * Speed) * 6 * (y + 1)) + 0x2B5 * (y + 3);
                    int[] col = SceneKit.FromList(Colors, (y / (double)h) * 0.999 * (Colors.Count - 1) / Colors.Count, RowColor);
                    for (int x = 0; x < w; x++) if (((count >> Math.Min(62, w - 1 - x)) & 1) != 0) Target.Set(x, y, col, 1);
                }
            }
        }
        public override string Id { get { return "binary"; } }
        public override string Name { get { return "Binary counter"; } }
        public override string Description { get { return "Every row counts up in binary at its own pace: the right-hand bits flicker, the left-hand ones turn over once in a long while."; } }
        public override ParamSpec[] Params { get { return _params; } }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", new[] { "#40ff80", "#00e5ff" }), ParamSpec.MaxColors);
                c.Bg = p.Color("bg", "#010503"); c.Speed = p.Num("speed", 1.0);
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            c.Prepare(ctx);
            c.Single = ctx.Leds.Length == 1;
            // the counters are a function of the time: their changes - faster than the frames on the
            // lower rows - melt in through a fixed grid of moments, the same at every frame rate
            c.MeltThrough(ctx, 40);
            c.Show(ctx, 40, false);
        }
    }

    /// <summary>Sorting: a shuffled row of bars is put in order before your eyes, comparison by comparison, by one of the classic sorting methods.</summary>
    public class SortingEffect : EffectBase
    {
        static readonly string[] Algs = { "all", "bubble", "insertion", "selection" };
        static readonly string[] AlgLabels = { "All, one after another", "Bubble sort", "Insertion sort", "Selection sort" };
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(new[] { "#2060ff", "#00e5ff", "#40ff80", "#ffd500", "#ff2d2d" }),
            ParamSpec.Color("mark", "Marker", "#ffffff", "Color of the two bars that are being compared.").InGroup("Colors"),
            EffectSupport.Background("#020208", "Color above the bars."),
            ParamSpec.Enum("method", "Method", "all", Algs, AlgLabels, "Which sorting method is shown.").InGroup("Motion"),
            EffectSupport.Speed(1.0, "How fast the comparisons follow each other.")
        };
        class Cfg : CellCfg { public List<int[]> Colors; public int[] Mark, Bg; public double Speed, DoneAt; public string Method; public int[] V; public int Alg, I, J, Min, A = -1, B = -1, Round; public bool Done; public readonly int[] BarColor = new int[3]; }

        /// <summary>The seconds (at speed 1) a finished row stays before the next round is shuffled, and the seconds its light takes to run over it.</summary>
        const double PauseSeconds = 2.2, SweepSeconds = 0.7;
        public override string Id { get { return "sorting"; } }
        public override string Name { get { return "Sorting"; } }
        public override string Description { get { return "A shuffled row of bars is put in order before your eyes, comparison by comparison, by the classic sorting methods."; } }
        public override ParamSpec[] Params { get { return _params; } }

        static void Shuffle(Cfg c, int w, Random rnd)
        {
            if (c.V == null || c.V.Length != w) c.V = new int[w];   // the same bars for every round
            for (int i = 0; i < w; i++) c.V[i] = i;
            for (int i = w - 1; i > 0; i--) { int j = rnd.Next(i + 1); int tmp = c.V[i]; c.V[i] = c.V[j]; c.V[j] = tmp; }
            int fixedAlg = Array.IndexOf(Algs, c.Method) - 1;
            c.Alg = fixedAlg >= 0 ? fixedAlg : c.Round % 3;
            c.I = c.Alg == 1 ? 1 : 0; c.J = c.Alg == 1 ? 1 : 0; c.Min = 0; c.Done = false; c.A = c.B = -1; c.Round++;
        }

        /// <summary>One comparison (and the swap it leads to) of the running method.</summary>
        static void Step(Cfg c)
        {
            int n = c.V.Length, tmp;
            switch (c.Alg)
            {
                case 0:   // bubble
                    if (c.I >= n - 1) { c.Done = true; return; }
                    c.A = c.J; c.B = c.J + 1;
                    if (c.V[c.J] > c.V[c.J + 1]) { tmp = c.V[c.J]; c.V[c.J] = c.V[c.J + 1]; c.V[c.J + 1] = tmp; }
                    if (++c.J >= n - 1 - c.I) { c.J = 0; c.I++; }
                    break;
                case 1:   // insertion
                    if (c.I >= n) { c.Done = true; return; }
                    c.A = c.J - 1; c.B = c.J;
                    if (c.J > 0 && c.V[c.J - 1] > c.V[c.J]) { tmp = c.V[c.J]; c.V[c.J] = c.V[c.J - 1]; c.V[c.J - 1] = tmp; c.J--; }
                    else { c.I++; c.J = c.I; }
                    break;
                default:  // selection
                    if (c.I >= n - 1) { c.Done = true; return; }
                    if (c.J <= c.I) { c.J = c.I + 1; c.Min = c.I; }
                    c.A = c.Min; c.B = c.J;
                    if (c.V[c.J] < c.V[c.Min]) c.Min = c.J;
                    if (++c.J >= n) { tmp = c.V[c.I]; c.V[c.I] = c.V[c.Min]; c.V[c.Min] = tmp; c.I++; c.J = c.I; }
                    break;
            }
        }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", new[] { "#2060ff", "#00e5ff", "#40ff80", "#ffd500", "#ff2d2d" }), ParamSpec.MaxColors);
                c.Mark = p.Color("mark", "#ffffff"); c.Bg = p.Color("bg", "#020208"); c.Speed = p.Num("speed", 1.0); c.Method = p.Enum("method", "all", Algs);
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            c.Prepare(ctx);
            int w = c.Target.W, h = c.Target.H;
            if (c.V == null || c.V.Length != w) Shuffle(c, w, ctx.State.Rnd);
            // every comparison melts in from its own moment; the pause after a finished sort is a
            // pause on the step clock, and the step at its end shuffles the next round - they counted the frames' time, from
            // the frame after the sort was done
            for (int n = c.Due(ctx, 0.045 / c.Speed); n > 0; n--)
            {
                double at = c.BeforeStep(30);
                if (c.Done) Shuffle(c, w, ctx.State.Rnd);
                else
                {
                    Step(c);
                    if (c.Done) { c.A = c.B = -1; c.DoneAt = at; c.Rest(PauseSeconds / c.Speed, n - 1); break; }
                }
                if (n > 1) Paint(c, w, h);   // a second step of the frame melts in from this picture
            }
            Paint(c, w, h);
            Canvas frame = c.Melted(ctx, 30);
            if (c.Done)
            {
                // a light runs over the finished row, drawn where it is at this moment (not melted: it moves by time).
                // Laid over the background (Canvas.Light), as Fireworks lays its
                // sparks: it was added to it, and on a light background it did not show
                double sweep = (ctx.T - c.DoneAt) * c.Speed / SweepSeconds * w;
                for (int x = 0; x < w; x++) { double d = Math.Abs(x - sweep); if (d < 2) for (int y = 0; y < h; y++) frame.Light(x, y, c.Mark, (1 - d / 2) * 0.5, c.Bg); }
            }
            SceneKit.Present(frame, ctx, true);
        }

        /// <summary>The bars as they stand (Target), the two being compared in the marker color.</summary>
        static void Paint(Cfg c, int w, int h)
        {
            c.Target.Clear(c.Bg);
            for (int x = 0; x < w; x++)
            {
                double f = c.V[x] / (double)Math.Max(1, w - 1), height = 1 + f * (h - 1);                       // the smallest bar is one cell high, the largest fills the column
                int[] col = SceneKit.FromList(c.Colors, f * 0.999 * (c.Colors.Count - 1) / c.Colors.Count, c.BarColor);
                bool marked = x == c.A || x == c.B;
                for (int y = 0; y < h; y++)
                {
                    double fill = ColorMath.Clamp01(height - (h - 1 - y));
                    if (fill > 0) c.Target.Set(x, y, marked ? c.Mark : col, fill);
                }
            }
        }
    }

    /// <summary>Slot machine: the reels spin, stop one after another - and when they all show the same color, the whole zone flashes the jackpot.</summary>
    public class SlotsEffect : EffectBase
    {
        // a symbol on the reels per color, at most this many: the list editor stops here - it took 16, and
        // the thirteenth and later colors were dropped without a word
        const int MostColors = 12;
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(new[] { "#ff2d2d", "#ffd500", "#40ff80", "#00a0ff", "#c040ff" }).UpTo(MostColors),
            ParamSpec.Color("jackpot", "Jackpot flash", "#fff2a0", "Color of the flash when every reel shows the same.").InGroup("Colors"),
            EffectSupport.Speed(1.0, "How fast the game runs."),
            ParamSpec.Number("reels", "Reels", 3, 2, 6, 1, "", "How many reels the machine has.").InGroup("Shape"),
            ParamSpec.Number("luck", "Luck", 0.3, 0, 1, 0.01, "", "How often all the reels stop on the same color.").InGroup("Motion")
        };
        class Cfg : CellCfg { public List<int[]> Colors; public int[] Jackpot; public double Speed, Luck, Clock, RoundFrom = double.NaN; public int Reels; public double[] Pos, From; public int[] Stop; public bool Win; }
        public override string Id { get { return "slots"; } }
        public override string Name { get { return "Slot machine"; } }
        public override string Description { get { return "The reels spin and stop one after another; when they all show the same color, the device flashes the jackpot."; } }
        public override ParamSpec[] Params { get { return _params; } }

        const double SpinFor = 1.4, StopGap = 0.55, Settle = 0.6, Rest = 1.8;

        /// <summary>The jackpot's fastest flashing, in radians a second: five flashes a second (Render).</summary>
        const double FlashMost = 2 * Math.PI * 5;

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            Random rnd = ctx.State.Rnd;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", new[] { "#ff2d2d", "#ffd500", "#40ff80", "#00a0ff", "#c040ff" }), MostColors);   // (a longer stored list still stops here)
                c.Jackpot = p.Color("jackpot", "#fff2a0"); c.Speed = p.Num("speed", 1.0);
                c.Reels = p.Int("reels", 3); c.Luck = EffectSupport.Clamp(p.Num("luck", 0.3), 0, 1);
                c.Pos = new double[c.Reels]; c.From = new double[c.Reels]; c.Stop = new int[c.Reels];
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            c.Prepare(ctx);
            int w = c.Target.W, h = c.Target.H, n = c.Colors.Count;
            double round = SpinFor + StopGap * c.Reels + Settle + Rest;
            if (double.IsNaN(c.RoundFrom) || ctx.T < c.RoundFrom) { c.RoundFrom = ctx.T; c.Clock = 0; NewRound(c, n, rnd); }   // (the first frame, or a clock that went back)
            // the round's clock is the time since the round began (RoundFrom), at the game's pace,
            // and a new round begins at the moment the last one ended - the new reels spin for the time past it. It added up
            // the frames' time steps, and a round began on the frame after the one that found the last one over, the time
            // past it lost: the rounds drifted by up to a frame each (the reels stood still in that time)
            double before = c.Clock;
            c.Clock = (ctx.T - c.RoundFrom) * c.Speed;
            if (c.Clock >= round)
            {
                c.RoundFrom += round / c.Speed;
                if (ctx.T - c.RoundFrom >= round / c.Speed) c.RoundFrom = ctx.T;   // (a frame long after the one before: from now)
                c.Clock = (ctx.T - c.RoundFrom) * c.Speed; before = 0;
                NewRound(c, n, rnd);
            }
            for (int r = 0; r < c.Reels; r++)
            {
                double stopAt = SpinFor + StopGap * r;
                if (c.Clock < stopAt) { c.Pos[r] += (c.Clock - before) * (9 + r); c.From[r] = c.Pos[r]; }
                else
                {
                    // the reel stops spinning at its moment: where it was then (it settled from where it was on the
                    // frame before, which the frame rate decided)
                    if (before < stopAt) { c.Pos[r] += (stopAt - before) * (9 + r); c.From[r] = c.Pos[r]; }
                    // the reel runs out over Settle seconds onto the symbol it must show in its middle row, at least two symbols further on
                    double k = ColorMath.Clamp01((c.Clock - stopAt) / Settle), mid = h / 2;
                    // (the class of CellCfg.MeltThrough's walk) the symbols still to go, worked out at
                    // once: a loop stepped the goal on by one symbol at a time until (int) of it showed the symbol, and once
                    // the reels' place had grown past what an int holds (years of a layer's time at the fastest pace) that
                    // never came - no loop on the render thread may be able to stand still
                    double goal = Math.Ceiling(c.From[r] + 2);
                    goal += ((c.Stop[r] - (goal + mid)) % n + n) % n;
                    c.Pos[r] = c.From[r] + (goal - c.From[r]) * (1 - Math.Pow(1 - k, 3));
                }
            }
            bool flash = c.Win && c.Clock > SpinFor + StopGap * (c.Reels - 1) + Settle;
            // the jackpot flashes 3.5 times a second at the game's pace, five at the most - a
            // quarter of 20 frames a second, as Thunderstorm's flicker: it went up with the speed to 17.5 a second at 5,
            // faster than the frames can show below 35 a second, and at 20 frames a second it fell into a slow false
            // rhythm of its own (2.5 a second). Worked out once for the frame: it is the whole zone's.
            double jackpot = flash ? 0.5 + 0.5 * Math.Sin((ctx.T - c.RoundFrom) * Math.Min(22 * c.Speed, FlashMost)) : 0;
            for (int x = 0; x < w; x++)
            {
                int r = Math.Min(c.Reels - 1, x * c.Reels / w);
                bool border = c.Reels > 1 && x * c.Reels / w != Math.Min(c.Reels - 1, (x + 1) * c.Reels / w) && x < w - 1;
                for (int y = 0; y < h; y++)
                {
                    double pos = c.Pos[r] + y, f = pos - Math.Floor(pos);
                    int s0 = (((int)Math.Floor(pos) % n) + n) % n, s1 = (s0 + 1) % n;
                    int[] a = c.Colors[s0], b = c.Colors[s1];
                    double mix = ColorMath.SmoothStep((f - 0.5) * 3 + 0.5), dim = border ? 0.12 : (y == h / 2 ? 1.0 : 0.45);
                    int o = y * w + x;
                    c.Target.R[o] = (a[0] + (b[0] - a[0]) * mix) * dim; c.Target.G[o] = (a[1] + (b[1] - a[1]) * mix) * dim; c.Target.B[o] = (a[2] + (b[2] - a[2]) * mix) * dim;
                    if (flash) c.Target.Set(x, y, c.Jackpot, jackpot * 0.8);
                }
            }
            // shown as it is: the reels move by time, and the melt of 60 a second it had went all the
            // way at every frame rate up to 60 - it never melted anything
            SceneKit.Present(c.Target, ctx, false);
        }

        /// <summary>A new round: whether it wins, and the symbol each reel is to stop on (never all alike when it does not).</summary>
        static void NewRound(Cfg c, int n, Random rnd)
        {
            c.Win = rnd.NextDouble() < c.Luck;
            int same = rnd.Next(n);
            for (int r = 0; r < c.Reels; r++) { c.Stop[r] = c.Win ? same : rnd.Next(n); c.From[r] = c.Pos[r]; }
            if (!c.Win && c.Reels > 1 && n > 1) { bool all = true; for (int r = 1; r < c.Reels; r++) if (c.Stop[r] != c.Stop[0]) all = false; if (all) c.Stop[c.Reels - 1] = (c.Stop[0] + 1) % n; }
        }
    }

    /// <summary>Cube shift: rows and columns of colored tiles are shifted one after another until all is scrambled - then every move is taken back and the pattern is whole again.</summary>
    public class RubikEffect : EffectBase
    {
        // the tiles' colors, at most this many: the list editor stops here - it took 16, and the
        // thirteenth and later colors were dropped without a word. (How many of them a zone shows depends on its size:
        // the pattern has (columns / 3, rounded up) + rows - 1 different colors - eleven on a 17 x 6 keyboard, so a
        // twelfth shows only on a larger zone.)
        const int MostColors = 12;
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(new[] { "#ff2d2d", "#ff8a00", "#ffd500", "#40ff80", "#00a0ff", "#ffffff" }).UpTo(MostColors),
            EffectSupport.Speed(1.0, "How fast the moves follow each other."),
            ParamSpec.Number("moves", "Moves", 24, 6, 80, 1, "", "How many moves scramble the pattern before it is solved again.").InGroup("Motion")
        };
        class Cfg : CellCfg { public List<int[]> Colors; public double Speed; public int Moves; public int[] Grid; public List<int> Done = new List<int>(); public bool Solving; }
        public override string Id { get { return "rubik"; } }
        // shown as "Cube shift": it was "Rubik shift", after Rubik's Cube - a trademark of its owner, which
        // the project does not use as a name. The id "rubik" (and this class's name) stay, so saved profiles still find
        // the effect.
        public override string Name { get { return "Cube shift"; } }
        public override string Description { get { return "Rows and columns of colored tiles are shifted until all is scrambled - then every move is taken back and the pattern is whole again."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>move: line * 4 + (column ? 2 : 0) + (forward ? 1 : 0); back = the same line the other way.</summary>
        static void Apply(Cfg c, int w, int h, int move, bool back)
        {
            bool column = (move & 2) != 0, forward = ((move & 1) != 0) != back; int line = move / 4;
            if (column)
            {
                if (h < 2) return;
                int x = line % w;
                if (forward) { int last = c.Grid[(h - 1) * w + x]; for (int y = h - 1; y > 0; y--) c.Grid[y * w + x] = c.Grid[(y - 1) * w + x]; c.Grid[x] = last; }
                else { int first = c.Grid[x]; for (int y = 0; y < h - 1; y++) c.Grid[y * w + x] = c.Grid[(y + 1) * w + x]; c.Grid[(h - 1) * w + x] = first; }
            }
            else
            {
                int y = line % h, o = y * w;
                if (forward) { int last = c.Grid[o + w - 1]; for (int x = w - 1; x > 0; x--) c.Grid[o + x] = c.Grid[o + x - 1]; c.Grid[o] = last; }
                else { int first = c.Grid[o]; for (int x = 0; x < w - 1; x++) c.Grid[o + x] = c.Grid[o + x + 1]; c.Grid[o + w - 1] = first; }
            }
        }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", new[] { "#ff2d2d", "#ff8a00", "#ffd500", "#40ff80", "#00a0ff", "#ffffff" }), MostColors);   // (a longer stored list still stops here)
                c.Speed = p.Num("speed", 1.0); c.Moves = p.Int("moves", 24);
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            c.Prepare(ctx);
            int w = c.Target.W, h = c.Target.H, n = c.Colors.Count;
            Random rnd = ctx.State.Rnd;
            if (c.Grid == null || c.Grid.Length != w * h)
            {
                // the whole pattern: blocks of color, three columns wide, a different color in every row of blocks
                c.Grid = new int[w * h]; c.Done.Clear(); c.Solving = false;
                if (c.Done.Capacity < c.Moves) c.Done.Capacity = c.Moves;   // the moves' list at its full length at once, not grown while they are made
                for (int i = 0; i < w * h; i++) c.Grid[i] = ((i % w) / 3 + (i / w)) % n;
            }
            double rate = 18 * c.Speed;
            // every move melts in from its own moment; the waits after the scramble (0.8 s at speed 1)
            // and after the solve (1.6 s) are pauses on the step clock - the next move comes a step (0.16 s) after them. They
            // counted the frames' time down from the frame after the last move, and gave the next move a frame's time of its own
            for (int k = c.Due(ctx, 0.16 / c.Speed); k > 0; k--)
            {
                c.BeforeStep(rate);
                if (!c.Solving)
                {
                    int move = rnd.Next(Math.Max(w, h)) * 4 + (h > 1 && rnd.Next(3) == 0 ? 2 : 0) + rnd.Next(2);
                    Apply(c, w, h, move, false); c.Done.Add(move);
                    if (c.Done.Count >= c.Moves) { c.Solving = true; c.Rest((0.8 + 0.16) / c.Speed, k - 1); break; }
                }
                else
                {
                    int last = c.Done[c.Done.Count - 1]; c.Done.RemoveAt(c.Done.Count - 1);
                    Apply(c, w, h, last, true);
                    if (c.Done.Count == 0) { c.Solving = false; c.Rest((1.6 + 0.16) / c.Speed, k - 1); break; }
                }
                if (k > 1) Paint(c, w, h, n, ctx.Leds.Length == 1);   // a second move of the frame melts in from this picture
            }
            Paint(c, w, h, n, ctx.Leds.Length == 1);
            c.Show(ctx, rate, false);
        }

        /// <summary>
        /// The tiles as they lie (Target). A single light: the brightest tile of the pattern (always
        /// the white one) showed for good. It shows the tile in the middle - the color changes as rows and columns are
        /// shifted over it, and comes back when the pattern is whole again.
        /// </summary>
        static void Paint(Cfg c, int w, int h, int n, bool single)
        {
            if (single) c.Target.Clear(c.Colors[c.Grid[(h / 2) * w + w / 2] % n]);
            else for (int i = 0; i < w * h; i++) { int[] col = c.Colors[c.Grid[i] % n]; c.Target.R[i] = col[0]; c.Target.G[i] = col[1]; c.Target.B[i] = col[2]; }
        }
    }

    /// <summary>Circuit board: faint copper tracks run over the zone in right angles, and pulses of current travel along them from pad to pad.</summary>
    public class CircuitEffect : EffectBase, IOverKeys
    {
        /// <summary>The most tracks (the slider's end): a track's pulse takes the color of its number (Colors[track % count]), so a color list stops there too.</summary>
        const int MostTracks = 14;

        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Colors", new[] { "#40ff80", "#00e5ff", "#ffd500" }, "The colors of the pulses, one per track in turn (at most fourteen).").InGroup("Colors").UpTo(MostTracks),
            ParamSpec.Color("track", "Track color", "#0c3a1c", "Color of the tracks while no pulse is on them.").InGroup("Colors"),   // ("Tracks", the count's label too)
            EffectSupport.Background("#010804", "Color of the circuit board."),
            EffectSupport.Speed(1.0, "How fast the pulses travel."),
            ParamSpec.Number("tracks", "Tracks", 7, 2, MostTracks, 1, "", "How many tracks the board has.").InGroup("Shape")
        };
        class Cfg : CellCfg
        {
            public List<int[]> Colors; public int[] Track, Bg; public double Speed, BoardFrom; public int Tracks;
            // the board's tracks (Layout): track k's cells in Path[k][0 .. Length[k] - 1], Count tracks in all.
            // Made once for the board's width and laid out anew in them: every board was a new list of new arrays
            // and its pulses' arrays, 2.3 to 2.7 KB a board in the frames (4.6 KB on the reference bar)
            public int[][] Path; public int[] Length; public int Count;
            // the pulses where they are at the moment RunTo, and the moment each last passed its track's end (Run)
            public readonly double[] Pulse = new double[MostTracks], PassedAt = new double[MostTracks]; public double RunTo;

            /// <summary>
            /// The board at a moment of the frame (CellCfg.MeltThrough): track after track with its
            /// pulse - a later track lies over an earlier pulse where they cross - the pads at the tracks' ends brighter. A
            /// pulse was where it is (at RunTo) less the way it ran since; one that came back after the moment was still
            /// running out past its track's end.
            /// </summary>
            protected override void PaintAt(double moment)
            {
                int w = Target.W;
                Target.Clear(Bg);
                for (int k = 0; k < Count; k++)
                {
                    int[] path = Path[k]; int len = Length[k];
                    for (int s = 0; s < len; s++) Target.Set(path[s] % w, path[s] / w, Track, s == 0 || s == len - 1 ? 1.0 : 0.6);
                    double v = PulseSpeed(k) * Speed;
                    double pos = moment >= PassedAt[k] ? Pulse[k] - (RunTo - moment) * v : len + 4 - (PassedAt[k] - moment) * v;
                    int[] col = Colors[k % Colors.Count];
                    for (int s = 0; s < len; s++)
                    {
                        double d = pos - s;                                                                     // behind the head (positive) the pulse tails off
                        double lvl = d < -1 ? 0 : (d < 0 ? 1 + d : Math.Max(0, 1 - d / 4.0));
                        if (lvl > 0) Target.Set(path[s] % w, path[s] / w, col, lvl);
                    }
                }
            }
        }
        public override string Id { get { return "circuit"; } }
        public override string Name { get { return "Circuit board"; } }
        public override string Description { get { return "Faint copper tracks cross the device in right angles, and pulses of current run along them from pad to pad."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>
        /// A new board: the tracks laid out in Cfg.Path (a track is at most the board's width and five cells long: arrays
        /// of w + 6 cells, made once for the width), the ones of at least two cells kept, and their pulses set off.
        /// </summary>
        static void Layout(Cfg c, int w, int h, Random rnd)
        {
            if (c.Path == null || c.Path[0].Length < w + 6)
            {
                c.Path = new int[MostTracks][]; c.Length = new int[MostTracks];
                for (int k = 0; k < MostTracks; k++) c.Path[k] = new int[w + 6];
            }
            c.Count = 0;
            for (int k = 0; k < c.Tracks; k++)
            {
                int[] cells = c.Path[c.Count]; int n = 0;   // (the next free track: one of fewer than two cells is laid over again)
                // track 0 runs through the middle of the board (a zone with one light sees its pulse pass); the others start anywhere
                int x = k == 0 ? 0 : rnd.Next(w), y = k == 0 ? h / 2 : rnd.Next(h), dir = k == 0 ? 0 : rnd.Next(4), len = k == 0 ? w : 6 + rnd.Next(w);
                for (int s = 0; s < len; s++)
                {
                    cells[n++] = y * w + x;
                    if (k != 0 && rnd.Next(4) == 0) dir = (dir + (rnd.Next(2) == 0 ? 1 : 3)) % 4;
                    int nx = x + (dir == 0 ? 1 : dir == 2 ? -1 : 0), ny = y + (dir == 1 ? 1 : dir == 3 ? -1 : 0);
                    if (nx < 0 || nx >= w || ny < 0 || ny >= h) { dir = (dir + 1) % 4; nx = x + (dir == 0 ? 1 : dir == 2 ? -1 : 0); ny = y + (dir == 1 ? 1 : dir == 3 ? -1 : 0); if (nx < 0 || nx >= w || ny < 0 || ny >= h) break; }
                    x = nx; y = ny;
                }
                if (n >= 2) c.Length[c.Count++] = n;
            }
            for (int k = 0; k < c.Count; k++) { c.Pulse[k] = k == 0 ? c.Length[0] * 0.5 : -rnd.NextDouble() * 6; c.PassedAt[k] = double.NegativeInfinity; }
        }

        /// <summary>The seconds (at speed 1) a board stays before a new one is laid out.</summary>
        const double BoardSeconds = 45;

        /// <summary>The cells a second (at speed 1) track k's pulse travels: 7 to 10, each track's own.</summary>
        static double PulseSpeed(int k) { return 7 + 3 * SceneKit.Hash(k, 5); }

        /// <summary>
        /// The pulses move on by `run` (seconds at the effect's pace) up to the moment `to`. Past its track's end, a pulse
        /// comes back after a random pause of up to 8 cells' time. From the moment it passed the
        /// end - the time past it stays - and the pulses past their ends draw their pauses in the order they passed them:
        /// they came back from the frame that found them past, and drew in the order of the tracks, which at another frame
        /// rate was another order.
        /// </summary>
        static void Run(Cfg c, double run, Random rnd, double to)
        {
            for (int k = 0; k < c.Count; k++) c.Pulse[k] += run * PulseSpeed(k);
            for (;;)
            {
                int first = -1; double late = 0;
                for (int k = 0; k < c.Count; k++)
                {
                    double past = (c.Pulse[k] - (c.Length[k] + 4)) / PulseSpeed(k);   // the time since it passed the end
                    if (past > late) { late = past; first = k; }
                }
                if (first < 0) break;
                c.PassedAt[first] = to - late / c.Speed;
                c.Pulse[first] -= c.Length[first] + 4 + rnd.NextDouble() * 8;
            }
            c.RunTo = to;
        }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", new[] { "#40ff80", "#00e5ff", "#ffd500" }), MostTracks);   // (a longer stored list still stops here)
                c.Track = p.Color("track", "#0c3a1c"); c.Bg = p.Color("bg", "#010804"); c.Speed = p.Num("speed", 1.0);
                c.Tracks = p.Int("tracks", 7);
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            c.Prepare(ctx);
            int w = c.Target.W, h = c.Target.H;
            Random rnd = ctx.State.Rnd;
            double run = SceneKit.Dt(ctx) * c.Speed;   // the time (at the effect's pace) the pulses move on this frame
            if (c.Path == null) { Layout(c, w, h, rnd); c.BoardFrom = ctx.T; c.RunTo = ctx.T; }
            else if (ctx.T - c.BoardFrom >= BoardSeconds / c.Speed)
            {
                // a new board now and then - from its own moment: the old board and its pulses run on
                // up to then (a pause they draw before it is drawn before the new board's) and melt through the moments
                // before it, and the new board's pulses run from then
                double at = c.BoardFrom + BoardSeconds / c.Speed;
                if (ctx.T - at >= BoardSeconds / c.Speed) at = ctx.T;   // (a frame long after the one before: from now)
                Run(c, Math.Max(0, run - (ctx.T - at) * c.Speed), rnd, at);
                c.MeltThrough(at, 40);
                c.BoardFrom = at;
                Layout(c, w, h, rnd);
                c.RunTo = at;
                run = (ctx.T - at) * c.Speed;
            }
            Run(c, run, rnd, ctx.T);
            // the pulses move by time: the board melts through the moments of a fixed grid, with the
            // pulses where they were at each, the same at every frame rate - a melt of the frames' pictures differed with the
            // moments the frames sample
            c.MeltThrough(ctx, 40);
            c.Show(ctx, 40, false);
        }
    }

    /// <summary>Light cycles: riders race over the grid and leave walls of light behind them; who runs into a wall is gone in a flash, and the last wall fades before the next round.</summary>
    public class LightCyclesEffect : EffectBase, IRowsEffect, IOverKeys
    {
        // one color per rider, so the color list holds as many as there can be riders: the list editor
        // took 16 and Render 8, yet rider k's walls take color k and there are never more than four riders - the fifth
        // and later colors showed nowhere. The description says whose color is whose.
        const int MostRiders = 4;
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Colors", new[] { "#00e5ff", "#ff7a00", "#ff2d95", "#c0ff40" }, "The colors of the riders' walls, one per rider (at most four).").InGroup("Colors").UpTo(MostRiders),
            EffectSupport.Background("#010208", "Color of the empty grid."),
            EffectSupport.Speed(1.0, "How fast the riders race."),
            ParamSpec.Number("riders", "Riders", 3, 1, MostRiders, 1, "", "How many riders start a round.").InGroup("Shape")
        };
        class Cfg : CellCfg
        {
            public List<int[]> Colors; public int[] Bg; public double Speed, GlowAt; public int Riders; public int[] Wall; public double[] Glow; public int[] X, Y, Dir; public bool[] Alive; public double[] Crash;
            public Canvas Picture;   // the walls, the melted riders (Target) over them and the crashes
        }
        public override string Id { get { return "lightCycles"; } }
        public override string Name { get { return "Light cycles"; } }
        public override string Description { get { return "Riders race over the grid leaving walls of light; who runs into a wall is gone in a flash, and the walls fade before the next round."; } }
        public override ParamSpec[] Params { get { return _params; } }

        static readonly int[] Dx = { 1, 0, -1, 0 }, Dy = { 0, 1, 0, -1 };
        static readonly int[] White = { 255, 255, 255 };   // a rider and its crash (a new array for every rider in every frame)
        static readonly int[] Black = { 0, 0, 0 };         // under the riders' picture (Target)

        static bool Free(Cfg c, int w, int h, int x, int y) { return x >= 0 && y >= 0 && x < w && y < h && c.Wall[y * w + x] == 0; }

        static void NewRound(Cfg c, int w, int h, Random rnd)
        {
            // the arrays of the round before, cleared, where their sizes are the same: new ones every round
            if (c.Wall == null || c.Wall.Length != w * h) { c.Wall = new int[w * h]; c.Glow = new double[w * h]; }
            else { Array.Clear(c.Wall, 0, c.Wall.Length); Array.Clear(c.Glow, 0, c.Glow.Length); }
            if (c.X == null || c.X.Length != c.Riders) { c.X = new int[c.Riders]; c.Y = new int[c.Riders]; c.Dir = new int[c.Riders]; c.Alive = new bool[c.Riders]; c.Crash = new double[c.Riders]; }
            else Array.Clear(c.Crash, 0, c.Crash.Length);
            for (int k = 0; k < c.Riders; k++)
            {
                // rider 0 starts in the middle; the others at the edges, heading inward
                c.X[k] = k == 0 ? w / 2 : (k % 2 == 1 ? 0 : w - 1); c.Y[k] = k == 0 ? h / 2 : Math.Min(h - 1, (k * h) / c.Riders);
                c.Dir[k] = k % 2 == 1 ? 0 : 2; c.Alive[k] = true;
                c.Wall[c.Y[k] * w + c.X[k]] = k + 1;
            }
        }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                // the colors and the riders stop at the same number, the spec's four (both were 8 here; the
                // riders never got past four - EffectParams.WithDefaults keeps them within the spec - so the fifth to eighth
                // colors showed nowhere)
                c.Colors = EffectSupport.Take(p.Colors("colors", new[] { "#00e5ff", "#ff7a00", "#ff2d95", "#c0ff40" }), MostRiders);
                c.Bg = p.Color("bg", "#010208"); c.Speed = p.Num("speed", 1.0); c.Riders = (int)EffectSupport.Clamp(p.Int("riders", 3), 1, MostRiders);
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            c.Prepare(ctx);
            int w = c.Target.W, h = c.Target.H;
            Random rnd = ctx.State.Rnd;
            if (c.Wall == null || c.Wall.Length != w * h || c.X.Length != c.Riders) { NewRound(c, w, h, rnd); c.GlowAt = ctx.T; }
            if (c.Picture == null || c.Picture.W != w || c.Picture.H != h) c.Picture = new Canvas(w, h);
            // every move at its own moment: the riders melt in from it, the walls' glow and the
            // crashes are brought up to it first. A round over is a pause on the step clock from the moment the last rider
            // crashed (the walls fade from then), and the step at its end begins the next round - it counted the frames' time
            // from the frame after, and a wall new in a frame glowed a whole frame's time in it
            for (int n = c.Due(ctx, 0.11 / c.Speed); n > 0; n--)
            {
                double at = c.BeforeStep(40);
                Advance(c, at);
                if (!AnyAlive(c)) { NewRound(c, w, h, rnd); if (n > 1) PaintRiders(c); continue; }   // the round's rest is over
                for (int k = 0; k < c.Riders; k++)
                {
                    if (!c.Alive[k]) continue;
                    int dir = c.Dir[k];
                    bool ahead = Free(c, w, h, c.X[k] + Dx[dir], c.Y[k] + Dy[dir]);
                    if (!ahead || rnd.Next(9) == 0)
                    {
                        int left = (dir + 3) % 4, right = (dir + 1) % 4; if (rnd.Next(2) == 0) { int tmp = left; left = right; right = tmp; }
                        if (Free(c, w, h, c.X[k] + Dx[left], c.Y[k] + Dy[left])) dir = left;
                        else if (Free(c, w, h, c.X[k] + Dx[right], c.Y[k] + Dy[right])) dir = right;
                    }
                    int nx = c.X[k] + Dx[dir], ny = c.Y[k] + Dy[dir];
                    if (!Free(c, w, h, nx, ny)) { c.Alive[k] = false; c.Crash[k] = 1; continue; }
                    c.Dir[k] = dir; c.X[k] = nx; c.Y[k] = ny; c.Wall[ny * w + nx] = k + 1;
                }
                if (!AnyAlive(c)) { c.Rest(RoundOverSeconds / c.Speed, n - 1); break; }   // round over: the walls fade, then a new round
                if (n > 1) PaintRiders(c);   // a second move of the frame melts in from this picture
            }
            Advance(c, ctx.T);
            PaintRiders(c);
            Canvas riders = c.Melted(ctx, 40);
            // the picture: the walls at their glow, the riders over them as they melt from cell to cell, the crashes
            Canvas pic = c.Picture;
            pic.Clear(c.Bg);
            for (int i = 0; i < c.Wall.Length; i++)
                if (c.Wall[i] != 0) pic.Set(i % w, i / w, c.Colors[(c.Wall[i] - 1) % c.Colors.Count], c.Glow[i] * 0.75);
            for (int i = 0; i < riders.R.Length; i++) if (riders.R[i] > 0) pic.Set(i % w, i / w, White, riders.R[i] / 255.0);
            for (int k = 0; k < c.Riders; k++)
                if (!c.Alive[k] && c.Crash[k] > 0)
                    for (int yy = -1; yy <= 1; yy++) for (int xx = -1; xx <= 1; xx++) pic.Set(c.X[k] + xx, c.Y[k] + yy, White, c.Crash[k] * (xx == 0 && yy == 0 ? 1 : 0.5));
            SceneKit.Present(pic, ctx, false);
        }

        /// <summary>The seconds (at speed 1) the walls fade once every rider has crashed, before the next round.</summary>
        const double RoundOverSeconds = 1.6;

        static bool AnyAlive(Cfg c) { foreach (bool a in c.Alive) if (a) return true; return false; }

        /// <summary>The riders (Target, on black): each white-hot on its cell - what melts from cell to cell.</summary>
        static void PaintRiders(Cfg c)
        {
            c.Target.Clear(Black);
            for (int k = 0; k < c.Riders; k++) if (c.Alive[k]) c.Target.Set(c.X[k], c.Y[k], White, 0.85);
        }

        /// <summary>
        /// The walls' glow and the crashes brought on from the moment they were last brought up to
        /// (Cfg.GlowAt) to `to`, by time: while a rider races the walls glow up (fully in a sixth of a second at speed 1)
        /// and once all have crashed they fade; a crash's flash dies away in 0.4 s.
        /// </summary>
        static void Advance(Cfg c, double to)
        {
            double t = (to - c.GlowAt) * c.Speed;
            c.GlowAt = to;
            if (!(t > 0)) return;
            bool alive = AnyAlive(c);
            for (int i = 0; i < c.Wall.Length; i++)
            {
                if (c.Wall[i] == 0) continue;
                c.Glow[i] = alive ? Math.Min(1, c.Glow[i] + t * 6) : Math.Max(0, c.Glow[i] - t * 0.9);
            }
            for (int k = 0; k < c.Riders; k++) if (!c.Alive[k] && c.Crash[k] > 0) c.Crash[k] = Math.Max(0, c.Crash[k] - t * 2.5);
        }
    }

    /// <summary>Fuse: a sputtering spark eats its way along a cord laid back and forth over the whole zone, leaving embers - and at the end of the cord: the bang.</summary>
    public class FuseEffect : EffectBase, IOverKeys
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Color("spark", "Spark", "#fff4c0", "Color of the burning spark.").InGroup("Colors"),
            ParamSpec.Color("cord", "Cord", "#3a2a1c", "Color of the cord that has not burned yet.").InGroup("Colors"),
            ParamSpec.Color("ember", "Embers", "#ff4a00", "Color of the glow the spark leaves behind.").InGroup("Colors"),
            EffectSupport.Background("#020101", "Color around the cord."),
            EffectSupport.Speed(1.0, "How fast the fuse burns.")
        };
        class Cfg : CellCfg
        {
            public int[] Spark, Cord, Ember, Bg; public double Speed, LitFrom = double.NaN;
            readonly int[] BangColor = new int[3];   // the bang's color at a moment, worked out once for the whole cord (PaintAt)

            /// <summary>
            /// The fuse at a moment of the layer (CellCfg.MeltThrough), a function of the time since
            /// the first cord was lit (LitFrom): the spark eats 9 cells a second at speed 1, the bang fades over 1 / 0.7 s
            /// from the moment the spark reaches the end, and the next cord is lit at the moment the bang is over. It moved on
            /// by every frame's time step, and the bang and the new cord began on the frame that found them due, the time past
            /// them lost: at a moment both show, the spark stood on another cell at 20 frames a second than at 60.
            /// </summary>
            protected override void PaintAt(double moment)
            {
                int w = Target.W, h = Target.H, total = w * h;
                double cycle = (total / 9.0 + 1 / 0.7) / Speed, since = Math.Max(0, moment - LitFrom), round = Math.Floor(since / cycle);
                double age = (since - round * cycle) * Speed, pos = age * 9;
                double bang = pos >= total ? Math.Max(0, 1 - (pos - total) / 9 * 0.7) : 0;
                double fresh = round == 0 ? 1 : Math.Min(1, age * 1.2);   // a new cord comes up out of the dark, it is not switched on (the first one is there at once)
                Target.Clear(Bg);
                // the bang: white-hot, cooling through the ember color into the dark - one melt, no switch from the one color
                // to the other. Its color and strength are the whole cord's at a moment: worked out once
                // (a new color for every cell of every frame of the bang, half a megabyte a frame on a long strip)
                double bangK = bang * bang;
                if (bang > 0) SceneKit.Lerp(Ember, Spark, ColorMath.SmoothStep((bang - 0.35) / 0.45), BangColor);
                // the cord lies on every row, back and forth (every other row runs the other way), so that the spark
                // visits every cell
                for (int s = 0; s < total; s++)
                {
                    int y = s / w, x = y % 2 == 0 ? s % w : w - 1 - s % w;
                    double d = pos - s;
                    if (bang > 0)
                    {
                        Target.Set(x, y, BangColor, bangK * (0.75 + 0.25 * SceneKit.Noise(s * 0.9, moment * 9)));
                        continue;
                    }
                    if (d < -0.5) Target.Set(x, y, Cord, 0.8 * fresh);                                          // not burnt yet
                    else if (d < 1) Target.Set(x, y, Spark, 0.7 + 0.3 * SceneKit.Hash(s, (int)(moment * 40)));     // the spark, sputtering
                    else Target.Set(x, y, Ember, Math.Max(0, 1 - d / 9.0) * 0.8);                                // embers cooling behind it
                }
            }
        }
        public override string Id { get { return "fuse"; } }
        public override string Name { get { return "Fuse"; } }
        public override string Description { get { return "A spark eats its way along a cord laid back and forth over the device, leaving embers - and at the end of the cord: the bang."; } }
        public override ParamSpec[] Params { get { return _params; } }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Spark = p.Color("spark", "#fff4c0"); c.Cord = p.Color("cord", "#3a2a1c"); c.Ember = p.Color("ember", "#ff4a00"); c.Bg = p.Color("bg", "#020101");
                c.Speed = p.Num("speed", 1.0);
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            c.Prepare(ctx);
            if (double.IsNaN(c.LitFrom) || ctx.T < c.LitFrom) c.LitFrom = ctx.T;   // (the first frame, or a clock that went back)
            // the fuse is a function of the time: it melts through a fixed grid of moments, the same
            // at every frame rate - a melt of the frames' pictures differed with the moments the frames sample
            c.MeltThrough(ctx, 40);
            c.Show(ctx, 40, false);
        }
    }

    /// <summary>
    /// Rain on glass: drops gather on the pane, grow, and when they are heavy enough they run down, swallowing the drops in
    /// their way and leaving a wet trail. A drop that rests is one key or cell, which brightens as the drop
    /// grows (Rest), and there are about a dozen of them on a keyboard. Each was laid over its cells sixty times a second,
    /// at whatever level, so every drop was at full light at once; forty of them, each over four cells, had most of the
    /// keyboard white, and neither the drops nor their runs could be made out.
    /// </summary>
    public class RainGlassEffect : EffectBase, IOverKeys
    {
        static readonly ParamSpec[] _params =
        {
            SceneKit.Color("#a8d8ff"),
            EffectSupport.Background("#030812", "Color of the night behind the pane."),
            EffectSupport.Speed(1.0, "How fast the drops grow and run."),
            ParamSpec.Number("rain", "Rain", 0.5, 0.05, 1, 0.01, "", "How hard it rains: how quickly new drops gather.").InGroup("Motion")
        };
        class Drop { public double X, Y, Size, V; public bool Running; }
        // every drop the pane can hold is made with the settings, and one that ran off or was swallowed
        // waits in Spare for the next one to gather: a new object for every drop was nine a second
        const int MostDrops = 18;   // a new drop gathers only while fewer are on the pane (a single light's small pane: its share of them, Render)
        class Cfg : CellCfg
        {
            public int[] Drop, Bg; public double Speed, Rain; public bool Cleared;
            public readonly List<Drop> Drops = new List<Drop>(MostDrops), Spare = NewSpares();
            static List<Drop> NewSpares() { var l = new List<Drop>(MostDrops); for (int i = 0; i < MostDrops; i++) l.Add(new Drop()); return l; }
        }

        /// <summary>A spare drop begins to gather at this place and size.</summary>
        static void Gather(Cfg c, double x, double y, double size)
        {
            int n = c.Spare.Count;
            Drop d = c.Spare[n - 1];
            c.Spare.RemoveAt(n - 1);
            d.X = x; d.Y = y; d.Size = size; d.V = 0; d.Running = false;
            c.Drops.Add(d);
        }

        /// <summary>The drop at index i is gone (ran off the pane, or swallowed): it waits for the next one.</summary>
        static void Gone(Cfg c, int i) { c.Spare.Add(c.Drops[i]); c.Drops.RemoveAt(i); }
        public override string Id { get { return "rainGlass"; } }
        public override string Name { get { return "Rain on glass"; } }
        public override string Description { get { return "Drops gather on the pane and grow; when they are heavy enough they run down, swallowing the drops in their way and leaving a wet trail."; } }
        public override ParamSpec[] Params { get { return _params; } }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Drop = p.Color("color", "#a8d8ff"); c.Bg = p.Color("bg", "#030812"); c.Speed = p.Num("speed", 1.0); c.Rain = p.Num("rain", 0.5);
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            c.Prepare(ctx);
            int w = c.Target.W, h = c.Target.H;
            Random rnd = ctx.State.Rnd;
            // a single light is a spot of the pane: the cell in its middle, as a key in the middle of a
            // keyboard shows the pane - drops gather there, grow brighter and run off, and the spot dries. It showed the
            // brightest cell of the pane (SceneKit.Present), which forty drops on the single light's small pane (9 × 3 cells)
            // kept at the color of a drop for good (within 18 levels after the first second, measured). The pane
            // holds as many drops for its cells as the reference keyboard's 17 × 6 do, and they gather as often for its
            // cells: forty on 27 cells were a pane under water, every spot of it wet at once
            bool single = ctx.Leds.Length == 1;
            double share = single ? Math.Min(1.0, w * h / (double)TunedCells) : 1;
            int most = single ? Math.Max(2, (int)Math.Round(MostDrops * share)) : MostDrops;
            if (!c.Cleared) { c.Target.Clear(c.Bg); c.Cleared = true; Gather(c, w / 2, h / 2, 0.8); Tick(c, w, h, 0, rnd, share, most); }
            // the pane moves on in ticks of the layer's time (CellCfg.Ticks, GameTicks: a frame's
            // moves at 60 frames a second), the same at every frame rate: it moved on by the frames' time steps - a new drop
            // was a chance drawn every frame (other random numbers at every frame rate), a running drop left its trail where
            // it was at each frame (dots at 20 frames a second), and one that ran more than 1.2 cells in a frame (from speed
            // 1.7 at 20 frames a second) could pass over a drop in its way
            for (int n = c.Ticks(ctx, CellCfg.GameTicks); n > 0; n--) Tick(c, w, h, c.Speed / CellCfg.GameTicks, rnd, share, most);
            // shown as it is: the pane keeps its own wet trails (they dry by time), and its melt of the frames' pictures
            // differed with the moments the frames sample
            if (single) { int mid = (h / 2) * w + w / 2; SceneKit.Put(ctx.Rgb, 0, c.Target.R[mid], c.Target.G[mid], c.Target.B[mid]); }
            else SceneKit.Present(c.Target, ctx, false);
        }

        /// <summary>The cells of the reference keyboard's pane (17 × 6), which the drops of MostDrops are made for.</summary>
        const int TunedCells = 17 * 6;

        /// <summary>
        /// One tick of the pane, dt seconds at its pace: the trails dry, a drop may gather (as often as `share` of the
        /// reference keyboard's pane gathers, while fewer than `most` are on it), the drops grow or run and are stamped
        /// where they are.
        /// </summary>
        static void Tick(Cfg c, int w, int h, double dt, Random rnd, double share, int most)
        {
            c.Target.FadeTo(c.Bg, Math.Pow(0.35, dt));                                                          // the wet trails dry slowly
            if (c.Drops.Count < most && rnd.NextDouble() < dt * (0.8 + 5 * c.Rain) * share) Gather(c, rnd.Next(w), rnd.Next(Math.Max(1, (int)Math.Ceiling(h * 0.7))), 0.05);
            for (int i = c.Drops.Count - 1; i >= 0; i--)
            {
                Drop d = c.Drops[i];
                if (!d.Running) { d.Size += dt * (0.10 + 0.25 * c.Rain) * (0.5 + SceneKit.Hash(i, 3)); if (d.Size >= 1) { d.Running = true; d.V = 0.6; } }
                else
                {
                    d.V = Math.Min(14, d.V + dt * 9); d.Y += d.V * dt; d.X += dt * 0.6 * (SceneKit.Noise(d.Y * 0.9, i) - 0.5);
                    for (int j = c.Drops.Count - 1; j >= 0; j--)                                               // it swallows the resting drops in its way and gets faster
                    {
                        if (j == i || c.Drops[j].Running) continue;
                        if (Math.Abs(c.Drops[j].X - d.X) < 0.8 && Math.Abs(c.Drops[j].Y - d.Y) < 0.6) { d.V += 1.5; Gone(c, j); if (j < i) i--; }
                    }
                    if (d.Y > h + 0.5) { Gone(c, i); continue; }
                }
                if (d.Running) c.Target.Dot(d.X, d.Y, c.Drop, 1.0);
                else Rest(c, w, (int)d.X, (int)d.Y, 0.08 + 0.52 * d.Size * d.Size);
            }
        }

        /// <summary>A drop that rests in this cell: the cell shows it at its level, or stays as wet as it is where that is more.</summary>
        static void Rest(Cfg c, int w, int x, int y, double level)
        {
            int at = y * w + x; Canvas p = c.Target;
            double r = c.Bg[0] + (c.Drop[0] - c.Bg[0]) * level, g = c.Bg[1] + (c.Drop[1] - c.Bg[1]) * level, b = c.Bg[2] + (c.Drop[2] - c.Bg[2]) * level;
            if (Math.Abs(r - c.Bg[0]) + Math.Abs(g - c.Bg[1]) + Math.Abs(b - c.Bg[2]) <= Math.Abs(p.R[at] - c.Bg[0]) + Math.Abs(p.G[at] - c.Bg[1]) + Math.Abs(p.B[at] - c.Bg[2])) return;
            p.R[at] = r; p.G[at] = g; p.B[at] = b;
        }
    }

    /// <summary>Thunderstorm: heavy clouds drift along the top, rain streaks down - and now and then a bolt of lightning tears down and the whole sky flickers white.</summary>
    public class StormEffect : EffectBase, IOverKeys
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Color("cloud", "Clouds", "#3a4660", "Color of the clouds.").InGroup("Colors"),
            ParamSpec.Color("rain", "Rain", "#5a8cff", "Color of the rain.").InGroup("Colors"),
            ParamSpec.Color("bolt", "Lightning", "#f4f0ff", "Color of the lightning.").InGroup("Colors"),
            EffectSupport.Background("#02030a", "Color of the night sky."),
            EffectSupport.Speed(1.0, "How fast the clouds drift and the rain falls."),
            ParamSpec.Number("strikes", "Seconds between strikes", 5, 1, 20, 0.5, "s", "About how long it takes until the next bolt of lightning.").InGroup("Motion")
        };
        class Cfg : CellCfg { public int[] Cloud, Rain, Bolt, Bg; public double Speed, Every, NextAt = double.NaN, StruckAt = double.NaN; public int[] Path; }
        /// <summary>
        /// How many times the sky flickers while a strike's flash fades (in 1 / 2.4 s: about five a second, a quarter of 20
        /// frames a second - the slowest rate the self-tests hold the effects to). At the slowest
        /// rate the settings allow (AppSettings.FpsMin, 10 frames a second) it is about half the frame rate: two frames a
        /// flicker.
        /// </summary>
        const double StrikeFlickers = 2;
        public override string Id { get { return "storm"; } }
        public override string Name { get { return "Thunderstorm"; } }
        public override string Description { get { return "Heavy clouds drift along the top and rain streaks down - and now and then a bolt of lightning tears down and the sky flickers white."; } }
        public override ParamSpec[] Params { get { return _params; } }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg(); EffectParams p = ctx.Params;
                c.Cloud = p.Color("cloud", "#3a4660"); c.Rain = p.Color("rain", "#5a8cff"); c.Bolt = p.Color("bolt", "#f4f0ff"); c.Bg = p.Color("bg", "#02030a");
                c.Speed = p.Num("speed", 1.0); c.Every = p.Num("strikes", 5);
                c.Stamp(ctx); ctx.State.Extra = c;
            }
            c.Prepare(ctx);
            int w = c.Target.W, h = c.Target.H;
            Random rnd = ctx.State.Rnd;
            double t = ctx.T * c.Speed;
            if (double.IsNaN(c.NextAt) || ctx.T < c.StruckAt) { c.NextAt = ctx.T + 1.0; c.StruckAt = double.NaN; }   // the first strike a second in
            if (ctx.T >= c.NextAt)
            {
                // the strike at its own moment, and its flash fades from then: it flashed from the
                // frame that found it due, a frame's time late at most - the flash was another at 20 frames a second than at
                // 60 at the same moment, and so was its flicker. The next strike from when
                // this one was due: the wait grew by a frame at every strike, the more the fewer frames there were.
                c.StruckAt = c.NextAt;
                c.NextAt += c.Every * (0.5 + rnd.NextDouble());
                if (c.NextAt <= ctx.T) c.NextAt = ctx.T + 0.05;
                if (c.Path == null || c.Path.Length != h) c.Path = new int[h];   // one path for every strike
                int x = rnd.Next(w);
                for (int y = 0; y < h; y++) { c.Path[y] = x; x = Math.Max(0, Math.Min(w - 1, x + rnd.Next(3) - 1)); }
            }
            double flash = double.IsNaN(c.StruckAt) ? 0 : Math.Max(0, 1 - (ctx.T - c.StruckAt) * 2.4);
            // the double flicker of a real strike: two while the flash fades, about five a second.
            // They were six, fifteen a second - more than half of 20 frames a second can show: at 20 they fell into a
            // slower false rhythm of their own, and the storm looked another at 20 and at 60 frames a second
            double flicker = flash <= 0 ? 0 : flash * (0.55 + 0.45 * Math.Sin(flash * StrikeFlickers * 2 * Math.PI));
            c.Target.Clear(c.Bg);
            int cloudRows = Math.Max(1, h / 3);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (y < cloudRows)
                    {
                        double n = SceneKit.Noise(x * 0.35 + t * 0.25, y * 0.9 + 3);
                        c.Target.Set(x, y, c.Cloud, 0.45 + 0.55 * n);
                        if (flicker > 0) c.Target.Set(x, y, c.Bolt, flicker * (0.35 + 0.4 * n));
                    }
                    else
                    {
                        double fall = SceneKit.Fract(SceneKit.Hash(x, 1) - t * (0.9 + 0.8 * SceneKit.Hash(x, 2)) + y * 0.21);   // every column's streak has a pace of its own
                        double lvl = fall < 0.30 ? 1 - fall / 0.30 : 0;                                          // the drop arrives at once and its wet trace fades: nothing that glows is switched off
                        if (SceneKit.Hash(x, 4) < 0.7 && lvl > 0) c.Target.Set(x, y, c.Rain, lvl * 0.85);
                        // the strike's flicker laid over the sky (Canvas.Light), as
                        // Fireworks lays its sparks: it was added to it, and on a light sky it did not show
                        if (flicker > 0) c.Target.Light(x, y, c.Bolt, flicker * 0.10, c.Bg);
                    }
                }
            if (flash > 0.35 && c.Path != null && c.Path.Length == h) for (int y = 0; y < h; y++) c.Target.Set(c.Path[y], y, c.Bolt, Math.Min(1.0, flash * 1.6));
            // shown as it is: its melt of 60 a second went all the way at every frame rate up to 60
            SceneKit.Present(c.Target, ctx, false);
        }
    }
}
