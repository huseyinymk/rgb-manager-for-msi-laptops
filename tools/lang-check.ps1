# RGB Manager for MSI Laptops - lighting for the keyboards, light bars and lid logos of MSI laptops
# Copyright (C) 2026, 2027 Hüseyin Yamakoğlu <huseyin@yamakoglu.com>
#
# This file is part of RGB Manager for MSI Laptops.
#
# RGB Manager for MSI Laptops is free software: you can redistribute it and/or modify
# it under the terms of the GNU General Public License as published by
# the Free Software Foundation, version 3.
#
# RGB Manager for MSI Laptops is distributed in the hope that it will be useful,
# but WITHOUT ANY WARRANTY; without even the implied warranty of
# MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
# GNU General Public License for more details.
#
# You should have received a copy of the GNU General Public License
# along with RGB Manager for MSI Laptops.  If not, see <https://www.gnu.org/licenses/>.
#
# SPDX-License-Identifier: GPL-3.0-only

# Localization coverage check. Lists every English UI literal of the app (L.T / L.F / L.Count calls in src\App, the
# effect and model strings in src\Engine, the package tools' sentences wherever they are written
# - and the built-in packages' own texts: a name, a zone's word, a driver's reason, each in a language its
# package.json does not give it in, under "[package] text") and compares it with the keys of every language pack -
# languages\*.json, or the one -Pack names (the packs are JSON files, embedded into the exe). Prints the literals that
# have no entry (MISSING), the keys no text of the code is any more (EXTRA: a reworded or removed text, whose pair is
# dead) and duplicate keys (DUPS - the JSON parser keeps the last one, so a duplicate hides a translation).
# It holds the numbers too (NUMBERS): every unit the code names has its pattern in
# src\Engine\Effects\ValueUnits.cs (a unit without one is MISSING - the unit words were skipped as ids, and none had a
# translation), no English text writes a spaced percent ("20 %": English writes "20%"), no text of the app writes a
# number with a dot or glues a unit to it by hand (L.Num writes a number as the language does), no count's word is
# chosen by hand - nor left to a count of one before its plural ("1 passes") -, and no text stands beside
# a value by hand (a phrase with a value is one text: L.Count, L.F; only a label that ends with a colon, or a list's
# "and", stands beside its value). No text says "legacy" (WORDS), nor "scene", nor
# writes a count's word with "(s)". Every line of the pack is one "key": "value" pair (LAYOUT).
# A text in a context of its own (L.In) is asked for under its key "[context] text".
# A choice a text names at a sentence's start is named by the choice's own translation (LABELS).
# A translation holds its key's placeholders and line breaks, and what a text says in its key alone - a file,
# a switch, a command - stands in it as it is; a number has the language's own decimal mark (VALUES).
# A pack writes the names it quotes in one kind of quotation marks (MARKS). The word list of a script without
# spaces covers the pack's texts and holds nothing else (WORD LIST). A trigger and the laptop's lights are called by the
# word that means them, in the packs and in the README pages (TERMS).
# Exit code 0 = every text has its pair, every key is a text of the code, none is there twice and every rule holds; 1 =
# something is MISSING, EXTRA or a DUP, or a rule is broken; 2 = it could not run (PowerShell 7, a pack or a source it
# cannot read, a text table below it cannot find).
# Run from anywhere - under Windows PowerShell 5.1 (powershell.exe), not PowerShell 7:
#   powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools\lang-check.ps1
param([string]$Pack = "")
$ErrorActionPreference = 'Stop'
# The pack is read with .NET Framework's JavaScriptSerializer (System.Web.Extensions). PowerShell 7 (pwsh,
# on .NET) loads that assembly but cannot run it: the check stopped half way with "Could not load type
# 'System.Web.UI.WebResourceAttribute'" and exit code 1 - the code that means "a text has no translation". It stops
# here now, before anything is read, with the command to use and exit code 2 (neither "LANG OK" nor "MISSING").
if ($PSVersionTable.PSEdition -eq 'Core') {
    Write-Output "lang-check runs under Windows PowerShell 5.1 only: this is PowerShell $($PSVersionTable.PSVersion), whose .NET cannot run the JSON reader the check uses (JavaScriptSerializer). Run it so:"
    Write-Output "  powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools\lang-check.ps1"
    exit 2
}
$root = Split-Path -Parent $PSScriptRoot
if ($Pack -eq "") { $packFiles = @(Get-ChildItem -LiteralPath (Join-Path $root 'languages') -Filter *.json | Sort-Object Name | ForEach-Object { $_.FullName }) }
# a -Pack given relative is taken from PowerShell's current folder, not the process's, which .NET
# ([IO.File]::ReadAllText below) would take - Windows PowerShell does not keep the two in step with Set-Location
else { $packFiles = @($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Pack)) }
Add-Type -AssemblyName System.Web.Extensions
$ser = New-Object System.Web.Script.Serialization.JavaScriptSerializer
$ser.MaxJsonLength = [int]::MaxValue
$set = New-Object System.Collections.Generic.HashSet[string]
# a C# literal to the text it produces; the pack's keys are real text, so both sides are compared unescaped.
# In one pass from left to right, as C# reads them: one Replace after another turned the
# literal's "\\n" (a backslash and an n) into a line break, and a letter written as a backslash-u escape (a
# backslash, a "u" and four hex digits) stayed six characters - such a text would have been MISSING and its key EXTRA.
# Tried on three samples below. The third is built with [char]92 for its backslash: typed
# into a tool's input, the escape had landed in this file as the letter itself, and the sample tried no escape at all -
# a copy with the escape's branch taken out of the pattern passed it.
function Unescape([string]$s) {
    return [regex]::Replace($s, '\\(u[0-9A-Fa-f]{4}|[\\"''0rnt])', {
        param($m)
        $e = $m.Groups[1].Value
        if ($e.Length -eq 5) { return [string][char][Convert]::ToInt32($e.Substring(1), 16) }
        switch -CaseSensitive ($e) { 'r' { "`r" } 'n' { "`n" } 't' { "`t" } '0' { [string][char]0 } default { $e } }
    })
}
if ((Unescape 'a\\nb') -cne 'a\nb' -or (Unescape 'a\nb') -cne "a`nb" -or (Unescape ([string][char]92 + 'u00e7 \"x\"')) -cne ([string][char]0xE7 + ' "x"')) {
    Write-Output "lang-check's Unescape no longer reads a C# literal as C# does"; exit 2
}
function JsonUnescape([string]$raw) { return [string]$ser.DeserializeObject('"' + $raw + '"') }
# a source the check reads that is not there (moved, renamed) ends it with exit code 2, "it
# could not run": under ErrorActionPreference Stop the read error ended it with 1, the code of "a text has no pair".
# The reason goes to the console itself: ReadText's output is its caller's value
# ("DeclaredLiterals (ReadText ...)"), so a Write-Output here became that value and the run ended with 2 and no word -
# measured with a source moved away.
function ReadText([string]$path) {
    try { return [IO.File]::ReadAllText($path, [Text.Encoding]::UTF8) }
    catch { [Console]::WriteLine("lang-check cannot read $path - $($_.Exception.Message)"); exit 2 }
}

