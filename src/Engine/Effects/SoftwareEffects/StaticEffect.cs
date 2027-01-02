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

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// One solid color on every LED. Static (EffectCaps.Static): written as a color table where the zone's device keeps
    /// colors in its memory (LightCaps.PersistentTable), streamed where the device only takes frames (Capabilities).
    /// </summary>
    public class StaticEffect : EffectBase
    {
        static readonly ParamSpec[] _params =
        {
            ParamSpec.Color("color", "Color", "#ff0000", "The color applied to every LED.").InGroup("Colors")
        };

        class Cfg : EffectConfig { public int[] Color; }

        public override string Id { get { return "static"; } }
        public override string Name { get { return "Static color"; } }
        public override string Category { get { return "Static"; } }
        public override string Description { get { return "One solid color on every LED."; } }
        public override EffectCaps Caps { get { return EffectCaps.Software | EffectCaps.Static; } }
        public override ParamSpec[] Params { get { return _params; } }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                c.Color = ctx.Params.Color("color", "#ff0000");
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            byte[] rgb = ctx.Rgb;
            int n = ctx.Leds.Length;
            for (int i = 0; i < n; i++) ColorMath.Set(rgb, i * 3, c.Color, 1.0);
        }
    }
}
