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

// The package checker (the package rules): run by build\build.ps1 on packages\ before the exe is compiled and on
// docs\guides (the templates' packages) after it, and by build\check.ps1 -All on packages\. It reads every folder of
// the folder it is given and checks it with the app's own PackageValidator (compiled together with this file:
// src\Engine\Packages\PackageJson.cs, Package.cs, PackageValidator.cs, KeyboardDrawingData.cs and LogoDrawingData.cs,
// the drawings' grammars). A broken package stops the build, and the reason is a plain sentence: "keyboard-x: the 'keyboard'
// zone uses LED id 0x29 twice." Given the JSON schema too (docs\schemas\package.schema.json), it checks every
// package.json against it as well (SchemaCheck): the schema an editor checks a package with must take every package
// the rules take - and the build's own check (check.ps1 -All) gives it packages the rules refuse, which it must refuse,
// and packages the rules take, which it must take. A package's files are package.json and the
// files it names (Package.NamedFiles): any other file of a package folder is refused, as a folder inside one is.
//
//   package-check <packages folder> [<schema>]   exit code 0 = every package keeps the rules (and the schema), 1 = one
//                                                does not, 2 = it could not check (no folder, a schema it cannot use)
//   package-check --word-lists          the rules' word and field lists, one a line ("ZoneTypes: keyboard, strip, matrix,
//                                       point"): build\build.ps1 compares the JSON schema's lists with them
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using RgbManagerForMsiLaptops.Engine;

