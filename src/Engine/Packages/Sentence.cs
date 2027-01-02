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
    /// A sentence the package tools give the app to show - why a package cannot be imported or
    /// exported (PackageImport, PackageExport), why the store left a package out (PackageStore.Errors), what a map of the
    /// LED mapping tool still misses and what its package will do differently (LedMap.Problems), why the developer tools
    /// cannot light a controller (the app's OpenController) -:
    /// its English with {0}, {1} … and the values that fill them. The app shows it in the user's language (L.T of a
    /// Sentence: the language pack's entry for Format, filled with Args - a value that is a Sentence itself is translated
    /// first); Text is the English, for the log and the self-tests. The language check (tools\lang-check.ps1) reads the
    /// formats where they are written ("new Sentence(\"…\""). A text that is not the tools' own - a package rule's sentence
    /// (the validator's: English on purpose, as the EC dump tool keeps them), an exception's message (the system's
    /// language) - comes as Plain and is shown as it is. Until then these sentences were English inside the Turkish pages
    /// ("Paket içe aktarılamıyor: The app has … built in …").
    /// </summary>
    public sealed class Sentence
    {
        readonly string _format;
        readonly object[] _args;
        readonly bool _plain;
        readonly bool _joined;

        /// <summary>A sentence of the tools' own: its English format and the values of its placeholders.</summary>
        public Sentence(string format, params object[] args) : this(format, args, false, false) { }

        Sentence(string format, object[] args, bool plain, bool joined)
        {
            _format = format ?? "";
            // the values go into an object[] of the sentence's own: an array of a narrower type given as the
            // params array - a Sentence[] or a string[], which C# passes on as it is (array covariance) - made Args an array
            // that holds nothing else, and L.T, which puts each value's translation in its place, threw
            // ArrayTypeMismatchException (the test bench's lists of sentences: the page showed no result at all)
            var own = new object[args == null ? 0 : args.Length];
            if (args != null) Array.Copy(args, own, args.Length);
            _args = own;
            _plain = plain;
            _joined = joined;
        }

        /// <summary>A text shown as it is in every language: a package rule's sentence, an exception's message.</summary>
        public static Sentence Plain(string text) { return new Sentence(text, null, true, false); }

        /// <summary>
        /// Values put together by a pattern of the maker's own that holds no word - a list's
        /// commas ("{0}, {1}, {2}"), a pair's brackets ("{0} ({1})"), a label and its value ("{0}: {1}"): the pattern is no
        /// text of the language pack and is filled as it is, its values translated as any sentence's are. Through the pack
        /// such a pattern took the meaning another text gave the same key: the driver test bench's lists and pairs are
        /// "{0} {1}" and "{0} ({1})", the keys the effects' summaries have in the pack - a translation of
        /// a summary's order or brackets would have changed the bench's results too.
        /// </summary>
        public static Sentence Joined(string pattern, params object[] args) { return new Sentence(pattern, args, false, true); }

        /// <summary>The English format ({0}, {1} …) - a plain sentence's text.</summary>
        public string Format { get { return _format; } }

        /// <summary>The values of the placeholders (a copy): numbers, names, sentences.</summary>
        public object[] Args { get { return (object[])_args.Clone(); } }

        /// <summary>Shown as it is, in every language (Plain).</summary>
        public bool IsPlain { get { return _plain; } }

        /// <summary>Its format is a pattern of its maker's own, filled as it is in every language - its values translated (Joined).</summary>
        public bool IsJoined { get { return _joined; } }

        /// <summary>The English sentence, its placeholders filled (a Sentence value by its own English).</summary>
        public string Text
        {
            get
            {
                if (_plain || _args.Length == 0) return _format;
                try { return string.Format(CultureInfo.InvariantCulture, _format, _args); }
                catch (FormatException) { return _format; }
            }
        }

        /// <summary>The English sentence (Text): what the log writes when a sentence is added to its line.</summary>
        public override string ToString() { return Text; }
    }
}
