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
using System.Globalization;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// The units a value is shown with - an effect parameter's (ParamSpec.Unit), a setting's, a
    /// trigger condition's number - and the one way a number and its unit are written. A unit is an id ("s", "%",
    /// "keys"); its English pattern here ("{0} s", "{0}%" - "{0}" stands for the number) is a text of the app like any
    /// other: a language pack translates it and so places and spells the unit its own way (Turkish "{0} sn", "%{0}").
    /// The number is written with the decimal mark the caller gives (the app's L.Numbers: "0,16" in Turkish). The app's
    /// L.Num is Format with the pack in use; the engine's English summaries for the log are Format without one.
    /// Until then the sliders wrote every number with a dot and glued "%" and "°" to it, the other units untranslated
    /// after a space, and the pages built "20 %", "2.5 s" by hand: one Turkish screen showed "0.16 s" under the pack's
    /// "0,16 sn" and the percent in three places. Every unit the code names is listed here: tools\lang-check.ps1 holds
    /// the units written in the code (an effect's, a slider's, a trigger condition's) to this list, the loop self-test the
    /// units of every effect's sliders on the reference zones, and every unit's English and Turkish text.
    /// </summary>
    public static class ValueUnits
    {
        /// <summary>The English pattern of a value with this unit ("{0}" = the number); null for a unit not listed.</summary>
        static string Listed(string unit)
        {
            switch (unit ?? "")
            {
                case "": return "{0}";
                case "%": return "{0}%";                // no space in English (20%)
                case "°": return "{0}°";
                case "°C": return "{0} °C";
                case "×": return "{0}×";                // a factor, glued to its number like the percent (Speed 2×)
                case "s": return "{0} s";
                case "ms": return "{0} ms";
                case "min": return "{0} min";
                case "h": return "{0} h";
                case "/s": return "{0}/s";              // per second: the slash belongs to the number
                case "/min": return "{0}/min";
                case "Hz": return "{0} Hz";
                case "bpm": return "{0} bpm";
                case "fps": return "{0} fps";
                case "Mbit/s": return "{0} Mbit/s";
                case "cells/s": return "{0} cells/s";
                case "keys": return "{0} keys";
                case "keys/s": return "{0} keys/s";
                case "dB": return "{0} dB";
                case "cells": return "{0} cells";
                case "columns": return "{0} columns";
                default: return null;
            }
        }

        /// <summary>The English pattern of a value with this unit; a unit not listed is written after the number, untranslated.</summary>
        static string Pattern(string unit)
        {
            return Listed(unit) ?? "{0} " + (unit ?? "").Replace("{", "{{").Replace("}", "}}");
        }

        /// <summary>
        /// The pattern translate gives for the unit's English one (null = English), or the English one when the
        /// translation has no "{0}" or does not format (a broken entry of a pack shows the value in English, never a bare
        /// pattern).
        /// </summary>
        static string PatternIn(string unit, Func<string, string> translate)
        {
            string english = Pattern(unit);
            if (translate == null) return english;
            string p = translate(english);
            if (string.IsNullOrEmpty(p) || p.IndexOf("{0}", StringComparison.Ordinal) < 0) return english;
            try { string.Format(p, ""); return p; }
            catch (FormatException) { return english; }
        }

        /// <summary>
        /// A number with its unit: the number formatted by format ("0.#", "F2") with the decimal mark of numbers (null =
        /// a dot), put into the unit's pattern as translate gives it (null = English): Format(0.16, "0.##", "s", …) is
        /// "0.16 s" in English and "0,16 sn" in Turkish, Format(20, "0", "%", …) "20%" and "%20".
        /// </summary>
        public static string Format(double value, string format, string unit, IFormatProvider numbers, Func<string, string> translate)
        {
            string n = value.ToString(format, numbers ?? CultureInfo.InvariantCulture);
            return string.Format(PatternIn(unit, translate), n);
        }

        /// <summary>
        /// What stands before and after the number in the unit's pattern (translate as in Format): for a box with the unit
        /// written beside it - the trigger editor's number boxes: "" and "%" in English, "%" and "" in Turkish.
        /// </summary>
        public static void Around(string unit, Func<string, string> translate, out string before, out string after)
        {
            string p = PatternIn(unit, translate);
            int i = p.IndexOf("{0}", StringComparison.Ordinal);
            before = p.Substring(0, i).Replace("{{", "{").Replace("}}", "}").Trim();
            after = p.Substring(i + 3).Replace("{{", "{").Replace("}}", "}").Trim();
        }
    }
}