/// <summary>
/// PackageRulesCheck, not PackageCheck: the engine has a PackageCheck of its own (the Hardware tab's
/// check of a controller's package, src\Engine\Devices\PackageCheck.cs), and a search for the name mixed the two.
/// </summary>
static class PackageRulesCheck
{
    static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--word-lists") return WordLists();
        string root = args.Length > 0 ? args[0] : "packages";
        if (!Directory.Exists(root)) { Console.WriteLine("no packages folder: " + root); return 2; }
        SchemaCheck schema = null;
        if (args.Length > 1)
        {
            try { schema = new SchemaCheck(PackageJson.ParseObject(File.ReadAllText(args[1]))); }
            catch (Exception ex) { Console.WriteLine("the schema cannot be read: " + args[1] + " - " + ex.Message); return 2; }
            // all of the schema is read before any package: a keyword, a type or
            // a form this checker does not know stopped it in the middle of a package with a stack trace and the exit code
            // -532462766, where it says why and ends with 2 ("could not run")
            string unreadable = schema.Unreadable();
            if (unreadable != null) { Console.WriteLine("the schema cannot be used: " + args[1] + " - " + unreadable); return 2; }
        }
        var packages = new List<Package>();
        var errors = new List<string>();
        string[] dirs = Directory.GetDirectories(root);
        Array.Sort(dirs, StringComparer.OrdinalIgnoreCase);
        foreach (string dir in dirs)
        {
            string folder = Path.GetFileName(dir);
            if (!File.Exists(Path.Combine(dir, "package.json"))) { errors.Add(folder + ": the folder has no package.json."); continue; }
            Package p;
            try { p = Package.FromFolder(dir, PackageSource.Embedded); }
            catch (PackageJsonException ex) { errors.Add(folder + ": package.json is not valid JSON - " + ex.Message); continue; }
            catch (Exception ex) { errors.Add(folder + ": " + ex.Message); continue; }
            if (p.Id != folder) errors.Add(folder + ": the folder has the id \"" + p.Id + "\" in its package.json; a package folder has the name of its id.");
            // Unreadable above has walked every keyword and form Check reads, so Check meets none it cannot
            // read here (check.ps1 -All holds that: a keyword it does not know is a sentence and 2, with packages and without)
            if (schema != null)
                foreach (string e in schema.Errors(p.Manifest)) errors.Add(folder + ": the JSON schema refuses it - " + e);
            // code only in the packages that are code, in their "driver" folder; data packages carry none.
            // The code is there: the build compiles driver\**\*.cs, so an empty driver folder was a code package without
            // its code that passed
            string driver = Path.Combine(dir, "driver");
            bool code = Directory.Exists(driver);
            if (PackageTypes.IsCode(p.Type) && !code) errors.Add(p.Id + ": " + PackageValidator.WithArticle(p.Type) + " package keeps its code in a \"driver\" folder, and it has none.");
            else if (PackageTypes.IsCode(p.Type) && Directory.GetFiles(driver, "*.cs", SearchOption.AllDirectories).Length == 0)
                errors.Add(p.Id + ": the \"driver\" folder of " + PackageValidator.WithArticle(p.Type) + " package has no code (no .cs file).");
            if (!PackageTypes.IsCode(p.Type) && p.Type.Length > 0 && code) errors.Add(p.Id + ": " + PackageValidator.WithArticle(p.Type) + " package is data only; it cannot have a \"driver\" folder.");
            // no other folder: the build embeds a package's top-level files only and the app reads
            // those (Package.FromFolder), so a picture in a subfolder was left behind without a word
            foreach (string sub in Directory.GetDirectories(dir))
                if (!string.Equals(Path.GetFileName(sub), "driver", StringComparison.Ordinal))
                    errors.Add(p.Id + ": \"" + Path.GetFileName(sub) + "\" is a folder; a package keeps its files next to package.json (and a driver's code in \"driver\").");
            // the other files of a package are its data: plain names, each one its package.json names.
            // The build embeds every top-level file of a package and an export carries it: a forgotten photo.png or notes.txt
            // went into the exe and on to everyone, and nothing refused it. Named by its exact name: the app finds a built-in
            // package's file among the exe's resources, where "Logo.png" is not "logo.png"
            List<string> named = Package.NamedFiles(p.Manifest);
            foreach (string f in Directory.GetFiles(dir))
            {
                string name = Path.GetFileName(f);
                if (!Package.IsPlainFileName(name)) { errors.Add(p.Id + ": \"" + name + "\" is not a plain file name."); continue; }
                if (string.Equals(name, "package.json", StringComparison.OrdinalIgnoreCase))
                {
                    if (name != "package.json") errors.Add(p.Id + ": its package.json is called \"" + name + "\" - the app finds a built-in package by \"package.json\", in small letters.");
                    continue;
                }
                string asNamed = named.Find(x => string.Equals(x, name, StringComparison.OrdinalIgnoreCase));
                if (asNamed == null) errors.Add(p.Id + ": \"" + name + "\" is a file nothing in package.json names (a package keeps package.json and the pictures or drawings its zones name).");
                else if (asNamed != name) errors.Add(p.Id + ": package.json names \"" + asNamed + "\", and the file is \"" + name + "\" - the app finds a built-in package's file by its exact name.");
            }
            packages.Add(p);
        }
        errors.AddRange(PackageValidator.ValidateAll(packages));
        foreach (string e in errors) Console.WriteLine("PACKAGE ERROR  " + e);
        Console.WriteLine(errors.Count == 0 ? "PACKAGES OK (" + packages.Count + ")" : "PACKAGES BROKEN (" + errors.Count + " problem(s))");
        return errors.Count == 0 ? 0 : 1;
    }

    /// <summary>
    /// The words the rules take, each list on a line: the package types (PackageTypes.All) and every
    /// word list of the validator (its static string[] fields - most of them private, so they are read by reflection:
    /// this file is compiled with the validator). The build compared the schema with the validator's source text until
    /// then, through a pattern that could not read the package types, written as constants.
    /// </summary>
    static int WordLists()
    {
        Console.WriteLine("PackageTypes: " + string.Join(", ", PackageTypes.All));
        foreach (FieldInfo f in typeof(PackageValidator).GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
            if (f.FieldType == typeof(string[]) && f.IsInitOnly) Console.WriteLine(f.Name + ": " + string.Join(", ", (string[])f.GetValue(null)));
        return 0;
    }
}

/// <summary>
/// The JSON schema of the packages (JSON Schema draft-07), read as an editor reads it - for the
/// keywords docs\schemas\package.schema.json uses, over the values PackageJson parses (objects, lists, doubles, texts,
/// true / false, null). A keyword it does not know stops it - Unreadable says so before any package is checked
/// -: a schema that grows one is not checked half. Its patterns are read as ECMAScript reads them
/// (Ecma).
/// The schema's first line said it "describes the same rules" as the checker, and no one had checked it against a
/// single package: it accepted a device package without "requires", a "print" on a matrix, candidateLeds past 0xFFFF
/// and a generic package with boards, all of which the rules refuse.
/// </summary>
sealed class SchemaCheck
{
    static readonly HashSet<string> Known = new HashSet<string>(StringComparer.Ordinal)
    {
        "$schema", "title", "description", "definitions", "$ref", "type", "enum", "const", "pattern", "minLength", "maxLength",
        "minimum", "maximum", "exclusiveMinimum", "items", "minItems", "maxItems", "required", "properties", "patternProperties",
        "additionalProperties", "propertyNames", "minProperties", "maxProperties", "dependencies", "allOf", "anyOf", "oneOf", "not", "if", "then"
    };

    readonly Dictionary<string, object> _root;

    public SchemaCheck(Dictionary<string, object> root) { _root = root; }

