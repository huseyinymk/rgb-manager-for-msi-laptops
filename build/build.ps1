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

# RGB Manager for MSI Laptops - build script (Windows)
# The .NET SDK makes the app from rgb-manager-for-msi-laptops.csproj: one exe with .NET, the packages, the language packs and the
# libraries the windows are drawn with in it (the csproj says what and why). The language packs (languages\*.json) are
# embedded as resources RgbManagerForMsiLaptops.App.languages.<file>; the installer writes them into <install folder>\languages
# (editable copies, the source of new translations). The Linux packages: -Linux below.
# Usage: powershell -ExecutionPolicy Bypass -File build\build.ps1 [-Debug] [-Out path] [-Run] [-Linux] [-NoTests]
# -Out: the exe to write - a full path, or one relative to the current folder (a bare file name too); bin\rgb-manager-for-msi-laptops_windows.exe
# by default.
# -Run: starts the build as a development run afterwards (--dev): no installer window, a data folder of
# its own, the installed copy untouched - it refuses to start while the installed copy runs.
# Before the exe is made every check and self-test of the repository is run (build\check.ps1 -All, tools\*-selftest.ps1,
# tools\golden-trace.ps1; some minutes), and one that fails stops the build: there is no exe with a fault they know.
# -Run goes without them, and so does -NoTests: to try a change out.
# -Linux: the Linux packages as well, beside the exe: a .deb, one for Arch and an archive for the others
# (build\linux\make-packages.cs, which a Linux computer runs as "dotnet run --project build/linux").
param([switch]$Debug, [string]$Out = "", [switch]$Run, [switch]$Linux, [switch]$NoTests)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

# the SDK and how it is called, the package checker and this run's temporary folder: BuildCommon.ps1, shared with
# check.ps1 and the tools' scripts
. "$PSScriptRoot\BuildCommon.ps1"
if (-not $Dotnet) { Invoke-Dotnet @(); exit 2 }   # (says where the SDK is to be had)
# the build's own intermediate files (the package checker, the published app)
$tmp = New-RunTempFolder 'rgb-manager-for-msi-laptops-build'

# -Out is made a full path first, against PowerShell's current folder: a bare file name has no
# folder of its own (Split-Path gave "" and New-Item stopped the build), and .NET resolves a relative path against the
# process's folder, which Windows PowerShell does not keep in step with Set-Location - the lock test below then opened
# another file than Test-Path had found, took the idle exe for a running one and moved it aside
if ($Out -eq "") { $Out = "$root\bin\rgb-manager-for-msi-laptops_windows.exe" }
else { $Out = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Out) }

New-Item -ItemType Directory -Force (Split-Path -Parent $Out) | Out-Null

# A running copy of the previous build locks the output exe. Windows still allows renaming a running exe, so the
# old file is moved aside (<its name>.stale-<time>.exe; the process keeps working from it) and stale files that are
# no longer locked are removed on every build.
$outDir = Split-Path -Parent $Out
$outName = [IO.Path]::GetFileNameWithoutExtension($Out)
Get-ChildItem -LiteralPath $outDir -Filter "$outName.stale-*.exe" -ErrorAction SilentlyContinue | ForEach-Object { try { Remove-Item -LiteralPath $_.FullName -Force -ErrorAction Stop } catch { } }
if (Test-Path -LiteralPath $Out) {
    $locked = $false
    try { $fs = [IO.File]::Open($Out, 'Open', 'ReadWrite', 'None'); $fs.Close() } catch { $locked = $true }
    if ($locked) {
        $stale = Join-Path $outDir ("$outName.stale-" + (Get-Date -Format 'yyyyMMdd-HHmmss') + '.exe')
        Rename-Item -LiteralPath $Out -NewName (Split-Path -Leaf $stale)
        Write-Output "previous exe is running: moved aside as $(Split-Path -Leaf $stale)"
    }
}
$icon = "$PSScriptRoot\app.ico"
if (-not (Test-Path -LiteralPath $icon)) { & "$PSScriptRoot\make-icon.ps1" -Out $icon | Out-Null }

