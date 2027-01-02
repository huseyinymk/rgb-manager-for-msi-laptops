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

// The dead-code scan of build\check.ps1 -All ("a dead-code scan in the build"). It reads the C#
// sources of the app (src and the packages' drivers) and of the tools (every C# file under tools\: the self-tests and
// checkers as their scripts compile them, any other file as an exe of its own), and fails on a member nothing uses: a
// method, a property, a field, a constant or an event that is private (written so, or with no access word) or
// internal - in a tool also public: a tool is an exe nothing else compiles against - whose name appears nowhere else
// where it could be reached: the file (a private member; every file of the class for a partial one), the assembly (an
// internal one), the tool and the app (a tool's public one: an interface of the app it implements names it). A name
// inside a string ("GetMethod(\"Name\")") counts as a use anywhere: the self-tests reach members by reflection. It fails
// as well on a file of tools\, docs\ or build\ that no other file of the repository names (UnnamedFiles: no script runs
// it, no guide sends anyone to it).
// Also:
// - a field of a class that is only ever assigned ("X = ...", ".X = ..." - a declaration's initializer too) is dead: a
//   write is no use. The scan counted every appearance of the name, so its own Source.Path and Assembly.Tool, set and
//   never read, passed it; and the compiler's CS0414 reports a private field only when all it is given are constants
//   (measured with csc 4.8: "_constOnly = 5" is reported, "_paramOnly = p" and "_newOnly = new object()" are not);
// - a public member of a type that is not public itself (or of a type nested in one) is no contract: it is looked at as
//   an internal one;
// - a member that could be private is refused too ("private"): an internal one - a public one of a
//   non-public type, a tool's public one - whose name appears only inside its own type's body (every part of a partial
//   one). The loop self-test's FakeHub.KlcCommit / AlcCommit were public and used by FakeHub alone.
//
// What it cannot see, and so leaves alone: members written public or protected in public types of the app (the
// engine's contract, the drivers' and the tests' ways in), overrides and interface members, a public method, property
// or event of a class with a base list (it may implement an interface, one of .NET's included: IDisposable.Dispose), a
// member of an enum, the fields of a [StructLayout] type (Windows reads them), one overload of several (the name is used
// once the others are), whole types and parameters. A field only ever assigned is not refused when it is a struct's
// (Windows reads the fields of a structure handed to it) or a timer's (its type's name ends in "Timer": the field keeps
// it from being collected); a property only ever set is not refused (its setter may do more than keep the value). A
// field that code only writes and something reads by reflection alone - a serializer - would be refused wrongly: the
// app's settings and profiles, which its own JSON writer (Json.cs) saves, are public types of the app, whose members the scan
// leaves alone. A name used for something else where it is looked for - a local of the same name, another class's
// member, the same word in any string - hides a dead member too: the scan counts names, not bindings. The compiler's
// own warnings (WarningsAsErrors in Directory.Build.props) see private fields and local variables it misses that way,
// not the fields of other access. A file named only in a comment counts as
// named. There is no designer and no XAML: every control and handler is wired in code, where its name is seen.
//
//   dead-code <repository folder>   exit code 0 = nothing unused, 1 = something is (each a DEAD or an OWN line), 2 = it
//   could not run
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

static class DeadCodeScan
{
    /// <summary>
    /// A source file: its path from the repository, its code with comments and strings blanked (lines kept), where each
    /// identifier appears (At: its places in Code, in order) and how often it is assigned to (Writes: "X = ...", not
    /// "X == ..." or "X => ...").
    /// </summary>
    sealed class Source
    {
        public string Rel;
        public string Code;
        public readonly Dictionary<string, List<int>> At = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        public readonly Dictionary<string, int> Writes = new Dictionary<string, int>(StringComparer.Ordinal);
        public readonly List<string> Strings = new List<string>();

        public int Count(string name) { List<int> l; return At.TryGetValue(name, out l) ? l.Count : 0; }
        public int WritesOf(string name) { int n; return Writes.TryGetValue(name, out n) ? n : 0; }

        /// <summary>How often the name appears in Code between from and to (both included).</summary>
        public int CountIn(string name, int from, int to)
        {
            List<int> l;
            if (!At.TryGetValue(name, out l)) return 0;
            int n = 0;
            foreach (int i in l) if (i >= from && i <= to) n++;
            return n;
        }
    }