    /// <summary>
    /// What of the schema this checker cannot read - a keyword or a type it does not know, a
    /// keyword's value in another form than draft-07 gives it (a "type" list, a "dependencies" schema), a $ref it cannot
    /// follow, a pattern .NET cannot read - as a sentence; null when it reads all of it. Main asks before any package:
    /// Check threw at such a place in the middle of a package, and the build ended with a stack trace and the exit code
    /// -532462766 instead of a sentence and 2.
    /// </summary>
    public string Unreadable()
    {
        try { Walk(_root, ""); return null; }
        catch (InvalidOperationException ex) { return ex.Message; }
    }

    void Walk(object schemaValue, string at)
    {
        if (schemaValue is bool) return;
        var s = schemaValue as Dictionary<string, object>;
        if (s == null) throw new InvalidOperationException("the schema at " + Where(at) + " is neither an object nor true / false");
        foreach (KeyValuePair<string, object> kv in s)
        {
            string k = kv.Key, place = at + "/" + kv.Key;
            object v = kv.Value;
            if (!Known.Contains(k)) throw new InvalidOperationException("SchemaCheck does not know the keyword \"" + k + "\" (at " + Where(at) + ")");
            switch (k)
            {
                case "$ref": Resolve(v as string); break;
                case "type": if (!(v is string)) throw Unread(place, "the name of one type"); IsType(null, (string)v); break;   // IsType throws for a type it does not know
                case "enum": if (!(v is List<object>)) throw Unread(place, "a list"); break;
                case "required": if (!Names(v)) throw Unread(place, "a list of names"); break;
                case "pattern": if (!(v is string)) throw Unread(place, "a text"); Pattern((string)v, place); break;
                case "minLength": case "maxLength": case "minimum": case "maximum": case "exclusiveMinimum": case "minItems": case "maxItems": case "minProperties": case "maxProperties":
                    if (!(v is double)) throw Unread(place, "a number");
                    break;
                case "items":
                    if (v is List<object>) foreach (object sub in (List<object>)v) Walk(sub, place);
                    else Walk(v, place);
                    break;
                case "properties": case "patternProperties": case "definitions":
                    {
                        var d = v as Dictionary<string, object>;
                        if (d == null) throw Unread(place, "an object of schemas");
                        foreach (KeyValuePair<string, object> e in d)
                        {
                            if (k == "patternProperties") Pattern(e.Key, place);
                            Walk(e.Value, place + "/" + e.Key);
                        }
                        break;
                    }
                case "additionalProperties": case "propertyNames": case "not": case "if": case "then": Walk(v, place); break;
                case "allOf": case "anyOf": case "oneOf":
                    {
                        var l = v as List<object>;
                        if (l == null) throw Unread(place, "a list of schemas");
                        foreach (object sub in l) Walk(sub, place);
                        break;
                    }
                case "dependencies":
                    {
                        var d = v as Dictionary<string, object>;
                        if (d == null) throw Unread(place, "an object");
                        foreach (KeyValuePair<string, object> e in d) if (!Names(e.Value)) throw Unread(place + "/" + e.Key, "a list of names (a schema there is not read)");
                        break;
                    }
                // "$schema", "title", "description" and "const" take a value of any form
            }
        }
    }

    static bool Names(object v)
    {
        var l = v as List<object>;
        if (l == null) return false;
        foreach (object o in l) if (!(o is string)) return false;
        return true;
    }

    static void Pattern(string pattern, string at)
    {
        try { new System.Text.RegularExpressions.Regex(Ecma(pattern)); }
        catch (ArgumentException ex) { throw new InvalidOperationException("the pattern at " + at + " cannot be read: " + ex.Message); }
    }

    static InvalidOperationException Unread(string at, string what) { return new InvalidOperationException("the value at " + at + " is not " + what + ", as this checker reads the schema"); }

