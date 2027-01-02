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

# What the build, the checks and the self-tests share: the .NET SDK and how it is called, the
# drivers' sources, the package checker and the temporary folder of a run. Dot-sourced by build\build.ps1,
# build\check.ps1 and the tools' scripts (tools\*.ps1). Until then build.ps1 and check.ps1 each kept a copy of all of it
# and the tools their own compiler path: a reference added to one copy would have weakened the other.

# The .NET SDK of the version Directory.Build.props names, which builds the app and every tool from their projects
# (rgb-manager-for-msi-laptops.csproj, tools\*.csproj): its dotnet in the folder DOTNET_ROOT names, else the one on the PATH. A machine
# without it is told where it is to be had.
# The compiler's warnings for code nothing uses are errors in every one of those builds (Directory.Build.props,
# WarningsAsErrors: a variable declared and never used, a private field never read, code that can never run, ...).
$DotnetMajor = [regex]::Match([IO.File]::ReadAllText("$PSScriptRoot\..\Directory.Build.props"), '<TargetFramework>net(\d+)\.0<').Groups[1].Value
function Find-Dotnet {
    $ways = @()
    if ($env:DOTNET_ROOT) { $ways += (Join-Path $env:DOTNET_ROOT 'dotnet.exe') }
    $onPath = Get-Command dotnet -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($onPath) { $ways += $onPath.Source }
    foreach ($w in $ways) {
        if (-not (Test-Path -LiteralPath $w)) { continue }
        if (@(& $w --list-sdks 2>$null | Where-Object { $_ -match "^$DotnetMajor\." }).Count -gt 0) { return $w }
    }
    return $null
}
$Dotnet = Find-Dotnet

# dotnet with these arguments; its exit code is left in $LASTEXITCODE for the caller - 2 and the reason without an SDK
function Invoke-Dotnet([string[]]$Arguments) {
    if (-not $Dotnet) { "The .NET $DotnetMajor SDK is needed: https://dotnet.microsoft.com/download/dotnet/$DotnetMajor.0 (or DOTNET_ROOT set to its folder)"; $global:LASTEXITCODE = 2; return }
    & $Dotnet @Arguments
}

# A project of the repository built into a folder of its own ($Out): its exe or dll and what it needs beside it. Quiet but
# for its errors.
function Build-Project([string]$Project, [string]$Out, [string[]]$More = @()) {
    Invoke-Dotnet (@('build', $Project, '-c', 'Release', '-o', $Out, '-nologo', '-v', 'q', '-clp:ErrorsOnly') + $More)
}

# The C# 5 compiler that ships with .NET Framework 4.8 (WINDIR: Windows need not be on C:): for the tools a user compiles by
# hand on a Windows without any SDK (tools\alc-recovery, its README) - build\check.ps1 -All compiles them so.
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"

# The compiler's warnings for code nothing uses stop those compiles too: a variable declared and never
# used or assigned and never read, a private field never used, assigned and never read
# or never assigned, an event never used, code that can never run.
$DeadCodeWarnings = '/warnaserror:0067,0162,0168,0169,0219,0414,0649'

# A csc call takes its arguments from a response file: one quoted argument a line, UTF-8 with its mark,
# which csc reads, for the letters of a user's folder that are not ASCII. The file has a name of its own for every call and
# is deleted afterwards. csc's exit code is left in $LASTEXITCODE for the caller; without a compiler it is 2, and the reason
# is on the output. The warnings for code nothing uses are errors in every call ($DeadCodeWarnings, above).
# An exe it compiles gets build\target-framework.cs: the mark of the .NET Framework it is built for,
# without which .NET runs an exe with the behaviour of 4.0 (no paths longer than 260 characters).
$TargetFrameworkSource = Join-Path $PSScriptRoot 'target-framework.cs'
function Invoke-Csc([string[]]$Arguments) {
    if (-not (Test-Path -LiteralPath $csc)) { "csc.exe not found: $csc (.NET Framework 4.8 is required)"; $global:LASTEXITCODE = 2; return }
    $rsp = Join-Path $env:TEMP ('rgb-manager-for-msi-laptops-csc-' + [guid]::NewGuid().ToString('N') + '.rsp')
    if (@($Arguments | Where-Object { $_ -ceq '/target:exe' }).Count -gt 0) { $Arguments = @($Arguments) + @($TargetFrameworkSource) }
    [IO.File]::WriteAllLines($rsp, [string[]]@(@($DeadCodeWarnings) + $Arguments | ForEach-Object { '"' + $_ + '"' }), (New-Object System.Text.UTF8Encoding($true)))
    try { & $csc "@$rsp" } finally { Remove-Item -LiteralPath $rsp -Force -ErrorAction SilentlyContinue }
}

# The package rules' checker - tools\package-check.cs with the engine's own rules (PackageValidator and what it reads,
# tools\package-check.csproj) - built into the folder $Out; its exe's path. The caller stops when it does not build.
function New-PackageChecker([string]$Root, [string]$Out) {
    $said = @(Build-Project "$Root\tools\package-check.csproj" $Out)
    if ($LASTEXITCODE -ne 0) { $said | ForEach-Object { "  " + $_ } | Write-Host; throw 'the package checker failed to build' }
    Join-Path $Out 'package-check.exe'
}

