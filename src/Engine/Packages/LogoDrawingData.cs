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

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// A lid logo's drawing file: the emblem as shapes, which the app draws at the size it shows the lid (LogoView) and
    /// lights in the LED's color - what a keyboard's drawing (KeyboardDrawingData) is to a keyboard. The package rules and the
    /// view read it through this one grammar.
    ///
    /// The file (JSON; places in the drawing's own units, from its top left):
    ///   "size": [w, h]                              the drawing's extent
    ///   "shapes": [ { "p": "M...", "c": "#rrggbb" } ]   what is seen without light, from the back to the front (optional)
    ///   "light": [ "M...", ... ]                    the parts the LED lights, over them: a part inside a part is a hole
    /// A path has the commands M L C Z of a keyboard legend's outline, and stays inside the extent.
    /// </summary>
    public sealed class LogoDrawingData
    {
        /// <summary>A shape that does not light: its outline and its color (0xRRGGBB).</summary>
        public sealed class Shape { public KeyboardDrawingData.PathOp[] Outline; public int Color; }

        public float Width, Height;
        public readonly List<Shape> Shapes = new List<Shape>();
        /// <summary>The lit parts, one path.</summary>
        public KeyboardDrawingData.PathOp[] Light;

        LogoDrawingData() { }

        /// <summary>Reads a drawing file; null with the reason when it breaks the grammar (English: the package checker's and the log's).</summary>
        public static LogoDrawingData Parse(string json, out string error) { return KeyboardDrawingData.ParseAs(json, out error, Read); }

        static LogoDrawingData Read(Dictionary<string, object> d)
        {
            var l = new LogoDrawingData();
            float[] size = KeyboardDrawingData.SizeOf(d);
            l.Width = size[0]; l.Height = size[1];
            List<object> shapes = KeyboardDrawingData.ArrayOf(d, "shapes", "the drawing") ?? new List<object>();
            for (int i = 0; i < shapes.Count; i++)
            {
                string where = "shape " + (i + 1);
                var sd = shapes[i] as Dictionary<string, object>;
                var s = new Shape();
                s.Outline = l.PathOf(PackageJson.Get(sd, "p"), where);
                s.Color = KeyboardDrawingData.ColorOf(sd, "c", -1, where);
                if (s.Color < 0) throw KeyboardDrawingData.Error(where, "\"c\" is a color \"#rrggbb\"");
                l.Shapes.Add(s);
            }
            List<object> light = KeyboardDrawingData.ArrayOf(d, "light", "the drawing");
            if (light == null || light.Count == 0) throw KeyboardDrawingData.Error("the drawing", "\"light\" is missing or empty");
            var parts = new List<KeyboardDrawingData.PathOp>();
            for (int i = 0; i < light.Count; i++) parts.AddRange(l.PathOf(light[i], "light " + (i + 1)));
            l.Light = parts.ToArray();
            return l;
        }

        KeyboardDrawingData.PathOp[] PathOf(object text, string where)
        {
            if (!(text is string)) throw KeyboardDrawingData.Error(where, "its outline is a text (\"M0,0 L10,0 L10,10 Z\")");
            return KeyboardDrawingData.OutlineOf((string)text, 0, 0, Width, Height, where);
        }
    }
}