    /// <summary>A member the scan looks at: the type it is declared in, where its declaration starts (At), a field's type (the last word of its name: TypeWord) and whether it has an initializer (Assigned).</summary>
    sealed class Member
    {
        public Source File;
        public Scope Type;
        public int Line, At;
        public string Name, Kind, Access, TypeWord;
        public bool Assigned;
    }

    /// <summary>An assembly: its name ("the app", or a tool's) and its files.</summary>
    sealed class Assembly
    {
        public string Name;
        public readonly List<Source> Files = new List<Source>();
    }

    static readonly HashSet<string> Keywords = new HashSet<string>(StringComparer.Ordinal)
    {
        "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked", "class", "const", "continue",
        "decimal", "default", "delegate", "do", "double", "else", "enum", "event", "explicit", "extern", "false", "finally",
        "fixed", "float", "for", "foreach", "goto", "if", "implicit", "in", "int", "interface", "internal", "is", "lock",
        "long", "namespace", "new", "null", "object", "operator", "out", "override", "params", "private", "protected",
        "public", "readonly", "ref", "return", "sbyte", "sealed", "short", "sizeof", "stackalloc", "static", "string",
        "struct", "switch", "this", "throw", "true", "try", "typeof", "uint", "ulong", "unchecked", "unsafe", "ushort",
        "using", "virtual", "void", "volatile", "while", "get", "set", "value", "add", "remove", "partial", "var", "where"
    };

    static int Main(string[] args)
    {
        if (args.Length < 1 || !Directory.Exists(args[0])) { Console.WriteLine("usage: dead-code <repository folder>"); return 2; }
        try { return Scan(args[0]); }
        catch (Exception ex) { Console.WriteLine("the dead-code scan could not run: " + ex.Message); return 2; }   // a file it expects is missing, say
    }

