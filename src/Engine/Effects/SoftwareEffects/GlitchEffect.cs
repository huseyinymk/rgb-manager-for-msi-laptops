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
    /// Glitch: a calm two-color gradient that keeps breaking up — blocks of LEDs jump to a shifted copy, split into
    /// red and cyan, invert, black out or flash white for a few frames, sometimes in a burst that shakes the whole
    /// zone. Distinct from Neon (one tube flickering) and Strobe (regular flashes): the damage is local, random
    /// and short. State: Extra = a Live object with the active glitch blocks and the burst, beside the parameter cache.
    /// </summary>
    public class GlitchEffect : EffectBase, IHardwareApproximation, IKeepsStateOnEdit
    {
        const int MaxBlocks = 8;
        /// <summary>How many times a second a burst's noise changes (Render), and the salt of its second hash.</summary>
        const double NoiseRate = 30; const int NoiseSalt = 7919;
        static readonly string[] DefaultColors = { "#00e0ff", "#ff00c8" };

        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Colors", DefaultColors, "Colors of the calm gradient underneath.").InGroup("Colors"),
            ParamSpec.Number("rate", "Glitches per second", 2, 0.2, 8, 0.1, "/s", "How often a block breaks up.").InGroup("Motion"),
            ParamSpec.Number("intensity", "Intensity", 0.7, 0.1, 1, 0.01, "", "How large and how violent the glitches are.").InGroup("Shape"),
            // "the zone", not "the keys": the glitch plays on every zone
            ParamSpec.Bool("scan", "Scanline", true, "A faint line keeps rolling down the zone, like a bad monitor.").InGroup("Shape")
        };

        class Block { public int Row; public double X0, X1, Left, Total, Shift; public int Type; }

        class Cfg : EffectConfig
        {
            public List<int[]> Colors; public double Rate, Intensity; public bool Scan;
            public readonly byte[] Tmp = new byte[3];
        }

        /// <summary>
        /// What the layer keeps between frames in EffectState.Extra: the parameter cache and, beside it,
        /// the LIVE glitches. The blocks and the burst used to sit in the Cfg itself, which is rebuilt whenever the
        /// parameters are handed over anew (EffectConfig: a new version or a new dictionary): every block on the
        /// zone vanished mid-glitch and a burst stopped short. Here only the Cfg is replaced; running glitches play
        /// out, new ones take the new settings. The compositor keeps the state through an edit (IKeepsStateOnEdit).
        /// </summary>
        sealed class Live
        {
            public Cfg Cfg;   // the parameter cache (derived settings only)
            public readonly Block[] Blocks = NewBlocks();   // all made at once, not one by one as the effect first needs them
            static Block[] NewBlocks() { var a = new Block[MaxBlocks]; for (int i = 0; i < MaxBlocks; i++) a[i] = new Block(); return a; }
            public double Burst;   // seconds left in a whole-zone burst
        }

        public override string Id { get { return "glitch"; } }
        public override string Name { get { return "Glitch"; } }
        public override string Description { get { return "A calm gradient keeps breaking up into shifted, split and flashing blocks."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>
        /// In-device stand-in: the gradient colors, each held calm and broken now and then - the breaks Render's blocks
        /// make, in turn: a white flash, the color inverted, a black-out and a shifted copy (the next color).
        /// A break is as short as the device can go there and back (DeviceProgram.ReachTicks):
        /// the step after a break was the calm color's whole hold, so the device faded back from a black-out over a
        /// second - on a single light it was dark far longer than the stream's brief blocks (9..255 against 111..228) - and
        /// every color had a white flash and a black-out. Three steps a break (back to the color, its hold, the break):
        /// two breaks a color for one or two colors, one for three to five - colors 6 and on play only in the stream
        /// (the device's step budget, not a choice).
        /// </summary>
        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            List<int[]> colors = EffectSupport.Take(p.Colors("colors", DefaultColors), DeviceProgram.MaxSteps / 3);
            double rate = EffectSupport.Clamp(p.Num("rate", 2), 0.2, 8);
            double calm = Math.Max(0.32, 2.0 / rate);
            int breaks = colors.Count <= 2 ? 2 : 1, made = 0;
            var prog = new DeviceProgram();
            var hits = new List<int[]>();
            for (int i = 0; i < colors.Count; i++)
                for (int k = 0; k < breaks; k++)
                {
                    int[] c = colors[i];
                    switch (made++ % 4)
                    {
                        case 0: hits.Add(new int[] { 255, 255, 255 }); break;               // a white flash
                        case 1: hits.Add(new int[] { 255 - c[0], 255 - c[1], 255 - c[2] }); break;   // inverted
                        case 2: hits.Add(new int[] { 0, 0, 0 }); break;                     // blacked out
                        default: hits.Add(colors[(i + 1) % colors.Count]); break;            // a shifted copy of the gradient
                    }
                }
            for (int j = 0; j < hits.Count; j++)
            {
                int[] c = colors[j / breaks], before = hits[(j + hits.Count - 1) % hits.Count];   // (the loop's last break comes before its first step)
                prog.Steps.Add(new ProgramStep(c[0], c[1], c[2], DeviceProgram.ReachTicks(before, c) * DeviceProgram.TickUnits));      // back to the color
                prog.Steps.Add(new ProgramStep(c[0], c[1], c[2], EffectSupport.Units(j % breaks == 0 ? calm : calm * 0.6)));             // calm
                prog.Steps.Add(new ProgramStep(hits[j][0], hits[j][1], hits[j][2], DeviceProgram.ReachTicks(c, hits[j]) * DeviceProgram.TickUnits));   // the break
            }
            EffectSupport.StartFromLastStep(prog);
            EffectSupport.WaveToward(prog.Wave, 1, 0, 1.0);
            EffectSupport.FitProgram(prog);
            return prog;
        }

        public override void Render(RenderContext ctx)
        {
            // the live glitches outlast a rebuilt parameter cache (Live)
            Live live = ctx.State.Extra as Live;
            if (live == null) { live = new Live(); ctx.State.Extra = live; }
            Cfg c = live.Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                EffectParams p = ctx.Params;
                c.Colors = p.Colors("colors", DefaultColors);
                c.Rate = p.Num("rate", 2);
                c.Intensity = p.Num("intensity", 0.7);
                c.Scan = p.Bool("scan", true);
                c.Stamp(ctx);
                live.Cfg = c;
            }
            // a strip's LEDs by their place along it, as the effects that draw along a line read
            // them (SceneKit.SceneLeds): the gradient and the blocks run along the strip, the scan line across
            // it (where every LED stands alike). Read by their x, an upright strip showed one color but for the scan line
            // and a burst's noise. A keyboard's or a matrix's LEDs are its own (their rows: the blocks of one row)
            LedPoint[] leds = SceneKit.SceneLeds(ctx);
            byte[] rgb = ctx.Rgb;
            Random rnd = ctx.State.Rnd;
            double dt = ctx.Dt, t = ctx.T;
            bool rows = ctx.Zone.Is2D;
            // ---- spawn / age the blocks ----
            if (live.Burst > 0) live.Burst -= dt;
            double chance = c.Rate * dt;
            if (rnd.NextDouble() < chance)
            {
                if (live.Burst <= 0 && rnd.NextDouble() < 0.12) live.Burst = 0.15 + rnd.NextDouble() * 0.25;
                for (int k = 0; k < (live.Burst > 0 ? 3 : 1); k++)
                {
                    for (int s = 0; s < MaxBlocks; s++)
                    {
                        Block b = live.Blocks[s];
                        if (b.Left > 0) continue;
                        b.Row = rows && rnd.NextDouble() < 0.8 ? rnd.Next(ctx.Zone.Rows) : -1;
                        double w = (0.08 + rnd.NextDouble() * 0.35) * (0.5 + c.Intensity);
                        b.X0 = rnd.NextDouble() * (1.0 - w * 0.5) - w * 0.25; b.X1 = b.X0 + w;
                        b.Total = b.Left = 0.05 + rnd.NextDouble() * 0.25 * c.Intensity;
                        b.Type = rnd.Next(5);
                        b.Shift = (rnd.NextDouble() < 0.5 ? -1 : 1) * (0.05 + rnd.NextDouble() * 0.2);
                        break;
                    }
                }
            }
            for (int s = 0; s < MaxBlocks; s++) { Block b = live.Blocks[s]; if (b.Left > 0) b.Left -= dt; }
            double scanY = c.Scan ? (t * 0.35) - Math.Floor(t * 0.35) : -1;
            int noiseTick = (int)Math.Floor(t * NoiseRate);
            double drift = 0.12 * Math.Sin(t * 0.3);
            for (int i = 0; i < leds.Length; i++)
            {
                double x = leds[i].X, y = leds[i].Y;
                double pos = (x + drift) * 0.7;
                ColorMath.Gradient(c.Colors, pos, c.Tmp, 0);
                double r = c.Tmp[0], g = c.Tmp[1], bl = c.Tmp[2];
                if (scanY >= 0)
                {
                    double d = Math.Abs(y - scanY);
                    if (d < 0.09) { double k = 1.0 - d / 0.09; r *= 1.0 - 0.35 * k; g *= 1.0 - 0.35 * k; bl *= 1.0 - 0.35 * k; }
                }
                for (int s = 0; s < MaxBlocks; s++)
                {
                    Block b = live.Blocks[s];
                    if (b.Left <= 0) continue;
                    if (b.Row >= 0 && leds[i].Row != b.Row) continue;
                    if (x < b.X0 || x > b.X1) continue;
                    switch (b.Type)
                    {
                        case 0:   // red / cyan split: the left part of the block goes red, the right part cyan
                            if (x < (b.X0 + b.X1) / 2) { r = Math.Min(255, r * 0.4 + 200 * c.Intensity); g *= 0.3; bl *= 0.3; }
                            else { r *= 0.3; g = Math.Min(255, g * 0.4 + 200 * c.Intensity); bl = Math.Min(255, bl * 0.4 + 200 * c.Intensity); }
                            break;
                        case 1:   // inverted
                            r = 255 - r; g = 255 - g; bl = 255 - bl;
                            break;
                        case 2:   // blacked out
                            r = 0; g = 0; bl = 0;
                            break;
                        case 3:   // white flash that decays
                            {
                                double k = b.Total > 0 ? b.Left / b.Total : 0;
                                r += (255 - r) * k; g += (255 - g) * k; bl += (255 - bl) * k;
                            }
                            break;
                        default:  // a displaced copy of the gradient
                            ColorMath.Gradient(c.Colors, (x + drift + b.Shift) * 0.7, c.Tmp, 0);
                            r = c.Tmp[0]; g = c.Tmp[1]; bl = c.Tmp[2];
                            break;
                    }
                }
                // the burst's noise: a third of the LEDs dimmed at random, the pattern new 30 times a second
                // (it was drawn anew every frame - twice as busy at 60 frames a second as at 20)
                if (live.Burst > 0 && SceneKit.Hash(i, noiseTick) < 0.3) { double k = 0.5 + SceneKit.Hash(i + NoiseSalt, noiseTick) * 0.5; r *= k; g *= k; bl *= k; }
                int o = i * 3;
                rgb[o] = (byte)EffectSupport.Clamp(r, 0, 255); rgb[o + 1] = (byte)EffectSupport.Clamp(g, 0, 255); rgb[o + 2] = (byte)EffectSupport.Clamp(bl, 0, 255);
            }
        }
    }
}