# Two lists of words hold the same words, case and all (their order does not count): the build compares the schema's
# word lists and the guides' list of assemblies with the code's. Case counts - the validator, a
# JSON Schema enum and C# are case-sensitive - and the build had compared with -ne, which let "performancemode" pass for
# "performanceMode" (measured). build\check.ps1 -All tries it with words that differ only in case.
function Test-SameWords($a, $b) {
    $x = @($a | Where-Object { $_ -ne $null } | Sort-Object -CaseSensitive -Unique)
    $y = @($b | Where-Object { $_ -ne $null } | Sort-Object -CaseSensitive -Unique)
    return $x.Count -gt 0 -and ($x -join "`n") -ceq ($y -join "`n")
}

# The code snippets the guides quote from a file (a "<!-- from: path -->" line before the code block): each line of the
# snippet is still in that file, in its order ("..." and "// ..." leave lines out). Returns the problems found (each a
# sentence) and the number of snippets. Case counts, as in C# (the build compared with -ne).
function Test-GuideSnippets([string]$Guides) {
    $count = 0; $problems = @()
    foreach ($md in @(Get-ChildItem -LiteralPath $Guides -Filter *.md)) {
        $lines = [IO.File]::ReadAllLines($md.FullName)
        for ($i = 0; $i -lt $lines.Length; $i++) {
            $m = [regex]::Match($lines[$i], '<!--\s*from:\s*(\S+)\s*-->')
            if (-not $m.Success) { continue }
            $rel = $m.Groups[1].Value
            $src = Join-Path $md.DirectoryName $rel
            if (-not (Test-Path -LiteralPath $src)) { $problems += "$($md.Name): the snippet's file $rel is not there"; continue }
            $j = $i + 1
            while ($j -lt $lines.Length -and $lines[$j].Trim() -eq '') { $j++ }
            if ($j -ge $lines.Length -or -not $lines[$j].TrimStart().StartsWith('```')) { $problems += "$($md.Name): no code block after the marker for $rel"; continue }
            $code = @([IO.File]::ReadAllLines($src) | ForEach-Object { $_.Trim() })
            $k = 0; $j++
            while ($j -lt $lines.Length -and -not $lines[$j].TrimStart().StartsWith('```')) {
                $t = $lines[$j].Trim(); $j++
                if ($t -eq '' -or $t -eq '...' -or $t -eq '// ...') { continue }   # an elision: lines of the file left out
                while ($k -lt $code.Length -and $code[$k] -cne $t) { $k++ }
                if ($k -ge $code.Length) { $problems += "$($md.Name): the snippet from $rel has a line that is not in the file (in its order): $t"; break }
                $k++
            }
            $count++
        }
    }
    New-Object PSObject -Property @{ Count = $count; Problems = $problems }
}

# The rule "names no laptop model" of the build's MODULAR check (here, so
# that build\check.ps1 -All can try it): a pattern that finds a laptop model in a line. The models
# come from the packages themselves: every board code, EC firmware family and product they name (a product without its
# trailing "*", and each word of it that has letters and digits: "GE68", "A2XW"), a series word the products begin with
# when a model number follows it ("Katana 15", "Vector GP68") and any MSI board code ("MS-1" and three letters or
# digits; not MS-1A2B, the guides' made-up example). The rule knew only the reference machine's names until then ("ge68",
# "raider", "15m1"). A series word alone is not refused: "vector glyph" and "pulse" are words of the app. Not seen: a
# model the packages do not name, written without its series.
# Case aside in no culture (CultureInvariant): in the Turkish culture "I" is not the capital of "i",
# and on a Turkish Windows "RAIDER 18", "TITAN 18" and "CROSSHAIR 16" passed the rule (measured). A model word
# that ends in a digit may have letters after it - MSI writes the reference machine "GE68HX" -, and so may a series'
# model number ("Vector GP68HX"): the rule wanted a word's end there, and they passed it (measured). Not the letters a
# to f: a color ("#a15f00") or a GUID holding "A15" is no model.
function New-ModelNamesRule([string]$Root) {
    $words = @(); $series = @()
    foreach ($d in @(Get-ChildItem -LiteralPath "$Root\packages" -Directory -ErrorAction SilentlyContinue)) {
        $pkg = [IO.File]::ReadAllText((Join-Path $d.FullName 'package.json'), [Text.Encoding]::UTF8) | ConvertFrom-Json
        $words += @($pkg.boards) + @($pkg.firmware) | Where-Object { $_ }
        foreach ($product in @($pkg.products | Where-Object { $_ })) {
            $name = $product.TrimEnd('*').Trim()
            $words += $name
            # (-cmatch: a class of letters in the current culture's case-insensitive -match does not take a Turkish "I")
            $words += @($name -split '\s+' | Where-Object { $_.Length -ge 3 -and $_ -cmatch '\d' -and $_ -cmatch '[A-Za-z]' })
            $series += ($name -split '\s+')[0]
        }
    }
    $patterns = @($words | Sort-Object -CaseSensitive -Unique | ForEach-Object {
        $end = if ($_ -cmatch '\d$') { '(?![0-9A-Fa-f])' } else { '(?![A-Za-z0-9])' }
        '(?<![A-Za-z0-9])' + [regex]::Escape($_) + $end
    })
    if ($series.Count -gt 0) { $patterns += '\b(?:' + (($series | Sort-Object -CaseSensitive -Unique | ForEach-Object { [regex]::Escape($_) }) -join '|') + ')\s+[A-Z]{0,2}\d{2}(?![0-9A-Fa-f])' }
    $patterns += '\bMS-1(?!A2B\b)[0-9A-Z]{3}\b'
    New-Object Text.RegularExpressions.Regex(($patterns -join '|'), 'IgnoreCase, CultureInvariant')
}

