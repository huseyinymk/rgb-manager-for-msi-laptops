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
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>A public member of a saved class that is computed: neither written to the file nor looked for in it.</summary>
    [AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
    public sealed class NotSavedAttribute : Attribute { }

    /// <summary>
    /// The JSON of the user's own files - the settings, the profiles, the animations.
    ///
    /// The app's own in place of .NET Framework's JavaScriptSerializer, which modern .NET does not
    /// have. It reads and writes the same files, because both directions are used: this version takes over the files of
    /// the last one, and who goes back finds them readable. So the old habits stay - '&lt;', '&gt;', '&amp;' and the apostrophe are
    /// written as escapes, a member is found whatever the case of its name, a number in quotes fits a number and a number
    /// a text, an enum is written as its number.
    /// </summary>
    public static class Json
    {
        /// <summary>
        /// How deep the files may nest, writing and reading. Each group of layers (a trigger, a sequence) inside another
        /// takes two levels - the layer, its list of children - and a profile has four before its first layer: 256 holds
        /// about 120 groups one inside another. It was 64, 28 groups, while the zone page lets layers
        /// nest without a limit: a 29th group made every save of the profile fail, the edit kept in memory alone and lost at
        /// the next start. A save that fails is shown now (AppStore.Notice); the limit stays, so that a file nested beyond
        /// reason cannot run the reader out of stack.
        /// </summary>
        const int MaxDepth = 256;
        /// <summary>No file of the app's own is longer: a text past it is refused before it is read.</summary>
        const int MaxLength = 64 * 1024 * 1024;

        // ------------------------------------------------------------------ writing

        public static string Serialize(object o)
        {
            var sb = new StringBuilder();
            Write(o, sb, 0, null);
            return sb.ToString();
        }

        static void Write(object o, StringBuilder sb, int depth, HashSet<object> above)
        {
            if (++depth > MaxDepth) throw new ArgumentException("The data nests deeper than " + MaxDepth + " levels.");
            switch (o)
            {
                case null: case DBNull: sb.Append("null"); return;
                case string s: WriteText(s, sb); return;
                case char c: if (c == '\0') sb.Append("null"); else WriteText(c.ToString(), sb); return;
                case bool b: sb.Append(b ? "true" : "false"); return;
                case Enum e: sb.Append(Enum.Format(e.GetType(), e, "d")); return;
                // NaN and the infinities are no JSON: written as .NET writes them, they made the
                // whole file unreadable (PackageJson takes no "NaN"). As null the rest of it is read, and a member that takes
                // no null keeps its default (AppStore.Fit drops it and says so).
                case double d: sb.Append(double.IsFinite(d) ? d.ToString("R", CultureInfo.InvariantCulture) : "null"); return;
                case float f: sb.Append(float.IsFinite(f) ? f.ToString("R", CultureInfo.InvariantCulture) : "null"); return;
            }
            Type t = o.GetType();
            if (t.IsPrimitive || o is decimal) { sb.Append(Convert.ToString(o, CultureInfo.InvariantCulture)); return; }

            // an object that holds itself would be written for ever: refused by name, as the depth is
            above = above ?? new HashSet<object>(ReferenceEqualityComparer.Instance);
            if (!t.IsValueType && !above.Add(o)) throw new InvalidOperationException("A " + t.Name + " holds itself.");
            try
            {
                if (o is IDictionary dict)
                {
                    sb.Append('{');
                    bool first = true;
                    foreach (DictionaryEntry e in dict)
                    {
                        if (!(e.Key is string key)) throw new ArgumentException("A dictionary's keys are texts in JSON (" + t + ").");
                        if (!first) sb.Append(',');
                        first = false;
                        WriteText(key, sb); sb.Append(':');
                        Write(e.Value, sb, depth, above);
                    }
                    sb.Append('}');
                }
                else if (o is IEnumerable list)
                {
                    sb.Append('[');
                    bool first = true;
                    foreach (object item in list)
                    {
                        if (!first) sb.Append(',');
                        first = false;
                        Write(item, sb, depth, above);
                    }
                    sb.Append(']');
                }
                else
                {
                    sb.Append('{');
                    bool first = true;
                    foreach (Member m in Shape.Of(t).Written)
                    {
                        if (!first) sb.Append(',');
                        first = false;
                        WriteText(m.Name, sb); sb.Append(':');
                        Write(m.Get(o), sb, depth, above);
                    }
                    sb.Append('}');
                }
            }
            finally { if (!t.IsValueType) above.Remove(o); }
        }

        static void WriteText(string s, StringBuilder sb)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\r': sb.Append("\\r"); break;
                    default:
                        if (c < 0x20 || c == '\'' || c == '<' || c == '>' || c == '&' || c == 0x85 || c == 0x2028 || c == 0x2029)
                            sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }

        // ------------------------------------------------------------------ reading

        /// <summary>
        /// The JSON value of a text, as the packages' reader reads it (PackageJson: strict, a mistake named by its line and
        /// column): an object as Dictionary&lt;string, object&gt;, an array as List&lt;object&gt;, a number as a double, then string,
        /// bool and null. A name given twice in one object is the last one's here - in a file the user wrote by hand it
        /// must not cost the rest. Throws for a text that is not JSON.
        /// </summary>
        public static object DeserializeObject(string json)
        {
            if (json == null) throw new ArgumentNullException(nameof(json));
            if (json.Length > MaxLength) throw new ArgumentException("The text is longer than " + MaxLength / 1048576 + " MB.");
            return PackageJson.Parse(json, MaxDepth, true);
        }

        /// <summary>A JSON-shaped value (from DeserializeObject) as an object of the given type; throws when it does not fit.</summary>
        public static T ConvertTo<T>(object o) { return (T)ConvertTo(o, typeof(T)); }

        /// <summary>The same for a type known at run time (AppStore's part-by-part reading of a file: the type of each member).</summary>
        public static object ConvertTo(object o, Type t) { return Convert_(o, t, 0); }

        static object Convert_(object o, Type t, int depth)
        {
            if (++depth > MaxDepth) throw new ArgumentException("The data nests deeper than " + MaxDepth + " levels.");
            if (o == null)
            {
                if (t.IsValueType && Nullable.GetUnderlyingType(t) == null) throw new InvalidOperationException("null is no " + t.Name + ".");
                return null;
            }
            if (t == typeof(object) || t.IsInstanceOfType(o) && !(o is IDictionary) && !(o is Array)) return o;
            Type inner = Nullable.GetUnderlyingType(t);
            if (inner != null) return Convert_(o, inner, depth);

            if (o is IDictionary<string, object> dict)
            {
                Type[] arguments = t.IsGenericType && t.GetGenericTypeDefinition() == typeof(Dictionary<,>) ? t.GetGenericArguments() : null;
                if (arguments != null)
                {
                    if (arguments[0] != typeof(string)) throw new InvalidOperationException("A dictionary's keys are texts in JSON (" + t + ").");
                    var result = (IDictionary)Activator.CreateInstance(t);
                    foreach (KeyValuePair<string, object> e in dict) result[e.Key] = Convert_(e.Value, arguments[1], depth);
                    return result;
                }
                if (t.IsPrimitive || t.IsEnum || t == typeof(string) || t == typeof(decimal) || typeof(IEnumerable).IsAssignableFrom(t)) throw new InvalidOperationException("An object is no " + t.Name + ".");
                object made = Activator.CreateInstance(t);
                Shape shape = Shape.Of(t);
                foreach (KeyValuePair<string, object> e in dict)
                {
                    // a key the class has no member for is passed over: an older file's field, a newer version's
                    Member m = shape.Settable(e.Key);
                    if (m != null) m.Set(made, Convert_(e.Value, m.Type, depth));
                }
                return made;
            }
            if (o is IList list)
            {
                if (t.IsArray)
                {
                    Type element = t.GetElementType();
                    Array a = Array.CreateInstance(element, list.Count);
                    for (int i = 0; i < list.Count; i++) a.SetValue(Convert_(list[i], element, depth), i);
                    return a;
                }
                if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>))
                {
                    Type element = t.GetGenericArguments()[0];
                    var l = (IList)Activator.CreateInstance(t);
                    foreach (object item in list) l.Add(Convert_(item, element, depth));
                    return l;
                }
                throw new InvalidOperationException("A list is no " + t.Name + ".");
            }
            return Scalar(o, t);
        }

        /// <summary>
        /// A number, a text or true / false as another of them, as far as JavaScriptSerializer went (its type converters):
        /// any number to a fraction, a whole one to a whole number, each to a text and back from its text, an enum from its
        /// number or its name. A fraction is no whole number ("Fps": 30.5), and true / false are no number.
        /// </summary>
        static object Scalar(object o, Type t)
        {
            CultureInfo inv = CultureInfo.InvariantCulture;
            string text = o as string;
            if (t == typeof(string)) return text ?? Convert.ToString(o, inv);
            if (text != null) text = text.Trim();
            if (t == typeof(bool)) return text != null ? bool.Parse(text) : throw Misfit(o, t);   // (true / false themselves are returned above)
            if (t == typeof(double)) return text != null ? double.Parse(text, NumberStyles.Float, inv) : o is bool ? throw Misfit(o, t) : Convert.ToDouble(o, inv);
            if (t.IsEnum && text != null) return Enum.Parse(t, text, true);
            if (t == typeof(int) || t == typeof(long) || t.IsEnum)
            {
                long whole;
                if (text != null) whole = long.Parse(text, NumberStyles.Integer, inv);
                else
                {
                    if (o is bool) throw Misfit(o, t);
                    double d = Convert.ToDouble(o, inv);
                    if (d != Math.Floor(d) || Math.Abs(d) > 9007199254740992) throw Misfit(o, t);   // (2^53: a double counts in ones up to there)
                    whole = (long)d;
                }
                if (t == typeof(long)) return whole;
                int n = checked((int)whole);
                return t.IsEnum ? Enum.ToObject(t, n) : n;
            }
            throw Misfit(o, t);
        }

        static Exception Misfit(object o, Type t) { return new InvalidOperationException(Convert.ToString(o, CultureInfo.InvariantCulture) + " is no " + t.Name + "."); }

        // ------------------------------------------------------------------ the classes' members

        sealed class Member
        {
            readonly PropertyInfo _p;
            readonly FieldInfo _f;
            public Member(PropertyInfo p) { _p = p; }
            public Member(FieldInfo f) { _f = f; }
            public string Name { get { return _p != null ? _p.Name : _f.Name; } }
            public Type Type { get { return _p != null ? _p.PropertyType : _f.FieldType; } }
            public object Get(object o) { return _p != null ? _p.GetValue(o) : _f.GetValue(o); }
            public void Set(object o, object v) { if (_p != null) _p.SetValue(o, v); else _f.SetValue(o, v); }
        }

        /// <summary>A class as a file has it: its public fields and then its public properties, in the order they are declared.</summary>
        sealed class Shape
        {
            static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, Shape> Known = new System.Collections.Concurrent.ConcurrentDictionary<Type, Shape>();
            public readonly List<Member> Written = new List<Member>();
            readonly Dictionary<string, Member> _settable = new Dictionary<string, Member>(StringComparer.OrdinalIgnoreCase);

            public static Shape Of(Type t) { return Known.GetOrAdd(t, delegate(Type k) { return new Shape(k); }); }

            Shape(Type t)
            {
                const BindingFlags members = BindingFlags.Public | BindingFlags.Instance;
                var properties = new Dictionary<string, Member>(StringComparer.OrdinalIgnoreCase);
                foreach (FieldInfo f in t.GetFields(members))
                {
                    var m = new Member(f);
                    if (!f.IsDefined(typeof(NotSavedAttribute), true)) Written.Add(m);
                    _settable[f.Name] = _settable.ContainsKey(f.Name) ? null : m;   // two names alike apart from case: neither is meant
                }
                foreach (PropertyInfo p in t.GetProperties(members))
                {
                    if (p.GetIndexParameters().Length > 0) continue;
                    var m = new Member(p);
                    if (p.GetGetMethod() != null && !p.IsDefined(typeof(NotSavedAttribute), true)) Written.Add(m);
                    if (p.GetSetMethod() != null) properties[p.Name] = properties.ContainsKey(p.Name) ? null : m;
                }
                foreach (KeyValuePair<string, Member> e in properties) _settable[e.Key] = e.Value;   // a property comes before a field of its name
            }

            /// <summary>The member a file's name sets, in any case, or null.</summary>
            public Member Settable(string name) { Member m; return _settable.TryGetValue(name, out m) ? m : null; }
        }

        // ------------------------------------------------------------------ JSON-shaped values

        /// <summary>Deep-copies a JSON-shaped dictionary (Dictionary / List&lt;object&gt; or an array / scalars).</summary>
        public static Dictionary<string, object> CloneDict(Dictionary<string, object> d)
        {
            if (d == null) return new Dictionary<string, object>();
            var c = new Dictionary<string, object>();
            foreach (var kv in d) c[kv.Key] = CloneValue(kv.Value);
            return c;
        }

        public static object CloneValue(object v)
        {
            if (v == null || v is string || v.GetType().IsValueType) return v;
            var dict = v as Dictionary<string, object>;
            if (dict != null) return CloneDict(dict);
            IEnumerable e = v as IEnumerable;
            if (e != null)
            {
                var list = new List<object>();
                foreach (object o in e) list.Add(CloneValue(o));
                return list;
            }
            return v;
        }

        /// <summary>Structural equality of two JSON-shaped values (used to detect parameter edits).</summary>
        public static bool ValueEquals(object a, object b)
        {
            if (a == null || b == null) return a == null && b == null;
            var da = a as Dictionary<string, object>; var db = b as Dictionary<string, object>;
            if (da != null || db != null)
            {
                if (da == null || db == null || da.Count != db.Count) return false;
                foreach (var kv in da) { object o; if (!db.TryGetValue(kv.Key, out o) || !ValueEquals(kv.Value, o)) return false; }
                return true;
            }
            if (a is string || b is string) return string.Equals(a as string, b as string, StringComparison.Ordinal);
            IEnumerable ea = a as IEnumerable; IEnumerable eb = b as IEnumerable;
            if (ea != null || eb != null)
            {
                if (ea == null || eb == null) return false;
                IEnumerator ia = ea.GetEnumerator(), ib = eb.GetEnumerator();
                while (true)
                {
                    bool ha = ia.MoveNext(), hb = ib.MoveNext();
                    if (ha != hb) return false;
                    if (!ha) return true;
                    if (!ValueEquals(ia.Current, ib.Current)) return false;
                }
            }
            if (a is bool || b is bool) return (a is bool) && (b is bool) && (bool)a == (bool)b;
            try { return Convert.ToDouble(a, CultureInfo.InvariantCulture) == Convert.ToDouble(b, CultureInfo.InvariantCulture); }
            catch { return a.Equals(b); }
        }
    }
}
