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
    // Games that play themselves. They move in steps of their own (Steps), never longer than a 120th of a second, so that a
    // ball passes through nothing at any frame rate. On a strip each is the game along one line; a single light shows its hits.

    /// <summary>Brick breaker: a ball clears a wall of bricks, and the bat below never misses it for long. Along a strip the ball eats the wall at one end away.</summary>
    public class BricksEffect : SceneEffect, IOverKeys
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Brick colors", new[] { "#ff2030", "#ff9000", "#20d050", "#2080ff" }, "Colors of the bricks, row by row.").InGroup("Colors"),
            ParamSpec.Color("ball", "Ball color", "#ffffff", "Color of the ball.").InGroup("Colors").OnRow(),
            ParamSpec.Color("bat", "Bat color", "#40e0ff", "Color of the bat.").InGroup("Colors").OnRow(),
            EffectSupport.Background("#020206", "Color of the board."),
            EffectSupport.Speed(1.0, "How fast the ball flies."),
            ParamSpec.Number("rows", "Rows of bricks", 2, 1, 4, 1, "", "How many rows of bricks the wall has.").InGroup("Shape").OnArea()
        };
        class Cfg : SceneConfig
        {
            public int[] Ball, Bat; public int Rows, W, H, Left; public bool[] Brick; public double[] Gone;
            public double X, Y, Vx, Vy, BatX, Hit, Over; public int[] HitColor;
        }
        public override string Id { get { return "bricks"; } }
        public override string Name { get { return "Brick breaker"; } }
        public override string Description { get { return "A ball clears a wall of bricks, and the bat below sends it back up."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p)
        {
            var c = (Cfg)scene;
            c.Ball = Color(p, "ball"); c.Bat = Color(p, "bat");
            // the board in keys: bricks two keys wide on a keyboard or a matrix; a strip's wall is the right half of it
            if (ctx.Zone.Is2D) { c.W = Math.Max(2, (int)Math.Round(EffectSupport.CellsAcross(ctx.Zone) / 2)); c.H = Math.Max(3, ctx.Zone.Rows); c.Rows = Math.Min(c.H - 2, Int(p, "rows")); }
            else { c.W = 1; c.H = 16; c.Rows = 8; }
            c.Brick = new bool[c.W * c.Rows]; c.Gone = new double[c.Brick.Length];
            Build(c, ctx.State.Rnd);
        }

        static void Build(Cfg c, Random rnd)
        {
            for (int k = 0; k < c.Brick.Length; k++) { c.Brick[k] = true; c.Gone[k] = 0; }
            c.Left = c.Brick.Length; c.Over = 0;
            c.X = c.BatX = 0.3 + 0.4 * rnd.NextDouble(); c.Y = c.H - 1.5; c.Vx = (rnd.Next(2) == 0 ? 1 : -1) * (0.25 + 0.2 * rnd.NextDouble()); c.Vy = -c.H * 0.85;
        }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            double left = SceneKit.Dt(ctx) * c.Speed;
            while (left > 1e-9) { double dt = Math.Min(left, 1 / 120.0); left -= dt; Step(c, dt, ctx.State.Rnd); }
            for (int i = 0; i < leds.Length; i++)
            {
                double r = c.Bg[0], g = c.Bg[1], b = c.Bg[2], x = leds[i].X, row = c.Strip ? (1 - leds[i].X) * c.H : leds[i].Row + 0.5;   // a strip's wall stands at its right end
                if (c.Single) { double lit = c.Hit; int[] col = c.HitColor ?? c.Ball; SceneKit.Put(ctx.Rgb, 0, r + (col[0] - r) * lit, g + (col[1] - g) * lit, b + (col[2] - b) * lit); return; }
                if (row < c.Rows)
                {
                    int by = (int)row, bx = Math.Min(c.W - 1, (int)(x * c.W)), k = by * c.W + bx;
                    double lit = c.Brick[k] ? 0.8 : c.Gone[k];   // a brick that is hit flares up and is gone
                    int[] col = c.Colors[(c.Strip ? by / 2 : by + bx) % c.Colors.Count];
                    double white = c.Brick[k] ? 0 : c.Gone[k] * 0.6;
                    r += (col[0] + (255 - col[0]) * white - r) * lit; g += (col[1] + (255 - col[1]) * white - g) * lit; b += (col[2] + (255 - col[2]) * white - b) * lit;
                }
                double bat = c.Strip ? ColorMath.SmoothStep((row - c.H + 1) * 1.6) : row > c.H - 1 ? ColorMath.SmoothStep(1.4 - Math.Abs(x - c.BatX) / 0.085) : 0;
                r += (c.Bat[0] - r) * bat; g += (c.Bat[1] - g) * bat; b += (c.Bat[2] - b) * bat;
                double du = c.Strip ? 0 : (x - c.X) * EffectSupport.CellsAcross(ctx.Zone), dv = row - c.Y, ball = c.Over > 0 ? 0 : ColorMath.SmoothStep((1.25 - Math.Sqrt(du * du + dv * dv)) * 1.8);
                r += (c.Ball[0] - r) * ball; g += (c.Ball[1] - g) * ball; b += (c.Ball[2] - b) * ball;
                SceneKit.Put(ctx.Rgb, i, r, g, b);
            }
        }

        static void Step(Cfg c, double dt, Random rnd)
        {
            c.Hit *= Math.Exp(-dt * 4);
            for (int k = 0; k < c.Gone.Length; k++) if (c.Gone[k] > 0) c.Gone[k] = Math.Max(0, c.Gone[k] - dt * 3);
            if (c.Over > 0) { c.Over -= dt; if (c.Over <= 0) Build(c, rnd); return; }
            c.X += c.Vx * dt; c.Y += c.Vy * dt;
            if (c.X < 0.02 && c.Vx < 0 || c.X > 0.98 && c.Vx > 0) c.Vx = -c.Vx;
            if (c.Y < 0.3 && c.Vy < 0) c.Vy = -c.Vy;
            c.BatX += Math.Max(-1.1 * dt, Math.Min(1.1 * dt, c.X - c.BatX));
            if (c.Vy > 0 && c.Y >= c.H - 1.2) { c.Vy = -c.Vy; c.Vx = Math.Max(-0.6, Math.Min(0.6, c.Vx + (rnd.NextDouble() - 0.5) * 0.35)); }   // off the bat at a slightly other slant each time: no ball goes round for ever
            int by = (int)Math.Floor(c.Y), bx = Math.Max(0, Math.Min(c.W - 1, (int)(c.X * c.W)));
            if (by < 0 || by >= c.Rows || !c.Brick[by * c.W + bx]) return;
            c.Brick[by * c.W + bx] = false; c.Gone[by * c.W + bx] = 1; c.Vy = -c.Vy; c.Y += Math.Sign(c.Vy) * 0.3;
            c.Hit = 1; c.HitColor = c.Colors[(c.W == 1 ? by / 2 : by + bx) % c.Colors.Count];
            if (--c.Left == 0) c.Over = 1.2;
        }
    }

    /// <summary>
    /// Falling blocks: pieces of four cells fall, are turned and put where they fit best, and full rows vanish. A zone wider than
    /// high is a well that lies on its side - the pieces come from the right and pile up on the left -, so that it is deep enough
    /// to play in. Along a strip pieces of one to four cells close the gaps of a line.
    /// </summary>
    public class FallingBlocksEffect : SceneEffect, IOverKeys
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Block colors", new[] { "#00d0ff", "#ffd000", "#b040ff", "#20d040", "#ff3030", "#3060ff", "#ff8000" }, "Colors of the pieces, in turn.").InGroup("Colors"),
            ParamSpec.Color("flash", "Flash color", "#ffffff", "Color of a full row before it vanishes.").InGroup("Colors"),
            EffectSupport.Background("#020208", "Color of the empty board."),
            EffectSupport.Speed(1.0, "How fast the pieces fall.")
        };
        // the seven ways four cells hang together, as (across, down) pairs
        static readonly int[][] Pieces =
        {
            new[] { 0, 0, 1, 0, 2, 0, 3, 0 }, new[] { 0, 0, 1, 0, 0, 1, 1, 1 }, new[] { 0, 0, 1, 0, 2, 0, 1, 1 }, new[] { 1, 0, 2, 0, 0, 1, 1, 1 },
            new[] { 0, 0, 1, 0, 1, 1, 2, 1 }, new[] { 0, 0, 0, 1, 1, 1, 2, 1 }, new[] { 2, 0, 0, 1, 1, 1, 2, 1 }
        };
        class Cfg : SceneConfig
        {
            public int[] Flash; public int W, H, N, At; public int[] Cell;   // the well: W across, H deep; a cell's color, 0 = empty
            public readonly int[] Now = new int[8], Try = new int[8]; public double Fall, To, Clear; public bool[] Full; public double Landed;
        }
        public override string Id { get { return "fallingBlocks"; } }
        public override string Name { get { return "Falling blocks"; } }
        public override string Description { get { return "Pieces fall, are turned and put where they fit best, and full rows flash and vanish."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p)
        {
            var c = (Cfg)scene;
            c.Flash = Color(p, "flash");
            int across = ctx.Zone.Is2D ? Math.Max(4, (int)Math.Round(EffectSupport.CellsAcross(ctx.Zone))) : 20, rows = ctx.Zone.Is2D ? Math.Max(4, ctx.Zone.Rows) : 1;
            if (c.Strip || c.Single) { c.W = 1; c.H = 20; } else { c.W = Math.Min(across, rows); c.H = Math.Max(across, rows); }
            c.Cell = new int[c.W * c.H]; c.Full = new bool[c.H];
            Next(c, ctx.State.Rnd);
        }

        /// <summary>The next piece: every turn and every column is tried, and the one that leaves the fewest holes and the lowest pile wins.</summary>
        static void Next(Cfg c, Random rnd)
        {
            c.N++; c.Fall = -2;
            if (c.W == 1) { int size = 1 + rnd.Next(4); for (int k = 0; k < 4; k++) { c.Now[k * 2] = 0; c.Now[k * 2 + 1] = Math.Min(k, size - 1); } c.At = 0; c.To = Depth(c, c.Now, 0); if (c.To < size) Empty(c, rnd); return; }
            int[] piece = Pieces[rnd.Next(Pieces.Length)];
            double best = double.MaxValue;
            for (int turn = 0; turn < 4; turn++)
            {
                int wide = 0, left = 9, top = 9;
                for (int k = 0; k < 4; k++)
                {
                    int x = piece[k * 2], y = piece[k * 2 + 1];
                    for (int n = 0; n < turn; n++) { int was = x; x = -y; y = was; }
                    c.Try[k * 2] = x; c.Try[k * 2 + 1] = y; left = Math.Min(left, x); top = Math.Min(top, y);
                }
                for (int k = 0; k < 4; k++) { c.Try[k * 2] -= left; c.Try[k * 2 + 1] -= top; wide = Math.Max(wide, c.Try[k * 2] + 1); }
                for (int at = 0; at + wide <= c.W; at++)
                {
                    int to = Depth(c, c.Try, at); double cost = Cost(c, at, to);
                    if (cost >= best) continue;
                    best = cost; Array.Copy(c.Try, c.Now, 8); c.At = at; c.To = to;
                }
            }
            if (c.To < 1) Empty(c, rnd);   // the pile has reached the top: a new game
        }

        static void Empty(Cfg c, Random rnd) { Array.Clear(c.Cell, 0, c.Cell.Length); Next(c, rnd); }

        /// <summary>How deep a piece falls in a column: the row its own first one comes to rest in.</summary>
        static int Depth(Cfg c, int[] piece, int at)
        {
            int y = 0;
            while (true)
            {
                for (int k = 0; k < 4; k++) { int cy = y + piece[k * 2 + 1]; if (cy >= c.H || c.Cell[cy * c.W + at + piece[k * 2]] != 0) return y - 1; }
                y++;
            }
        }

        /// <summary>What a place costs: the holes under the piece count most, then how high it stands; a row it fills counts in its favor.</summary>
        static double Cost(Cfg c, int at, int to)
        {
            double cost = 0;
            for (int k = 0; k < 4; k++)
            {
                int x = at + c.Try[k * 2], y = to + c.Try[k * 2 + 1];
                cost += (c.H - y) * 1.0;
                for (int d = y + 1; d < c.H && c.Cell[d * c.W + x] == 0; d++)
                {
                    bool own = false;
                    for (int j = 0; j < 4; j++) if (at + c.Try[j * 2] == x && to + c.Try[j * 2 + 1] == d) own = true;
                    if (own) break;
                    cost += 6;
                }
                int filled = 0;
                for (int n = 0; y >= 0 && n < c.W; n++) if (c.Cell[y * c.W + n] != 0) filled++;
                cost -= filled * 0.6;
            }
            return cost;
        }

        protected override void Move(RenderContext ctx, SceneConfig scene, double seconds)
        {
            var c = (Cfg)scene; double dt = seconds * c.Speed;
            c.Landed = Math.Max(0, c.Landed - dt * 4);
            if (c.Clear > 0) { c.Clear -= dt; if (c.Clear <= 0) { Vanish(c); Next(c, ctx.State.Rnd); } }
            else
            {
                c.Fall += dt * c.H * 0.75;
                if (c.Fall >= c.To) Land(c, ctx.State.Rnd);
            }
        }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            bool lying = c.W > 1 && EffectSupport.CellsAcross(ctx.Zone) > ctx.Zone.Rows;
            double blink = c.Clear > 0 ? 0.5 + 0.5 * Math.Cos(c.Clear * 40) : 0;
            for (int i = 0; i < leds.Length; i++)
            {
                // the place in the well: lying, its depth runs from the right to the left
                double ax, ay;
                if (c.Single) { int[] now = c.Colors[c.N % c.Colors.Count]; double lit = c.Clear > 0 ? blink : 0.25 + 0.75 * c.Landed; int[] with = c.Clear > 0 ? c.Flash : now; SceneKit.Put(ctx.Rgb, 0, c.Bg[0] + (with[0] - c.Bg[0]) * lit, c.Bg[1] + (with[1] - c.Bg[1]) * lit, c.Bg[2] + (with[2] - c.Bg[2]) * lit); return; }
                if (c.Strip) { ax = 0.5; ay = (1 - leds[i].X) * c.H; }
                else if (lying) { ax = leds[i].Row + 0.5; ay = (1 - leds[i].X) * c.H; }
                else { ax = leds[i].X * c.W; ay = leds[i].Row + 0.5; }
                int x = Math.Max(0, Math.Min(c.W - 1, (int)ax)), y = Math.Max(0, Math.Min(c.H - 1, (int)ay)), cell = c.Cell[y * c.W + x];
                double r = c.Bg[0], g = c.Bg[1], b = c.Bg[2];
                if (cell != 0)
                {
                    int[] col = c.Colors[cell % c.Colors.Count]; r = col[0] * 0.85; g = col[1] * 0.85; b = col[2] * 0.85;
                    if (c.Clear > 0 && c.Full[y]) { r += (c.Flash[0] - r) * blink; g += (c.Flash[1] - g) * blink; b += (c.Flash[2] - b) * blink; }
                }
                else if (c.Clear <= 0)
                    for (int k = 0; k < 4; k++)
                    {
                        if (x != c.At + c.Now[k * 2]) continue;
                        double off = Math.Abs(ay - 0.5 - c.Fall - c.Now[k * 2 + 1]);   // it glides from cell to cell
                        if (off >= 1) continue;
                        double lvl = ColorMath.SmoothStep((1 - off) * 1.7); int[] col = c.Colors[c.N % c.Colors.Count];
                        r += (col[0] - r) * lvl; g += (col[1] - g) * lvl; b += (col[2] - b) * lvl;
                    }
                SceneKit.Put(ctx.Rgb, i, r, g, b);
            }
        }

        static void Land(Cfg c, Random rnd)
        {
            int color = c.N % c.Colors.Count + c.Colors.Count;   // (never 0, which is an empty cell)
            for (int k = 0; k < 4; k++) { int y = (int)c.To + c.Now[k * 2 + 1]; if (y >= 0) c.Cell[y * c.W + c.At + c.Now[k * 2]] = color; }
            c.Landed = 1;
            bool any = false;
            if (c.W == 1)
            {
                // a strip is one line: it is full when its last cell is
                int filled = 0; for (int y = 0; y < c.H; y++) if (c.Cell[y] != 0) filled++;
                any = filled >= c.H - 3; for (int y = 0; y < c.H; y++) c.Full[y] = any;
            }
            else for (int y = 0; y < c.H; y++) { bool full = true; for (int x = 0; x < c.W && full; x++) full = c.Cell[y * c.W + x] != 0; c.Full[y] = full; any |= full; }
            if (any) c.Clear = 0.6; else Next(c, rnd);
        }

        static void Vanish(Cfg c)
        {
            int to = c.H - 1;
            for (int y = c.H - 1; y >= 0; y--) if (!c.Full[y]) { if (to != y) Array.Copy(c.Cell, y * c.W, c.Cell, to * c.W, c.W); to--; }
            for (; to >= 0; to--) Array.Clear(c.Cell, to * c.W, c.W);
            c.Landed = 0;
        }
    }

    /// <summary>Space battle: two ships, one at each side, dodge and fire at each other until one bursts. Along a strip they fire along the line.</summary>
    public class SpaceBattleEffect : SceneEffect, IOverKeys
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Color("first", "Left ship", "#40ff60", "Color of the left ship and its shots.").InGroup("Colors"),
            ParamSpec.Color("second", "Right ship", "#ff5030", "Color of the right ship and its shots.").InGroup("Colors"),
            EffectSupport.Background("#000006", "Color of the space between them."),
            EffectSupport.Speed(1.0, "How fast the ships and the shots fly."),
            ParamSpec.Number("rate", "Fire rate", 2.5, 0.5, 8, 0.5, "/s", "How many shots a ship fires a second.").InGroup("Motion"),
            ParamSpec.Number("lives", "Shield", 5, 1, 12, 1, "", "How many hits a ship takes before it bursts.").InGroup("Motion")
        };
        const int Shots = 24;
        class Cfg : SceneConfig
        {
            public bool Line; public int[][] Ship; public double Rate; public int Lives, Next;
            public readonly double[] Y = { 0.35, 0.65 }, Vy = new double[2], Wait = new double[2], Hurt = new double[2], Burst = new double[2]; public readonly int[] Life = new int[2];
            public readonly double[] X = new double[Shots], Sy = new double[Shots]; public readonly int[] Of = new int[Shots];   // a shot's ship + 1, 0 = none
        }
        public override string Id { get { return "spaceBattle"; } }
        public override string Name { get { return "Space battle"; } }
        public override string Description { get { return "Two ships dodge and fire at each other until one of them bursts."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }
        const double Left = 0.05, BurstTime = 1.6;

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p)
        {
            var c = (Cfg)scene;
            c.Ship = new[] { Color(p, "first"), Color(p, "second") }; c.Rate = Num(p, "rate"); c.Lives = Int(p, "lives");
            c.Life[0] = c.Life[1] = c.Lives; c.Wait[1] = 0.2; c.Line = c.Strip || c.Single;
        }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            double left = SceneKit.Dt(ctx) * c.Speed, key = SceneKit.KeyHeight(ctx.Zone);
            while (left > 1e-9) { double dt = Math.Min(left, 1 / 120.0); left -= dt; Step(c, dt, ctx.State.Rnd); }
            for (int i = 0; i < leds.Length; i++)
            {
                double r = c.Bg[0], g = c.Bg[1], b = c.Bg[2];
                for (int s = 0; s < 2; s++)
                {
                    double at = s == 0 ? Left : 1 - Left, lit; int[] col = c.Ship[s];
                    if (c.Single) lit = Math.Max(c.Hurt[s], c.Burst[s] > 0 ? c.Burst[s] / BurstTime : 0.12);
                    else
                    {
                        double du = (leds[i].X - at) * c.Aspect * (s == 0 ? 1 : -1), dv = c.Strip ? 0 : leds[i].Y - c.Y[s], d;
                        if (c.Burst[s] > 0)
                        {
                            double f = 1 - c.Burst[s] / BurstTime; d = Math.Sqrt(du * du + dv * dv);   // a ball of fire that runs out
                            lit = (1 - f) * ColorMath.SmoothStep(1.3 - Math.Abs(d - f * 0.8) / (key * 1.3));
                        }
                        else lit = ColorMath.SmoothStep((1.25 - Math.Sqrt(du * du * (du > 0 ? 0.35 : 1) + dv * dv) / (key * 0.85)) * 2) * (0.75 + 0.25 * c.Life[s] / c.Lives);   // longer toward its enemy
                    }
                    double white = Math.Min(1, c.Hurt[s] * 0.7);
                    r += (col[0] + (255 - col[0]) * white - r) * lit; g += (col[1] + (255 - col[1]) * white - g) * lit; b += (col[2] + (255 - col[2]) * white - b) * lit;
                }
                for (int k = 0; k < Shots && !c.Single; k++)
                {
                    if (c.Of[k] == 0) continue;
                    double dv = c.Strip ? 0 : (leds[i].Y - c.Sy[k]) / (key * 0.6), du = (leds[i].X - c.X[k]) * c.Aspect / (key * 0.9), lit = ColorMath.SmoothStep((1.15 - Math.Sqrt(du * du + dv * dv)) * 1.8);
                    if (lit <= 0) continue;
                    int[] col = c.Ship[c.Of[k] - 1];
                    r += (col[0] - r) * lit; g += (col[1] - g) * lit; b += (col[2] - b) * lit;
                }
                SceneKit.Put(ctx.Rgb, i, r, g, b);
            }
        }

        static void Step(Cfg c, double dt, Random rnd)
        {
            for (int s = 0; s < 2; s++)
            {
                c.Hurt[s] *= Math.Exp(-dt * 6);
                if (c.Burst[s] > 0) { c.Burst[s] -= dt; if (c.Burst[s] <= 0) { c.Life[s] = c.Lives; c.Y[s] = 0.2 + 0.6 * rnd.NextDouble(); } continue; }
                // it keeps away from the nearest shot that comes at it, and drifts toward its enemy's height otherwise
                double aim = c.Y[1 - s] - c.Y[s], near = 0.22;
                for (int k = 0; k < Shots; k++)
                {
                    if (c.Of[k] != 2 - s) continue;
                    double far = Math.Abs(c.X[k] - (s == 0 ? Left : 1 - Left));
                    if (far < near && Math.Abs(c.Sy[k] - c.Y[s]) < 0.2) { near = far; aim = c.Sy[k] > c.Y[s] ? -1 : 1; }
                }
                c.Vy[s] += (Math.Max(-1, Math.Min(1, aim * 3)) * 0.62 - c.Vy[s]) * EffectSupport.EaseShare(5, dt);
                c.Y[s] = Math.Max(0.1, Math.Min(0.9, c.Y[s] + c.Vy[s] * dt));
                c.Wait[s] -= dt;
                if (c.Wait[s] > 0 || c.Burst[1 - s] > 0) continue;
                int n = (c.Next++ & int.MaxValue) % Shots; c.Of[n] = s + 1; c.X[n] = s == 0 ? Left + 0.04 : 1 - Left - 0.04; c.Sy[n] = c.Y[s]; c.Wait[s] = (0.6 + 0.8 * rnd.NextDouble()) / c.Rate;
            }
            for (int k = 0; k < Shots; k++)
            {
                if (c.Of[k] == 0) continue;
                int target = 2 - c.Of[k]; double to = target == 0 ? Left : 1 - Left;   // the other ship
                c.X[k] += (target == 0 ? -1 : 1) * dt * 0.75;
                if (target == 0 ? c.X[k] > to : c.X[k] < to) continue;
                c.Of[k] = 0;
                if (c.Line ? rnd.Next(2) == 0 : Math.Abs(c.Sy[k] - c.Y[target]) > 0.13) continue;   // along a line nobody can dodge: half of the shots are lost
                if (c.Burst[target] > 0) continue;
                c.Hurt[target] = 1;
                if (--c.Life[target] <= 0) c.Burst[target] = BurstTime;
            }
        }
    }

    /// <summary>Pinball: a ball rolls down a table, is thrown about by its bumpers, which light up, and is shot up again from the bottom. Along a strip the bumpers stand on the line.</summary>
    public class PinballEffect : SceneEffect, IOverKeys
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Bumper colors", new[] { "#ff2060", "#ffc000", "#20e080", "#40a0ff", "#c050ff" }, "Colors of the bumpers, in turn.").InGroup("Colors"),
            ParamSpec.Color("ball", "Ball color", "#ffffff", "Color of the ball.").InGroup("Colors").OnRow(),
            EffectSupport.Background("#030208", "Color of the table."),
            EffectSupport.Speed(1.0, "How fast the ball rolls."),
            ParamSpec.Number("count", "Bumpers", 5, 2, 9, 1, "", "How many bumpers the table has.").InGroup("Shape").OnRow()
        };
        const int Tail = 10;
        class Cfg : SceneConfig
        {
            public int[] Ball; public int Count; public double[] Bx, By, Lit; public double X, Y, Vx, Vy, Due; public int Last = -1;
            public readonly double[] Tx = new double[Tail], Ty = new double[Tail];   // where the ball was: its trail
        }
        public override string Id { get { return "pinball"; } }
        public override string Name { get { return "Pinball"; } }
        public override string Description { get { return "A ball rolls down a table, is thrown about by bumpers that light up, and is shot up again."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }
        const double Bumper = 0.15, Ball = 0.05;   // radii, in heights

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p)
        {
            var c = (Cfg)scene;
            c.Ball = Color(p, "ball"); c.Count = Int(p, "count");
            c.Bx = new double[c.Count]; c.By = new double[c.Count]; c.Lit = new double[c.Count];
            for (int k = 0; k < c.Count; k++) { c.Bx[k] = (k + 0.5) / c.Count * c.Aspect; c.By[k] = c.Strip ? 0.5 : k % 2 == 0 ? 0.6 : 0.3; }
            Shoot(c, ctx.State.Rnd);
        }

        static void Shoot(Cfg c, Random rnd)
        {
            c.Last = -1;
            if (c.Strip) { c.X = 0.02; c.Y = 0.5; c.Vx = 2.6 + rnd.NextDouble(); c.Vy = 0; return; }
            c.X = (0.1 + 0.8 * rnd.NextDouble()) * c.Aspect; c.Y = 1.02; c.Vx = (rnd.NextDouble() - 0.5) * 1.6; c.Vy = -(2 + 0.4 * rnd.NextDouble());
        }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            double left = SceneKit.Dt(ctx) * c.Speed, key = SceneKit.KeyHeight(ctx.Zone);
            while (left > 1e-9) { double dt = Math.Min(left, 1 / 240.0); left -= dt; Step(c, dt, ctx.State.Rnd); }
            for (int i = 0; i < leds.Length; i++)
            {
                double u = leds[i].X * c.Aspect, v = c.Strip ? 0.5 : leds[i].Y, r = c.Bg[0], g = c.Bg[1], b = c.Bg[2];
                for (int k = 0; k < c.Count; k++)
                {
                    double lit;
                    if (c.Single) lit = c.Lit[k];
                    else
                    {
                        double d = Math.Sqrt((u - c.Bx[k]) * (u - c.Bx[k]) + (v - c.By[k]) * (v - c.By[k])) / (key * (1 + 0.9 * c.Lit[k]));
                        if (d >= 1.2) continue;
                        lit = ColorMath.SmoothStep((1.2 - d) * 2) * (0.3 + 0.7 * c.Lit[k]);
                    }
                    int[] col = c.Colors[k % c.Colors.Count];
                    r += (col[0] - r) * lit; g += (col[1] - g) * lit; b += (col[2] - b) * lit;
                }
                for (int n = 0; n <= Tail && !c.Single; n++)
                {
                    double x = n == 0 ? c.X : c.Tx[n - 1], y = n == 0 ? c.Y : c.Ty[n - 1], d = Math.Sqrt((u - x) * (u - x) + (v - y) * (v - y)) / (key * 0.8), lit = ColorMath.SmoothStep((1.15 - d) * 2) * (n == 0 ? 1 : 0.32 * (1 - n / (Tail + 1.0)));
                    if (lit <= 0) continue;
                    r += (c.Ball[0] - r) * lit; g += (c.Ball[1] - g) * lit; b += (c.Ball[2] - b) * lit;
                }
                SceneKit.Put(ctx.Rgb, i, r, g, b);
            }
        }

        static void Step(Cfg c, double dt, Random rnd)
        {
            for (int k = 0; k < c.Count; k++) c.Lit[k] *= Math.Exp(-dt * 4.5);
            for (c.Due += dt; c.Due >= 0.022; c.Due -= 0.022)
            {
                for (int n = Tail - 1; n > 0; n--) { c.Tx[n] = c.Tx[n - 1]; c.Ty[n] = c.Ty[n - 1]; }
                c.Tx[0] = c.X; c.Ty[0] = c.Y;
            }
            if (c.Strip)
            {
                // the table lies along the strip and leans to the left: the ball rolls up, passes a bumper or is thrown back by it
                c.Vx -= 1.5 * dt; c.X += c.Vx * dt;
                if (c.X > c.Aspect && c.Vx > 0) c.Vx = -c.Vx;
                if (c.X < 0) { Shoot(c, rnd); return; }
                for (int k = 0; k < c.Count; k++)
                {
                    if (Math.Abs(c.X - c.Bx[k]) > 0.02 || k == c.Last) continue;
                    c.Last = k; c.Lit[k] = 1;
                    if (rnd.NextDouble() < 0.45) { double v = Math.Max(1.1, Math.Abs(c.Vx)); c.Vx = c.Vx > 0 ? -v * 0.8 : v * 1.15; }
                }
                return;
            }
            c.Vy += 1.7 * dt; c.X += c.Vx * dt; c.Y += c.Vy * dt;
            if (c.X < Ball && c.Vx < 0 || c.X > c.Aspect - Ball && c.Vx > 0) { c.Vx = -c.Vx * 0.9; c.Last = -1; }
            if (c.Y < Ball && c.Vy < 0) { c.Vy = -c.Vy * 0.8; c.Last = -1; }
            if (c.Y > 1.1) { Shoot(c, rnd); return; }
            for (int k = 0; k < c.Count; k++)
            {
                double dx = c.X - c.Bx[k], dy = c.Y - c.By[k], d = Math.Sqrt(dx * dx + dy * dy), into = dx * c.Vx + dy * c.Vy;
                if (d > Bumper + Ball || into >= 0 || d < 1e-6) continue;
                dx /= d; dy /= d; double along = c.Vx * dx + c.Vy * dy;
                c.Vx -= 2 * along * dx; c.Vy -= 2 * along * dy;                            // off it as light off a mirror, and with a kick
                double speed = Math.Sqrt(c.Vx * c.Vx + c.Vy * c.Vy), want = Math.Max(1.5, Math.Min(2.6, speed * 1.15)), f = want / Math.Max(1e-6, speed);
                c.Vx *= f; c.Vy *= f; c.Lit[k] = 1;
            }
        }
    }

    /// <summary>Pipes: pipes of many colors grow through the zone, turn at random and fill it, and it is emptied for the next ones. Along a strip they are laid end to end.</summary>
    public class PipesEffect : SceneEffect, IOverKeys
    {
        static readonly ParamSpec[] _params =
        {
            SceneKit.Colors(new[] { "#ff3020", "#20c040", "#2070ff", "#ffc000", "#c030e0", "#00c8c0" }),
            ParamSpec.Color("joint", "Joint color", "#ffffff", "Color of the joints, where a pipe turns.").InGroup("Colors").OnRow(),
            EffectSupport.Background("#020204", "Color of the empty device."),
            EffectSupport.Speed(1.0, "How fast the pipes grow."),
            ParamSpec.Number("turns", "Turns", 0.3, 0, 1, 0.01, "", "How often a pipe turns.").InGroup("Shape").OnRow()
        };
        class Cfg : SceneConfig
        {
            public int[] Joint; public double Turns, Due, Empty; public int W, H, X, Y, Dir, N, Filled, Length; public int[] Cell; public double[] Glow; public bool[] Bent;
        }
        public override string Id { get { return "pipes"; } }
        public override string Name { get { return "Pipes"; } }
        public override string Description { get { return "Pipes of many colors grow through the device, turning at random, until it is full."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override SceneConfig New() { return new Cfg(); }
        static readonly int[] Dx = { 1, 0, -1, 0 }, Dy = { 0, 1, 0, -1 };

        protected override void Start(RenderContext ctx, SceneConfig scene, EffectParams p)
        {
            var c = (Cfg)scene;
            c.Joint = Color(p, "joint"); c.Turns = Num(p, "turns");
            if (ctx.Zone.Is2D) { c.W = Math.Max(1, (int)Math.Round(EffectSupport.CellsAcross(ctx.Zone))); c.H = Math.Max(1, ctx.Zone.Rows); }
            else { c.W = c.Single ? 8 : Math.Max(2, Math.Min(34, ctx.Leds.Length)); c.H = 1; }
            c.Cell = new int[c.W * c.H]; c.Glow = new double[c.Cell.Length]; c.Bent = new bool[c.Cell.Length];
            Lay(c, ctx.State.Rnd);
        }

        /// <summary>A new pipe, in the next color: from an empty cell (along a strip: where the last one ended), into any direction.</summary>
        static void Lay(Cfg c, Random rnd)
        {
            c.N++; c.Length = 0;
            if (c.H == 1) { c.X = c.Filled; c.Y = 0; c.Dir = 0; }
            else
            {
                int n = rnd.Next(c.Cell.Length);
                while (c.Cell[n] != 0) n = (n + 1) % c.Cell.Length;
                c.X = n % c.W; c.Y = n / c.W; c.Dir = rnd.Next(4);
            }
            Fill(c, false);
        }

        static void Fill(Cfg c, bool bent) { int n = c.Y * c.W + c.X; c.Cell[n] = c.N; c.Glow[n] = 1; c.Bent[n] = bent; c.Filled++; c.Length++; }

        static bool Free(Cfg c, int dir) { int x = c.X + Dx[dir], y = c.Y + Dy[dir]; return x >= 0 && y >= 0 && x < c.W && y < c.H && c.Cell[y * c.W + x] == 0; }

        static void Grow(Cfg c, Random rnd)
        {
            if (c.Filled >= c.Cell.Length * (c.H == 1 ? 1.0 : 0.9)) { c.Empty = 1; return; }
            if (c.H == 1)
            {
                if (c.Length >= 2 && rnd.NextDouble() < 0.12 + 0.35 * c.Turns) Lay(c, rnd);   // along a strip a turn is the joint to the next pipe
                else { c.X++; Fill(c, false); }
                return;
            }
            bool bent = false;
            if (rnd.NextDouble() < c.Turns || !Free(c, c.Dir))
            {
                int side = rnd.Next(2) == 0 ? 1 : 3, dir = (c.Dir + side) % 4;
                if (!Free(c, dir)) dir = (c.Dir + 4 - side) % 4;
                if (Free(c, dir)) { c.Bent[c.Y * c.W + c.X] = true; bent = true; c.Dir = dir; }
            }
            if (!Free(c, c.Dir) || c.Length > c.W * 1.5) { Lay(c, rnd); return; }
            c.X += Dx[c.Dir]; c.Y += Dy[c.Dir]; Fill(c, false);
            if (bent) c.Length++;
        }

        protected override void Move(RenderContext ctx, SceneConfig scene, double seconds)
        {
            var c = (Cfg)scene; double dt = seconds * c.Speed;
            if (c.Empty > 0)
            {
                c.Empty -= dt * 0.8;
                if (c.Empty <= 0) { Array.Clear(c.Cell, 0, c.Cell.Length); Array.Clear(c.Bent, 0, c.Bent.Length); c.Filled = 0; c.Due = 0; Lay(c, ctx.State.Rnd); }
            }
            else for (c.Due += dt * 11; c.Due >= 1 && c.Empty <= 0; c.Due -= 1) Grow(c, ctx.State.Rnd);
            for (int k = 0; k < c.Glow.Length; k++) if (c.Glow[k] > 0) c.Glow[k] = Math.Max(0, c.Glow[k] - dt * 3);
        }

        protected override void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds)
        {
            var c = (Cfg)scene;
            double fade = c.Empty > 0 ? ColorMath.SmoothStep(c.Empty) : 1;
            for (int i = 0; i < leds.Length; i++)
            {
                int x = Math.Max(0, Math.Min(c.W - 1, (int)(leds[i].X * c.W))), y = c.H > 1 ? Math.Max(0, Math.Min(c.H - 1, leds[i].Row)) : 0, n = y * c.W + x;
                if (c.Single) n = c.Y * c.W + c.X;
                double lit = c.Cell[n] == 0 ? 0 : (0.62 + 0.38 * c.Glow[n]) * fade, joint = c.Cell[n] != 0 && (c.Bent[n] || c.Strip && c.Cell[n] != c.Cell[Math.Max(0, n - 1)]) ? 0.45 : 0, head = 0.6 * c.Glow[n] * c.Glow[n];
                int[] col = c.Colors[c.Cell[n] % c.Colors.Count];
                double white = c.Single ? 0 : Math.Max(joint, head);
                SceneKit.Put(ctx.Rgb, i, Mix(c, col, 0, white, lit), Mix(c, col, 1, white, lit), Mix(c, col, 2, white, lit));
            }
        }

        static double Mix(Cfg c, int[] col, int ch, double white, double lit) { return c.Bg[ch] + (col[ch] + (c.Joint[ch] - col[ch]) * white - c.Bg[ch]) * lit; }
    }
}