# A self-test's exit code as the tools' scripts promise it: 0 = every check passed, 1 = a check
# failed, 2 = it could not run. The tests turn a section's exception into a failed check (their Section) and a hang into
# exit code 1 (SelfTestShared.Watchdog); a crash past that - the CLR's own code, 0xE0434352 for an exception nobody
# caught, or a stack overflow - was handed on as it was. It counts as a failed check, and the script says so (on the
# console: a function's Write-Output would be part of what it returns).
function Get-SelfTestCode([int]$Code) {
    if ($Code -ge 0 -and $Code -le 2) { return $Code }
    [Console]::WriteLine("the self-test crashed (exit code $Code): counted as a failed check")
    return 1
}

# A self-test of tools\: its project (and those of $Also, built for their IL alone) built from the sources into a
# folder of this run, and run there with $Arguments ("<name>.dll" in them: that one's path in the folder), with TEMP
# its own and RMFML_REPO the repository (what reads the sources reads this checkout's). Its exit code - 2 when it
# could not run: it did not build, or its folder could not be made.
function Invoke-SelfTest([string]$Root, [string]$Name, [string[]]$Arguments = @(), [string[]]$Also = @()) {
    $code = 2
    $work = $null
    $repoBefore = $env:RMFML_REPO; $tempBefore = $env:TEMP; $tmpBefore = $env:TMP
    try {
        $work = New-RunTempFolder "rgb-manager-for-msi-laptops-$Name"
        # the projects are built by one run at a time: the build starts the self-tests side by side, and two builds of
        # one project write the same files under obj
        $turn = New-Object Threading.Mutex($false, 'rgb-manager-for-msi-laptops-selftest-build')
        try { [void]$turn.WaitOne() } catch [Threading.AbandonedMutexException] { }   # (a run that was stopped: the turn is ours)
        try {
            foreach ($p in @($Also) + @($Name)) {
                $said = @(Build-Project "$Root\tools\$p.csproj" $work)
                if ($LASTEXITCODE -ne 0) { $said | ForEach-Object { Write-Host $_ }; Write-Host "$p failed to build"; return 2 }
            }
        }
        finally { $turn.ReleaseMutex(); $turn.Dispose() }
        $runTemp = Join-Path $work 'temp'
        New-Item -ItemType Directory -Force $runTemp | Out-Null
        $env:RMFML_REPO = $Root
        $env:TEMP = $runTemp; $env:TMP = $runTemp
        $given = @($Arguments | ForEach-Object { if ($_ -like '*.dll' -and -not [IO.Path]::IsPathRooted($_)) { Join-Path $work $_ } else { $_ } })
        & (Join-Path $work "$Name.exe") @given | Write-Host
        $code = Get-SelfTestCode $LASTEXITCODE
    }
    catch { Write-Host "the self-test could not run: $($_.Exception.Message)"; $code = 2 }
    finally {
        $env:RMFML_REPO = $repoBefore; $env:TEMP = $tempBefore; $env:TMP = $tmpBefore   # (a variable that was not set: $null takes it away again)
        if ($work) { Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue }
    }
    return $code
}

# The temporary folder of one build or check run. Its intermediate files (the package checker, the version
# stamp, a throw-away check library) live in a folder named after the process, so two runs at once - two checkouts of
# the repository, a check beside a build - never write over each other's files; until then they all used the same names
# in %TEMP%. A folder whose process has ended (a run that stopped on an error) is removed by the next run.
function New-RunTempFolder([string]$Prefix) {
    Get-ChildItem -LiteralPath $env:TEMP -Directory -Filter "$Prefix-*" -ErrorAction SilentlyContinue | ForEach-Object {
        $n = 0
        if ([int]::TryParse($_.Name.Substring($Prefix.Length + 1), [ref]$n) -and -not (Get-Process -Id $n -ErrorAction SilentlyContinue)) {
            Remove-Item -LiteralPath $_.FullName -Recurse -Force -ErrorAction SilentlyContinue
        }
    }
    $dir = Join-Path $env:TEMP "$Prefix-$PID"
    New-Item -ItemType Directory -Force $dir | Out-Null
    $dir
}
