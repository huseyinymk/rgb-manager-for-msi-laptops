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
using System.Globalization;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    /// <summary>
    /// The "Layer options" rows at the end of an effect layer's settings: how strongly the
    /// layer shows (Layer.Opacity) and how it mixes with the layers under it (Layer.Blend). They stood in the left column
    /// under the layer list, which then scrolled as a whole; they belong among the layer's own settings, and the
    /// list alone between its fixed heading and buttons. Ordinary ParamPanel rows, as the entrance and exit rows are
    /// (TransitionUi): their keys start with "@layer." so they never meet an effect parameter, and the page routes them
    /// here instead of into Layer.Params.
    /// </summary>
    static class LayerOptionsUi
    {
        const string Prefix = "@layer.";
        /// <summary>The opacity slider's key: the page changes the layer while it moves (the blend box's comes as one choice).</summary>
        public const string Opacity = "@layer.opacity";
        const string Blend = "@layer.blend", Normal = "normal", Add = "add";

        /// <summary>true for the keys of these rows.</summary>
        public static bool IsKey(string key) { return key != null && key.StartsWith(Prefix, StringComparison.Ordinal); }

        /// <summary>
        /// The two rows for a layer of effect e.
        /// Their defaults - what "Reset to defaults" brings back - are the ones a layer of e is made with: fully there, and
        /// added on top of what is under it for an effect meant to sit over other layers (IOverlayEffect), covering it for
        /// any other.
        /// </summary>
        public static ParamSpec[] Specs(IEffect e)
        {
            // translated here, as TransitionUi's (the panel's own L.T then finds nothing to do); in sentence case as every other
            // heading of the panel ("Layer Options" was left from an earlier left column)
            string group = L.T("Layer options");
            return new[]
            {
                ParamSpec.Number(Opacity, L.T("Opacity"), 100, 0, 100, 1, "%",
                    L.T("How strongly this layer shows: 100% covers the ones below, 0% is invisible.")).InGroup(group),
                ParamSpec.Enum(Blend, L.T("Blend"), e is IOverlayEffect ? Add : Normal, new[] { Normal, Add }, new[] { L.T("Normal"), L.T("Add (black = transparent)") },
                    L.T("Normal: covers the layers under it. Add: its light is added to theirs.")).InGroup(group)
            };
        }

        /// <summary>Adds the rows' current values (by their keys) to the dictionary the panel is bound to.</summary>
        public static void FillValues(Layer l, Dictionary<string, object> values)
        {
            values[Opacity] = Math.Round(l.Opacity * 100);
            values[Blend] = l.Blend == BlendMode.Add ? Add : Normal;
        }

        /// <summary>Stores a changed row in the layer.</summary>
        public static void Apply(Layer l, string key, object value)
        {
            if (l == null) return;
            if (key == Opacity)
            {
                double v;
                try { v = Convert.ToDouble(value, CultureInfo.InvariantCulture); } catch { v = 100; }
                l.Opacity = Math.Max(0, Math.Min(100, v)) / 100.0;
            }
            else if (key == Blend) l.Blend = (value as string) == Add ? BlendMode.Add : BlendMode.Normal;
        }
    }
}