    static int Scan(string repository)
    {
        string root = Path.GetFullPath(repository).TrimEnd('\\');
        var sources = new Dictionary<string, Source>(StringComparer.OrdinalIgnoreCase);
        Func<string, Source> read = delegate(string path)
        {
            Source s;
            if (!sources.TryGetValue(path, out s)) { s = Read(root, path); sources[path] = s; }
            return s;
        };
        Func<string, string, IEnumerable<string>> files = delegate(string dir, string pattern)
        {
            string d = Path.Combine(root, dir);
            return Directory.Exists(d) ? Directory.GetFiles(d, pattern, SearchOption.AllDirectories) : new string[0];
        };

        // the assemblies as the build and the tools' scripts make them (build.ps1, tools\*.ps1, check.ps1)
        var app = new Assembly(); app.Name = "the app";
        foreach (string f in files("src", "*.cs")) app.Files.Add(read(f));
        foreach (string d in Directory.GetDirectories(Path.Combine(root, "packages")))
            if (Directory.Exists(Path.Combine(d, "driver")))
                foreach (string f in Directory.GetFiles(Path.Combine(d, "driver"), "*.cs", SearchOption.AllDirectories)) app.Files.Add(read(f));
        var tools = new List<Assembly>();
        Action<string, string[]> tool = delegate(string name, string[] parts)
        {
            var a = new Assembly(); a.Name = name;
            foreach (string p in parts)
            {
                if (p.EndsWith("\\", StringComparison.Ordinal)) { foreach (string f in files(p.TrimEnd('\\'), "*.cs")) a.Files.Add(read(f)); }
                else a.Files.Add(read(Path.Combine(root, p)));
            }
            tools.Add(a);
        };
        tool("loop-selftest", new[] { @"tools\loop-selftest.cs", @"tools\reference-machine.cs", @"tools\selftest-shared.cs", @"docs\guides\" });
        tool("effect-selftest", new[] { @"tools\effect-selftest.cs", @"tools\reference-machine.cs", @"tools\selftest-shared.cs" });
        tool("golden-trace", new[] { @"tools\golden-trace.cs", @"tools\reference-machine.cs" });
        tool("package-check", new[] { @"tools\package-check.cs" });
        tool("dead-code", new[] { @"tools\dead-code.cs" });
        // every other C# file under tools\ is scanned too, each as an exe of its own - as the
        // alc-recovery tools are compiled, one file each (their README.md). The scan saw the list above alone, so those
        // three and any new tool were never looked at. A file that belongs to a tool of the list must be added to its
        // list: scanned alone, the members that tool uses are found dead - which is how the scan says so.
        var listed = new HashSet<Source>();
        foreach (Assembly a in tools) foreach (Source s in a.Files) listed.Add(s);
        foreach (string f in files("tools", "*.cs"))
        {
            if (listed.Contains(read(f))) continue;
            tool(Path.GetFileNameWithoutExtension(f), new[] { f.Substring(root.Length + 1) });
        }

        // a name inside a string anywhere: a use by reflection
        var strings = new HashSet<string>(StringComparer.Ordinal);
        foreach (Source s in sources.Values) foreach (string t in s.Strings) strings.Add(t);

        var members = new List<Member>();
        foreach (Source s in sources.Values) members.AddRange(Declarations(s));
        // every part of a partial type, by its name (its parts may be in several files)
        var partsOf = new Dictionary<string, List<Scope>>(StringComparer.Ordinal);
        foreach (Member m in members)
            if (m.Type.Partial)
            {
                List<Scope> l;
                if (!partsOf.TryGetValue(m.Type.Name, out l)) { l = new List<Scope>(); partsOf[m.Type.Name] = l; }
                if (!l.Contains(m.Type)) l.Add(m.Type);
            }

        // how often each name is declared in each file (a declaration is no use), and how often with an initializer
        // (that one appearance is a write, not a read)
        var declared = new Dictionary<Source, Dictionary<string, int>>();
        var declaredAssigned = new Dictionary<Source, Dictionary<string, int>>();
        foreach (Member m in members)
        {
            Bump(declared, m.File, m.Name);
            if (m.Assigned) Bump(declaredAssigned, m.File, m.Name);
        }
        var found = new List<KeyValuePair<Member, string>>();   // a member and what is wrong with it
        int looked = 0;
        foreach (Member m in members)
        {
            // the assemblies the member's file is compiled into
            var owners = new List<Assembly>();
            if (app.Files.Contains(m.File)) owners.Add(app);
            foreach (Assembly a in tools) if (a.Files.Contains(m.File)) owners.Add(a);
            if (owners.Count == 0) continue;
            bool inTool = !owners.Contains(app);
            // a public member of a type that is not public itself - or of a type nested in one - is no
            // contract: nothing outside the assembly reaches it but by reflection, which the strings show
            string access = m.Access == "public" && !m.Type.Open ? "internal" : m.Access;
            if (access == "public" && !inTool) continue;   // the app's contract
            // a public method, property or event in a class with a base list may implement an interface - one of
            // .NET's (IDisposable.Dispose) too, whose name the sources never write: left alone; its fields and constants
            // are looked at
            if (m.Access == "public" && m.Type.Bases && (m.Kind == "method" || m.Kind == "property" || m.Kind == "event")) continue;
            looked++;
            if (strings.Contains(m.Name)) continue;           // reached by reflection
            var where = new List<Source>();
            if (access == "private") { foreach (Scope part in PartsOf(m, partsOf)) if (!where.Contains(part.File)) where.Add(part.File); }
            else
            {
                foreach (Assembly a in owners) foreach (Source f in a.Files) if (!where.Contains(f)) where.Add(f);
                // a tool's public member: an interface of the app it implements names it, or a member of the app whose name
                // it is bound by (the loop self-test's InstallRecorder: Delegate.CreateDelegate by the names of the fields of
                // the app's install steps)
                if (m.Access == "public" && inTool) foreach (Source f in app.Files) if (!where.Contains(f)) where.Add(f);
            }
            // uses: every appearance but the declarations; reads: the appearances that are not assigned to
            int uses = 0, reads = 0;
            foreach (Source f in where)
            {
                int n = f.Count(m.Name), d = Get(declared, f, m.Name), da = Get(declaredAssigned, f, m.Name);
                uses += n - d;
                reads += n - f.WritesOf(m.Name) - (d - da);
            }
            string kind = m.Kind + " (" + (access == m.Access ? access : "public, in a type that is not") + (inTool ? ", " + owners[0].Name : "") + ")";
            if (uses <= 0) { found.Add(new KeyValuePair<Member, string>(m, "DEAD  " + m.File.Rel + ":" + m.Line + " " + kind + " " + m.Name + ": nothing uses it")); continue; }
            // a field of a class that is only ever assigned is dead too. Not a struct's: Windows reads
            // the fields of a structure handed to it (a size field only the code sets), [StructLayout] or not. Nor a timer's
            // (a type whose name ends in "Timer"): a System.Threading.Timer nothing refers to is collected before it fires -
            // the field that keeps it is its one use (RgbAppContext._startupReportTimer)
            if (m.Kind == "field" && m.Type.Kind == "class" && reads <= 0 && !m.TypeWord.EndsWith("Timer", StringComparison.Ordinal))
            {
                found.Add(new KeyValuePair<Member, string>(m, "DEAD  " + m.File.Rel + ":" + m.Line + " " + kind + " " + m.Name + ": only assigned, never read"));
                continue;
            }
            // not private, and used only inside its own type (every part of it): it could
            // be private. The appearances inside the type's body, less the declarations there, are all its uses
            if (access != "private")
            {
                int inside = 0;
                foreach (Scope part in PartsOf(m, partsOf))
                {
                    inside += part.File.CountIn(m.Name, part.Start, part.End);
                    foreach (Member o in members) if (o.File == part.File && o.Name == m.Name && o.At >= part.Start && o.At <= part.End) inside--;
                }
                if (inside >= uses) found.Add(new KeyValuePair<Member, string>(m, "OWN   " + m.File.Rel + ":" + m.Line + " " + kind + " " + m.Name + ": used only inside " + m.Type.Name + " - make it private"));
            }
        }
        found.Sort(delegate(KeyValuePair<Member, string> x, KeyValuePair<Member, string> y) { int c = string.Compare(x.Key.File.Rel, y.Key.File.Rel, StringComparison.OrdinalIgnoreCase); return c != 0 ? c : x.Key.Line.CompareTo(y.Key.Line); });
        int failed = 0;
        foreach (KeyValuePair<Member, string> f in found)
        {
            Console.WriteLine(f.Value);
            failed++;
        }
        int fileCount = UnnamedFiles(root, ref failed);
        Console.WriteLine(failed == 0
            ? "NO DEAD CODE (" + looked + " members of " + sources.Count + " files, " + fileCount + " files of tools, docs and build looked at)"
            : "DEAD CODE: " + failed + " finding(s) (" + looked + " members, " + fileCount + " files looked at)");
        return failed == 0 ? 0 : 1;
    }

    /// <summary>The body of the member's type: every part of a partial one.</summary>
    static List<Scope> PartsOf(Member m, Dictionary<string, List<Scope>> partsOf)
    {
        List<Scope> parts;
        if (m.Type.Partial && partsOf.TryGetValue(m.Type.Name, out parts)) return parts;
        return new List<Scope> { m.Type };
    }

    static void Bump(Dictionary<Source, Dictionary<string, int>> table, Source f, string name)
    {
        Dictionary<string, int> d;
        if (!table.TryGetValue(f, out d)) { d = new Dictionary<string, int>(StringComparer.Ordinal); table[f] = d; }
        int k; d.TryGetValue(name, out k); d[name] = k + 1;
    }

    static int Get(Dictionary<Source, Dictionary<string, int>> table, Source f, string name)
    {
        Dictionary<string, int> d; int k;
        return table.TryGetValue(f, out d) && d.TryGetValue(name, out k) ? k : 0;
    }

    /// <summary>
    /// The files of tools\, docs\ and build\ that nothing names: each must be named by another file of the repository - a
    /// script that runs it, a guide that sends the reader to it, a snippet marker. A name several of these files share
    /// (README.md) counts from a file of its own folder (a relative link) or with its folder ("alc-recovery/README.md");
    /// a package's package.json is its folder's (the build reads every package folder). Returns the files looked at.
    /// </summary>
    static int UnnamedFiles(string root, ref int failed)
    {
        var scanned = new List<string>();
        foreach (string dir in new[] { "tools", "docs", "build" })
        {
            string d = System.IO.Path.Combine(root, dir);
            if (Directory.Exists(d)) scanned.AddRange(Directory.GetFiles(d, "*", SearchOption.AllDirectories));
        }
        var texts = new List<KeyValuePair<string, string>>();
        foreach (string dir in new[] { "src", "packages", "tools", "docs", "build", "tests", "languages" })
        {
            string d = System.IO.Path.Combine(root, dir);
            if (!Directory.Exists(d)) continue;
            foreach (string f in Directory.GetFiles(d, "*", SearchOption.AllDirectories))
                if (IsText(f)) texts.Add(new KeyValuePair<string, string>(f, File.ReadAllText(f)));
        }
        foreach (string f in Directory.GetFiles(root, "*.md")) texts.Add(new KeyValuePair<string, string>(f, File.ReadAllText(f)));
        var count = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (string f in scanned) { string n = System.IO.Path.GetFileName(f); int k; count.TryGetValue(n, out k); count[n] = k + 1; }
        foreach (string f in scanned)
        {
            string name = System.IO.Path.GetFileName(f);
            if (name.Equals("package.json", StringComparison.OrdinalIgnoreCase)) continue;
            string folder = System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(f));
            // case aside as Windows sets it aside in a file name - in no culture: on a Turkish Windows
            // IgnoreCase alone does not take "I" for the capital of "i" (build\check.ps1 -All refuses it without CultureInvariant)
            var bare = new Regex(@"(?<![\w.-])" + Regex.Escape(name) + @"(?![\w-])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            var withFolder = new Regex(Regex.Escape(folder) + @"[\\/]" + Regex.Escape(name) + @"(?![\w-])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            bool shared = count[name] > 1, named = false;
            foreach (KeyValuePair<string, string> t in texts)
            {
                if (string.Equals(t.Key, f, StringComparison.OrdinalIgnoreCase)) continue;
                bool sameFolder = string.Equals(System.IO.Path.GetDirectoryName(t.Key), System.IO.Path.GetDirectoryName(f), StringComparison.OrdinalIgnoreCase);
                if ((!shared || sameFolder) ? bare.IsMatch(t.Value) : withFolder.IsMatch(t.Value)) { named = true; break; }
            }
            if (!named) { Console.WriteLine("DEAD  " + f.Substring(root.Length + 1) + ": a file nothing names (no script runs it, no guide or file sends anyone to it)"); failed++; }
        }
        return scanned.Count;
    }

    static bool IsText(string f)
    {
        string e = System.IO.Path.GetExtension(f).ToLowerInvariant();
        return e == ".cs" || e == ".ps1" || e == ".md" || e == ".json" || e == ".txt" || e == ".manifest";
    }

    /// <summary>Reads a file: its code with comments, strings and characters blanked, its strings, its identifiers.</summary>
    static Source Read(string root, string path)
    {
        var s = new Source();
        s.Rel = path.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase) ? path.Substring(root.Length + 1) : path;
        string text = File.ReadAllText(path, Encoding.UTF8);
        var code = new StringBuilder(text.Length);
        int i = 0;
        while (i < text.Length)
        {
            char c = text[i];
            if (c == '/' && i + 1 < text.Length && text[i + 1] == '/') { while (i < text.Length && text[i] != '\n') { code.Append(' '); i++; } continue; }
            if (c == '/' && i + 1 < text.Length && text[i + 1] == '*')
            {
                code.Append("  "); i += 2;
                while (i < text.Length && !(text[i] == '*' && i + 1 < text.Length && text[i + 1] == '/')) { code.Append(text[i] == '\n' ? '\n' : ' '); i++; }
                if (i < text.Length) { code.Append("  "); i += 2; }
                continue;
            }
            if (c == '#' && LineStart(text, i)) { while (i < text.Length && text[i] != '\n') { code.Append(' '); i++; } continue; }
            if (c == '@' && i + 1 < text.Length && text[i + 1] == '"')
            {
                var lit = new StringBuilder();
                code.Append("  "); i += 2;
                while (i < text.Length)
                {
                    if (text[i] == '"' && i + 1 < text.Length && text[i + 1] == '"') { lit.Append('"'); code.Append("  "); i += 2; continue; }
                    if (text[i] == '"') { code.Append(' '); i++; break; }
                    lit.Append(text[i]); code.Append(text[i] == '\n' ? '\n' : ' '); i++;
                }
                s.Strings.Add(lit.ToString());
                continue;
            }
            if (c == '"' || c == '\'')
            {
                var lit = new StringBuilder();
                code.Append(' '); i++;
                while (i < text.Length && text[i] != c && text[i] != '\n')
                {
                    if (text[i] == '\\' && i + 1 < text.Length) { lit.Append(text[i + 1]); code.Append("  "); i += 2; continue; }
                    lit.Append(text[i]); code.Append(' '); i++;
                }
                if (i < text.Length && text[i] == c) { code.Append(' '); i++; }
                if (c == '"') s.Strings.Add(lit.ToString());
                continue;
            }
            code.Append(c); i++;
        }
        s.Code = code.ToString();
        foreach (Match m in Regex.Matches(s.Code, @"(?<![\w@])@?([A-Za-z_]\w*)"))
        {
            string n = m.Groups[1].Value;
            List<int> at;
            if (!s.At.TryGetValue(n, out at)) { at = new List<int>(); s.At[n] = at; }
            at.Add(m.Groups[1].Index);
            // assigned to: "=" follows (spaces between), not "==" or "=>"
            int j = m.Index + m.Length;
            while (j < s.Code.Length && (s.Code[j] == ' ' || s.Code[j] == '\t' || s.Code[j] == '\r' || s.Code[j] == '\n')) j++;
            if (j + 1 < s.Code.Length && s.Code[j] == '=' && s.Code[j + 1] != '=' && s.Code[j + 1] != '>') { int k; s.Writes.TryGetValue(n, out k); s.Writes[n] = k + 1; }
        }
        return s;
    }

    static bool LineStart(string text, int i)
    {
        for (int j = i - 1; j >= 0 && text[j] != '\n'; j--) if (text[j] != ' ' && text[j] != '\t') return false;
        return true;
    }

    /// <summary>
    /// The scope a brace opens: a namespace or a type (class, struct, interface, enum). A type's: its file, the places of
    /// its braces in the code (Start, End), and whether it is public all the way out (Open: public, in a public type or none).
    /// </summary>
    sealed class Scope
    {
        public string Kind, Name;
        public bool Partial, Layout, Bases, Open;
        public Source File;
        public int Start, End;
    }

    static readonly Regex TypeHeader = new Regex(@"(?:^|\s)(class|struct|interface|enum)\s+([A-Za-z_]\w*)");

    /// <summary>The members declared directly in a class or a struct of the file.</summary>
    static List<Member> Declarations(Source s)
    {
        var list = new List<Member>();
        string code = s.Code;
        var scopes = new Stack<Scope>();
        var header = new StringBuilder();
        int headerStart = 0;
        for (int i = 0; i < code.Length; i++)
        {
            char c = code[i];
            Scope top = scopes.Count > 0 ? scopes.Peek() : null;
            bool inType = top != null && (top.Kind == "class" || top.Kind == "struct");
            if (c == '{')
            {
                string h = header.ToString();
                Match t = TypeHeader.Match(StripAttributes(h));
                if (t.Success && !HasTopLevel(StripAttributes(h), '=') && !HasTopLevel(StripAttributes(h), '('))
                {
                    var sc = new Scope(); sc.Kind = t.Groups[1].Value; sc.Name = t.Groups[2].Value;
                    sc.File = s; sc.Start = i; sc.End = code.Length - 1;
                    sc.Open = Regex.IsMatch(StripAttributes(h), @"\bpublic\b") && (top == null || top.Kind == "namespace" || top.Open);
                    sc.Partial = Regex.IsMatch(h, @"\bpartial\b");
                    sc.Layout = h.Contains("StructLayout");
                    sc.Bases = Regex.IsMatch(StripAttributes(h), @"\b(?:class|struct)\s+[A-Za-z_]\w*(?:<[^>]*>)?\s*:");
                    scopes.Push(sc);
                    header.Clear(); headerStart = i + 1;
                    continue;
                }
                if (inType && HasTopLevel(StripAttributes(h), '='))
                {
                    // a field's initializer with a block ({ 1, 2 }, a lambda): the field goes on to its ";"
                    int end = SkipBlock(code, i);
                    header.Append(' ', end - i + 1);
                    i = end;
                    continue;
                }
                if (inType) Record(list, s, top, h, headerStart, true);
                if (top == null || top.Kind == "namespace" || inType || top.Kind == "interface" || top.Kind == "enum")
                {
                    if (!inType && Regex.IsMatch(h, @"\bnamespace\b")) { var ns = new Scope(); ns.Kind = "namespace"; scopes.Push(ns); header.Clear(); headerStart = i + 1; continue; }
                    // a member's body (or an interface's / enum's contents): skipped whole
                    int end = SkipBlock(code, i);
                    i = end;
                    header.Clear(); headerStart = i + 1;
                    continue;
                }
                i = SkipBlock(code, i);
                header.Clear(); headerStart = i + 1;
                continue;
            }
            if (c == '}') { if (scopes.Count > 0) scopes.Pop().End = i; header.Clear(); headerStart = i + 1; continue; }
            if (c == ';')
            {
                if (inType) Record(list, s, top, header.ToString(), headerStart, false);
                header.Clear(); headerStart = i + 1;
                continue;
            }
            if (header.Length == 0 && char.IsWhiteSpace(c)) { headerStart = i + 1; continue; }
            header.Append(c);
        }
        return list;
    }

    /// <summary>The index of the brace that closes the one at open.</summary>
    static int SkipBlock(string code, int open)
    {
        int depth = 0;
        for (int i = open; i < code.Length; i++)
        {
            if (code[i] == '{') depth++;
            else if (code[i] == '}') { depth--; if (depth == 0) return i; }
        }
        return code.Length - 1;
    }

    static string StripAttributes(string h)
    {
        string t = h.TrimStart();
        while (t.StartsWith("[", StringComparison.Ordinal))
        {
            int depth = 0, i = 0;
            for (; i < t.Length; i++)
            {
                if (t[i] == '[') depth++;
                else if (t[i] == ']') { depth--; if (depth == 0) break; }
            }
            t = i + 1 < t.Length ? t.Substring(i + 1).TrimStart() : "";
        }
        return t;
    }

    /// <summary>The character occurs outside brackets of every kind (the generic ones too).</summary>
    static bool HasTopLevel(string h, char what)
    {
        int depth = 0;
        for (int i = 0; i < h.Length; i++)
        {
            char c = h[i];
            if (c == what && depth == 0)
            {
                if (what == '=' && ((i + 1 < h.Length && h[i + 1] == '=') || (i > 0 && "=!<>".IndexOf(h[i - 1]) >= 0) || (i + 1 < h.Length && h[i + 1] == '>'))) continue;
                return true;
            }
            if (c == '(' || c == '[' || c == '<') depth++;
            else if ((c == ')' || c == ']' || c == '>') && depth > 0) depth--;
        }
        return false;
    }

    /// <summary>The member a header declares (a method, a property or an event with a body when block; else fields, constants, events, an extern or abstract method).</summary>
    static void Record(List<Member> list, Source s, Scope type, string header, int start, bool block)
    {
        if (type.Layout) return;   // Windows reads a [StructLayout] type's fields
        string h = StripAttributes(header).Trim();
        if (h.Length == 0) return;
        int line = LineOf(s.Code, start + (header.Length - header.TrimStart().Length));
        var words = new List<string>();
        foreach (Match w in Regex.Matches(h, @"[A-Za-z_]\w*")) words.Add(w.Value);
        if (words.Contains("override") || words.Contains("abstract") || words.Contains("virtual") || words.Contains("delegate") || words.Contains("operator")) return;
        string access = words.Contains("public") ? "public" : words.Contains("protected") ? "protected" : words.Contains("internal") ? "internal" : "private";
        if (access == "protected") return;
        int paren = IndexTopLevel(h, '(');
        int equals = IndexTopLevel(h, '=');
        if (paren >= 0 && (equals < 0 || paren < equals))
        {
            // a method, a constructor, an extern method
            string before = h.Substring(0, paren).TrimEnd();
            if (before.EndsWith(">", StringComparison.Ordinal)) { int lt = MatchingOpen(before); if (lt > 0) before = before.Substring(0, lt).TrimEnd(); }
            Match n = Regex.Match(before, @"([A-Za-z_]\w*)$");
            if (!n.Success) return;
            string name = n.Groups[1].Value;
            if (name == type.Name || before.Contains("~") || name == "Main" || Keywords.Contains(name)) return;
            if (before.Length > name.Length && before[before.Length - name.Length - 1] == '.') return;   // an interface's member, written out
            Add(list, s, type, line, start, name, "method", access, false, "");
            return;
        }
        if (block)
        {
            if (h.EndsWith("]", StringComparison.Ordinal)) return;   // an indexer
            Match n = Regex.Match(h, @"([A-Za-z_]\w*)\s*$");
            if (!n.Success || Keywords.Contains(n.Groups[1].Value)) return;
            string name = n.Groups[1].Value;
            if (h.Length > name.Length && h.TrimEnd()[h.TrimEnd().Length - name.Length - 1] == '.') return;
            Add(list, s, type, line, start, name, words.Contains("event") ? "event" : "property", access, false, "");
            return;
        }
        // fields, constants, event fields: each declarator's name (the first one's type, its last word, is theirs all)
        string kind = words.Contains("const") ? "constant" : words.Contains("event") ? "event" : "field";
        bool first = true;
        string typeWord = "";
        foreach (string part in SplitTopLevel(h))
        {
            string decl = part;
            int eq = IndexTopLevel(decl, '=');
            if (eq >= 0) decl = decl.Substring(0, eq);
            Match n = Regex.Match(decl.TrimEnd(), @"([A-Za-z_]\w*)$");
            if (first && n.Success)
            {
                Match tw = Regex.Match(decl.TrimEnd().Substring(0, n.Index), @"([A-Za-z_]\w*)\W*$");
                if (tw.Success) typeWord = tw.Groups[1].Value;
            }
            if (n.Success && !Keywords.Contains(n.Groups[1].Value) && (first || Regex.IsMatch(decl.Trim(), @"^[A-Za-z_]\w*$")))
                Add(list, s, type, line, start, n.Groups[1].Value, kind, access, eq >= 0, typeWord);
            first = false;
        }
    }

    static void Add(List<Member> list, Source s, Scope type, int line, int at, string name, string kind, string access, bool assigned, string typeWord)
    {
        var m = new Member();
        m.File = s; m.Type = type; m.Line = line; m.At = at; m.Name = name; m.Kind = kind; m.Access = access; m.Assigned = assigned; m.TypeWord = typeWord;
        list.Add(m);
    }

    static int IndexTopLevel(string h, char what)
    {
        int depth = 0;
        for (int i = 0; i < h.Length; i++)
        {
            char c = h[i];
            if (c == what && depth == 0)
            {
                if (what == '=' && ((i + 1 < h.Length && (h[i + 1] == '=' || h[i + 1] == '>')) || (i > 0 && "=!<>".IndexOf(h[i - 1]) >= 0))) continue;
                return i;
            }
            if (c == '(' || c == '[' || c == '<' || c == '{') depth++;
            else if ((c == ')' || c == ']' || c == '>' || c == '}') && depth > 0) depth--;
        }
        return -1;
    }

    static int MatchingOpen(string s)
    {
        int depth = 0;
        for (int i = s.Length - 1; i >= 0; i--)
        {
            if (s[i] == '>') depth++;
            else if (s[i] == '<') { depth--; if (depth == 0) return i; }
        }
        return -1;
    }

    static List<string> SplitTopLevel(string h)
    {
        var parts = new List<string>();
        int depth = 0, from = 0;
        for (int i = 0; i < h.Length; i++)
        {
            char c = h[i];
            if (c == '(' || c == '[' || c == '<' || c == '{') depth++;
            else if ((c == ')' || c == ']' || c == '>' || c == '}') && depth > 0) depth--;
            else if (c == ',' && depth == 0) { parts.Add(h.Substring(from, i - from)); from = i + 1; }
        }
        parts.Add(h.Substring(from));
        return parts;
    }

    static int LineOf(string code, int index)
    {
        int line = 1;
        for (int i = 0; i < index && i < code.Length; i++) if (code[i] == '\n') line++;
        return line;
    }
}
