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
using System.Text;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// A package file that is not valid JSON: the message names the line and the column (every reader shows the message;
    /// the two numbers were fields as well, which nothing read).
    /// </summary>
    public sealed class PackageJsonException : Exception
    {
        public PackageJsonException(string message, int line, int column)
            : base("line " + line + ", column " + column + ": " + message) { }
    }

    /// <summary>
    /// The JSON of the packages (package.json and the data files next to it), and the reader of every other JSON file of
    /// the app (Json). A number is read with double.Parse from its own text, so a LED position the writer wrote comes
    /// back as the very same double (the reference keyboard's layout, moved from code into a package, had to give the
    /// effects the same coordinates, bit for bit - Num writes every double so); and a syntax error says where it is,
    /// which the package validator repeats to whoever wrote the file.
    ///
    /// The reader takes strict JSON only, as the editors and the schema's tools read it: no number
    /// with a leading zero ("01"), no raw control character inside a text (a tab, a CR), no half of a character (an
    /// escape of a first half, U+D800..U+DBFF, without its second half). It took all three, so a package.json that every
    /// strict JSON tool refuses passed the build's checker and the app - and a half character it wrote back became U+FFFD
    /// in the file's UTF-8.
    ///
    /// Objects read as Dictionary&lt;string, object&gt; (keys in file order), arrays as List&lt;object&gt;, numbers as
    /// double, then string, bool and null. Self-contained (the build compiles it into the package checker too).
    /// </summary>
    public static class PackageJson
    {
        // ------------------------------------------------------------------ reading

        /// <summary>
        /// The JSON value of a text. A byte order mark in front of it is allowed and skipped (the Reader): the callers hand
        /// the text over as they read it (four of them stripped the mark themselves first).
        /// </summary>
        public static object Parse(string text) { return Parse(text, MaxDepth, false); }

        /// <summary>
        /// Parse for the user's own files (Json): how deep objects and arrays may nest there, and (lastCounts) a name given
        /// twice in one object taken for its last value - a package that does it is refused, as one of the two is a mistake.
        /// </summary>
        internal static object Parse(string text, int maxDepth, bool lastCounts)
        {
            if (text == null) throw new PackageJsonException("no text", 1, 1);
            var r = new Reader(text, maxDepth, lastCounts);
            r.SkipSpace();
            object v = r.Value();
            r.SkipSpace();
            if (!r.End) r.Fail("unexpected text after the end of the JSON");
            return v;
        }

        /// <summary>Parse, for a file that must hold an object.</summary>
        public static Dictionary<string, object> ParseObject(string text)
        {
            var d = Parse(text) as Dictionary<string, object>;
            if (d == null) throw new PackageJsonException("the file must hold one JSON object ({ … })", 1, 1);
            return d;
        }

        /// <summary>
        /// The text of a package file's bytes (package.json, a drawing), decoded the one way every
        /// reader of a package decodes it - as the store reads a package folder (File.ReadAllText with UTF-8): a byte order
        /// mark says the encoding (UTF-8, UTF-16 - what Notepad saves as "Unicode" - or UTF-32), and without one it is
        /// UTF-8. An import decoded package.json as UTF-8 alone and refused a UTF-16 one ("unexpected U+FFFD") that the
        /// store used when the same folder was copied in by hand; the rules and the view read a drawing as UTF-8 alone too.
        /// null for null.
        /// </summary>
        public static string TextOf(byte[] bytes)
        {
            if (bytes == null) return null;
            using (var r = new System.IO.StreamReader(new System.IO.MemoryStream(bytes), new UTF8Encoding(false), true)) return r.ReadToEnd();
        }

        /// <summary>
        /// How deep objects and arrays may nest. The reader goes down one call per level,
        /// and a file of tens of thousands of nested brackets ran the stack out - a StackOverflowException that no
        /// catch stops: a broken or hostile package in the user's folder would end the app at every start, an import
        /// would end it at once. A package nests five levels at most.
        /// </summary>
        public const int MaxDepth = 64;

        sealed class Reader
        {
            readonly string _s;
            int _i, _line = 1, _col = 1;
            int _depth;   // the objects and arrays open around the reader now
            readonly int _maxDepth;
            readonly bool _lastCounts;

            public Reader(string s, int maxDepth, bool lastCounts)
            {
                _s = s; _maxDepth = maxDepth; _lastCounts = lastCounts;
                if (_s.Length > 0 && _s[0] == '\uFEFF') _i = 1;   // a byte order mark
            }

            public bool End { get { return _i >= _s.Length; } }

            public void Fail(string message) { throw new PackageJsonException(message, _line, _col); }

            char Peek() { return _i < _s.Length ? _s[_i] : '\0'; }

            char Next()
            {
                if (_i >= _s.Length) Fail("the file ends too early");
                char c = _s[_i++];
                if (c == '\n') { _line++; _col = 1; } else _col++;
                return c;
            }

            public void SkipSpace()
            {
                while (_i < _s.Length)
                {
                    char c = _s[_i];
                    if (c == ' ' || c == '\t' || c == '\r' || c == '\n') Next();
                    else break;
                }
            }

            public object Value()
            {
                SkipSpace();
                char c = Peek();
                switch (c)
                {
                    case '{': { Enter(); Dictionary<string, object> o = Obj(); _depth--; return o; }
                    case '[': { Enter(); List<object> a = Arr(); _depth--; return a; }
                    case '"': return Str();
                    case 't': Word("true"); return true;
                    case 'f': Word("false"); return false;
                    case 'n': Word("null"); return null;
                    default:
                        if (c == '-' || (c >= '0' && c <= '9')) return Num();
                        if (End) Fail("the file ends where a value should come");
                        Fail("unexpected '" + c + "' where a value should come");
                        return null;
                }
            }

            void Enter()
            {
                if (++_depth > _maxDepth) Fail("objects and arrays nest more than " + _maxDepth.ToString(CultureInfo.InvariantCulture) + " deep");
            }

            void Word(string w)
            {
                for (int k = 0; k < w.Length; k++) if (Next() != w[k]) Fail("expected '" + w + "'");
            }

            Dictionary<string, object> Obj()
            {
                var d = new Dictionary<string, object>(StringComparer.Ordinal);
                Next();   // {
                SkipSpace();
                if (Peek() == '}') { Next(); return d; }
                while (true)
                {
                    SkipSpace();
                    if (Peek() != '"') Fail("a name in quotes was expected");
                    int line = _line, col = _col;
                    string key = Str();
                    if (!_lastCounts && d.ContainsKey(key)) throw new PackageJsonException("\"" + key + "\" appears twice in the same object", line, col);
                    SkipSpace();
                    if (Next() != ':') Fail("':' was expected after \"" + key + "\"");
                    d[key] = Value();
                    SkipSpace();
                    char c = Next();
                    if (c == '}') return d;
                    if (c != ',') Fail("',' or '}' was expected");
                }
            }

            List<object> Arr()
            {
                var l = new List<object>();
                Next();   // [
                SkipSpace();
                if (Peek() == ']') { Next(); return l; }
                while (true)
                {
                    l.Add(Value());
                    SkipSpace();
                    char c = Next();
                    if (c == ']') return l;
                    if (c != ',') Fail("',' or ']' was expected");
                }
            }

            string Str()
            {
                Next();   // "
                var sb = new StringBuilder();
                while (true)
                {
                    char c = Next();
                    if (c == '"') return sb.ToString();
                    if (c == '\n') Fail("a text value runs past the end of the line (a closing \" is missing)");
                    // JSON writes a control character only as an escape: a raw tab or CR inside a text
                    // passed here, and a strict reader (an editor, the schema's tools) refuses the file
                    if (c < 0x20) Fail("a control character (U+" + ((int)c).ToString("X4", CultureInfo.InvariantCulture) + ") inside a text value: write it as an escape (\\t, \\r)");
                    if (c != '\\')
                    {
                        // a character beyond U+FFFF is two halves, in their order; a half alone is no character (only a caller
                        // that hands over a text of its own can have one: a decoder makes U+FFFD of it)
                        if (char.IsHighSurrogate(c) && char.IsLowSurrogate(Peek())) { sb.Append(c).Append(Next()); continue; }
                        if (char.IsSurrogate(c)) Fail("half of a character (U+" + ((int)c).ToString("X4", CultureInfo.InvariantCulture) + ") without its other half");
                        sb.Append(c);
                        continue;
                    }
                    char e = Next();
                    switch (e)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            {
                                int v = Hex4();
                                // a character beyond U+FFFF is written as the escapes of its two halves,
                                // in their order: a half alone is no character - written back into the file's UTF-8 it became
                                // U+FFFD, the text silently changed
                                if (v >= 0xDC00 && v <= 0xDFFF) Fail("the escape of the second half of a character (DC00-DFFF) without its first half before it");
                                if (v >= 0xD800 && v <= 0xDBFF)
                                {
                                    if (Next() != '\\' || Next() != 'u') Fail("the escape of the first half of a character (D800-DBFF) without the escape of its second half after it");
                                    int low = Hex4();
                                    if (low < 0xDC00 || low > 0xDFFF) Fail("the escape of the first half of a character (D800-DBFF) is followed by one that is not its second half (DC00-DFFF)");
                                    sb.Append((char)v).Append((char)low);
                                    break;
                                }
                                sb.Append((char)v);
                                break;
                            }
                        default: Fail("unknown escape \\" + e); break;
                    }
                }
            }

            /// <summary>The four hexadecimal digits after an escape's "u", as a number.</summary>
            int Hex4()
            {
                int v = 0;
                for (int k = 0; k < 4; k++)
                {
                    char h = Next();
                    int d = h >= '0' && h <= '9' ? h - '0' : (h >= 'a' && h <= 'f' ? h - 'a' + 10 : (h >= 'A' && h <= 'F' ? h - 'A' + 10 : -1));
                    if (d < 0) Fail("\\u needs four hexadecimal digits");
                    v = v * 16 + d;
                }
                return v;
            }

            double Num()
            {
                int start = _i;
                if (Peek() == '-') Next();
                if (!(Peek() >= '0' && Peek() <= '9')) Fail("a digit was expected");
                // a whole part of 0 is the digit 0 alone: JSON has no leading zero ("01", "-00"),
                // which double.Parse took and a strict reader refuses
                if (Peek() == '0') { Next(); if (Peek() >= '0' && Peek() <= '9') Fail("a number does not start with 0 (\"01\" is no JSON number)"); }
                else while (Peek() >= '0' && Peek() <= '9') Next();
                if (Peek() == '.') { Next(); if (!(Peek() >= '0' && Peek() <= '9')) Fail("a digit was expected after '.'"); while (Peek() >= '0' && Peek() <= '9') Next(); }
                if (Peek() == 'e' || Peek() == 'E')
                {
                    Next();
                    if (Peek() == '+' || Peek() == '-') Next();
                    if (!(Peek() >= '0' && Peek() <= '9')) Fail("a digit was expected in the exponent");
                    while (Peek() >= '0' && Peek() <= '9') Next();
                }
                // a number beyond a double (1e400) is a broken file like any other, not an OverflowException the
                // callers of Parse do not expect
                double v;
                if (!double.TryParse(_s.Substring(start, _i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out v) || double.IsInfinity(v))
                    Fail("the number is too large");
                return v;
            }
        }

        // ------------------------------------------------------------------ values

        /// <summary>A member of an object, or null.</summary>
        public static object Get(Dictionary<string, object> d, string key)
        {
            object v;
            return d != null && d.TryGetValue(key, out v) ? v : null;
        }

        public static string GetString(Dictionary<string, object> d, string key) { return Get(d, key) as string; }

        public static Dictionary<string, object> GetObject(Dictionary<string, object> d, string key) { return Get(d, key) as Dictionary<string, object>; }

        public static List<object> GetArray(Dictionary<string, object> d, string key) { return Get(d, key) as List<object>; }

        /// <summary>
        /// A number, or a whole number written as text: "0x29" (hexadecimal) or "41". false when it is neither.
        /// Hexadecimal text is a count, never negative: read as a long, 16 digits wrapped round -
        /// "0xFFFFFFFFFFFFFFFF" was -1 and a whole number to TryInt - so it is read unsigned and refused above
        /// long.MaxValue.
        /// </summary>
        public static bool TryNumber(object v, out double value)
        {
            value = 0;
            if (v is double) { value = (double)v; return true; }
            var s = v as string;
            if (s == null) return false;
            s = s.Trim();
            long n;
            if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                ulong u;
                if (!ulong.TryParse(s.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out u) || u > long.MaxValue) return false;
                value = u; return true;
            }
            if (!long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) return false;
            value = n; return true;
        }

        /// <summary>A whole number (see TryNumber), or false when it is not one.</summary>
        public static bool TryInt(object v, out int value)
        {
            double d;
            value = 0;
            if (!TryNumber(v, out d) || d != Math.Floor(d) || d < int.MinValue || d > int.MaxValue) return false;
            value = (int)d;
            return true;
        }

        // ------------------------------------------------------------------ writing

        /// <summary>
        /// JSON text of a value (dictionaries, lists, doubles / ints, strings, bools, null), indented with two spaces.
        /// Doubles are written so that reading the text back gives the same double (Num). On one line: an array of
        /// numbers only (a size, a rectangle) of any length, an array of up to 8 simple values and an object of up to 12
        /// members that are all simple values (a simple value: null, a bool, a string, a number or an array of numbers
        /// only). Anything else is written one value or member a line.
        /// </summary>
        public static string Write(object v)
        {
            var sb = new StringBuilder();
            WriteValue(sb, v, 0);
            sb.Append('\n');
            return sb.ToString();
        }

        static void WriteValue(StringBuilder sb, object v, int indent)
        {
            if (v == null) { sb.Append("null"); return; }
            if (v is bool) { sb.Append((bool)v ? "true" : "false"); return; }
            if (v is string) { WriteString(sb, (string)v); return; }
            if (v is double) { sb.Append(Num((double)v)); return; }
            if (v is float) { sb.Append(Num((float)v)); return; }
            if (v is int || v is long || v is short || v is byte || v is sbyte || v is ushort || v is uint) { sb.Append(Convert.ToInt64(v).ToString(CultureInfo.InvariantCulture)); return; }
            if (v is ulong || v is decimal) { sb.Append(Convert.ToString(v, CultureInfo.InvariantCulture)); return; }   // numbers too, not their text in quotes
            var d = v as IDictionary<string, object>;
            if (d != null)
            {
                if (d.Count == 0) { sb.Append("{}"); return; }
                bool flat = true;
                foreach (KeyValuePair<string, object> kv in d) if (!Simple(kv.Value)) flat = false;
                if (flat && d.Count <= 12)
                {
                    sb.Append("{ ");
                    bool first = true;
                    foreach (KeyValuePair<string, object> kv in d)
                    {
                        if (!first) sb.Append(", ");
                        first = false;
                        WriteString(sb, kv.Key); sb.Append(": "); WriteValue(sb, kv.Value, indent);
                    }
                    sb.Append(" }");
                    return;
                }
                sb.Append("{\n");
                int n = 0;
                foreach (KeyValuePair<string, object> kv in d)
                {
                    sb.Append(' ', (indent + 1) * 2);
                    WriteString(sb, kv.Key); sb.Append(": ");
                    WriteValue(sb, kv.Value, indent + 1);
                    if (++n < d.Count) sb.Append(',');
                    sb.Append('\n');
                }
                sb.Append(' ', indent * 2).Append('}');
                return;
            }
            var l = v as System.Collections.IList;
            if (l != null)
            {
                if (l.Count == 0) { sb.Append("[]"); return; }
                bool numbers = true, simple = true;
                foreach (object o in l) { if (!(o is double || o is int || o is float || o is long)) numbers = false; if (!Simple(o)) simple = false; }
                if (numbers || (simple && l.Count <= 8))
                {
                    sb.Append('[');
                    for (int i = 0; i < l.Count; i++) { if (i > 0) sb.Append(", "); WriteValue(sb, l[i], indent); }
                    sb.Append(']');
                    return;
                }
                sb.Append("[\n");
                for (int i = 0; i < l.Count; i++)
                {
                    sb.Append(' ', (indent + 1) * 2);
                    WriteValue(sb, l[i], indent + 1);
                    if (i < l.Count - 1) sb.Append(',');
                    sb.Append('\n');
                }
                sb.Append(' ', indent * 2).Append(']');
                return;
            }
            WriteString(sb, Convert.ToString(v, CultureInfo.InvariantCulture));
        }

        static bool Simple(object v)
        {
            if (v == null || v is bool || v is string || v is double || v is float || v is int || v is long) return true;
            var l = v as System.Collections.IList;
            if (l == null) return false;
            foreach (object o in l) if (!(o is double || o is int || o is float || o is long)) return false;
            return true;
        }

        /// <summary>
        /// A double as text that reads back as the very same double. The round-trip format "R"
        /// alone did not always: on the 64-bit .NET Framework, which once ran the app, it wrote some doubles with 15
        /// digits that read back one bit off (8 of 2,000,000 random doubles; 0.84551240822557006 is one). Its text is read
        /// back here, and a double it does not give back is written with 17 significant digits ("G17"), which always do.
        /// </summary>
        static string Num(double d)
        {
            if (double.IsNaN(d) || double.IsInfinity(d)) return "0";
            string r = d.ToString("R", CultureInfo.InvariantCulture);
            double back;
            if (double.TryParse(r, NumberStyles.Float, CultureInfo.InvariantCulture, out back) && back == d) return r;
            return d.ToString("G17", CultureInfo.InvariantCulture);
        }

        static void WriteString(StringBuilder sb, string s)
        {
            sb.Append('"');
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        // a character beyond U+FFFF: its two halves as they are
                        else if (char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])) { sb.Append(c).Append(s[i + 1]); i++; }
                        // half a character alone, as an escape: written as it was, the file's UTF-8 made
                        // U+FFFD of it - the text changed without a word; now the reader refuses the file and says why
                        else if (char.IsSurrogate(c)) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }
    }
}