# the packages are checked before anything is compiled: a package that breaks a rule stops the build, with the reason.
# The checker is built whatever is there - the guides' template packages are checked with it after the build, and
# with it compiled only for packages\ a tree without that folder failed there on an undefined checker.
# With the JSON schema: a package the rules take and the schema an editor checks it with refuses is a schema
# that lies (docs\schemas\package.schema.json)
$pc = New-PackageChecker $root (Join-Path $tmp 'package-check')
$schemaFile = "$root\docs\schemas\package.schema.json"
if (Test-Path -LiteralPath "$root\packages") {
    & $pc "$root\packages" $schemaFile
    if ($LASTEXITCODE -ne 0) { throw 'a package in packages\ breaks the rules or the JSON schema (see above)' }
}

# the app knows no particular machine or driver: its code (src) reaches the drivers through the engine's
# interfaces alone - no namespace of a driver package (RgbManagerForMsiLaptops.Packages.*) - and names no laptop model, nor do its
# manifest and language packs. A line that breaks the rule stops the build, with its place.
# The laptop models the rule knows come from the packages themselves, in no culture's case (New-ModelNamesRule,
# BuildCommon.ps1 - build\check.ps1 -All tries it on the models it must see, on a Turkish Windows' culture too).
$modelNames = New-ModelNamesRule $root
$packageNamespace = [regex]'using\s+RgbManagerForMsiLaptops\.Packages|RgbManagerForMsiLaptops\.Packages\.[A-Z]'
$bound = @()
$watched = @(Get-ChildItem -LiteralPath "$root\src" -Recurse -Filter *.cs) + @(Get-Item -LiteralPath "$PSScriptRoot\app.manifest") + @(Get-ChildItem -LiteralPath "$root\languages" -Filter *.json -ErrorAction SilentlyContinue)
foreach ($f in $watched) {
    $rel = $f.FullName.Substring($root.Length + 1)
    $lines = [IO.File]::ReadAllLines($f.FullName)
    for ($i = 0; $i -lt $lines.Length; $i++) {
        if ($modelNames.IsMatch($lines[$i])) { $bound += "${rel}:$($i + 1): names a laptop model" }
        if ($f.Extension -eq '.cs' -and $packageNamespace.IsMatch($lines[$i])) { $bound += "${rel}:$($i + 1): uses a driver package's namespace" }
    }
}
if ($bound.Count -gt 0) { $bound | ForEach-Object { "MODULAR ERROR  $_" }; throw 'the app knows a particular machine or driver (see above): src reaches the drivers through the engine alone and names no laptop' }
"MODULAR OK ($($watched.Count) files: no driver namespace, no laptop model)"

# The version lives in Installer.Version (rgb-manager-for-msi-laptops.csproj stamps it into the exe and its manifest, and so does the
# terminal's command, src\Terminal): an installed copy tells from the file alone whether the build in its source folder is
# newer (Settings > Update). Read as UTF-8, as every other source this script reads.
$installerCs = [IO.File]::ReadAllText("$root\src\App\Installer.cs", [Text.Encoding]::UTF8)
# \b, as for the names below: Version itself, not a field such as DriverMinVersion above it
$ver = ([regex]::Match($installerCs, '\bVersion = "([^"]+)"')).Groups[1].Value
if ($ver -eq '') { throw 'Installer.Version not found in src\App\Installer.cs' }
# the exe's manifest names the app as well (build\app.manifest's <description>): it must be
# Installer.AppName, or a rename would leave the manifest's copy behind. Compared as the app compares
# texts, case and all (-cne): -ne let "RGB manager for MSI laptops" pass
$appName = ([regex]::Match($installerCs, '\bAppName = "([^"]+)"')).Groups[1].Value
$manifestName = ([xml][IO.File]::ReadAllText("$PSScriptRoot\app.manifest")).assembly.description
if ($manifestName -cne $appName) { throw "build\app.manifest's <description> ($manifestName) is not Installer.AppName ($appName)" }