# C# texts. A C# text without its comments (strings and characters kept whole: a "//" in a
# string is no comment, an apostrophe in a comment no character). The tokens are the loop self-test's
# (CommentOrString, which its AppPhraseTests reads the app's code with): a verbatim string first, whose backslash is no
# escape, and no plain string or character that runs past its line. A verbatim string was read as a plain one, and one
# that ends with a backslash (@"Global\") ran on past its quote: Installer.cs, Program.cs and MediaUse.cs were read with
# their strings and their code swapped from there on - on the tree as it was, no text and no rule's finding changed.
$csTokens = '@"(?:[^"]|"")*"|"(?:[^"\\\n]|\\.)*"|''(?:[^''\\\n]|\\.)+''|//[^\n]*|/\*[\s\S]*?\*/'
function StripComments([string]$t) {
    return [regex]::Replace($t, $csTokens, { param($m) if ($m.Value.StartsWith('/')) { '' } else { $m.Value } })
}
# the statements of a C# text: split at the semicolons outside strings and characters (a text says "failed; …") - a
# text without its comments (StripComments)
function Statements([string]$t) {
    $list = New-Object System.Collections.Generic.List[string]
    $from = 0
    foreach ($m in [regex]::Matches($t, $csTokens + '|;')) {
        if ($m.Value -eq ';') { $list.Add($t.Substring($from, $m.Index - $from)); $from = $m.Index + 1 }
    }
    $list.Add($t.Substring($from))
    return ,$list
}
# the arguments of the call whose "(" stands at $open, split at the commas outside brackets, strings and characters
function CallArgs([string]$t, [int]$open) {
    $list = New-Object System.Collections.Generic.List[string]
    $depth = 0; $from = $open + 1; $i = $open + 1
    while ($i -lt $t.Length) {
        $c = $t[$i]
        if ($c -eq '"' -or $c -eq "'") { $i++; while ($i -lt $t.Length -and $t[$i] -ne $c) { if ($t[$i] -eq '\') { $i++ }; $i++ } }
        elseif ('([{'.IndexOf($c) -ge 0) { $depth++ }
        elseif (')]}'.IndexOf($c) -ge 0) { if ($depth -eq 0) { $list.Add($t.Substring($from, $i - $from).Trim()); return ,$list }; $depth-- }
        elseif ($c -eq ',' -and $depth -eq 0) { $list.Add($t.Substring($from, $i - $from).Trim()); $from = $i + 1 }
        $i++
    }
    return ,$list
}
# the texts of a translate call's argument: the argument when it is a literal, and every branch of a ?: in it
# (n == 1 ? "1 layer" : "{0} layers") or the fallback of a ?? - a literal after "?", ":" or an opening bracket - but
# not the empty text. Only a literal right after "L.T(" was read: the words a ?: chose were never
# checked - with "frames" and "layers" taken out of a copy of the pack the check said LANG OK, and a Turkish page
# showed "3 layers".
function ArgTexts([string]$arg) {
    $list = New-Object System.Collections.Generic.List[string]
    foreach ($m in [regex]::Matches($arg, '(?:^|[?:(]\s*)"((?:[^"\\]|\\.)+)"')) { $list.Add((Unescape $m.Groups[1].Value)) }
    return ,$list
}
# the texts of every call $call (a pattern that ends at the call's "(") in a C# text: of its arguments number $which
function CallTexts([string]$text, [string]$call, [int[]]$which) {
    $list = New-Object System.Collections.Generic.List[string]
    foreach ($m in [regex]::Matches($text, $call)) {
        $a = CallArgs $text ($m.Index + $m.Length - 1)
        foreach ($i in $which) { if ($a.Count -gt $i) { foreach ($s in (ArgTexts $a[$i])) { $list.Add($s) } } }
    }
    return ,$list
}

# the pack's key of a text in a context of its own (L.In, src\App\Lang.cs: Keyed): the context in
# square brackets, a space and the text - "[color] orange"
function Keyed([string]$context, [string]$text) { return '[' + $context + '] ' + $text }
# the literals of a C# text ("..." with its escapes), unescaped - not the blank ones: "" and " " are no texts to translate
function Literals([string]$code) { @([regex]::Matches($code, '"((?:[^"\\]|\\.)*)"') | ForEach-Object { Unescape $_.Groups[1].Value } | Where-Object { $_.Trim().Length -gt 0 }) }
# the literals of one declaration of a file: a string constant ("const string A = "x", Name = "y"") or an array of
# texts ("string[] Name = { ... }")
function DeclaredLiterals([string]$text, [string]$name) {
    $m = [regex]::Match($text, '(?:\bconst\s+string\b|\bstring\s*\[\s*\])[^;]*?\b' + [regex]::Escape($name) + '\s*=\s*(\{[^}]*\}|"(?:[^"\\]|\\.)*")')
    if ($m.Success) { Literals $m.Groups[1].Value } else { $null }
}
# 1. the app's texts: L.T(…) and L.F(…) - their first argument - and L.Count(n, "1 …", "{0} …") - its second and third -
#    in src\App, every branch of a ?: included
Get-ChildItem -LiteralPath "$root\src\App", "$root\src\Cli" -Recurse -Filter *.cs | ForEach-Object {
    $text = StripComments (ReadText $_.FullName)
    foreach ($s in (CallTexts $text '\bL\.[TF]\(' @(0))) { [void]$set.Add($s) }
    foreach ($s in (CallTexts $text '\bL\.Count\(' @(1, 2))) { [void]$set.Add($s) }
    # L.In(context, "text"): the text under its key in the context (Keyed) - the context written
    # in the call or a constant of the same file, the text written in it
    foreach ($m in [regex]::Matches($text, '\bL\.In\(')) {
        $a = CallArgs $text ($m.Index + $m.Length - 1)
        if ($a.Count -lt 2) { continue }
        $context = @(ArgTexts $a[0])
        if ($context.Count -eq 0) { $context = @(DeclaredLiterals $text $a[0]) }
        if ($context.Count -ne 1 -or $context[0] -eq $null) { continue }
        foreach ($s in (ArgTexts $a[1])) { [void]$set.Add((Keyed $context[0] $s)) }
    }
    # the texts of a name the first argument of L.T / L.F reads that the same file declares
    # (L.T(PresetLabels[i]), L.T(GroupMine), a foreach variable over one on its line): the pack's keys read that way were
    # counted as EXTRA, and a dead key could hide among them
    foreach ($m in [regex]::Matches($text, '\bL\.[TF]\(')) {
        $a = CallArgs $text ($m.Index + $m.Length - 1)
        if ($a.Count -eq 0) { continue }
        $bare = [regex]::Replace($a[0], '"(?:[^"\\]|\\.)*"', '""')
        foreach ($id in [regex]::Matches($bare, '(?<![\w.])([A-Za-z_]\w*)(?!\s*\()')) {
            $name = $id.Groups[1].Value
            $loop = [regex]::Match($text, 'foreach\s*\(\s*string\s+' + [regex]::Escape($name) + '\s+in\s+(\w+)\s*\)')
            if ($loop.Success) { $name = $loop.Groups[1].Value }
            foreach ($s in @(DeclaredLiterals $text $name)) { if ($s -ne $null) { [void]$set.Add($s) } }
        }
    }
}
# ... the engine's own translation hook (EffectRegistry.Tr, the words of a layer's name), wherever the engine calls it
Get-ChildItem -LiteralPath "$root\src\Engine" -Recurse -Filter *.cs | ForEach-Object {
    foreach ($s in (CallTexts (StripComments (ReadText $_.FullName)) '(?<![\w.])Tr\(' @(0))) { [void]$set.Add($s) }
}
# ... and the texts that reach L.T through a value no call names: each is a declaration of a file (a table of the
#    check's own; one it cannot find stops the check with exit code 2, so the table never outlives its texts)
$throughValues = @(
    @('src\App\Pages\DevicePage.cs', 'GroupAnimated', 'the effect list''s headings, through ListItem.Group - L.T(row.Group)'),
    @('src\App\Pages\DevicePage.cs', 'GroupReactive', 'the same'),
    @('src\App\Pages\DevicePage.cs', 'GroupSystem', 'the same'),
    @('src\Engine\Model\Triggers.cs', 'IntervalUnitLabels', 'an "every ..." condition''s units, through TriggerKinds.IntervalUnitLabel')
)
foreach ($v in $throughValues) {
    $lits = @(DeclaredLiterals (ReadText (Join-Path $root $v[0])) $v[1])
    if ($lits.Count -eq 0 -or $lits[0] -eq $null) { Write-Output "lang-check's table of texts read through a value names $($v[1]) in $($v[0]), which is not there any more"; exit 2 }
    foreach ($s in $lits) { [void]$set.Add($s) }
}
# 2. Effects + model: every English-looking literal (ids, units, colors and type names are skipped); the texts of the
#    engine's own translate call, EffectRegistry.Tr, whatever they look like, are read above
$files = @(Get-ChildItem -LiteralPath "$root\src\Engine\Effects" -Recurse -Filter *.cs | Where-Object { $_.Name -ne 'Font3x5.cs' }) + @(Get-Item -LiteralPath "$root\src\Engine\Model\Design.cs") + @(Get-Item -LiteralPath "$root\src\Engine\Model\Transitions.cs") + @(Get-Item -LiteralPath "$root\src\Engine\Model\Triggers.cs") + @(Get-Item -LiteralPath "$root\src\Engine\Model\Capabilities.cs")   # (Capabilities.cs: the reasons a page shows for what a zone's device cannot do)
foreach ($f in $files) {
    # without every comment (StripComments), as the other sections read the code: the comments at
    # a line's end and in /* */ stayed, and a word a comment quoted counted as a text - the 'HH:mm' of $ignore stood
    # there for one ("HH:mm" local time, Design.cs), and a reworded text quoted in a comment hid its dead key
    $text = StripComments (ReadText $f.FullName)
    foreach ($m in [regex]::Matches($text, '"((?:[^"\\]|\\.)*)"')) {
        $s = Unescape $m.Groups[1].Value
        if ($s.Length -lt 2) { continue }
        if ($s.StartsWith('#')) { continue }
        if ($s -cmatch '^[a-z0-9_\-/×°%.+:]+$') { continue }   # ids and units - and the keys of the active set ("step:") and the key choices ("ctrl+shift")
        if ($s -cmatch '^[a-z]+[A-Z][A-Za-z]*$') { continue }
        if ($s -cmatch '^[A-Za-z]+\.[A-Za-z.]+$') { continue }
        # no letter: not a text - but a unit's pattern of symbols is one ("{0}%" is "%{0}" in Turkish; ValueUnits.cs).
        # (-c: a text of capital I's alone had no letter in the Turkish culture's -notmatch)
        if ($s -cnotmatch '[A-Za-z]' -and $s -notmatch '^(\{0\}\S+|\S+\{0\})$') { continue }
        [void]$set.Add($s)
    }
}
# 3a. the built-in packages' own texts, each with the languages its package.json gives it in: "names" beside a
#     "name" (a device, a zone, a value, a reading), "words" of a zone, "reasons" of a signal driver. A pack holds the ones
#     its language is not among - the Turkish stands in the packages, every other language in its pack (L.OfPackage)
$packageTexts = New-Object 'System.Collections.Generic.List[object]'
function ReadPackage($o) {
    if ($o -is [System.Collections.Generic.Dictionary[string, object]]) {
        if ($o.ContainsKey('names')) { $packageTexts.Add(@($o['name'], @($o['names'].Keys))) }
        if ($o.ContainsKey('words')) {
            $words = $o['words']
            foreach ($form in 'label', 'inSentence') { if ($words.ContainsKey($form)) { $packageTexts.Add(@($words[$form], @($words.Keys | Where-Object { $words[$_] -isnot [string] -and $words[$_].ContainsKey($form) }))) } }
        }
        if ($o.ContainsKey('reasons')) { foreach ($r in $o['reasons'].Keys) { $packageTexts.Add(@($r, @($o['reasons'][$r].Keys))) } }
        foreach ($k in $o.Keys) { ReadPackage $o[$k] }
    } elseif ($o -is [System.Collections.IEnumerable] -and $o -isnot [string]) { foreach ($x in $o) { ReadPackage $x } }
}
foreach ($f in @(Get-ChildItem -LiteralPath "$root\packages" -Recurse -Filter package.json)) { ReadPackage ($ser.DeserializeObject((ReadText $f.FullName))) }
# a name that names a laptop ("MSI EC 15M1 (…)") is the same in every language and stays the package's: the app's files name
# no laptop model (build\build.ps1, MODULAR), so a pack that holds one has an EXTRA key here
. "$root\build\BuildCommon.ps1"
$laptopNames = New-ModelNamesRule $root
[void]$packageTexts.RemoveAll([Predicate[object]] { param($p) $laptopNames.IsMatch([string]$p[0]) })
if ($packageTexts.Count -lt 100) { Write-Output "lang-check read only $($packageTexts.Count) texts of the packages: 3a no longer reads package.json"; exit 2 }
# 3b. the sentences the package tools give the app to show later through the pack (a Sentence:
#     "new Sentence(\"...\"" - the LED mapping tool's problems, an import's and an export's reasons, a controller the
#     developer tools cannot light): wherever one is written - every source file and every driver's
#     code; a list of three files let a Sentence added anywhere else reach the user in English with MISSING 0
$sentenceFiles = @(Get-ChildItem -LiteralPath "$root\src" -Recurse -Filter *.cs)
if (Test-Path -LiteralPath "$root\packages") { $sentenceFiles += @(Get-ChildItem -LiteralPath "$root\packages" -Recurse -Filter *.cs | Where-Object { $_.FullName -match '\\driver\\' }) }
foreach ($f in $sentenceFiles) {
    $text = ReadText $f.FullName
    foreach ($m in [regex]::Matches($text, 'new Sentence\(\s*"((?:[^"\\]|\\.)*)"')) { [void]$set.Add((Unescape $m.Groups[1].Value)) }
}
# 3c. the colors by name of the command line (CommandValues.ColorWords), each under its key in their context
$commandValues = ReadText "$root\src\Cli\CommandValues.cs"
$colorContext = @(DeclaredLiterals $commandValues 'ColorContext'); $colorWords = @(DeclaredLiterals $commandValues 'ColorWords')
if ($colorContext.Count -ne 1 -or $colorWords.Count -lt 8) { Write-Output "lang-check reads the colors' names from CommandValues.ColorWords (src\Cli\CommandValues.cs), which are not there any more"; exit 2 }
foreach ($w in $colorWords) { [void]$set.Add((Keyed $colorContext[0] $w)) }
# 4. the numbers.
# 4a. every unit the code names has its pattern in ValueUnits.cs: the unit of an effect's number (ParamSpec.Number, the
#     7th argument), a slider's (.Unit = "…", the settings page's Slider(…, "fps")), a value's (L.Num / ValueUnits.Format,
#     the 3rd), a box's (L.UnitAround, the 1st) and a trigger condition's (TriggerKinds.NumberUnit). Each would show as
#     the bare English word after the number.
$unitsFile = "$root\src\Engine\Effects\ValueUnits.cs"
$known = New-Object System.Collections.Generic.HashSet[string]
foreach ($m in [regex]::Matches((ReadText $unitsFile), 'case\s+"((?:[^"\\]|\\.)*)"\s*:\s*return\s')) { [void]$known.Add((Unescape $m.Groups[1].Value)) }
# (a Dictionary, not @{}: a hashtable's keys are read before its properties - the unit "keys" answered $named.Keys - and
# they ignore case)
$named = New-Object 'System.Collections.Generic.SortedDictionary[string,string]' ([StringComparer]::Ordinal)
$calls = @(@('ParamSpec\.Number\(', 6), @('\bL\.Num\(', 2), @('\bValueUnits\.Format\(', 2), @('\bL\.UnitAround\(', 0), @('\bSlider\(', 4))
foreach ($f in @(Get-ChildItem -LiteralPath "$root\src" -Recurse -Filter *.cs)) {
    $text = StripComments (ReadText $f.FullName)
    $rel = $f.FullName.Substring($root.Length + 1)
    foreach ($call in $calls) {
        foreach ($m in [regex]::Matches($text, $call[0])) {
            $a = CallArgs $text ($m.Index + $m.Length - 1)
            if ($a.Count -gt $call[1] -and $a[$call[1]] -match '^"((?:[^"\\]|\\.)*)"$') { $named[(Unescape $Matches[1])] = $rel }
        }
    }
    foreach ($m in [regex]::Matches($text, '\.Unit\s*=\s*"((?:[^"\\]|\\.)*)"')) { $named[(Unescape $m.Groups[1].Value)] = $rel }
    foreach ($m in [regex]::Matches($text, 'static string NumberUnit\([^)]*\)\s*\{[^}]*\}')) {
        foreach ($u in [regex]::Matches($m.Value, '"((?:[^"\\]|\\.)*)"')) { $named[(Unescape $u.Groups[1].Value)] = $rel }
    }
}
$unitsMissing = @($named.GetEnumerator() | Where-Object { -not $known.Contains($_.Key) } | ForEach-Object { "(a unit without its pattern in src\Engine\Effects\ValueUnits.cs, named in " + $_.Value + ") " + $_.Key })
$unitCount = @($named.GetEnumerator()).Count
$numberRules = New-Object System.Collections.Generic.List[string]
function Shown([string]$st) { $one = ($st.Trim() -replace '\s+', ' '); return $one.Substring(0, [Math]::Min(160, $one.Length)) }
# 4b. no English text writes a spaced percent: English writes "20%", the language pack "%20". Every string of
#     the code - the app's, the engine's, the drivers' and the guides' code (the tools' own code is not read) -, every
#     string of the JSON files of packages and docs (a package's description, a name, a drawing's legend; the guides'
#     template packages; the schema's descriptions) and the prose of the Markdown files - the guides, the tools' notes,
#     the files at the root (their code blocks and code spans left out: "x % 10" is C#). The pack (languages) and the
#     test data (tests) are no English text of their own. The packages and the Markdown files outside the
#     guides were not read: the reference keyboard's description said "blue at 50 %", TRADEMARKS.md "at 82 % opacity";
#     nor were the JSON files of docs - the same words in the template driver's package.json or the
#     schema passed.
$percentFiles = @(Get-ChildItem -LiteralPath "$root\src" -Recurse -Filter *.cs) + @(Get-ChildItem -LiteralPath "$root\docs\guides" -Recurse -Filter *.cs -ErrorAction SilentlyContinue)
if (Test-Path -LiteralPath "$root\packages") { $percentFiles += @(Get-ChildItem -LiteralPath "$root\packages" -Recurse -Filter *.cs | Where-Object { $_.FullName -match '\\driver\\' }) }
foreach ($f in $percentFiles) {
    $text = StripComments (ReadText $f.FullName)
    foreach ($m in [regex]::Matches($text, '"((?:[^"\\]|\\.)*)"')) {
        $s = $m.Groups[1].Value
        if ($s -match '[0-9}] %' -or $s -match '^ %') { $numberRules.Add("(a spaced percent in English: write 20%) " + $f.Name + ": " + $s) }
    }
}
foreach ($dir in @("$root\packages", "$root\docs")) {
    if (-not (Test-Path -LiteralPath $dir)) { continue }
    foreach ($f in @(Get-ChildItem -LiteralPath $dir -Recurse -Filter *.json)) {
        foreach ($m in [regex]::Matches((ReadText $f.FullName), '"((?:[^"\\]|\\.)*)"')) {
            $s = $m.Groups[1].Value
            $at = [regex]::Match($s, '[0-9}] %')
            if ($at.Success) { $numberRules.Add("(a spaced percent in English: write 20%) " + $f.FullName.Substring($root.Length + 1) + ": " + $s.Substring([Math]::Max(0, $at.Index - 40), [Math]::Min($s.Length, $at.Index + 20) - [Math]::Max(0, $at.Index - 40))) }
        }
    }
}
$markdown = @(Get-ChildItem -LiteralPath "$root\docs", "$root\tools" -Recurse -Filter *.md -ErrorAction SilentlyContinue) + @(Get-ChildItem -LiteralPath $root -File -Filter *.md)
foreach ($f in $markdown) {
    $prose = [regex]::Replace((ReadText $f.FullName), '(?ms)^\s*```.*?^\s*```|`[^`\n]*`', '')
    foreach ($m in [regex]::Matches($prose, '[^\n]{0,40}[0-9] %[^\n]{0,20}')) { $numberRules.Add("(a spaced percent in English: write 20%) " + $f.FullName.Substring($root.Length + 1) + ": " + $m.Value) }
}
# The log, the diagnostics report and a UI test's report stay English with the invariant culture (contributing.md): the
# rule 4c leaves out a statement that writes one (Log(, AppendLine(, UiTest, LastReport) and the files that write
# nothing else - they call no L.T / L.F / L.Num / L.Count (the app's log and diagnostics, the page transition's reports
# for the UI tests). A file of that list that calls one shows a text of the app: it is taken off
# the list, or the check fails.
# src\Cli\Typed.cs: numbers as they are typed in a command, with a dot in every language
$englishOnly = @('src\Cli\Typed.cs', 'src\App\AppContext.cs', 'src\App\Controls\PageTransition.cs')
$logStatement = '\bLog\(|\.AppendLine\(|\bUiTest\b|\bLastReport\b'
# A log line built over several statements is a log statement too: a StringBuilder
# filled in a loop - "for (...) sb.Append(...).Append(x.ToString("0.0", CultureInfo.InvariantCulture))" - and written by
# the Log call after it (the --ui-record lines of the paint costs and of the bar's steps). The statement that appends
# names no Log, so rule 4c read it as a text of the app and asked for L.Num, while build\check.ps1 asks a
# log's number for the invariant culture: the two checks could not both pass. A statement that appends to a builder
# counts as the log's when the builder's next use - the first later statement that names it other than to append to it
# - is a log statement; a builder that ends in a label's text, or is never used again, is still read as the app's.
function LogBuilder($sts, [int]$i) {
    $m = [regex]::Match($sts[$i], '(?:^|[\s(){};])([A-Za-z_]\w*)\s*\.Append\(')
    if (-not $m.Success) { return $false }
    $name = [regex]::Escape($m.Groups[1].Value)
    for ($j = $i + 1; $j -lt $sts.Count; $j++) {
        $s = $sts[$j]
        if ($s -notmatch ('\b' + $name + '\b')) { continue }
        # another append to the same builder is not its use: the line is still being built
        if ([regex]::Replace($s, '\b' + $name + '\s*\.Append\(', '') -notmatch ('\b' + $name + '\b')) { continue }
        return [bool]($s -match $logStatement)
    }
    return $false
}
foreach ($rel in $englishOnly) {
    if ((ReadText (Join-Path $root $rel)) -match '\bL\.(T|F|Num|Count)\(') { $numberRules.Add("(a file of the English-only list shows a text of the app: take it off `$englishOnly) " + $rel) }
}
# 4c. no text of the app writes a number with a fixed dot or glues a unit to it by hand: a statement that formats a
#     number with the invariant culture (a numeric format: "0.#", "F2"), or adds a unit literal to a text ("… + " %"",
#     "… + " s"", " B)", .Append(" s")). The number goes through L.Num (with its unit: L.Num(v, "0.#", "s")), or the unit
#     stands in the text's pattern ("Send feature report ({0} B)"). Only statements that also
#     called L.T / L.F were looked at: the layer row's "… + " s"" and the home card's .Append(" s") could have come back
#     unseen.
$unit = '( ?%| s| ms| min| h| ?×| fps| Hz| °C| ?°| B| px)[)\] ]?'
$glue = '\+\s*"' + $unit + '"|"' + $unit + '"\s*\+|\.Append\(\s*"' + $unit + '"\s*\)'
$dot = '\.ToString\("[0#.,]*[.#][0#.,]*"\s*,\s*(System\.Globalization\.)?CultureInfo\.InvariantCulture\)|\.ToString\("[FNP][0-9]*"\s*,\s*(System\.Globalization\.)?CultureInfo\.InvariantCulture\)'
$appFiles = @(Get-ChildItem -LiteralPath "$root\src\App", "$root\src\Cli" -Recurse -Filter *.cs | Where-Object { $englishOnly -notcontains $_.FullName.Substring($root.Length + 1) })
foreach ($f in $appFiles) {
    $text = StripComments (ReadText $f.FullName)
    $sts = Statements $text
    for ($i = 0; $i -lt $sts.Count; $i++) {
        $st = $sts[$i]
        if ($st -match $logStatement) { continue }
        $dotted = $st -match $dot; $glued = $st -match $glue
        # (a log line's builder: LogBuilder, only looked for where a rule would name the statement)
        if (($dotted -or $glued) -and (LogBuilder $sts $i)) { continue }
        if ($dotted) { $numberRules.Add("(a number of a text with a fixed dot: L.Num) " + $f.Name + ": " + (Shown $st)) }
        if ($glued) { $numberRules.Add("(a unit glued to a number by hand: L.Num(value, format, unit)) " + $f.Name + ": " + (Shown $st)) }
    }
}
# 4d. a phrase with a value is one text (contributing.md): no count's word chosen by hand (a ?: on "== 1" that picks a
#     text without its number - L.T(n == 1 ? "layer" : "layers"), n == 1 ? (kb ? L.T("key") : …) : … -, where
#     L.Count(n, "1 layer", "{0} layers") is one text each), and no text put beside a value by hand: a translate call
#     with a literal joined with " " to anything, before it or after it (L.T("LED") + " " + id, n + " " + L.T("steps"),
#     L.T("Update to") + " " + version) - but a label that ends with a colon before its value ("Version:" and 1.0.0)
#     and a list's "and" ("a, b and c": HardwareText.Join). The app's texts and the engine's own translate call
#     (EffectRegistry.Tr). Any value counts, as it does in the loop self-test's AppPhraseTests, which
#     holds the same rule for src\App: the value beside a text was taken from a list of the number forms the code used
#     (a count, "(i + 1)", L.Num, a version) until then, and L.T("LED") + " " + id passed.
$countWord = '==\s*1\s*\?\s*(?:"[^"\\{}0-9]*"\s*:\s*"[^"\\{}0-9]*"|\(?\s*(?:\w+\s*\?\s*)?(?:L\.T|Tr)\(\s*"[^"\\{}0-9]*"\s*\))'
# The rule is these two patterns - the loop self-test's AppPhraseTests reads them from here and tries them on made-up
# statements: one rule. Each match is a break, and its group 1 is the text's literal:
# - a text, then a value: brackets around the text call may close before the join ((b ? L.T("LED") : L.T("Key")) +
#   " " + id); not a label that ends with a colon, not "and";
# - a value, then a text: the text call may stand in brackets and in a ?: (id + " " + (b ? L.T("LED") : L.T("Key")));
#   not "and", and not after a label that ends with a colon (L.T("Now:") + " " + L.T("Static")).
# The text had to stand right beside the join: a text in brackets or in a ?: passed both copies of the
# rule, and so did three statements of the driver test bench - a sentence of a result joined to a sentence with the
# test's numbers ("The color table did not show green." + " " + "Zones: {0}."); each result is one text since, as a
# language that writes no space between sentences needs it.
$textThenValue = '\b(?:L\.T|Tr)\(\s*"(?!and")((?:[^"\\]|\\.)*(?<!:))"\s*\)(?:\s*\))*\s*\+\s*" "\s*\+'
$valueThenText = '(?<!:"\)\s*)\+\s*" "\s*\+\s*(?:\(\s*)*(?:[^;?"()]*\?\s*)?(?:[^;?:"()]*:\s*)?\b(?:L\.T|Tr)\(\s*"(?!and")((?:[^"\\]|\\.)*)"'
foreach ($f in @($appFiles) + @($files)) {
    $text = StripComments (ReadText $f.FullName)
    foreach ($st in (Statements $text)) {
        if ($st -match $logStatement -or $st -notmatch '\b(?:L\.T|Tr)\(') { continue }
        if ($st -match $countWord) { $numberRules.Add("(a count's word chosen by hand: L.Count(n, `"1 …`", `"{0} …`")) " + $f.Name + ": " + (Shown $st)) }
        if ([regex]::IsMatch($st, $textThenValue) -or [regex]::IsMatch($st, $valueThenText)) { $numberRules.Add("(a text put beside a value by hand: one text with {0}) " + $f.Name + ": " + (Shown $st)) }
    }
}
# 4f. ... nor a count given to L.F before a plural that its number can make wrong: a format with
#     "{N} LEDs" (keys, layers, steps, passes, pictures, bytes, bits, zones, signals, packages, ids, frames, controllers,
#     lights, cells) in a statement that does not choose by one ("== 1 ?", "> 1 ?") wrote "1 passes", "1 steps" and "1
#     LEDs found" - L.Count(n, "1 …", "{0} …"), or a text for the one. A limit or a total before the number ("at most
#     {0} ids", "up to {1} pictures", "of {1} bytes", "/ {1} steps", the upper end of a range "1..{0} bytes") is never one,
#     and so is the count of each format of $countNeverOne, with the reason. The "(s)" of a count's word ("1 layer(s)
#     copied") is rule 5's.
$countNoun = '(?<!(?:[Aa]t most|[Uu]p to|[Mm]ore than|of|/) |\.\.)\{\d+\} (?:LEDs|keys|layers|steps|passes|pictures|bytes|bits|zones|signals|packages|ids|frames|controllers|lights|cells)\b'
$byOne = '(?:[=!]=|[<>]=?)\s*[12]\s*\?'
$countNeverOne = @(
    @('{2} pictures at {3} a second, each one different.', 'the driver test bench''s frame test: 60 or 600 pictures (FramePictures)'),
    @('{0} pictures at {1} a second…', 'the same'),
    @('{0} pictures in {1} s:', 'the same'),
    @('{0}, {1} bytes, read only.', 'an embedded controller''s memory, a block of bytes'),
    @('{0} bits', 'a change of one bit has a text of its own ("bit {0}": MemoryChange.SingleBit)'),
    @('The GIF has {0} frames: the first {1} were imported.', 'said only of a GIF longer than the frames kept (FrameEditor): more than {1}, which is one at the least')
)
$countCalls = 0
foreach ($f in $appFiles) {
    $text = StripComments (ReadText $f.FullName)
    foreach ($st in (Statements $text)) {
        if ($st -match $byOne) { continue }
        foreach ($t in (CallTexts $st '\bL\.F\(' @(0))) {
            if ($t -cnotmatch $countNoun) { continue }
            $countCalls++
            $never = $false
            foreach ($n in $countNeverOne) { if ($t.StartsWith($n[0], [StringComparison]::Ordinal)) { $never = $true } }
            if (-not $never) { $numberRules.Add("(a count before its plural where the count can be one: L.Count(n, `"1 …`", `"{0} …`")) " + $f.Name + ": " + $t) }
        }
    }
}
if ($countCalls -lt 3) { Write-Output "lang-check found only $countCalls L.F texts with a count before its plural: rule 4f no longer reads the code"; exit 2 }

# literals that are not UI text - among them the effect categories that are only compared, never
# shown (IEffect.Category "Static", "Animated", "Custom"; "Reactive" and "System" are list headings as well)
$ignore = @('no driver reads ', ' on this machine', 'this machine has no ', ': some types failed to load', 'discovery: ', 'HELLO WORLD', 'SOS', 'Hz', 'Static', 'Animated', 'Custom', '°C', 'Mbit/s', 'Ctrl', 'Shift', 'Alt', 'Win', 'Ctrl + Shift', 'Ctrl + Alt', 'Shift + Alt')   # the last ones: units and key names, the same in every language
foreach ($i in $ignore) { [void]$set.Remove($i) }

$src = @($set) | Sort-Object
# 5. no text the app shows says "legacy" - an earlier app, which a reader of the texts does not
#    know (Fire's "legacy 5 ≈ one row each"): a text says what its number is
$wordRules = New-Object System.Collections.Generic.List[string]
foreach ($s in $src) { if ([regex]::IsMatch($s, '\blegacy\b', 'IgnoreCase, CultureInvariant')) { $wordRules.Add("(a text that says legacy: say what it means) " + $s) } }
#    nor "scene": a word of before the triggers - the power-on choice named the profile's start-up
#    animation so
foreach ($s in $src) { if ([regex]::IsMatch($s, '\bscenes?\b', 'IgnoreCase, CultureInvariant')) { $wordRules.Add("(a text that says scene: say what it is - the start-up animation, a trigger) " + $s) } }
#    nor a count's word with "(s)": "1 layer(s) copied", "{0} byte(s) changed" - L.Count(n, "1 …",
#    "{0} …") writes each form as the language does
foreach ($s in $src) { if ($s -cmatch '[A-Za-z]\(s\)') { $wordRules.Add("(a count's word with (s): L.Count(n, `"1 …`", `"{0} …`")) " + $s) } }
$placeholder = [regex]'\{\d+[^}]*\}'
$sameName = [regex]'(?:rmfml|\bCtrl\b|\bShift\b|(?<![\w-])--[a-z][a-z-]+|%[A-Z]+%|(?!game\.exe)\b[\w-]+\.(?:json|exe|md|rgbpkg|dll|txt|gif|cs))\b'
# a number with a decimal point in a text - not one of a command (enter=fade:0.5) nor of a version, the license's (GPL 3.0) too
$decimal = [regex]'(?<![:\w.]|GPL )(\d+)\.(\d+)(?!\.?\w)'
$failed = $false
foreach ($packFile in $packFiles) {
    # a pack that cannot be read, or is no language pack, ends with exit code 2 like the pwsh guard
    # above: under ErrorActionPreference Stop the read error (or the throw it had) ended the script with 1, the code of
    # "a text has no pair"
    try {
        $json = [IO.File]::ReadAllText($packFile, [Text.Encoding]::UTF8)
        $dict = $ser.DeserializeObject($json)   # (not $pack: PowerShell variable names are case-insensitive, and the [string] parameter would turn the dictionary into text)
    } catch { Write-Output "the language pack cannot be read: $packFile - $($_.Exception.Message)"; exit 2 }
    if ($dict -isnot [System.Collections.Generic.Dictionary[string, object]] -or -not $dict.ContainsKey('_code')) { Write-Output "not a language pack (no _code): $packFile"; exit 2 }
    $keys = New-Object System.Collections.Generic.HashSet[string]
    $dups = New-Object System.Collections.Generic.List[string]
    # duplicates: the parser keeps the last value silently, so the raw text is scanned for the keys
    foreach ($m in [regex]::Matches($json, '(?m)^\s*"((?:[^"\\]|\\.)*)"\s*:')) {
        $raw = $m.Groups[1].Value
        if ($raw.StartsWith('_')) { continue }
        $k = JsonUnescape $raw
        if (-not $keys.Add($k)) { $dups.Add($k) }
    }
    # 6. the pack's layout: a brace, or one pair a line - two spaces in, "key": "value", a comma after
    #    every pair but the last. A translation made line by line from this file sees every entry alike; six
    #    entries rewritten once had lost the space after the colon.
    $layout = New-Object System.Collections.Generic.List[string]
    $lines = $json -split "`r?`n"
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $l = $lines[$i]
        if ($l -eq '{' -or $l -eq '}' -or ($l -eq '' -and $i -eq $lines.Count - 1)) { continue }
        if ($l -notmatch '^  "(?:[^"\\]|\\.)*": "(?:[^"\\]|\\.)*",?$') { $layout.Add("(line " + ($i + 1) + ") " + $l.Substring(0, [Math]::Min(120, $l.Length))) }
    }
    # 7. a text that names a choice or a label at a sentence's start, as the list or the row shows
    #    it ("Start over: the sequence runs round after round. Stop: it plays once ..."), names it in the translation by
    #    that choice's own translation: the sequence's help said "Dur:" where its list says "Durdur", and the reader looked
    #    for a choice the list did not have. The name is a key of the pack; it is looked for in the translation without
    #    regard to case, by the rules of the pack's language.
    #    A choice's name may go on in brackets or stand after what it chooses ("Add (black = transparent)", "Mode:
    #    Hardware (in-device)"), where the word alone is another text ("Add" is a button, "Hardware" a tab): any of them counts.
    #    And one named in quotation marks ('press "Not seen"'), whose translation named another button than the pack
    #    had in three languages - not the profile of a command line's example (--profile "Fire"). A mode's name is a key only
    #    after its "Mode: ", and the "Add" of a sentence's start is the way a layer is mixed ("add"), not the button: neither
    #    was read, and ten packs explained the mixing under the button's word.
    $packCulture = [Globalization.CultureInfo]::InvariantCulture
    try { $packCulture = [Globalization.CultureInfo]::GetCultureInfo(([string]$dict['_code']).Replace('_', '-')) } catch { }
    $labelRules = New-Object System.Collections.Generic.List[string]
    $labelsRead = 0
    $longer = @($keys | Where-Object { $_ -cmatch '^[A-Z][a-z]+: |\(.*\)$' })
    $modes = @($keys | ForEach-Object { if ($_ -cmatch '^Mode: ([A-Z][a-z]+)( \(.*\))?$') { $Matches[1] } })
    foreach ($k in $keys) {
        if (-not $dict.ContainsKey($k)) { continue }
        $v = $dict[$k] -as [string]
        if ($v -eq $null) { continue }
        foreach ($m in @([regex]::Matches($k, '(?:^|[.;!?]\s+|\(\s*)([A-Z][A-Za-z ''/-]{1,40}?):\s')) + @([regex]::Matches($k, '(?<!--profile )"([A-Z][^"{}]{1,40})"'))) {
            $label = $m.Groups[1].Value
            if ($label -ceq 'Add' -and $m.Value.TrimEnd().EndsWith(':')) { $label = 'add' }
            $named = $null
            if ($keys.Contains($label) -and $dict.ContainsKey($label)) { $named = $dict[$label] -as [string] }
            if ($named -eq $null -and $modes -cnotcontains $label) { continue }
            $labelsRead++
            $ways = @($named | Where-Object { $_ })
            foreach ($x in $longer) {
                $lm = [regex]::Match($x, '^(?:([A-Z][a-z]+: )?)' + [regex]::Escape($label) + '( \(.*\))?$')
                if (-not $lm.Success -or $x -ceq $label) { continue }
                $w = [string]$dict[$x]
                if ($lm.Groups[1].Success) { $w = [regex]::Replace($w, '^[^:：]*[:：]\s*', '') }
                if ($lm.Groups[2].Success) { $w = [regex]::Replace($w, '\s*[(（].*$', '') }
                $ways += $w
            }
            # a name before a colon stands before one in the translation too: Turkish explained "Topla" (add) as
            # "Ekle: ... toplanir", and the verb at the end held the name
            $low = $packCulture.TextInfo.ToLower($v)
            $end = $(if ($m.Value.TrimEnd().EndsWith(':')) { '\s*[:\uFF1A]' } else { '' })
            if (@($ways | Where-Object { $low -match ([regex]::Escape($packCulture.TextInfo.ToLower($_)) + $end) }).Count -eq 0) { $labelRules.Add("(""$label"" is ""$($ways -join '" / "')"" in the pack, but this text names it otherwise) " + $k) }
        }
    }
    if ($labelsRead -lt 20) { Write-Output "lang-check found only $labelsRead choices named at a sentence's start: rule 7 no longer reads the pack"; exit 2 }
    #    And a label with an addition in brackets is the label's own translation with the addition: the button "Redo"
    #    and its key's text "Redo (Ctrl+Y)" were two words in five languages. Three labels are another text alone: "Add" is a
    #    button beside the way a layer is mixed, "Rows" a number beside a layout, "Network connected" a state beside its event.
    $additionsRead = 0
    foreach ($k in $keys) {
        $am = [regex]::Match($k, '^([A-Z].*) \([^()]*\)$')
        if (-not $am.Success) { continue }
        $label = $am.Groups[1].Value
        if (@('Add', 'Rows', 'Network connected') -ccontains $label -or -not $keys.Contains($label)) { continue }
        $v = $dict[$k] -as [string]; $named = $dict[$label] -as [string]
        if ($v -eq $null -or $named -eq $null) { continue }
        $additionsRead++
        if (-not $packCulture.TextInfo.ToLower($v).Contains($packCulture.TextInfo.ToLower($named))) { $labelRules.Add("(""$label"" is ""$named"" in the pack, but with its addition it is ""$v"") " + $k) }
    }
    if ($additionsRead -lt 20) { Write-Output "lang-check found only $additionsRead labels with an addition in brackets: rule 7 no longer reads the pack"; exit 2 }
    # 8. the values of a text: every {0} of its key and no other, as many line breaks, and the names that are the
    #    same in every language - the program's file name, a switch, a folder's variable, a file (not the example "game.exe"),
    #    the keys the app writes the same in every language ("Ctrl+Alt+F9", so not "Strg" or "Maj" beside it).
    #    And its numbers, with the decimal mark the app writes in that language (L.Num): in thirteen languages the
    #    slider showed "0,17" and its help said "0.17"
    $valueRules = New-Object System.Collections.Generic.List[string]
    $mark = '.'; if ($packCulture.NumberFormat.NumberDecimalSeparator -eq ',') { $mark = ',' }
    $decimalsRead = 0
    foreach ($k in $keys) {
        $v = $dict[$k] -as [string]
        if ($v -eq $null) { continue }
        if ($k.Contains('{') -or $v.Contains('{')) {
            $asked = @(foreach ($m in $placeholder.Matches($k)) { $m.Value }); $given = @(foreach ($m in $placeholder.Matches($v)) { $m.Value })
            [Array]::Sort($asked); [Array]::Sort($given)
            if (($asked -join ' ') -cne ($given -join ' ')) { $valueRules.Add("(the text has [$asked], its translation [$given]) " + $k) }
        }
        if ($k.Split("`n").Count -ne $v.Split("`n").Count) { $valueRules.Add("(other line breaks than its text) " + $k) }
        foreach ($m in $sameName.Matches($k)) { if (-not $v.Contains($m.Value)) { $valueRules.Add("(""$($m.Value)"" is not in its translation) " + $k) } }
        foreach ($m in $decimal.Matches($k)) {
            $decimalsRead++
            $number = $m.Groups[1].Value + $mark + $m.Groups[2].Value
            if (-not $v.Contains($number)) { $valueRules.Add("(the number is ""$number"" in this language) " + $k) }
        }
    }
    if ($decimalsRead -lt 5) { Write-Output "lang-check found only $decimalsRead texts with a decimal number: rule 8 no longer reads the pack"; exit 2 }
    # 9. one kind of quotation marks in a pack - the straight ones, or the language's own as the summary of a
    #    scrolling text has them: seven packs named a profile "Fire" and a button «Not seen». A pack with marks of its own
    #    has them round every button it names; what is typed (a file, a command, an id) and the terminal's texts keep the
    #    straight ones. The apostrophe is no mark here. (PowerShell reads a curly single mark as the end of a string: a number.)
    $markRules = New-Object System.Collections.Generic.List[string]
    $quoteMark = [regex]('[„“”«»「」『』' + [char]0x2018 + [char]0x201A + ']')
    $quoted = [string]$dict['{0} "{1}"']
    if ($quoted -eq '') { Write-Output 'lang-check does not find the pair of {0} "{1}": rule 9 no longer reads the pack'; exit 2 }
    $ownMark = $quoteMark.Match($quoted).Value
    foreach ($k in $keys) {
        $v = $dict[$k] -as [string]
        if ($v -eq $null) { continue }
        foreach ($m in $quoteMark.Matches($v)) { if (-not $quoted.Contains($m.Value)) { $markRules.Add("(""$($m.Value)"" is not the pack's quotation mark: $quoted) " + $k); break } }
        if ($ownMark -eq '' -or $v.Contains($ownMark)) { continue }
        foreach ($m in [regex]::Matches($k, '(?<!--profile )"([A-Z][^"{}]{1,40})"')) {
            if ($keys.Contains($m.Groups[1].Value)) { $markRules.Add("(names ""$($m.Groups[1].Value)"" without the pack's quotation marks: $quoted) " + $k); break }
        }
    }
    #    And one width: a pack that writes wide brackets (Japanese, Chinese - the pair of {0} ({1})) has the wide colon and
    #    brackets after its own letters, and no blank between a wide mark and a letter - "Now:" and "Undo (Ctrl+Z)" were
    #    narrow in three packs, and a quoted name stood between blanks.
    if (([string]$dict['{0} ({1})']).Contains([string][char]0xFF08)) {
        $letter = '[\p{IsHiragana}\p{IsKatakana}\p{IsCJKUnifiedIdeographs}]'
        $wideOpen = '[' + [char]0x201C + [char]0x300C + [char]0x300E + [char]0xFF08 + ']'
        $wideEnd = '[' + [char]0x201D + [char]0x300D + [char]0x300F + [char]0xFF09 + [char]0xFF1A + [char]0xFF1F + [char]0xFF01 + [char]0x3002 + [char]0x3001 + [char]0xFF0C + ']'
        $narrow = New-Object regex ($letter + '([:;,!?]( |$|' + $letter + ')| ?\()|\)' + $letter + '|' + $letter + ' ' + $wideOpen + '|' + $wideEnd + ' ' + $letter)
        foreach ($k in $keys) {
            $v = $dict[$k] -as [string]
            if ($v -ne $null -and $narrow.IsMatch($v)) { $markRules.Add("(a narrow mark, or a blank beside a wide one: ""$($narrow.Match($v).Value)"") " + $k) }
        }
    }
    # 10. Thai is written without spaces: a line ends between two words of "_words" (src\Core\LineBreaks.cs). So every
    #    stretch of Thai letters is made of listed words - one that is not breaks inside a word -, and every listed word is
    #    in a text: a word whose text was changed stays behind and cuts other words in two. (The language's own name is
    #    one word, and is never broken.)
    $listRules = New-Object System.Collections.Generic.List[string]
    $listed = @(([string]$dict['_words']).Split([char[]]@(' '), [StringSplitOptions]::RemoveEmptyEntries))
    $noSpaces = New-Object regex ('[\u0E00-\u0E7F]+')
    $made = New-Object regex ('^(?:' + (($listed | Sort-Object Length -Descending | ForEach-Object { [regex]::Escape($_) }) -join '|') + ')+$'), 'CultureInvariant'
    $seen = New-Object System.Collections.Generic.HashSet[string]
    foreach ($k in $keys) {
        $v = $dict[$k] -as [string]
        if ($v -eq $null) { continue }
        foreach ($m in $noSpaces.Matches($v)) {
            if ($seen.Add($m.Value) -and ($listed.Count -eq 0 -or -not $made.IsMatch($m.Value))) { $listRules.Add("(""$($m.Value)"" is not made of words of _words) " + $k) }
        }
    }
    $stretches = [string]::Join(' ', $seen)
    foreach ($w in $listed) { if ($stretches.IndexOf($w, [StringComparison]::Ordinal) -lt 0) { $listRules.Add("(no text has this word of _words) " + $w) } }
    $own = New-Object System.Collections.Generic.HashSet[string]   # the packages' texts this language's pack holds
    $code = ([string]$dict['_code']).ToLowerInvariant()
    foreach ($p in $packageTexts) { if (@($p[1]) -notcontains $code) { [void]$own.Add((Keyed 'package' $p[0])) } }
    # 11. a word that means something else in the language: "trigger" was a device driver in Persian, an operator in Hebrew
    #    and misspelled in Azerbaijani, and the laptop's lights were street lights in Russian - right in an effect that
    #    draws such lights alone. The README page of the language is held to it too.
    $termRules = New-Object System.Collections.Generic.List[string]
    $term = @{ fa = 'تریگر'; he = 'טריגר'; az = 'tətikləyici' }[$code]
    $wrongTerm = @{ fa = 'راه.?انداز(?!ی)'; he = 'מפעיל'; az = '[Tt]etikl'; ru = '\b[Оо]гн(и|ей|ям|ями|ях)\b' }[$code]
    if ($term) {
        $termsRead = 0
        foreach ($k in $keys) {
            if (-not [regex]::IsMatch($k, '\b[Tt]riggers?\b')) { continue }
            $termsRead++
            if (-not $packCulture.TextInfo.ToLower([string]$dict[$k]).Contains($term)) { $termRules.Add("(a trigger is ""$term"" in this language) " + $k) }
        }
        if ($termsRead -lt 10) { Write-Output "lang-check found only $termsRead texts that name a trigger: rule 11 no longer reads the pack"; exit 2 }
    }
    if ($code -eq 'ru') {
        foreach ($k in $keys) { $m = [regex]::Match([string]$dict[$k], $wrongTerm); if ($m.Success -and -not [regex]::IsMatch($k, '\b(chase|[Cc]ar|[Tt]ail|headlights|fully lit|greeting|flying|behind the lights|wander|Out-of-focus|colors of the lights)\b')) { $termRules.Add("(the laptop's lights are not ""$($m.Value)"") " + $k) } }
    }
    if ($wrongTerm) {
        $page = Join-Path $root "docs\i18n\README.$code.md"
        foreach ($m in [regex]::Matches([IO.File]::ReadAllText($page), $wrongTerm)) { $termRules.Add("(""$($m.Value)"" means something else) README.$code.md") }
    }
    $missing = @($src | Where-Object { -not $keys.Contains($_) }) + @($own | Where-Object { -not $keys.Contains($_) }) + $unitsMissing
    $extra = @($keys | Where-Object { -not $set.Contains($_) -and -not $own.Contains($_) } | Sort-Object)
    "PACK $($dict['_code']) ($($dict['_name']))  LITERALS $($src.Count + $own.Count)  KEYS $($keys.Count)  MISSING $($missing.Count)  EXTRA $($extra.Count)  DUPS $($dups.Count)  UNITS $unitCount  NUMBER RULES BROKEN $($numberRules.Count)  WORD RULES BROKEN $($wordRules.Count)  LAYOUT BROKEN $($layout.Count)  LABELS BROKEN $($labelRules.Count)  VALUES $($valueRules.Count)  MARKS $($markRules.Count)  WORD LIST $($listRules.Count)  TERMS $($termRules.Count)"
    if ($missing.Count -gt 0) { "---- MISSING (no entry in the pack) ----"; $missing }
    if ($dups.Count -gt 0) { "---- DUPS ----"; $dups }
    if ($numberRules.Count -gt 0) { "---- NUMBERS ----"; $numberRules }
    if ($wordRules.Count -gt 0) { "---- WORDS ----"; $wordRules }
    if ($layout.Count -gt 0) { "---- LAYOUT (one `"key`": `"value`" pair a line) ----"; $layout }
    if ($labelRules.Count -gt 0) { "---- LABELS (a choice named at a sentence's start, otherwise than the pack names it) ----"; $labelRules }
    if ($valueRules.Count -gt 0) { "---- VALUES ----"; $valueRules }
    if ($markRules.Count -gt 0) { "---- MARKS ----"; $markRules }
    if ($listRules.Count -gt 0) { "---- WORD LIST ----"; $listRules }
    if ($termRules.Count -gt 0) { "---- TERMS ----"; $termRules }
    # a key no text of the code is: a dead pair, listed always - the check counted them and passed
    if ($extra.Count -gt 0) { "---- EXTRA (no text of the code is this key any more: remove its pair) ----"; $extra }
    # a duplicate fails as a missing text does: the reader keeps the last value, so the other
    # translation is lost - the check listed them and still said LANG OK
    if ($missing.Count -gt 0 -or $dups.Count -gt 0 -or $extra.Count -gt 0 -or $numberRules.Count -gt 0 -or $wordRules.Count -gt 0 -or $layout.Count -gt 0 -or $labelRules.Count -gt 0 -or $valueRules.Count -gt 0 -or $markRules.Count -gt 0 -or $listRules.Count -gt 0 -or $termRules.Count -gt 0) { $failed = $true }
}
if ($failed) { exit 1 }
"LANG OK ($($packFiles.Count) packs)"
exit 0
