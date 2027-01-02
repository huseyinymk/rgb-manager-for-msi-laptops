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
    /// What a scene (SceneEffect) keeps between frames: the settings most scenes have, read once after every edit, and - in the
    /// scene's own class - its settings and whatever moves in it. A new one starts the scene afresh.
    /// </summary>
    public class SceneConfig : EffectConfig
    {
        public List<int[]> Colors; public int[] Bg;
        public double Speed = 1;
        /// <summary>How much wider than high the scene is (SceneKit.AspectOf): a distance across × this is a distance in heights.</summary>
        public double Aspect = 1;
        /// <summary>Strip: one row of LEDs, seen from the side. Single: one light alone. Neither: a keyboard or a matrix.</summary>
        public bool Strip, Single;
        /// <summary>Scratch for a color (three bytes) and for one in whole numbers.</summary>
        public readonly byte[] Rgb3 = new byte[3];
        public readonly int[] Int3 = new int[3];
    }

    /// <summary>
    /// The frame the effects share: the settings are read once after an edit - each with the default its own row
    /// declares, so that no default is written twice -, and every frame paints. New makes the scene's own class of SceneConfig.
    /// </summary>
    public abstract class SceneEffect : EffectBase
    {
        public sealed override void Render(RenderContext ctx)
        {
            var c = ctx.State.Extra as SceneConfig;
            if (c == null || !c.IsCurrent(ctx))
            {
                SceneConfig was = c;
                c = New();
                EffectParams p = Offered(ctx);
                if (Row("colors") != null) c.Colors = EffectSupport.Take(p.Colors("colors", (string[])Row("colors").Default), ParamSpec.MaxColors);
                if (Row("bg") != null) c.Bg = Color(p, "bg");
                if (Row("speed") != null) c.Speed = Num(p, "speed");
                c.Aspect = SceneKit.AspectOf(ctx.Zone);
                c.Single = ctx.Leds.Length == 1;
                c.Strip = !ctx.Zone.Is2D && !c.Single;
                Start(ctx, c, p);
                if (was != null && this is IKeepsStateOnEdit) Keep(c, was);
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            // what moves goes on in slices of a 120th of a second, so that a scene comes to the same picture at every frame rate
            double left = SceneKit.Dt(ctx); int slices = (int)Math.Ceiling(left * 120 - 1e-6);
            for (int n = 0; n < slices; n++) Move(ctx, c, left / slices);
            Paint(ctx, c, SceneKit.SceneLeds(ctx));
        }

        protected abstract SceneConfig New();

        /// <summary>After an edit and at the start: the scene's own settings, and what moves in it at its beginning.</summary>
        protected virtual void Start(RenderContext ctx, SceneConfig scene, EffectParams p) { }

        /// <summary>After an edit of an effect that keeps its state through it (IKeepsStateOnEdit): what lives on is taken over from the settings before.</summary>
        protected virtual void Keep(SceneConfig scene, SceneConfig before) { }

        /// <summary>What moves in the scene goes on by so many seconds - no more than a 120th of one.</summary>
        protected virtual void Move(RenderContext ctx, SceneConfig scene, double seconds) { }

        /// <summary>One frame. leds: the zone's, a strip's by their place along it (SceneKit.SceneLeds).</summary>
        protected abstract void Paint(RenderContext ctx, SceneConfig scene, LedPoint[] leds);

        /// <summary>The settings as this zone has them: one it is not offered (ParamSpec.OnRow, OnArea) - a layer copied from a keyboard to a single light brings it along - is as if it had not been set.</summary>
        EffectParams Offered(RenderContext ctx)
        {
            int has = ctx.Zone.Is2D ? ParamSpec.Area : ctx.Leds.Length == 1 ? 0 : ParamSpec.Row;
            var given = new Dictionary<string, object>(ctx.Params.Raw);
            foreach (ParamSpec s in Params) if (s.Zone > has) given.Remove(s.Key);
            return new EffectParams(given);
        }

        ParamSpec Row(string key)
        {
            foreach (ParamSpec s in Params) if (s.Key == key) return s;
            return null;
        }

        protected double Num(EffectParams p, string key) { return p.Num(key, (double)Row(key).Default); }
        protected int Int(EffectParams p, string key) { return p.Int(key, (int)(double)Row(key).Default); }
        protected bool Flag(EffectParams p, string key) { return p.Bool(key, (bool)Row(key).Default); }
        protected int[] Color(EffectParams p, string key) { return p.Color(key, (string)Row(key).Default); }
        protected string Choice(EffectParams p, string key) { return p.Enum(key, (string)Row(key).Default, Row(key).Options); }
    }
}
