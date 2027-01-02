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
    /// Northern-lights curtains: soft overlapping color bands drift and shimmer, brighter toward the top. The
    /// color comes from two slow travelling waves (so it never looks like a straight rainbow) and the brightness
    /// from a third shimmer wave. Approximated in-device as a slow wave through the same palette.
    /// </summary>
    public class AuroraEffect : EffectBase, IHardwareApproximation
    {
        static readonly string[] DefaultColors = { "#00ff7b", "#00b3ff", "#7a00ff", "#00ffc8" };

        static readonly ParamSpec[] _params =
        {
            ParamSpec.Colors("colors", "Colors", DefaultColors, "Colors of the curtains (blended, not shown in order).").InGroup("Colors"),
            EffectSupport.Speed(1.0, "How fast the curtains drift and shimmer."),
            ParamSpec.Number("scale", "Scale", 1.0, 0.3, 4, 0.05, "×", "How many color bands fit across the device.").InGroup("Shape"),
            ParamSpec.Number("floor", "Base glow", 0.18, 0, 1, 0.01, "", "Lowest brightness between the bright ribbons.").InGroup("Shape"),
            // on a zone with rows only: every LED of a strip or a single light sits at the middle height,
            // so the option dimmed the whole zone to 72.5 % with no gradient, and its help spoke of rows the zone lacks
            ParamSpec.Bool("topBright", "Brighter at top", true, "The upper part fades like a real aurora over the horizon.").InGroup("Shape").OnArea()
        };

        class Cfg : EffectConfig
        {
            public List<int[]> Colors; public double Speed, Scale, Floor; public bool TopBright; public byte[] Tmp = new byte[3]; public int[] Col = new int[3];
            public int StripRows;      // the first row of a deck's front strips (FirstStripRow), int.MaxValue on any other zone
            public double KeysShare;   // the share of the zone's height its key rows take (1 but on a deck)
        }

        public override string Id { get { return "aurora"; } }
        public override string Name { get { return "Aurora"; } }
        public override string Description { get { return "Soft northern-lights curtains drift and shimmer across the device."; } }
        public override ParamSpec[] Params { get { return _params; } }

        /// <summary>
        /// The colors in turn, as bright on average as Render shows them - "Base glow", the shimmer
        /// and "Brighter at top" (one program plays at every LED, so the top cannot be brighter than the bottom in the
        /// device: the zone's mean is what it gets) -, flowing left as the first of Render's two color waves does: its 1.4 ×
        /// scale cycles across the zone, a loop of 2π / 0.7 s at speed 1. It played the palette at full brightness (2.3
        /// times as bright as the stream on average) as one wave to the right in 3 s, each color's time rounded to a tick
        /// on its own. The brightness is measured, not worked out: Render's mean over the zone's LEDs at 48 moments of its
        /// motion against the mean of the program's own loop - the shimmer and the color waves share a term, so on a few
        /// LEDs their mean is not the shimmer's half. The steps shimmer too: one at the top of
        /// the shimmer, the next at its floor ("Base glow"), in turn - an odd list played twice round where it fits the
        /// steps, so every color comes bright and dim - before the whole is brought to the stream's mean. At one level the
        /// program glowed where the stream swung from its floor to its top (on a single light 90..113 against 28..184); with
        /// the four default colors a bright step comes every 4.5 s, about the stream's shimmer (2π / 1.3 s).
        /// Where a round is too fast for every color of the palette - a step cannot be shorter than it takes to
        /// reach its color from the one before -, fewer of them play, spread evenly over the palette with the first kept
        /// (EffectSupport.Spread), bright and dim in turn as before: the most whose steps fit, two at the least, as
        /// EffectSupport.ThinLoop takes them for a plain list. Sixteen colors at speed 5 played a round in 5.12 s where the
        /// color wave goes round in 1.8 s; five of them play now, two rounds (bright and dim in turn) in 3.52 s.
        /// </summary>
        public DeviceProgram Approximate(EffectParams p, LedPoint[] leds, ZoneInfo zone, ProgramLimits limits)
        {
            List<int[]> palette = EffectSupport.Take(p.Colors("colors", DefaultColors), DeviceProgram.MaxSteps);
            double scale = Math.Max(0.3, p.Num("scale", 1.0));
            double speed = p.Num("speed", 1.0);
            double floor = EffectSupport.Clamp(p.Num("floor", 0.18), 0, 1);
            double round = 2 * Math.PI / 0.7 / speed;   // the first color wave's period, a round of the palette
            int rounds;
            List<int[]> colors;
            for (int k = palette.Count; ; k--)
            {
                List<int[]> kept = EffectSupport.Spread(palette, k);
                rounds = kept.Count % 2 == 1 && 2 * kept.Count <= DeviceProgram.MaxSteps ? 2 : 1;
                colors = new List<int[]>();
                for (int r = 0; r < rounds; r++) foreach (int[] c in kept) colors.Add(EffectSupport.Scaled(c, colors.Count % 2 == 0 ? 1.0 : floor));
                if (k <= 2 || EffectSupport.LoopTicks(colors) <= EffectSupport.Units(rounds * round) / DeviceProgram.TickUnits) break;
            }
            var prog = new DeviceProgram();
            int[] units = EffectSupport.ShareLoop(rounds * round, colors);
            for (int i = 0; i < colors.Count; i++) prog.Steps.Add(new ProgramStep(colors[i][0], colors[i][1], colors[i][2], units[i]));
            EffectSupport.StartFromLastStep(prog);
            if (leds != null && leds.Length > 0)
            {
                var ctx = new RenderContext();
                ctx.Leds = leds; ctx.Rgb = new byte[leds.Length * 3]; ctx.Zone = zone; ctx.Params = p; ctx.State = new EffectState();
                double stream = 0, own = 0;
                var px = new byte[3];
                for (int s = 0; s < 48; s++)
                {
                    ctx.T = s * 1.37 / speed;   // 65 s of motion: many times round each wave, at no common beat of theirs
                    Render(ctx);
                    for (int i = 0; i < ctx.Rgb.Length; i += 3) stream += Math.Max(ctx.Rgb[i], Math.Max(ctx.Rgb[i + 1], ctx.Rgb[i + 2]));
                    prog.Evaluate(prog.PeriodSeconds * s / 48.0, 0, px, 0);
                    own += Math.Max(px[0], Math.Max(px[1], px[2])) * (double)leds.Length;
                }
                double level = own > 0 ? Math.Min(1.0, stream / own) : 1.0;
                foreach (ProgramStep st in prog.Steps)
                {
                    int[] c = EffectSupport.Scaled(new int[] { st.R, st.G, st.B }, level);
                    st.R = (byte)c[0]; st.G = (byte)c[1]; st.B = (byte)c[2];
                }
                EffectSupport.StartFromLastStep(prog);
                prog.Invalidate();
            }
            EffectSupport.WaveToward(prog.Wave, -1, 0, 1.4 * scale / rounds);   // (a loop of two rounds: the rounds keep their width)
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
                c.Colors = p.Colors("colors", DefaultColors);
                c.Speed = p.Num("speed", 1.0);
                c.Scale = Math.Max(0.3, p.Num("scale", 1.0));
                c.Floor = EffectSupport.Clamp(p.Num("floor", 0.18), 0, 1);
                c.TopBright = p.Bool("topBright", true) && ctx.Zone != null && ctx.Zone.Is2D;   // (rows to fade, see the setting)
                c.StripRows = FirstStripRow(ctx.Zone, ctx.Leds);
                c.KeysShare = c.StripRows < int.MaxValue ? (double)c.StripRows / ctx.Zone.Rows : 1.0;
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            LedPoint[] leds = ctx.Leds;
            byte[] rgb = ctx.Rgb;
            double t = ctx.T * c.Speed;
            for (int i = 0; i < leds.Length; i++)
            {
                double x = leds[i].X, y = leds[i].Y;
                double a = Math.Sin((x * 1.4 + y * 0.5) * c.Scale * Math.PI * 2 + t * 0.7);
                double b = Math.Sin((x * 0.7 - y * 1.1) * c.Scale * Math.PI * 2 - t * 0.5);
                double band = 0.5 + 0.25 * a + 0.25 * b;                       // palette position
                double shimmer = 0.5 + 0.5 * Math.Sin(y * Math.PI * 3 + a * 1.6 + t * 1.3);
                double k = c.Floor + (1 - c.Floor) * EffectSupport.Clamp(shimmer, 0, 1);
                // the keys' rows fade from the top of the keyboard to its
                // bottom row - on the deck too, where the keyboard's rows take the top of the height (KeysShare) -, and a
                // front strip that plays one picture with the keyboard there keeps its brightness, as a strip does alone (the
                // setting's help: a strip has no rows). The deck faded its height as a whole, the strip as its bottom row:
                // the reference bar's mean level was 70 on the deck against 142 alone, the keyboard's a little
                // brighter than alone
                if (c.TopBright && leds[i].Row < c.StripRows) k *= 0.45 + 0.55 * (1 - y / c.KeysShare);
                ColorMath.Gradient(c.Colors, band, c.Tmp, 0);
                c.Col[0] = c.Tmp[0]; c.Col[1] = c.Tmp[1]; c.Col[2] = c.Tmp[2];   // reused buffer: no per-key allocation
                ColorMath.Set(rgb, i * 3, c.Col, EffectSupport.Clamp(k, 0, 1));
            }
        }

        /// <summary>
        /// The first row of a deck's front strips, int.MaxValue on any other zone (every row of
        /// a keyboard or a matrix is a row of keys). The deck is a keyboard and the strips along its front edge as one zone of
        /// the keyboard's kind (DeckScenes): each strip a row below the keyboard's last, its LEDs with ids past every
        /// package's (PackageValidator.MaxLedId), by which they are told here.
        /// </summary>
        static int FirstStripRow(ZoneInfo zone, LedPoint[] leds)
        {
            int first = int.MaxValue;
            if (zone == null || zone.Type != ZoneType.Keyboard || leds == null) return first;
            foreach (LedPoint p in leds) if (p.Id > PackageValidator.MaxLedId && p.Row < first) first = p.Row;
            return first > 0 ? first : int.MaxValue;   // (a deck has its keyboard's rows above its strips')
        }
    }
}
