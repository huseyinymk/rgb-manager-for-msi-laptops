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

using System.Collections.Generic;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// The settings of a wave a device plays by itself, the same in every effect that lets the user set one (Wave, Disco, Custom
    /// program): how often the colors fit across the zone, how it spreads, its center and its way. They were a
    /// controller's raw numbers: a wavelength of 1 to 1001 and an "Inward" that was the wrong way round (WaveSettings).
    /// </summary>
    static class WaveRows
    {
        static readonly string[] Ways = { "out", "in" };
        static readonly string[] WayLabels = { "Outward (from the center)", "Inward (toward the center)" };
        static readonly string[] Spreads = { "x", "y", "xy" }, SpreadLabels = { "Horizontal", "Vertical", "Circular" };
        /// <summary>The same with a first choice for no wave at all (Custom program).</summary>
        static readonly string[] SpreadsOrNone = { "none", "x", "y", "xy" }, SpreadOrNoneLabels = { "No wave (all LEDs together)", "Horizontal", "Vertical", "Circular" };

        public static ParamSpec Repeats(double def, double max)
        {
            return ParamSpec.Number("repeats", "Repeats", def, 0.1, max, 0.1, "×", "How often the colors fit across the zone.").InGroup("Wave").OnRow();
        }

        /// <summary>The ways a wave spreads over rows and columns; along a strip it runs whichever is chosen.</summary>
        public static ParamSpec Spread(string def)
        {
            return ParamSpec.Enum("axis", "Spread", def, Spreads, SpreadLabels, "Which way the colors spread over the zone.").InGroup("Wave").OnArea();
        }

        /// <summary>The same with no wave at all (Custom program), so a strip has it too.</summary>
        public static ParamSpec SpreadOrNone()
        {
            return ParamSpec.Enum("axis", "Spread", "none", SpreadsOrNone, SpreadOrNoneLabels, "Which way the colors spread over the zone.").InGroup("Wave").OnRow().OptionsOnArea("y", "xy");
        }

        public static ParamSpec Way(string def)
        {
            return ParamSpec.Enum("direction", "Direction", def, Ways, WayLabels, "Which way the colors run.").InGroup("Wave").OnRow();
        }

        public static ParamSpec CenterX() { return ParamSpec.Number("originX", "Center X", 0.5, 0, 1, 0.01, "", "Where the center is, across the width.").InGroup("Wave").When("axis", "x", "xy").OnRow(); }
        public static ParamSpec CenterY() { return ParamSpec.Number("originY", "Center Y", 0.5, 0, 1, 0.01, "", "Where the center is, down the height.").InGroup("Wave").When("axis", "y", "xy").OnArea(); }

        /// <summary>The wave these settings make; repeats and spread are the effect's own defaults.</summary>
        public static void Read(EffectParams p, ZoneInfo zone, WaveSettings w, double repeats, string spread)
        {
            string axis = p.Enum("axis", spread, SpreadsOrNone);
            w.Enabled = axis != "none";
            w.AxisX = axis != "y"; w.AxisY = axis != "x";
            w.Repeats = p.Num("repeats", repeats);
            w.OriginX = EffectSupport.Clamp(p.Num("originX", 0.5), 0, 1);
            w.OriginY = EffectSupport.Clamp(p.Num("originY", 0.5), 0, 1);
            w.Outward = p.Enum("direction", "out", Ways) == "out";
            if (zone == null || zone.Is2D) return;
            // a strip is one line, lying or upright: the wave runs along it, and the one center it has is along it too
            w.AxisY = RunsDown(zone); w.AxisX = !w.AxisY;
            w.OriginY = w.OriginX;
        }

        /// <summary>An upright strip (a touch pad's lights, one below the other): a wave runs down it, and "Center X" is a place down it.</summary>
        public static bool RunsDown(ZoneInfo zone) { return zone != null && !zone.Is2D && zone.Height > zone.Width; }

        /// <summary>
        /// (IUpgradesParams) The raw wavelength and "inward" of old, in a loop of loopUnits. The repeats are the
        /// ones the SteelSeries controllers made of it (WaveRuler) over 2500 places, between a keyboard's width and a bar's: the
        /// lights look as they did. (Once it took the ones the preview had shown, several times as many.) "inward" ran
        /// away from the center.
        /// </summary>
        public static void Upgrade(Dictionary<string, object> p, int loopUnits)
        {
            if (!p.ContainsKey("wavelength")) return;
            var old = new EffectParams(p);
            p["repeats"] = System.Math.Max(0.1, System.Math.Round(15.375 * 2500 / System.Math.Max(1, old.Num("wavelength", 10)) / System.Math.Max(1, loopUnits), 1));
            p["direction"] = old.Bool("inward", false) ? "out" : "in";
            p.Remove("wavelength"); p.Remove("inward");
        }
    }
}