    /// <summary>
    /// A pattern of the schema as ECMAScript - the language JSON Schema's patterns are written in -
    /// reads it: its "$" is the end of the text, where .NET's is the end or before a line break at the end, so an id with
    /// a line break after it passed the schema here though an editor refuses it. Each "$" outside a character class
    /// becomes .NET's end of text, "\z".
    /// </summary>
    static string Ecma(string pattern)
    {
        var sb = new System.Text.StringBuilder();
        bool inClass = false;
        for (int i = 0; i < pattern.Length; i++)
        {
            char c = pattern[i];
            if (c == '\\' && i + 1 < pattern.Length) { sb.Append(c).Append(pattern[++i]); continue; }
            if (c == '[') inClass = true;
            else if (c == ']') inClass = false;
            if (c == '$' && !inClass) sb.Append("\\z");
            else sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>Where value breaks the schema ("/zones/0/type: not one of ..."), each once; empty = it keeps it.</summary>
    public List<string> Errors(object value)
    {
        var errors = new List<string>();
        Check(_root, value, "", errors);
        return errors;
    }

    bool Valid(object schema, object value, string at)
    {
        var errors = new List<string>();
        Check(schema, value, at, errors);
        return errors.Count == 0;
    }

    void Check(object schemaValue, object v, string at, List<string> errors)
    {
        if (schemaValue is bool) { if (!(bool)schemaValue) errors.Add(Where(at) + ": nothing may be here"); return; }
        var s = schemaValue as Dictionary<string, object>;
        if (s == null) throw new InvalidOperationException("the schema at " + Where(at) + " is neither an object nor true / false");
        foreach (string k in s.Keys) if (!Known.Contains(k)) throw new InvalidOperationException("SchemaCheck does not know the keyword \"" + k + "\" (at " + Where(at) + ")");
        object o;
        // draft-07: a $ref stands for the whole schema, its neighbours are left out
        if (s.TryGetValue("$ref", out o)) { Check(Resolve(o as string), v, at, errors); return; }
        if (s.TryGetValue("type", out o) && !IsType(v, o as string)) { errors.Add(Where(at) + ": not " + WithArticle(o as string)); return; }
        if (s.TryGetValue("enum", out o))
        {
            bool found = false;
            foreach (object x in (List<object>)o) if (Same(x, v)) found = true;
            if (!found) errors.Add(Where(at) + ": " + Show(v) + " is not one of " + Show(o));
        }
        if (s.TryGetValue("const", out o) && !Same(o, v)) errors.Add(Where(at) + ": " + Show(v) + " is not " + Show(o));

        // a bound of the schema in a sentence goes through Show, in the invariant culture: joined
        // as it was (a boxed double), it took the system's culture - "below 0,25" on a Turkish Windows beside the rules'
        // "0.25..1"
        string text = v as string;
        if (text != null)
        {
            if (s.TryGetValue("minLength", out o) && text.Length < (double)o) errors.Add(Where(at) + ": shorter than " + Show(o));
            if (s.TryGetValue("maxLength", out o) && text.Length > (double)o) errors.Add(Where(at) + ": longer than " + Show(o));
            if (s.TryGetValue("pattern", out o) && !System.Text.RegularExpressions.Regex.IsMatch(text, Ecma((string)o))) errors.Add(Where(at) + ": " + Show(v) + " does not match " + o);
        }
        if (v is double)
        {
            double n = (double)v;
            if (s.TryGetValue("minimum", out o) && n < (double)o) errors.Add(Where(at) + ": below " + Show(o));
            if (s.TryGetValue("maximum", out o) && n > (double)o) errors.Add(Where(at) + ": above " + Show(o));
            if (s.TryGetValue("exclusiveMinimum", out o) && n <= (double)o) errors.Add(Where(at) + ": not above " + Show(o));
        }
        var list = v as List<object>;
        if (list != null)
        {
            if (s.TryGetValue("minItems", out o) && list.Count < (double)o) errors.Add(Where(at) + ": fewer than " + Show(o) + " items");
            if (s.TryGetValue("maxItems", out o) && list.Count > (double)o) errors.Add(Where(at) + ": more than " + Show(o) + " items");
            if (s.TryGetValue("items", out o))
            {
                var tuple = o as List<object>;   // a list of schemas: one for each place
                for (int i = 0; i < list.Count; i++)
                    if (tuple == null) Check(o, list[i], at + "/" + i, errors);
                    else if (i < tuple.Count) Check(tuple[i], list[i], at + "/" + i, errors);
            }
        }
        var obj = v as Dictionary<string, object>;
        if (obj != null)
        {
            if (s.TryGetValue("required", out o))
                foreach (object r in (List<object>)o) if (!obj.ContainsKey((string)r)) errors.Add(Where(at) + ": \"" + r + "\" is missing");
            if (s.TryGetValue("minProperties", out o) && obj.Count < (double)o) errors.Add(Where(at) + ": fewer than " + Show(o) + " entries");
            if (s.TryGetValue("maxProperties", out o) && obj.Count > (double)o) errors.Add(Where(at) + ": more than " + Show(o) + " entries");
            var props = s.TryGetValue("properties", out o) ? (Dictionary<string, object>)o : null;
            var patterns = s.TryGetValue("patternProperties", out o) ? (Dictionary<string, object>)o : null;
            object additional = s.TryGetValue("additionalProperties", out o) ? o : null;
            object names = s.TryGetValue("propertyNames", out o) ? o : null;
            foreach (KeyValuePair<string, object> kv in obj)
            {
                string place = at + "/" + kv.Key;
                if (names != null) Check(names, kv.Key, place + " (the name)", errors);
                bool matched = false;
                object ps;
                if (props != null && props.TryGetValue(kv.Key, out ps)) { matched = true; Check(ps, kv.Value, place, errors); }
                if (patterns != null)
                    foreach (KeyValuePair<string, object> pp in patterns)
                        if (System.Text.RegularExpressions.Regex.IsMatch(kv.Key, Ecma(pp.Key))) { matched = true; Check(pp.Value, kv.Value, place, errors); }
                if (!matched && additional != null) Check(additional, kv.Value, place, errors);
            }
            if (s.TryGetValue("dependencies", out o))
                foreach (KeyValuePair<string, object> d in (Dictionary<string, object>)o)
                    if (obj.ContainsKey(d.Key))
                        foreach (object r in (List<object>)d.Value) if (!obj.ContainsKey((string)r)) errors.Add(Where(at) + ": \"" + d.Key + "\" needs \"" + r + "\"");
        }

        if (s.TryGetValue("allOf", out o)) foreach (object sub in (List<object>)o) Check(sub, v, at, errors);
        if (s.TryGetValue("anyOf", out o))
        {
            bool any = false;
            foreach (object sub in (List<object>)o) if (Valid(sub, v, at)) any = true;
            if (!any) errors.Add(Where(at) + ": none of the forms it may take (anyOf)");
        }
        if (s.TryGetValue("oneOf", out o))
        {
            int count = 0;
            foreach (object sub in (List<object>)o) if (Valid(sub, v, at)) count++;
            if (count != 1) errors.Add(Where(at) + ": " + (count == 0 ? "none" : count.ToString(System.Globalization.CultureInfo.InvariantCulture)) + " of the forms it may take (oneOf: exactly one)");
        }
        if (s.TryGetValue("not", out o) && Valid(o, v, at)) errors.Add(Where(at) + ": a form it may not take (not)");
        if (s.TryGetValue("if", out o) && Valid(o, v, at))
        {
            object then;
            if (s.TryGetValue("then", out then)) Check(then, v, at, errors);
        }
    }

    object Resolve(string reference)
    {
        const string prefix = "#/definitions/";
        object d;
        // a schema without "definitions" says so too, rather than ending with a NullReferenceException
        Dictionary<string, object> definitions = PackageJson.GetObject(_root, "definitions");
        if (reference == null || !reference.StartsWith(prefix, StringComparison.Ordinal) || definitions == null || !definitions.TryGetValue(reference.Substring(prefix.Length), out d))
            throw new InvalidOperationException("SchemaCheck cannot follow \"" + reference + "\"");
        return d;
    }

    static bool IsType(object v, string type)
    {
        switch (type)
        {
            case "object": return v is Dictionary<string, object>;
            case "array": return v is List<object>;
            case "string": return v is string;
            case "number": return v is double;
            case "integer": return v is double && Math.Floor((double)v) == (double)v;
            case "boolean": return v is bool;
            case "null": return v == null;
        }
        throw new InvalidOperationException("SchemaCheck does not know the type \"" + type + "\"");
    }

    static bool Same(object a, object b)
    {
        if (a == null || b == null) return a == null && b == null;
        if (a is double && b is double) return (double)a == (double)b;
        var la = a as List<object>; var lb = b as List<object>;
        if (la != null || lb != null)
        {
            if (la == null || lb == null || la.Count != lb.Count) return false;
            for (int i = 0; i < la.Count; i++) if (!Same(la[i], lb[i])) return false;
            return true;
        }
        var da = a as Dictionary<string, object>; var db = b as Dictionary<string, object>;
        if (da != null || db != null)
        {
            if (da == null || db == null || da.Count != db.Count) return false;
            foreach (KeyValuePair<string, object> kv in da) { object x; if (!db.TryGetValue(kv.Key, out x) || !Same(kv.Value, x)) return false; }
            return true;
        }
        return a.Equals(b);
    }

    static string Where(string at) { return at.Length == 0 ? "the package" : at; }

    static string WithArticle(string type) { return (type == "object" || type == "array" || type == "integer" ? "an " : "a ") + type; }

    static string Show(object v)
    {
        if (v is string) return "\"" + v + "\"";
        var list = v as List<object>;
        if (list != null) { var parts = new List<string>(); foreach (object x in list) parts.Add(Show(x)); return "[" + string.Join(", ", parts.ToArray()) + "]"; }
        return v == null ? "null" : Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture);
    }
}