# every fault found has its test, and no exe is made while one of them fails. Each in a Windows
# PowerShell of its own, which the checks need; what it said is shown when it failed. The checks first, then the
# three self-tests side by side: one after the other they took most of the build's time
if (-not $Run -and -not $NoTests) {
    foreach ($group in @('build\check.ps1 -All'), @('tools\loop-selftest.ps1', 'tools\effect-selftest.ps1', 'tools\golden-trace.ps1 compare')) {
        $runs = @(foreach ($t in $group) {
            $script, $more = $t -split ' '
            $said = Join-Path $tmp "$(Split-Path -Leaf $script).txt"
            $p = Start-Process powershell.exe -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$root\$script`" $more" -NoNewWindow -PassThru -RedirectStandardOutput $said -RedirectStandardError "$said.err"
            [void]$p.Handle   # (asked for while it runs: without it the exit code is not to be had later)
            [pscustomobject]@{ Name = $t; Process = $p; Said = $said }
        })
        foreach ($r in $runs) { $r.Process.WaitForExit() }
        foreach ($r in $runs) {
            if ($r.Process.ExitCode -eq 0) { "TESTS OK  $($r.Name)"; continue }
            $said = @(Get-Content -LiteralPath $r.Said, "$($r.Said).err")
            # (check.ps1 stops at its first fault, and names the places in the lines before it)
            $faults = @($said | Where-Object { $r.Name -notlike 'build\check*' -and $_ -match '^\s*FAIL|FAILED|error CS' })
            $(if ($faults.Count -gt 0) { $faults } else { $said | Select-Object -Last 30 })
        }
        $failed = @($runs | Where-Object { $_.Process.ExitCode -ne 0 } | ForEach-Object { "$($_.Name) (exit code $($_.Process.ExitCode))" })
        if ($failed.Count -gt 0) { throw "failed: $($failed -join ', '): no exe is made" }
    }
}

# the one file (rgb-manager-for-msi-laptops.csproj's settings for a build with a runtime), published into this run's folder and moved to $Out
$published = Join-Path $tmp 'publish'
Invoke-Dotnet @('publish', "$root\rgb-manager-for-msi-laptops.csproj", '-c', $(if ($Debug) { 'Debug' } else { 'Release' }), '-r', 'win-x64', '-o', $published, '-nologo', '-v', 'q', '-clp:ErrorsOnly')
if ($LASTEXITCODE -ne 0) { throw "Build failed (exit code $LASTEXITCODE)" }
$made = @(Get-ChildItem -LiteralPath $published -File)
if ($made.Count -ne 1 -or $made[0].Name -cne 'rgb-manager-for-msi-laptops.exe') { throw "the build made $($made.Count) file(s) ($(@($made | ForEach-Object { $_.Name }) -join ', ')), not the one exe" }
# THIRD-PARTY-NOTICES.md says that Avalonia's controls under the Microsoft Public License, which the GPL does
# not go together with, are not in the app: the build leaves out what nothing calls, and these must stay among it
$linked = "$root\obj\rgb-manager-for-msi-laptops\$(if ($Debug) { 'Debug' } else { 'Release' })\win-x64\linked\Avalonia.Controls.dll"
$left = [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($linked))
foreach ($n in @('AutoCompleteBox', 'CalendarItem', 'CalendarDatePicker', 'ISelectionAdapter')) { if ($left.Contains($n)) { throw "the build has Avalonia's $n in it, which is under the Microsoft Public License (THIRD-PARTY-NOTICES.md)" } }
# and the notices of .NET's own parts are those of the very .NET that was built in: its versions add to them
$runtime = [regex]::Match([IO.File]::ReadAllText("$root\obj\rgb-manager-for-msi-laptops\$(if ($Debug) { 'Debug' } else { 'Release' })\win-x64\rgb-manager-for-msi-laptops.deps.json"), 'runtimepack\.(Microsoft\.NETCore\.App\.Runtime\.win-x64)/([\d.]+)')
$packages = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { "$env:USERPROFILE\.nuget\packages" }
$given = [IO.File]::ReadAllText("$packages\$($runtime.Groups[1].Value)\$($runtime.Groups[2].Value)\THIRD-PARTY-NOTICES.TXT").Replace("`r`n", "`n").Trim()
if (-not [IO.File]::ReadAllText("$root\THIRD-PARTY-NOTICES.md").Contains($given)) {
    $behind = "THIRD-PARTY-NOTICES.md has not the notices of .NET $($runtime.Groups[2].Value), which is in the exe (its last part: the file THIRD-PARTY-NOTICES.TXT of the package $($runtime.Groups[1].Value))"
    # (a build to try a change out goes on: a later .NET of the same number must not stop an older source from building)
    if (($NoTests -or $Run) -and -not $env:GITHUB_ACTIONS) { Write-Warning $behind } else { throw $behind }
}
# and no folder of the computer it was built on: a library's symbols named one, with the account's name in it
# (rgb-manager-for-msi-laptops.csproj, TrimmerRemoveSymbols)
$body = [Text.Encoding]::GetEncoding(28591).GetString([IO.File]::ReadAllBytes($made[0].FullName))
foreach ($text in @("$root\obj\", "$root\src\")) {
    if ($body.IndexOf($text, [StringComparison]::OrdinalIgnoreCase) -ge 0 -or $body.IndexOf(($text.ToCharArray() -join [char]0), [StringComparison]::OrdinalIgnoreCase) -ge 0) { throw 'the exe names the folder it was built in' }
}
Move-Item -LiteralPath $made[0].FullName -Destination $Out -Force

# the guides cannot go stale: every package of docs\guides (the light driver's and the signal
# driver's templates) keeps the package rules, every snippet a guide quotes from a file (<!-- from: path --> before the
# code block) is still in that file, line for line, in its order, and the JSON schema's words are the code's. (Their
# code is compiled with the app by the loop self-test's project, tools\loop-selftest.csproj, which build\check.ps1 -All
# builds.)
$guides = "$root\docs\guides"
if (Test-Path -LiteralPath $guides) {
    $gp = @(& $pc $guides $schemaFile)
    if ($LASTEXITCODE -ne 0) { $gp | ForEach-Object { Write-Output $_ }; throw 'a package of docs\guides breaks the package rules (see above)' }
    $snips = Test-GuideSnippets $guides
    if ($snips.Problems.Count -gt 0) { $snips.Problems | ForEach-Object { Write-Output "GUIDE ERROR  $_" }; throw 'a snippet of the guides no longer matches its file (see above)' }
    # the JSON schema's word lists are the package checker's (docs\schemas\package.schema.json must not drift from it).
    # The checker names its lists itself (package-check --word-lists: the validator's, read by
    # reflection, and the package types): the build read them from PackageValidator.cs with a pattern, and the package
    # "type" - PackageTypes.All, written as constants - could not be read that way, so it was never compared, nor was
    # "ledIds". Compared case and all (-cne): the validator and a JSON Schema enum are case-sensitive.
    if (Test-Path -LiteralPath $schemaFile) {
        $schema = [IO.File]::ReadAllText($schemaFile, [Text.Encoding]::UTF8) | ConvertFrom-Json
        $checker = @{}
        foreach ($line in @(& $pc --word-lists)) { $m = [regex]::Match($line, '^(\w+): (.*)$'); if ($m.Success) { $checker[$m.Groups[1].Value] = @($m.Groups[2].Value -split ', ') } }
        if ($LASTEXITCODE -ne 0) { throw 'the package checker could not name its word lists' }
        # the value "ledIds" takes: the validator's one comparison ("usage")
        $ledIds = [regex]::Match([IO.File]::ReadAllText("$root\src\Engine\Packages\PackageValidator.cs"), '!"(\w+)"\.Equals\(ledIds\b')
        if (-not $ledIds.Success) { throw 'the value of "ledIds" is not found in PackageValidator.cs (the build looks for !"...".Equals(ledIds)' }
        $checker['LedIds'] = @($ledIds.Groups[1].Value)
        # a zone's "words": its own forms and the forms under a language code - the checker's
        # ZoneWordForms (the schema's "words" has no other properties, so a form the validator learns and the schema
        # does not refuses a package the checker takes)
        $words = $schema.definitions.zone.properties.words
        $wordForms = @($words.properties.PSObject.Properties | ForEach-Object { $_.Name })
        $languageForms = @($words.patternProperties.PSObject.Properties | ForEach-Object { $_.Value.properties.PSObject.Properties } | ForEach-Object { $_.Name })
        # the fields of one package type or zone shape: the schema's allOf entry that makes
        # the object that type when one of them is there ("if": { "anyOf": [ { "required": [...] } ] }, "then": the type),
        # found by a field of it (two entries make a keyboard zone: its keys' fields and the print / drawing pair). The
        # checker's lists of them (LightDriverFields, DeviceFields, EcMapFields, KeyboardZoneFields) were compared with
        # nothing at first
        function Get-TypeFields($allOf, [string]$type, [string]$field) {
            foreach ($e in @($allOf)) {
                $t = $e.then.properties.type
                if ($null -eq $t -or $t.const -ne $type -or $null -eq $e.if.anyOf) { continue }
                $names = @($e.if.anyOf | ForEach-Object { $_.required } | ForEach-Object { $_ })
                if ($names -contains $field) { return $names }
            }
            throw "the schema has no allOf entry that makes a $type of its field $field and others"
        }
        # ("status" makes a device package as well, but its rule of its own names the type - PackageValidator.DeviceFields)
        $deviceFields = @(Get-TypeFields $schema.allOf 'device' 'boards' | Where-Object { $_ -ne 'status' })
        # the fields only a number among a package's own readings has: the schema's entry that makes the kind
        # "number" of one of them
        $numberFields = @($schema.definitions.reading.allOf | Where-Object { $_.then.properties.kind.const -eq 'number' } | ForEach-Object { $_.if.anyOf } | ForEach-Object { $_.required } | ForEach-Object { $_ })
        $lists = @(
            @('package types', @($schema.properties.type.enum), 'PackageTypes'),
            @('LED id kinds', @($schema.properties.ledIds.enum), 'LedIds'),
            @('indicator names', @($schema.definitions.indicator.enum), 'IndicatorNames'),
            @('Fn functions', @($schema.definitions.fnFunction.enum), 'FnFunctions'),   # a key's "fn"
            @('yes / no signal names', @($schema.definitions.yesNoSignalName.enum), 'YesNoSignalNames'),   # an indicator color's "signal"
            @('signal names', @($schema.definitions.signalName.enum), 'SignalNames'),
            @('enumerated signal names', @($schema.definitions.enumeratedSignalName.enum), 'EnumeratedSignalNames'),
            @('zone types', @($schema.definitions.zone.properties.type.enum), 'ZoneTypes'),
            @('picture lights', @($schema.definitions.zone.properties.lights.enum), 'PictureLights'),   # a point's "lights"
            @('print layouts', @($schema.definitions.zone.properties.print.enum), 'PrintLayouts'),   # a keyboard's print
            @('strip edges', @($schema.definitions.zone.properties.edge.enum), 'StripEdges'),   # a strip's edge
            @('zone looks', @($schema.definitions.zone.properties.look.enum), 'ZoneLooks'),   # lights behind one surface
            # the fields of each object of a package: the schema refuses any other
            # (additionalProperties: false), as the checker does (PackageValidator.KnownFields) - a misspelled field was
            # passed over by both
            @('package fields', @($schema.properties.PSObject.Properties.Name), 'PackageFields'),
            @('requires fields', @($schema.properties.requires.properties.PSObject.Properties.Name), 'RequiresFields'),
            @('match fields', @($schema.properties.match.items.properties.PSObject.Properties.Name), 'MatchFields'),
            @('signal value fields', @($schema.definitions.signalValue.properties.PSObject.Properties.Name), 'SignalValueFields'),
            @('reading kinds', @($schema.definitions.reading.properties.kind.enum), 'ReadingKinds'),   # a package's own readings
            @('reading fields', @($schema.definitions.reading.properties.PSObject.Properties.Name), 'ReadingFields'),
            @('number reading fields', $numberFields, 'NumberReadingFields'),
            @('zone fields', @($schema.definitions.zone.properties.PSObject.Properties.Name), 'ZoneFields'),
            @('key fields', @($schema.definitions.key.properties.PSObject.Properties.Name), 'KeyFields'),
            @('virtual key fields', @($schema.definitions.virtualKey.properties.PSObject.Properties.Name), 'VirtualKeyFields'),
            @('LED fields', @($schema.definitions.stripLed.oneOf[1].properties.PSObject.Properties.Name), 'LedFields'),
            @('indicator color fields', @($schema.definitions.indicatorColor.properties.PSObject.Properties.Name), 'IndicatorColorFields'),
            @('color channels', @($schema.definitions.zone.properties.colorCorrection.properties.PSObject.Properties.Name), 'ColorChannels'),
            @('fields of a correction for some laptops', @($schema.definitions.zone.properties.colorCorrectionOn.items.properties.PSObject.Properties.Name), 'CorrectionOnFields'),
            @('EC signal fields', @($schema.definitions.ecSignal.properties.PSObject.Properties.Name), 'EcSignalFields'),
            @('EC value fields', @($schema.definitions.ecSignal.properties.values.items.properties.PSObject.Properties.Name), 'EcValueFields'),
            @('light driver fields', @(Get-TypeFields $schema.allOf 'lightDriver' 'match'), 'LightDriverFields'),
            @('device fields', $deviceFields, 'DeviceFields'),
            @('EC map fields', @(Get-TypeFields $schema.allOf 'ecMap' 'firmware'), 'EcMapFields'),
            @('keyboard zone fields', @(Get-TypeFields $schema.definitions.zone.allOf 'keyboard' 'keys'), 'KeyboardZoneFields'),
            @('zone word forms', $wordForms, 'ZoneWordForms'),
            @('zone word forms under a language code', $languageForms, 'ZoneWordForms')
        )
        $compared = @{}
        foreach ($l in $lists) {
            if (-not $checker.ContainsKey($l[2])) { throw "the package checker has no word list $($l[2]) (package-check --word-lists)" }
            if (-not (Test-SameWords $l[1] $checker[$l[2]])) { throw "the schema's $($l[0]) ($(@($l[1]) -join ', ')) are not the checker's $($l[2]) ($(@($checker[$l[2]]) -join ', '))" }
            $compared[$l[2]] = $true
        }
        # and every list the checker names is compared: a new one in the validator stops the build
        # until the schema's place for it is written here (ZoneWordForms was left out, and nothing said so)
        $uncompared = @($checker.get_Keys() | Where-Object { -not $compared.ContainsKey($_) } | Sort-Object)
        if ($uncompared.Count -gt 0) { throw "the package checker's word lists $($uncompared -join ', ') are compared with nothing in the schema (build.ps1, `$lists)" }
    }
    "GUIDES OK ($($snips.Count) snippet(s), schema lists as the checker's)"
}

if ($Linux) {
    Invoke-Dotnet @('run', '--project', "$root\build\linux\make-packages.csproj", '-c', 'Release', '-v', 'q', '--', (Split-Path -Parent $Out))
    if ($LASTEXITCODE -ne 0) { throw "the Linux packages were not made (exit code $LASTEXITCODE)" }
}

Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue
"BUILD OK -> $Out  (v$ver, $((Get-Item -LiteralPath $Out).Length) bytes)"

# -Run: the build starts as a development run (see Program.cs, DevRun); it says itself when another copy is running
if ($Run) {
    Start-Process -FilePath $Out -ArgumentList @('--dev') -WorkingDirectory (Split-Path -Parent $Out) | Out-Null
    "started as a development run: $Out --dev"
}
