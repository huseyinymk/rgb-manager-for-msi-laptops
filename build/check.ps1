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

# The checks of the repository (Windows: Windows PowerShell 5.1, with the .NET SDK).
# Usage: powershell -ExecutionPolicy Bypass -File build\check.ps1 [-All] [-RecordPackageVersions]
#        without -All: the app builds from its project, with every warning of code nothing uses an error, and so does the
#        spine alone - the engine and the drivers without the app (build\spine.csproj)
#        -All: every check of the repository first - the package versions, the packages and their JSON schema, the
#        guides' examples, the Markdown lines, the dead-code scan (tools\dead-code.cs) and the language pack
#        (tools\lang-check.ps1), the rules of the scripts and the sources below - then the app, the spine and every tool
#        of tools\ (the loop self-test's project builds the guides' drivers with the app)
#        -RecordPackageVersions: writes tests\package-versions.txt anew once the packages whose content changed have a new
#        version (and does nothing else)
param([switch]$All, [switch]$RecordPackageVersions)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
# the SDK and how it is called, the package checker and this run's temporary folder: BuildCommon.ps1, shared with
# build.ps1 and the tools' scripts
. "$PSScriptRoot\BuildCommon.ps1"
if (-not $Dotnet) { Invoke-Dotnet @(); exit 2 }   # (says where the SDK is to be had)

# A package's content - everything it ships: its package.json, the files beside it and a code
# package's driver folder - changes only with its version. tests\package-versions.txt keeps each package's id, version
# and a hash of that content: a package whose content differs from the one recorded for its version was changed without
# a new version, and a copy of the old content (an export, the LED mapping tool's) would stand beside the new one under
# one number - the store lets the built-in package win only at an equal version. (It has happened:
# one version with four contents.) The driver folder counts too: a driver's or a library's code is what
# its version stands for - a device package's "minVersion" asks for it, a driver's asks for its library's - and it
# counted for nothing, so the code of msi-ec, steelseries-common and steelseries-alc changed under the
# version it had. -All refuses such a package, and a new version not recorded yet; -RecordPackageVersions records the
# new versions and refuses the same as -All.
if ($All -or $RecordPackageVersions) {
    $ledger = "$root\tests\package-versions.txt"
    $sha = [Security.Cryptography.SHA256]::Create()
    $now = @{}
    foreach ($d in @(Get-ChildItem -LiteralPath "$root\packages" -Directory)) {
        # every file, by its path inside the package with "/" (a file beside package.json by its name alone)
        $names = [string[]]@(Get-ChildItem -LiteralPath $d.FullName -File -Recurse | ForEach-Object { $_.FullName.Substring($d.FullName.Length + 1).Replace('\', '/') })
        [Array]::Sort($names, [StringComparer]::Ordinal)
        $content = New-Object IO.MemoryStream
        foreach ($n in $names) {
            $nb = [Text.Encoding]::UTF8.GetBytes($n + [char]0); $content.Write($nb, 0, $nb.Length)
            $fb = [IO.File]::ReadAllBytes((Join-Path $d.FullName $n)); $content.Write($fb, 0, $fb.Length)
        }
        $hash = -join @($sha.ComputeHash($content.ToArray()) | ForEach-Object { $_.ToString('x2') })
        $version = ([IO.File]::ReadAllText((Join-Path $d.FullName 'package.json'), [Text.Encoding]::UTF8) | ConvertFrom-Json).version
        $now[$d.Name] = @([string]$version, $hash)
    }
    $old = @{}
    if (Test-Path -LiteralPath $ledger) { foreach ($l in [IO.File]::ReadAllLines($ledger)) { $p = @($l.Trim() -split '\s+'); if ($p.Count -eq 3) { $old[$p[0]] = @($p[1], $p[2]) } } }
    $unchangedVersion = @(); $unrecorded = @()
    foreach ($id in @($now.Keys | Sort-Object)) {
        $v = $now[$id][0]; $h = $now[$id][1]
        if (-not $old.ContainsKey($id)) { $unrecorded += "$id $v (new)"; continue }
        $ov = $old[$id][0]
        if ($h -cne $old[$id][1] -and [version]$v -le [version]$ov) { $unchangedVersion += "$id $v (recorded: $ov)" }
        elseif ($v -cne $ov -or $h -cne $old[$id][1]) { $unrecorded += "$id $ov -> $v" }
    }
    foreach ($id in @($old.Keys)) { if (-not $now.ContainsKey($id)) { $unrecorded += "$id (gone)" } }
    if ($unchangedVersion.Count -gt 0) { $unchangedVersion | ForEach-Object { "  " + $_ }; throw 'CHECK FAILED: a package changed without a new version (raise its "version", then build\check.ps1 -RecordPackageVersions)' }
    if ($RecordPackageVersions) {
        $lines = @($now.Keys | Sort-Object | ForEach-Object { $_ + ' ' + $now[$_][0] + ' ' + $now[$_][1] })
        [IO.File]::WriteAllText($ledger, ($lines -join "`n") + "`n", (New-Object System.Text.UTF8Encoding($false)))
        "PACKAGE VERSIONS RECORDED ($($unrecorded.Count) change(s)$(if ($unrecorded.Count -gt 0) { ': ' + ($unrecorded -join '; ') }))"
        if (-not $All) { exit 0 }
    }
    elseif ($unrecorded.Count -gt 0) { $unrecorded | ForEach-Object { "  " + $_ }; throw 'CHECK FAILED: a package version is not recorded yet (build\check.ps1 -RecordPackageVersions)' }
    else { "PACKAGE VERSIONS OK ($($now.Count) packages: each content under a version of its own)" }
    # A package's description says what the package is now, and where that is known from. What it was in an earlier version,
    # the days it was worked on and who asked for a change are not in it: they grew to a fifth of these texts once.
    $told = @(foreach ($d in @(Get-ChildItem -LiteralPath "$root\packages" -Directory)) {
        $text = [string]([IO.File]::ReadAllText((Join-Path $d.FullName 'package.json'), [Text.Encoding]::UTF8) | ConvertFrom-Json).description
        $m = [regex]::Match($text, '\b20\d\d-\d\d\b|\(\d+\.\d+\.\d+[,):;]|(?:^|\s)\d+\.\d+\.\d+(?::| \()|\buntil then\b|\bits owner (?!asks)')
        if ($m.Success) { $d.Name + ': "' + $m.Value.Trim() + '"' }
    })
    if ($told.Count -gt 0) { $told | ForEach-Object { "  " + $_ }; throw 'CHECK FAILED: the description of a package tells its history (a date, an earlier version, who asked for a change): it says what the package is now' }
    'PACKAGE DESCRIPTIONS OK (what each package is, not its history)'
}

# what the checks build lives in a folder of this run (New-RunTempFolder), removed at the end
$outDir = New-RunTempFolder 'rgb-manager-for-msi-laptops-check'

# -All also runs the package checker (the same one build.ps1 runs before it compiles)
if ($All -and (Test-Path -LiteralPath "$root\packages")) {
    $pc = New-PackageChecker $root (Join-Path $outDir 'package-check')
    $schemaFile = "$root\docs\schemas\package.schema.json"
    & $pc "$root\packages" $schemaFile
    if ($LASTEXITCODE -ne 0) { throw 'CHECK FAILED: a package breaks the rules or the JSON schema (see above)' }
    # the checker refuses what the build would leave behind without a word: a folder inside a
    # package (the build embeds its top-level files only) and a code package whose driver folder has no code - tried on
    # copies of the simulator's two packages in this run's folder
    $bad = Join-Path $outDir 'bad-packages'
    Copy-Item -Recurse -LiteralPath "$root\packages\simulator" -Destination (Join-Path $bad 'simulator')
    Copy-Item -Recurse -LiteralPath "$root\packages\simulator-matrix" -Destination (Join-Path $bad 'simulator-matrix')
    Get-ChildItem -LiteralPath (Join-Path $bad 'simulator\driver') -Recurse -Filter *.cs | Remove-Item -Force
    New-Item -ItemType Directory -Force (Join-Path $bad 'simulator-matrix\images') | Out-Null
    [IO.File]::WriteAllBytes((Join-Path $bad 'simulator-matrix\images\stray.png'), [byte[]](0x89, 0x50, 0x4E, 0x47))
    # and a file package.json does not name: the build embedded it and an export carried it along
    [IO.File]::WriteAllText((Join-Path $bad 'simulator-matrix\notes.txt'), 'a note')
    $said = @(& $pc $bad)
    $refused = $LASTEXITCODE -ne 0
    $noCode = @($said | Where-Object { $_ -like '*simulator: the "driver" folder of a lightDriver package has no code*' }).Count
    $folder = @($said | Where-Object { $_ -like '*simulator-matrix: "images" is a folder*' }).Count
    $unnamed = @($said | Where-Object { $_ -like '*simulator-matrix: "notes.txt" is a file nothing in package.json names*' }).Count
    if (-not $refused -or $noCode -ne 1 -or $folder -ne 1 -or $unnamed -ne 1) { $said | ForEach-Object { "  " + $_ }; throw 'CHECK FAILED: the package checker let a folder inside a package, a driver without code or a file nothing names pass' }
    'PACKAGE CHECKER OK (refuses a folder inside a package, a driver folder without code and a file package.json does not name)'
    # the JSON schema refuses what the rules refuse where an editor can see it - the schema said it
    # "describes the same rules" and took all four of these: copies of the simulator's matrix package without "requires",
    # with a "print" on its matrix and, being generic, with boards, and a copy of its driver whose candidateLeds pass
    # 0xFFFF. Each must be refused by the rules and by the schema. And a copy whose matrix has
    # "segments", a strip's alone: the schema's rule for it (an if / then) was held by nothing - taking it out failed no
    # check. And one whose matrix has "edge", a strip's alone as well.
    $both = Join-Path $outDir 'schema-packages'
    Copy-Item -Recurse -LiteralPath "$root\packages\simulator" -Destination (Join-Path $both 'simulator')
    Copy-Item -Recurse -LiteralPath "$root\packages\msi-ec" -Destination (Join-Path $both 'msi-ec')
    Copy-Item -Recurse -LiteralPath "$root\packages\msi-acpi" -Destination (Join-Path $both 'msi-acpi')   # the library it uses
    $matrixJson = [IO.File]::ReadAllText("$root\packages\simulator-matrix\package.json")
    $driverJson = [IO.File]::ReadAllText("$root\packages\simulator\package.json")
    $ecJson = [IO.File]::ReadAllText("$root\packages\ecmap-15m1\package.json")
    # and copies with a misspelled field, an author of a number, a check LED with a space and
    # an EC map's "on" of 2: the rules passed all four over until then, while the schema refused the last three
    $variants = @(
        @('simulator-matrix-typo', $matrixJson.Replace('"id": "simulator-matrix",', '"id": "simulator-matrix-typo",').Replace('"type": "matrix",', '"type": "matrix", "colorCorection": { "b": 0.5 },')),
        @('simulator-matrix-author', $matrixJson.Replace('"id": "simulator-matrix",', '"id": "simulator-matrix-author",') -creplace '"author": "[^"]*"', '"author": 5'),
        @('simulator-matrix-license', $matrixJson.Replace('"id": "simulator-matrix",', '"id": "simulator-matrix-license",').Replace('"license": "GPL-3.0-only",', '"license": 5,')),
        @('simulator-matrix-check', $matrixJson.Replace('"id": "simulator-matrix",', '"id": "simulator-matrix-check",').Replace('"matrix:0",', '"matrix: 0",')),
        @('ecmap-on2', $ecJson.Replace('"id": "ecmap-15m1",', '"id": "ecmap-on2",').Replace('"on": 1,', '"on": 2,')),
        @('simulator-matrix-no-driver', $matrixJson.Replace('"id": "simulator-matrix",', '"id": "simulator-matrix-no-driver",').Replace('"requires": { "driver": "simulator", "minVersion": "1.0.0" },', '')),
        @('simulator-matrix-print', $matrixJson.Replace('"id": "simulator-matrix",', '"id": "simulator-matrix-print",').Replace('"type": "matrix",', '"type": "matrix", "print": "en-US",')),
        @('simulator-matrix-boards', $matrixJson.Replace('"id": "simulator-matrix",', '"id": "simulator-matrix-boards",').Replace('"generic": true,', '"generic": true, "boards": ["MS-1A2B"],')),
        @('simulator-matrix-segments', $matrixJson.Replace('"id": "simulator-matrix",', '"id": "simulator-matrix-segments",').Replace('"type": "matrix",', '"type": "matrix", "segments": 3,')),
        @('simulator-matrix-squares', $matrixJson.Replace('"id": "simulator-matrix",', '"id": "simulator-matrix-squares",').Replace('"type": "matrix",', '"type": "matrix", "squareSize": 0.6,')),   # a strip's square size
        @('simulator-matrix-edge', $matrixJson.Replace('"id": "simulator-matrix",', '"id": "simulator-matrix-edge",').Replace('"type": "matrix",', '"type": "matrix", "edge": "front",')),   # a strip's edge
        @('simulator-matrix-fixed', $matrixJson.Replace('"id": "simulator-matrix",', '"id": "simulator-matrix-fixed",').Replace('"type": "matrix",', '"type": "matrix", "fixedColor": "red",')),   # a color of its own that is none
        @('simulator-matrix-reasons', $matrixJson.Replace('"id": "simulator-matrix",', '"id": "simulator-matrix-reasons", "reasons": { "It needs rights.": { "tr": "Hak gerekir." } },')),
        @('simulator-beside', $driverJson.Replace('"id": "simulator",', '"id": "simulator-beside",').Replace('"simulated": true,', '"simulated": true, "notBeside": "lamp",')),
        @('simulator-kernel', $driverJson.Replace('"id": "simulator",', '"id": "simulator-kernel",').Replace('"simulated": true,', '"simulated": true, "kernelLights": ["../light"],')),
        @('simulator-wide', $driverJson.Replace('"id": "simulator",', '"id": "simulator-wide",').Replace('"simulated": true,', '"simulated": true, "candidateLeds": "0x0-0x10000",'))
    )
    foreach ($v in $variants) {
        if ($v[1] -ceq $matrixJson -or $v[1] -ceq $driverJson -or $v[1] -ceq $ecJson -or -not $v[1].Contains('"id": "' + $v[0] + '"')) { throw "CHECK FAILED: the schema's test could not make the package $($v[0]) (the simulator's or the EC map's package.json changed its form)" }
        New-Item -ItemType Directory -Force (Join-Path $both $v[0]) | Out-Null
        [IO.File]::WriteAllText((Join-Path $both "$($v[0])\package.json"), $v[1])
        if ($v[0] -in 'simulator-wide', 'simulator-beside', 'simulator-kernel') { Copy-Item -Recurse -LiteralPath "$root\packages\simulator\driver" -Destination (Join-Path $both "$($v[0])\driver") }
    }
    $said = @(& $pc $both $schemaFile)
    $missed = @()
    foreach ($v in $variants) {
        $mine = @($said | Where-Object { $_ -like ('PACKAGE ERROR  ' + $v[0] + ': *') })
        $bySchema = @($mine | Where-Object { $_ -like '*: the JSON schema refuses it - *' }).Count
        if ($mine.Count - $bySchema -lt 1) { $missed += "$($v[0]): the rules take it" }
        if ($bySchema -lt 1) { $missed += "$($v[0]): the JSON schema takes it" }
    }
    if ($missed.Count -gt 0) { $said + $missed | ForEach-Object { "  " + $_ }; throw 'CHECK FAILED: the JSON schema and the package rules disagree (see above)' }
    'SCHEMA OK (every package keeps it; it refuses what the rules refuse: a device package without "requires", a "print" on a matrix, "segments" or "edge" on a matrix, a generic package with boards, candidateLeds past 0xFFFF, a misspelled field, an author or a license of a number, a check LED with a space, an EC map''s "on" of 2)'
    # ...and takes what the rules take: the build held that on the packages of the repository alone,
    # and the schema refused fields the rules took - a design's point without LEDs yet, an EC map's "valid", "max", "on",
    # "event" and a value's "with", a key's "label" and "group", a virtual key's "label", the package's "names". Packages
    # the rules take, with every field the format has, beside the drivers they need: no sentence, neither the rules' nor
    # the schema's
    $takes = Join-Path $outDir 'schema-takes'
    Copy-Item -Recurse -LiteralPath "$root\packages\simulator" -Destination (Join-Path $takes 'simulator')
    Copy-Item -Recurse -LiteralPath "$root\packages\msi-ec" -Destination (Join-Path $takes 'msi-ec')
    Copy-Item -Recurse -LiteralPath "$root\packages\msi-acpi" -Destination (Join-Path $takes 'msi-acpi')
    $taken = @(
        @('design-point', '{ "id": "design-point", "type": "device", "status": "design", "name": "A design", "version": "1.0.0", "zones": [ { "id": "logo", "type": "point", "size": [1, 1], "leds": [] } ] }'),
        @('ecmap-fields', '{ "id": "ecmap-fields", "type": "ecMap", "name": "An EC map", "names": { "tr": "Bir harita" }, "version": "1.0.0", "author": "test", "license": "GPL-3.0-only", "description": "Every field.", "requires": { "driver": "msi-ec", "minVersion": "1.0.0" }, "firmware": ["1A2B"], "signals": { "cpuTemp": { "address": "0x68", "unit": "C", "valid": [1, 120], "max": 120, "verified": true }, "fnLock": { "address": "0xD9", "bit": 1, "on": 0, "event": "0x22005C", "verified": false }, "scenario": { "address": "0xD2", "with": "0xD4", "values": [ { "value": "0xC4", "with": "0x0D", "name": "extreme" }, { "value": 193, "name": "balanced" } ] } } }'),
        # and one with readings of its own, every field of them, and a keyboard whose keys name them
        @('ecmap-readings', '{ "id": "ecmap-readings", "type": "ecMap", "name": "An EC map", "version": "1.0.0", "requires": { "driver": "msi-ec" }, "firmware": ["1A2C"], "readings": { "vrmTemp": { "kind": "number", "name": "A temperature", "names": { "tr": "Bir derece" }, "unit": "C", "min": -5.5, "max": 110, "step": 0.5, "margin": 2 }, "usbPower": { "kind": "yesNo", "name": "A switch" }, "gpuMode": { "kind": "choice", "name": "A mode", "values": [ { "id": "hybrid", "name": "Hybrid", "names": { "tr": "Karma" }, "aliases": ["Both"], "color": "#00ff00" }, { "id": "discrete", "name": "Discrete" } ] } }, "signals": { "vrmTemp": { "address": "0x41", "high": "0x40", "factor": 478000, "inverse": true, "offset": -0.5, "valid": [1, 65535], "max": 99.5 }, "usbPower": { "address": 9, "bit": 3, "valid": [0, 254] }, "gpuMode": { "address": 10, "with": 11, "values": [ { "value": 1, "with": 2, "name": "hybrid" }, { "value": 2, "name": "discrete" } ] } } }'),
        @('keyboard-readings', '{ "id": "keyboard-readings", "type": "device", "name": "A keyboard", "version": "1.0.0", "requires": { "driver": "simulator" }, "generic": true, "zones": [ { "id": "keyboard", "type": "keyboard", "size": [3, 1], "keys": [ { "led": 4, "key": 4, "x": 0, "y": 0, "w": 1, "h": 1, "fn": "gpuMode", "indicator": "usbPower", "indicatorColor": { "color": "#ffffff", "signal": "usbPower", "signalColor": "#ff9a1e" } }, { "led": 5, "key": 5, "x": 1, "y": 0, "w": 1, "h": 1, "fn": "coolerBoost" }, { "led": 6, "key": 6, "x": 2, "y": 0, "w": 1, "h": 1, "fn": "usbPower", "indicator": "cameraInUse" } ] } ] }'),
        @('keyboard-fields', '{ "id": "keyboard-fields", "type": "device", "name": "A keyboard", "names": { "tr": "Bir klavye" }, "version": "1.0.0", "author": "test", "license": "GPL-3.0-only", "description": "Every field.", "requires": { "driver": "simulator", "minVersion": "1.0.0" }, "boards": ["MS-1A2B"], "products": ["Prima 16*"], "families": ["PR"], "check": ["keyboard:0x04"], "zones": [ { "id": "keyboard", "type": "keyboard", "name": "Keyboard", "names": { "tr": "Klavye" }, "words": { "label": "Keyboard", "tr": { "label": "Klavye" } }, "size": [3, 1], "rows": 1, "snapRows": true, "print": "en-US", "colorCorrection": { "r": 1, "g": 1, "b": 0.5 }, "dimmest": 5, "fixedColor": "#ff0000", "keys": [ { "led": "0x04", "key": "0x04", "label": "A", "group": "main", "x": 0, "y": 0, "w": 1, "h": 1, "row": 0, "indicator": "capsLock", "indicatorColor": { "color": "#ffffff", "signal": "dgpuActive", "signalColor": "#ff9a1e" } }, { "led": 5, "key": 5, "x": 1, "y": 0, "w": 1, "h": 1, "fn": "touchpad" } ], "virtualKeys": [ { "key": "0x2C", "label": "Space", "x": 2, "y": 0, "w": 1, "h": 1, "row": 0 } ] } ] }'),
        @('lights-fields', '{ "id": "lights-fields", "type": "device", "name": "Lights", "version": "1.0.0", "requires": { "driver": "simulator" }, "zones": [ { "id": "glow", "type": "strip", "size": [3, 1], "segments": 2, "edge": "front", "leds": [ { "led": 1, "x": 0.5, "y": 0.5 }, { "led": 2, "x": 1.5 }, { "led": 3, "x": 2.5, "y": 0.5 } ] }, { "id": "grid", "type": "matrix", "size": [2, 1], "rows": 1, "columns": 2, "leds": [ { "led": 10, "x": 0.5, "y": 0.5, "row": 0 }, { "led": 11, "x": 1.5, "y": 0.5 } ] }, { "id": "logo", "type": "point", "size": [1, 1], "leds": [20] } ] }')
    )
    foreach ($v in $taken) {
        New-Item -ItemType Directory -Force (Join-Path $takes $v[0]) | Out-Null
        [IO.File]::WriteAllText((Join-Path $takes "$($v[0])\package.json"), $v[1])
    }
    $said = @(& $pc $takes $schemaFile)
    if ($LASTEXITCODE -ne 0) { $said | ForEach-Object { "  " + $_ }; throw 'CHECK FAILED: the JSON schema (or the rules) refuse a package with every field the format has (see above)' }
    'SCHEMA TAKES OK (a design''s point without LEDs, EC maps, keyboards and lights with every field the format has, readings of a map''s own among them: no rule and no schema refuses them)'
    # tools\new-driver.ps1: a driver of each kind made from the guides' templates in this run's folder keeps
    # the rules and the schema, has no word of the template's own left where its names go, and compiles with the engine;
    # an id that is a package's already, or is none, is refused
    $fresh = Join-Path $outDir 'new-drivers'
    $madeNow = @(& "$root\tools\new-driver.ps1" -Kind signal -Id check-new-signal -Name 'A new source' -Author 'check' -Into $fresh) + @(& "$root\tools\new-driver.ps1" -Kind light -Id check-new-light -Name 'A new controller' -Into $fresh)
    $freshCode = @(Get-ChildItem -LiteralPath $fresh -Recurse -Filter *.cs | ForEach-Object { $_.FullName })
    $said = @(& $pc $fresh $schemaFile)
    $kept = $LASTEXITCODE -eq 0
    $left = @(Get-ChildItem -LiteralPath $fresh -Recurse -File | Where-Object { [IO.File]::ReadAllText($_.FullName) -cmatch 'Template|template-|Copy the folder' } | ForEach-Object { "$($_.Name): still the template's" })
    $names = @(Get-ChildItem -LiteralPath $fresh -Directory | ForEach-Object { ([IO.File]::ReadAllText((Join-Path $_.FullName 'package.json'), [Text.Encoding]::UTF8) | ConvertFrom-Json).name }) -join ' / '
    if (-not $kept -or $left.Count -gt 0 -or $freshCode.Count -ne 3 -or $names -cne 'A new controller / A new source') { $madeNow + $said + $left + @($names) | ForEach-Object { "  " + $_ }; throw 'CHECK FAILED: tools\new-driver.ps1 made a package that breaks the rules, or left the template''s names in it (see above)' }
    $compiled = @(Build-Project "$root\build\spine.csproj" (Join-Path $outDir 'new-drivers') @("-p:Extra=$fresh"))
    if ($LASTEXITCODE -ne 0) { $compiled | ForEach-Object { "  " + $_ }; throw 'CHECK FAILED: a driver tools\new-driver.ps1 made does not build with the engine' }
    foreach ($taken in @('msi-ec', 'Acme')) {
        $said = @(& "$root\tools\new-driver.ps1" -Kind signal -Id $taken -Name 'x' -Into $fresh)
        if ($LASTEXITCODE -ne 1 -or (Test-Path -LiteralPath (Join-Path $fresh $taken))) { $said | ForEach-Object { "  " + $_ }; throw "CHECK FAILED: tools\new-driver.ps1 took the id $taken" }
    }
    'NEW DRIVER OK (tools\new-driver.ps1: a driver of each kind keeps the rules and compiles with the engine as it is made)'
    # a schema with a keyword the checker does not know: it says so in a sentence and ends with 2
    # ("could not run") before any package - a stack trace and the exit code -532462766 until then
    $odd = Join-Path $outDir 'odd.schema.json'
    [IO.File]::WriteAllText($odd, [IO.File]::ReadAllText($schemaFile).Replace('"type": "object",', '"type": "object", "else": {},'))
    # - and so it does for a folder without packages: the whole schema is read before any package, not only the parts a
    # package leads to (Unreadable; a run without it passed such a schema as "PACKAGES OK (0)")
    $noPackages = Join-Path $outDir 'no-packages'
    New-Item -ItemType Directory -Force $noPackages | Out-Null
    foreach ($folder in @($takes, $noPackages)) {
        $said = @(& $pc $folder $odd)
        $code = $LASTEXITCODE
        if ($code -ne 2 -or @($said | Where-Object { $_ -like 'the schema cannot be used: *does not know the keyword "else"*' }).Count -ne 1) { $said | ForEach-Object { "  " + $_ }; throw "CHECK FAILED: the package checker met a schema keyword it does not know ($(Split-Path -Leaf $folder)) and ended with $code, not a sentence and 2" }
    }
    'SCHEMA KEYWORDS OK (a keyword the checker does not know is a sentence and exit code 2, with packages and without)'
    # the sentences Device packages (section 4) shows as the rules' own are theirs: the reference
    # machine's two device packages, broken the way the examples say - the logo given the bar's LED 0x01, the keyboard's
    # F1 (LED 0x3A) without its "key" - make exactly those sentences. The guide said "key 12" for LED 0x3A, which is the
    # zone's key 2 (key 12 is F11).
    $ex = Join-Path $outDir 'guide-examples'
    foreach ($id in @('steelseries-common', 'steelseries-klc', 'steelseries-alc', 'matrix-bar-logo-1st-version', 'steelseries-per-key-rgb-keyboard-1st-version')) {
        Copy-Item -Recurse -LiteralPath "$root\packages\$id" -Destination (Join-Path $ex $id)
    }
    $breaks = @(
        @('matrix-bar-logo-1st-version', '"leds": [0], "drawing": "logo.json"', '"leds": [1], "drawing": "logo.json"'),
        @('steelseries-per-key-rgb-keyboard-1st-version', '{ "led": "0x3A", "key": "0x3A", "label": "F1"', '{ "led": "0x3A", "label": "F1"')
    )
    foreach ($b in $breaks) {
        $file = Join-Path $ex "$($b[0])\package.json"
        $json = [IO.File]::ReadAllText($file)
        if (-not $json.Contains($b[1])) { throw "CHECK FAILED: the guide's examples cannot be made - $($b[0])'s package.json has no $($b[1]) any more" }
        [IO.File]::WriteAllText($file, $json.Replace($b[1], $b[2]))
    }
    $made = @(& $pc $ex | ForEach-Object { $_ -replace '^PACKAGE ERROR  ', '' })
    $guide = [IO.File]::ReadAllText("$root\docs\guides\device-packages.md", [Text.Encoding]::UTF8)
    $block = [regex]::Match($guide, 'Each broken rule is one plain sentence[^\n]*\n+```text\n(.*?)\n```', [Text.RegularExpressions.RegexOptions]::Singleline)
    $shown = @($block.Groups[1].Value -split "`n" | Where-Object { $_.Trim() -ne '' })
    $untrue = @($shown | Where-Object { $made -cnotcontains $_ })
    if (-not $block.Success -or $shown.Count -ne 2 -or $untrue.Count -gt 0) { $made + @($untrue | ForEach-Object { 'NOT MADE: ' + $_ }) | ForEach-Object { "  " + $_ }; throw 'CHECK FAILED: Device packages, section 4, shows a sentence the rules do not make (see above)' }
    'GUIDE EXAMPLES OK (the rules make the two sentences Device packages shows)'
}
# -All also keeps the Markdown files' prose within the guides' 120 columns: lines left over it by
# an edit (the guides had seven, up to 177 characters). Tables, code blocks and indented code are left as they are.
# The README pages in the languages written without spaces between the words keep a paragraph on one line: a line
# end within it would be a space on the page.
if ($All) {
    $long = @()
    foreach ($md in @(Get-ChildItem -LiteralPath $root -File -Filter *.md) + @(Get-ChildItem -LiteralPath "$root\docs", "$root\tools" -Recurse -Filter *.md)) {
        if ($md.Name -match '^README\.(ja|th|zh-CN|zh-TW)\.md$') { continue }
        $inCode = $false; $n = 0
        foreach ($l in [IO.File]::ReadAllLines($md.FullName)) {
            $n++
            if ($l.TrimStart().StartsWith('```')) { $inCode = -not $inCode; continue }
            if ($inCode -or $l.StartsWith('|') -or $l.StartsWith('    ')) { continue }
            if ($l.Length -gt 120) { $long += ($md.FullName.Substring($root.Length + 1) + ":" + $n + " (" + $l.Length + " characters)") }
        }
    }
    if ($long.Count -gt 0) { $long | ForEach-Object { "  " + $_ }; throw 'CHECK FAILED: a line of prose over 120 columns (wrap it as the text around it is wrapped)' }
    'MARKDOWN LINES OK (the prose within 120 columns)'
}
# -All also looks for code nothing uses ("a dead-code scan in the build"):
# - tools\dead-code.cs: a private or internal member (in a tool a public one too; a public one of a type that is not
#   public) whose name appears nowhere it could be reached from, a field of a class that is only ever assigned, a member
#   that is not private and is used only inside its own type, and a file of tools\, docs\ or build\ that nothing names -
#   what it cannot see, its header says. The scan itself is tried on a repository made up in this
#   run's folder: each kind of finding it must make, and the cases it must leave alone (a timer's field, a structure's
#   field, a name reached by reflection, a method a base list may ask for);
# - the compiler's own warnings for code nothing uses are errors in every build: Directory.Build.props makes them so for
#   every project of the repository (tried: a variable declared and never used stops a build), and Invoke-Csc
#   (BuildCommon.ps1) passes $DeadCodeWarnings to the tools a user compiles by hand, tools\alc-recovery's (compiled so here)
# - and nothing silences a warning: no /nowarn, /warn:0-3 (CS0649 is a warning of level 4:
#   measured, /warn:3 let it pass) or /warnaserror- in a script of build\ or tools\ (either spelling, "-" or "/", any
#   case: csc takes them all), no project or props file that takes one of the seven off (NoWarn, WarningsNotAsErrors,
#   TreatWarningsAsErrors), and no "#pragma warning disable" in the code of src, packages, tools or docs;
# - tools\lang-check.ps1: a key of the language pack that no text of the code is (EXTRA) fails it as a missing one does -
#   run from here as well, under Windows PowerShell 5.1 (its JSON reader needs .NET Framework).
if ($All) {
    $dcBuilt = @(Build-Project "$root\tools\dead-code.csproj" (Join-Path $outDir 'dead-code'))
    if ($LASTEXITCODE -ne 0) { $dcBuilt | ForEach-Object { "  " + $_ }; throw 'the dead-code scan failed to build' }
    $dc = Join-Path $outDir 'dead-code\dead-code.exe'
    & $dc $root
    if ($LASTEXITCODE -ne 0) { throw 'CHECK FAILED: code or a file nothing uses (see above)' }
    # the scan on a made-up repository: the tools' files it reads (empty), a script that names them, and the planted code
    $made = Join-Path $outDir 'dead-code-plant'
    foreach ($d in @('src', 'packages', 'tools', 'docs\guides', 'build')) { New-Item -ItemType Directory -Force (Join-Path $made $d) | Out-Null }
    $toolFiles = @('loop-selftest.cs', 'reference-machine.cs', 'selftest-shared.cs', 'effect-selftest.cs', 'golden-trace.cs', 'package-check.cs', 'dead-code.cs')
    foreach ($tf in $toolFiles) { [IO.File]::WriteAllText((Join-Path $made "tools\$tf"), "static class Tool { }`n") }
    # a tool of no list, in a folder of its own (as tools\alc-recovery's are): scanned as an exe of its own
    New-Item -ItemType Directory -Force (Join-Path $made 'tools\sub') | Out-Null
    [IO.File]::WriteAllText((Join-Path $made 'tools\sub\Probe.cs'), "// a tool no list names`nstatic class Probe`n{`n    static void Main() { }`n    static void NeverCalled() { }`n}`n")
    [IO.File]::WriteAllText((Join-Path $made 'build\names.ps1'), "# $($toolFiles -join ' ') Probe.cs`n")
    [IO.File]::WriteAllText((Join-Path $made 'src\Planted.cs'), @'
// the made-up repository of build\check.ps1 -All (names.ps1 names its tools)
namespace Plant
{
    class Writes
    {
        public int WrittenOnly;                        // DEAD: only assigned
        System.Threading.Timer _keptTimer;             // left alone: the field keeps the timer
        public void Set(int v) { WrittenOnly = v; _keptTimer = new System.Threading.Timer(delegate { }, null, 1, 1); _param = v; }
        int _param;                                    // DEAD: only assigned (the compiler says nothing: v is no constant)
    }
    struct Native { public int Size; }                 // left alone: Windows reads a structure's fields
    class Own { internal int OwnOnly; void Bump() { OwnOnly++; Bump(); } }   // OWN: used only inside Own
    class Pub { public void NobodyCalls() { } }         // DEAD: public, in a type that is not
    class Reflected { internal int ByName; }            // left alone: reached by its name
    class Based : System.IDisposable { public void Dispose() { } }   // left alone: a base list may ask for it
    static class User
    {
        static void Go()
        {
            new Writes().Set(1);
            var n = new Native(); n.Size = 4;
            new Pub(); new Own(); new Reflected(); new Based();
            typeof(Reflected).GetField("ByName");
            Go();
        }
    }
}
'@)
    $said = @(& $dc $made)
    $scanned = $LASTEXITCODE
    $wrong = @()
    foreach ($want in @('DEAD  src\Planted.cs:6 field (public, in a type that is not) WrittenOnly: only assigned', 'DEAD  src\Planted.cs:9 field (private) _param: only assigned',
                        'OWN   src\Planted.cs:12 field (internal) OwnOnly: used only inside Own', 'DEAD  src\Planted.cs:13 method (public, in a type that is not) NobodyCalls: nothing uses it',
                        'DEAD  tools\sub\Probe.cs:5 method (private, Probe) NeverCalled: nothing uses it')) {
        if (@($said | Where-Object { $_.StartsWith($want, [StringComparison]::Ordinal) }).Count -ne 1) { $wrong += "not found: $want" }
    }
    foreach ($spared in @('_keptTimer', 'Size', 'ByName', 'Dispose')) { if (@($said | Where-Object { $_ -cmatch ('\b' + $spared + ':') }).Count -gt 0) { $wrong += "refused: $spared" } }
    if ($scanned -ne 1 -or $wrong.Count -gt 0) { $said + $wrong | ForEach-Object { "  " + $_ }; throw 'CHECK FAILED: the dead-code scan (tools\dead-code.cs) no longer finds what it should, or refuses what it should leave alone (see above)' }
    # every build makes the dead-code warnings errors: a variable declared and never used stops one - a project made in the
    # repository's obj folder, where Directory.Build.props reaches it as it reaches every project
    $unusedDir = Join-Path $root "obj\check-unused-$PID"
    New-Item -ItemType Directory -Force $unusedDir | Out-Null
    try {
        [IO.File]::WriteAllText((Join-Path $unusedDir 'unused.cs'), "static class Unused { static void Main() { int never; } }`n")
        [IO.File]::WriteAllText((Join-Path $unusedDir 'unused.csproj'), "<Project Sdk=`"Microsoft.NET.Sdk`"><PropertyGroup><OutputType>Exe</OutputType></PropertyGroup><ItemGroup><Compile Include=`"unused.cs`" /></ItemGroup></Project>`n")
        $compiled = @(Build-Project (Join-Path $unusedDir 'unused.csproj') (Join-Path $outDir 'unused'))
        $built = $LASTEXITCODE -eq 0
    }
    finally { Remove-Item -LiteralPath $unusedDir -Recurse -Force -ErrorAction SilentlyContinue; Remove-Item -LiteralPath (Join-Path $root 'obj\unused') -Recurse -Force -ErrorAction SilentlyContinue }
    if ($built -or -not ($compiled -match 'CS0168')) { $compiled | ForEach-Object { "  " + $_ }; throw 'CHECK FAILED: a project of the repository built a variable nothing uses - Directory.Build.props no longer makes the dead-code warnings errors' }
    $deadCodes = @('CS0067', 'CS0162', 'CS0168', 'CS0169', 'CS0219', 'CS0414', 'CS0649')
    $props = [IO.File]::ReadAllText("$root\Directory.Build.props")
    $asErrors = [regex]::Match($props, '<WarningsAsErrors>([^<]*)</WarningsAsErrors>').Groups[1].Value -split ';'
    $offList = @($deadCodes | Where-Object { $asErrors -notcontains $_ } | ForEach-Object { "Directory.Build.props: $_ is no error" })
    $quiet = [regex]'<(NoWarn|WarningsNotAsErrors)>[^<]*(CS0067|CS0162|CS0168|CS0169|CS0219|CS0414|CS0649)|<TreatWarningsAsErrors>\s*false'
    foreach ($f in @(Get-ChildItem -LiteralPath $root -Recurse -File | Where-Object { @('.csproj', '.props', '.targets') -contains $_.Extension -and $_.FullName -notmatch '\\(obj|bin)\\' })) {
        if ($quiet.IsMatch([IO.File]::ReadAllText($f.FullName))) { $offList += ($f.FullName.Substring($root.Length + 1) + ": takes a dead-code warning off") }
    }
    if ($offList.Count -gt 0) { $offList | ForEach-Object { "  " + $_ }; throw 'CHECK FAILED: a project or props file silences a warning for code nothing uses' }
    # the tools no script builds - tools\alc-recovery's, compiled by hand one file each (its
    # README.md) - are compiled here as C# 5 with the dead-code warnings, as every other compile is; nothing runs them
    foreach ($tf in @(Get-ChildItem -LiteralPath (Join-Path $root 'tools\alc-recovery') -Filter '*.cs')) {
        $compiled = @(Invoke-Csc @('/nologo', '/target:exe', '/langversion:5', '/codepage:65001', "/out:$(Join-Path $outDir ($tf.BaseName + '.exe'))", $tf.FullName))
        if ($LASTEXITCODE -ne 0) { $compiled | ForEach-Object { "  " + $_ }; throw "CHECK FAILED: tools\alc-recovery\$($tf.Name) does not compile as C# 5 without the dead-code warnings" }
    }
    $silencer = New-Object Text.RegularExpressions.Regex('(?<![\w-])[-/](?:nowarn\b|warn:[0-3]\b|warnaserror-)', 'IgnoreCase, CultureInvariant')
    $pragma = New-Object Text.RegularExpressions.Regex('#\s*pragma\s+warning\s+disable\b', 'IgnoreCase, CultureInvariant')
    # (the samples get their "/" or "-" here: this file's own lines are scanned too)
    $i = 0
    foreach ($sample in @('nowarn:1591', 'NOWARN:0168', 'warn:0', 'Warn:3', ('warnaserror' + '-:0168'))) {
        $i++; $option = $(if ($i % 2 -eq 0) { '-' } else { '/' }) + $sample
        if (-not $silencer.IsMatch("Invoke-Csc @('$option')")) { throw "CHECK FAILED: the check of compile options no longer sees $option" }
    }
    if ($silencer.IsMatch("Invoke-Csc @('/warn:4', '/warnaserror:0168')") -or -not $pragma.IsMatch('#pragma warning disable 0168')) { throw 'CHECK FAILED: the check of compile options sees what it should not, or not a #pragma' }
    $silenced = @()
    foreach ($f in @(Get-ChildItem -LiteralPath "$root\build", "$root\tools" -Recurse -Filter *.ps1)) {
        $n = 0
        foreach ($l in [IO.File]::ReadAllLines($f.FullName)) { $n++; if ($l -notmatch '^\s*#' -and $silencer.IsMatch($l)) { $silenced += ($f.FullName.Substring($root.Length + 1) + ":" + $n + " " + $l.Trim()) } }
    }
    foreach ($f in @(Get-ChildItem -LiteralPath "$root\src", "$root\packages", "$root\tools", "$root\docs" -Recurse -Filter *.cs)) {
        $n = 0
        foreach ($l in [IO.File]::ReadAllLines($f.FullName)) { $n++; if ($pragma.IsMatch($l)) { $silenced += ($f.FullName.Substring($root.Length + 1) + ":" + $n + " " + $l.Trim()) } }
    }
    if ($silenced.Count -gt 0) { $silenced | ForEach-Object { "  " + $_ }; throw 'CHECK FAILED: a compile silences the compiler''s warnings' }
    $lang = @(& "$env:WINDIR\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -File "$root\tools\lang-check.ps1" 2>&1)
    if ($LASTEXITCODE -ne 0) { $lang | ForEach-Object { "  " + $_ }; throw 'CHECK FAILED: a language pack has a text without its pair, a key twice, a key no text is or a broken rule (lang-check, see above)' }
    'DEAD CODE OK (no member or file nothing uses, the scan tried on planted code, the compiler''s dead-code warnings are errors in every build and silenced by none, no key of a language pack without its text)'
}
if ($All) {
    # the tools compiled with the engine or against the exe (tools\*.cs) declare no top-level type
    # the app has: the rules' checker was a second PackageCheck beside the engine's, and a search mixed the two
    $appTypes = @{}
    $decl = [regex]'^ {0,4}(?:(?:public|internal|private|protected|static|sealed|abstract)\s+)*(?:class|struct|interface|enum)\s+([A-Za-z_]\w*)'
    $appFiles = @(Get-ChildItem -LiteralPath "$root\src" -Recurse -Filter *.cs) + @(Get-ChildItem -LiteralPath "$root\packages" -Recurse -Filter *.cs -ErrorAction SilentlyContinue)
    foreach ($f in $appFiles) { foreach ($l in [IO.File]::ReadAllLines($f.FullName)) { $m = $decl.Match($l); if ($m.Success) { $appTypes[$m.Groups[1].Value] = $f.FullName.Substring($root.Length + 1) } } }
    $clash = @()
    foreach ($f in @(Get-ChildItem -LiteralPath "$root\tools" -Filter *.cs)) {
        foreach ($l in [IO.File]::ReadAllLines($f.FullName)) { $m = $decl.Match($l); if ($m.Success -and $appTypes.ContainsKey($m.Groups[1].Value)) { $clash += "tools\$($f.Name): $($m.Groups[1].Value) (also $($appTypes[$m.Groups[1].Value]))" } }
    }
    if ($clash.Count -gt 0) { $clash | ForEach-Object { "  " + $_ }; throw 'CHECK FAILED: a tool declares a type the app has (give it a name of its own)' }
    # no sentence puts a fixed "a" or "an" before a word it is given (a type, a shape: "a
    # ecMap"): PackageValidator.WithArticle chooses. Given by concatenation ("a " + type) or by a format
    # placeholder ("a {0}") - the check knew the first only. A word given that is always the same may keep its fixed
    # article: $fixedWords names each such sentence by its text (the export's extension, ".rgbpkg"). Lower case only:
    # "A " + ... in the tools is a key's legend (side A, key A), not an article
    $article = [regex]'\ban? (?:"\s*\+|\{\d+[^}]*\})'
    $fixedWords = @('Choose a {0} or .zip file')
    $fixed = @()
    foreach ($f in @(Get-ChildItem -LiteralPath "$root\src", "$root\packages", "$root\tools" -Recurse -Filter *.cs)) {
        $lines = [IO.File]::ReadAllLines($f.FullName)
        for ($i = 0; $i -lt $lines.Length; $i++) {
            if (-not $article.IsMatch($lines[$i])) { continue }
            $allowed = $false
            foreach ($w in $fixedWords) { if ($lines[$i].Contains($w)) { $allowed = $true } }
            if (-not $allowed) { $fixed += ($f.FullName.Substring($root.Length + 1) + ':' + ($i + 1)) }
        }
    }
    if ($fixed.Count -gt 0) { $fixed | ForEach-Object { "  " + $_ }; throw 'CHECK FAILED: a fixed "a" / "an" before a word the sentence is given (PackageValidator.WithArticle)' }
    # the published files say what a thing is and does, not where it was learnt or who tried it: no wording of an origin in
    # the code, the packages, the guides, the pages of the root and the forms. (THIRD-PARTY-NOTICES.md is what the
    # libraries' licenses ask for.) The pattern's own line and its try-out are left out
    $origin = [regex]::new('\b(?:drawn|measured|mapped|taken) (?:from|in|after) (?:a |an |the |its |their |MSI''s |SteelSeries'' )?(?:product |maker''s )?(?:photo|picture)s?\b(?! of the)|\bproduct photos?\b|\bpublic (?:sources|projects?|write-ups?|notes)\b|\bopen-source projects? that\b|\bpublicly known\b|\bby description\b|\bGG [0-9]+\b|\b(?:MSI Center|Dragon Center) [0-9]|\b(?:merge request|issue) [0-9]{2,}\b|\bnot (?:checked|tried|run|seen) (?:on|with|by) (?:a laptop|such a laptop|this app|one of its laptops)\b|\bwhere it was (?:tested|checked|measured)\b', [Text.RegularExpressions.RegexOptions]'IgnoreCase, CultureInvariant') # origin-rule
    foreach ($said in @('keyboards drawn from photos', 'as MSI''s product photo shows', 'known from public sources', 'SteelSeries GG 103')) { # origin-rule
        if (-not $origin.IsMatch($said)) { throw "CHECK FAILED: the check of origins no longer knows '$said'" }
    }
    $sources = @()
    $read = @(Get-ChildItem -LiteralPath "$root\src", "$root\packages", "$root\tools", "$root\docs", "$root\build", "$root\.github" -Recurse -File -Force) + @(Get-ChildItem -LiteralPath $root -File -Filter *.md) |
        Where-Object { $_.Extension -in '.cs', '.md', '.json', '.ps1', '.sh', '.yml' -and $_.Name -ne 'THIRD-PARTY-NOTICES.md' -and $_.FullName -notmatch '\\(?:bin|obj)\\' }
    foreach ($f in $read) {
        $lines = [IO.File]::ReadAllLines($f.FullName)
        for ($i = 0; $i -lt $lines.Length; $i++) {
            if ($origin.IsMatch($lines[$i]) -and -not $lines[$i].EndsWith('# origin-rule')) { $sources += ($f.FullName.Substring($root.Length + 1) + ':' + ($i + 1) + ': ' + $origin.Match($lines[$i]).Value) }
        }
    }
    if ($read.Count -lt 300) { throw "CHECK FAILED: the check of origins read $($read.Count) files" }
    if ($sources.Count -gt 0) { $sources | ForEach-Object { "  " + $_ }; throw 'CHECK FAILED: a published file says where something was learnt or who tried it' }
    # a driver's name constant (const string ...Name = "...") is the one spelling of its text in the
    # drivers' code: the SteelSeries controllers' names stood in four places, and a rename left the log and Diagnostics
    # disagreeing
    $driverCode = @(Get-ChildItem -LiteralPath "$root\packages" -Recurse -Filter *.cs | Where-Object { $_.FullName -match '\\driver\\' })
    $texts = @{}
    foreach ($f in $driverCode) { $texts[$f.FullName] = [IO.File]::ReadAllText($f.FullName) }
    $nameDecl = [regex]'\b(\w+Name)\s*=\s*("(?:[^"\\]|\\.)*")'
    $twice = @()
    foreach ($f in $driverCode) {
        foreach ($l in [IO.File]::ReadAllLines($f.FullName)) {
            if ($l -notmatch '\bconst\s+string\b') { continue }
            foreach ($m in $nameDecl.Matches($l)) {
                $spelled = 0
                foreach ($t in $texts.Values) { $spelled += ([regex]::Matches($t, [regex]::Escape($m.Groups[2].Value))).Count }
                if ($spelled -gt 1) { $twice += "$($m.Groups[1].Value) = $($m.Groups[2].Value): $spelled times in the drivers' code" }
            }
        }
    }
    if ($twice.Count -gt 0) { $twice | ForEach-Object { "  " + $_ }; throw 'CHECK FAILED: a driver writes out a name it has a constant for (use the constant)' }
    "NAMES OK (no tool type the app has; no fixed article before a given word; no word of where something was learnt or who tried it; each driver name written once)"
}
# -All also looks at the temporary files and folders of the build, the checks and the self-tests:
# a name joined onto the temporary folder carries a part of its own run - a GUID or the process id -, since two
# checkouts may build and run their checks at once. The development run's check wrote into one fixed folder, and two
# runs deleted each other's settings.json between the write and the read.
# Every way of joining a name onto it: Path.GetTempPath() or $env:TEMP / $env:TMP (any case -
# PowerShell's variables have none) followed by "," or "+", by "\" or "/" in a text, or after Join-Path; and the part of
# the run is looked for in the whole statement (C#: up to its ";"; PowerShell: its lines that go on - an open
# parenthesis, or a "|", ",", "+" or "(" at the end of a line). The check saw two spellings on one line, case and all:
# "Join-Path $env:temp", "$env:TEMP + ...", "$env:TEMP\...", "GetTempPath() + ..." and a Path.Combine over two lines
# passed it. Not seen: the folder taken into a variable first and joined from there.
function Get-SharedTempNames([string]$Text, [bool]$CSharp) {
    $token = New-Object Text.RegularExpressions.Regex('GetTempPath\(\)|\$\(?env:(?:TEMP|TMP)\b\)?', 'IgnoreCase, CultureInvariant')
    $joinBefore = New-Object Text.RegularExpressions.Regex('Join-Path\s+(?:-Path\s+)?$', 'IgnoreCase, CultureInvariant')
    $joinAfter = New-Object Text.RegularExpressions.Regex('^(?:\s*[,+]|[\\/])', 'IgnoreCase, CultureInvariant')
    $perRun = New-Object Text.RegularExpressions.Regex('Guid|\$PID\b|GetCurrentProcess\(\)\.Id', 'IgnoreCase, CultureInvariant')
    $found = @()
    foreach ($m in $token.Matches($Text)) {
        $lineStart = $Text.LastIndexOf("`n", [Math]::Max(0, $m.Index - 1)) + 1
        $lineText = $Text.Substring($lineStart, $m.Index - $lineStart)
        if ($lineText -match $(if ($CSharp) { '^\s*//' } else { '^\s*#' })) { continue }   # a comment
        $before = $Text.Substring([Math]::Max(0, $m.Index - 40), $m.Index - [Math]::Max(0, $m.Index - 40))
        $after = $Text.Substring($m.Index + $m.Length, [Math]::Min(8, $Text.Length - $m.Index - $m.Length))
        if (-not $joinBefore.IsMatch($before) -and -not $joinAfter.IsMatch($after)) { continue }   # the folder itself: listed, set, handed on
        if ($CSharp) {
            $from = [Math]::Max([Math]::Max($Text.LastIndexOf(';', $m.Index), $Text.LastIndexOf('{', $m.Index)), $Text.LastIndexOf('}', $m.Index)) + 1
            $to = $Text.IndexOf(';', $m.Index); if ($to -lt 0) { $to = $Text.Length - 1 }
        }
        else {
            # back to the statement's start: a line break outside parentheses, after a line that does not go on
            $from = $m.Index; $depth = 0; $open = 0
            while ($from -gt 0) {
                $c = $Text[$from - 1]
                if ($c -eq ')') { $depth++ }
                elseif ($c -eq '(') { if ($depth -gt 0) { $depth-- } else { $open++ } }
                elseif ($depth -eq 0 -and $open -eq 0 -and ($c -eq ';' -or $c -eq '{' -or $c -eq '}')) { break }
                elseif ($c -eq "`n" -and $depth -eq 0) {
                    $prev = $Text.Substring(0, $from - 1).TrimEnd("`r")
                    $prevLine = $prev.Substring($prev.LastIndexOf("`n") + 1)
                    if ($open -eq 0 -and $prevLine -notmatch '[|,+(`]\s*$') { break }
                }
                $from--
            }
            # on to its end: the parentheses closed, a line break after a line that does not go on
            $to = $m.Index; $depth = 0
            while ($to -lt $Text.Length) {
                $c = $Text[$to]
                if ($c -eq '(') { $depth++ }
                elseif ($c -eq ')') { if ($depth -gt 0) { $depth-- } elseif ($open -gt 0) { $open-- } }
                elseif ($depth -eq 0 -and $open -eq 0 -and ($c -eq ';' -or $c -eq '}')) { break }
                elseif ($c -eq "`n" -and $depth -eq 0 -and $open -eq 0) {
                    $line = $Text.Substring(0, $to).TrimEnd("`r"); $line = $line.Substring($line.LastIndexOf("`n") + 1)
                    if ($line -notmatch '[|,+(`]\s*$') { break }
                }
                $to++
            }
        }
        $statement = $Text.Substring($from, [Math]::Min($Text.Length, $to + 1) - $from)
        if (-not $perRun.IsMatch($statement)) { $found += New-Object PSObject -Property @{ Line = ($Text.Substring(0, $m.Index) -split "`n").Count; Text = ($statement -replace '\s+', ' ').Trim() } }
    }
    $found
}
if ($All) {
    # tried first on made-up lines (put together here: this file's own lines are scanned too; each in parentheses - in @( )
    # a comma binds tighter than +)
    $dollarEnv = '$' + 'env'
    $fixedPs = @("Join-Path ${dollarEnv}:temp 'x'", "${dollarEnv}:TEMP + '\x'", "`"${dollarEnv}:TMP\x`"", "[IO.Path]::Combine([IO.Path]::GetTempPath(),`n    'x')")
    $perRunPs = @("Join-Path ${dollarEnv}:TEMP ('x-' +`n    [guid]::NewGuid().ToString('N'))", "Join-Path ${dollarEnv}:Temp `"x-`$pid`"", "Get-ChildItem ${dollarEnv}:TEMP -Directory -Filter 'x-*'")
    $fixedCs = @(('string a = Path.GetTempPath' + '() + "x";'), ("string b = Path.Combine(Path.GetTempPath" + "(),`n    `"x`");"))
    $perRunCs = @(("string c = Path.Combine(Path.GetTempPath" + "(),`n    `"x-`" + Guid.NewGuid().ToString(`"N`"));"))
    $missed = @()
    foreach ($s in $fixedPs) { if (@(Get-SharedTempNames $s $false).Count -ne 1) { $missed += "not seen: $s" } }
    foreach ($s in $perRunPs) { if (@(Get-SharedTempNames $s $false).Count -ne 0) { $missed += "refused: $s" } }
    foreach ($s in $fixedCs) { if (@(Get-SharedTempNames $s $true).Count -ne 1) { $missed += "not seen: $s" } }
    foreach ($s in $perRunCs) { if (@(Get-SharedTempNames $s $true).Count -ne 0) { $missed += "refused: $s" } }
    if ($missed.Count -gt 0) { $missed | ForEach-Object { "  " + ($_ -replace '\s+', ' ') }; throw 'CHECK FAILED: the check of temporary names no longer tells a fixed name from a run''s own (see above)' }
    $shared = @()
    # the extensions picked by name: beside -LiteralPath, Windows PowerShell 5.1's Get-ChildItem
    # does nothing with -Include - every file and folder came back, and a folder's ReadAllText stopped this check (the same
    # in the spelling rule and the line ends' below)
    foreach ($f in @(Get-ChildItem -LiteralPath "$root\tools", "$root\build" -Recurse -File | Where-Object { @('.cs', '.ps1') -contains $_.Extension })) {
        foreach ($h in @(Get-SharedTempNames ([IO.File]::ReadAllText($f.FullName)) ($f.Extension -eq '.cs'))) { $shared += ($f.FullName.Substring($root.Length + 1) + ":" + $h.Line + " " + $h.Text) }
    }
    # and no tool's script writes into bin\ under a name of its own: the self-tests' scripts copied
    # their exe to bin\loop-selftest.exe and bin\effect-selftest.exe, names two runs of one checkout share (the second
    # run's copy failed). A tool names bin\ for the app's exe alone, which it reads; its own files go into its run's
    # folder under TEMP. (The made-up lines are put together here: this file names no such path.)
    $binName = [regex]'bin\\(?!rgb-manager-for-msi-laptops_windows\.exe\b)[A-Za-z0-9._-]+'
    if (-not $binName.IsMatch("Join-Path `$root 'bin" + "\loop-selftest.exe'") -or $binName.IsMatch("Join-Path `$root 'bin\rgb-manager-for-msi-laptops_windows.exe'")) { throw 'CHECK FAILED: the check of the tools'' files in bin\ no longer tells the app''s exe from another file' }
    foreach ($f in @(Get-ChildItem -LiteralPath "$root\tools" -Recurse -Filter *.ps1)) {
        $n = 0
        foreach ($l in [IO.File]::ReadAllLines($f.FullName)) { $n++; if ($l -notmatch '^\s*#' -and $binName.IsMatch($l)) { $shared += ($f.FullName.Substring($root.Length + 1) + ":" + $n + " " + $l.Trim()) } }
    }
    if ($shared.Count -gt 0) { $shared | ForEach-Object { "  " + $_ }; throw 'CHECK FAILED: a tool writes a file of its own into bin\ (it goes into its run''s folder under TEMP)' }
    "TEMPORARY NAMES OK (every temporary file and folder of the build and the tools is its run's own, none in bin\; tried on $($fixedPs.Count + $fixedCs.Count) fixed names and $($perRunPs.Count + $perRunCs.Count) of a run)"
}
# -All also tries the build's own comparisons: a word list or a snippet line that differs from the
# code in case alone is a difference. The build compared with -ne, which ignores case, while the package rules, a JSON
# Schema enum and C# do not - the schema's "performancemode" passed for the checker's "performanceMode" (measured).
if ($All) {
    $caseDir = Join-Path $outDir 'case'
    New-Item -ItemType Directory -Force $caseDir | Out-Null
    [IO.File]::WriteAllText((Join-Path $caseDir 'Code.cs'), "int Answer = 42;`n")
    [IO.File]::WriteAllText((Join-Path $caseDir 'guide.md'), '<!-- from: Code.cs -->' + "`n" + '```csharp' + "`n" + 'int answer = 42;' + "`n" + '```' + "`n")
    $caseSnips = Test-GuideSnippets $caseDir
    if ((Test-SameWords @('performanceMode') @('performancemode')) -or -not (Test-SameWords @('b', 'a') @('a', 'b')) -or $caseSnips.Problems.Count -ne 1) {
        throw 'CHECK FAILED: the build''s comparisons (Test-SameWords, Test-GuideSnippets in BuildCommon.ps1) no longer count case'
    }
    'BUILD COMPARISONS OK (a word list or a snippet line that differs in case alone is a difference)'
    # the build's rule for laptop models (New-ModelNamesRule, BuildCommon.ps1) sees every product the
    # packages name in capitals, every model word of theirs that ends in a digit with "HX" after it ("GE68HX") and a board
    # code no package names, in this Windows' culture and in the Turkish one (made and asked there: on a Turkish
    # Windows "RAIDER 18", "TITAN 18" and "CROSSHAIR 16" passed it) - and no color, GUID or series word alone
    $products = @(); $digitWords = @()
    foreach ($d in @(Get-ChildItem -LiteralPath "$root\packages" -Directory)) {
        foreach ($product in @(([IO.File]::ReadAllText((Join-Path $d.FullName 'package.json'), [Text.Encoding]::UTF8) | ConvertFrom-Json).products | Where-Object { $_ })) {
            $name = $product.TrimEnd('*').Trim()
            $products += $name.ToUpperInvariant()
            $words = @($name -split '\s+')
            if ($words.Count -ge 2 -and $words[1] -cmatch '^[A-Za-z]{0,2}\d{2}$') { $products += ($words[0] + ' ' + $words[1]).ToUpperInvariant() }   # a series and its number alone: "RAIDER 18"
            $digitWords += @($name -split '\s+' | Where-Object { $_.Length -ge 3 -and $_ -cmatch '[A-Za-z]' -and $_ -cmatch '\d$' } | ForEach-Object { $_.ToUpperInvariant() + 'HX' })
        }
    }
    $must = @($products) + @($digitWords) + @('MS-17K1')
    $mustNot = @('a vector glyph, a pulse, MS-1A2B, Raider', '#a15f00', '5CDF2C82-A15F-4546')
    foreach ($culture in @([Globalization.CultureInfo]::CurrentCulture.Name, 'tr-TR')) {
        $before = [Threading.Thread]::CurrentThread.CurrentCulture
        try {
            [Threading.Thread]::CurrentThread.CurrentCulture = [Globalization.CultureInfo]::GetCultureInfo($culture)
            $rule = New-ModelNamesRule $root
            $wrong = @($must | Where-Object { -not $rule.IsMatch($_) } | ForEach-Object { "not seen: $_" }) + @($mustNot | Where-Object { $rule.IsMatch($_) } | ForEach-Object { "seen: $_" })
        }
        finally { [Threading.Thread]::CurrentThread.CurrentCulture = $before }
        if ($wrong.Count -gt 0) { $wrong | ForEach-Object { "  " + $_ }; throw "CHECK FAILED: the build's rule for laptop models (New-ModelNamesRule) is wrong in the culture $culture (see above)" }
    }
    "MODEL NAMES OK ($($must.Count) models seen in capitals and with HX attached, in this culture and the Turkish one)"
    # and its helpers live in one file: the SDK and the compiler's path, the functions of
    # BuildCommon.ps1 are in build\BuildCommon.ps1 alone - build.ps1 and check.ps1 had a copy each of all of
    # it, and a reference added to one would have weakened the other. The
    # functions' names are read from BuildCommon.ps1's own "function" lines: the list written out here named seven of
    # its nine - Get-SelfTestCode and Get-NewerSource came after it, and a script's own copy of
    # either passed. Two of the names are looked for first: a list read wrong would leave the functions unchecked
    $commonNames = @([regex]::Matches([IO.File]::ReadAllText("$root\build\BuildCommon.ps1"), '(?m)^function\s+([\w-]+)') | ForEach-Object { $_.Groups[1].Value })
    if ($commonNames -notcontains 'Invoke-Dotnet' -or $commonNames -notcontains 'Invoke-SelfTest') { throw "CHECK FAILED: the check of the build's helpers read the functions of build\BuildCommon.ps1 as '$($commonNames -join ', ')' - it no longer finds them" }
    $helper = [regex]('csc\.exe|^\s*&\s*dotnet\b|\bfunction\s+(?:' + (($commonNames | ForEach-Object { [regex]::Escape($_) }) -join '|') + ')\b|/r(?:eference)?:(?:System|Microsoft)\.')
    $copies = @()
    foreach ($f in @(Get-ChildItem -LiteralPath "$root\build", "$root\tools" -Recurse -Filter *.ps1)) {
        if ($f.Name -eq 'BuildCommon.ps1') { continue }
        $n = 0
        foreach ($l in [IO.File]::ReadAllLines($f.FullName)) { $n++; if ($l -notmatch '^\s*#' -and $helper.IsMatch($l)) { $copies += ($f.FullName.Substring($root.Length + 1) + ":" + $n + " " + $l.Trim()) } }
    }
    if ($copies.Count -gt 0) { $copies | ForEach-Object { "  " + $_ }; throw 'CHECK FAILED: a script keeps its own copy of what build\BuildCommon.ps1 holds (dot-source it)' }
    "BUILD HELPERS OK (the SDK, the compiler, their calls and the $($commonNames.Count) functions in build\BuildCommon.ps1 alone)"
    # a script that cannot do its work says so with its exit code: 2 for "could not run" (no exe,
    # no compile), 1 for "a check failed". Write-Error under ErrorActionPreference Stop ends a script with 1 before its
    # "exit 2" is reached (measured: all three self-test scripts did), so the scripts write the reason and exit.
    # And the self-tests write their numbers as every Windows does (InvariantCulture): on a Turkish Windows their lines
    # said "measured 10,0" beside "0.06 s".
    $said = @()
    foreach ($f in @(Get-ChildItem -LiteralPath "$root\build", "$root\tools" -Recurse -Filter *.ps1)) {
        $n = 0
        foreach ($l in [IO.File]::ReadAllLines($f.FullName)) { $n++; if ($l -notmatch '^\s*#' -and $l -match '\bWrite-Error\s+["''$(]') { $said += ($f.FullName.Substring($root.Length + 1) + ":" + $n + " Write-Error") } }
    }
    # Every number format without a culture: a standard one (R, E, F, G, N, P, with digits or not) or
    # a custom one, text and all ("0.0 s"), and a format item ("{0:0.00}") of a text formatted without one - in the tools'
    # and the guides' C# and the scripts' PowerShell ("-f" too). The check knew "0.0" alone, and nine "R" of the effect
    # self-test wrote "0,86" on a Turkish Windows. A Guid's "N" and the hexadecimal formats are no culture's. A
    # number joined to a text without a format ("x = " + d), which takes the system's culture too, is not seen in the
    # source: the loop self-test reads the self-tests' IL for it (CultureTextTests).
    # a date's or a time's custom format too ("HH:mm:ss.fff"): its ":" and "/" are the culture's
    # separators
    $csFormat = New-Object Text.RegularExpressions.Regex('(?<!NewGuid\(\))\.ToString\(\s*"(?:[REFGNP]\d{0,2}|[^"]*[0#][^"]*|[^"]*(?:HH|yyyy|ss)[^"]*)"\s*\)|(?:string\.Format|\.AppendFormat|Console\.Write(?:Line)?)\(\s*@?"[^"]*\{\d+(?:,-?\d+)?:(?!X)[^}]*\}', 'IgnoreCase, CultureInvariant')
    $psFormat = New-Object Text.RegularExpressions.Regex("(?<!NewGuid\(\))\.ToString\(\s*'(?:[REFGNP]\d{0,2}|[^']*[0#][^']*)'\s*\)|\{\d+(?:,-?\d+)?:(?!X)[^}]*\}[^'`"]*['`"]\s*-f\b", 'IgnoreCase, CultureInvariant')
    $q = [char]34
    foreach ($s in @(('x.ToString(' + $q + 'R' + $q + ')'), ('x.ToString(' + $q + 'F2' + $q + ')'), ('x.ToString(' + $q + '0.0 s' + $q + ')'), ('t.ToString(' + $q + 'HH:mm:ss.fff' + $q + ')'), ('string.Format(' + $q + '{0' + ':0.00}' + $q + ', x)'))) { if (-not $csFormat.IsMatch($s)) { throw "CHECK FAILED: the check of number formats no longer sees $s" } }
    foreach ($s in @(('x.ToString(' + $q + 'R' + $q + ', CultureInfo.InvariantCulture)'), ('Guid.NewGuid().ToString(' + $q + 'N' + $q + ')'), ('b.ToString(' + $q + 'X2' + $q + ')'), ('t.ToString(' + $q + 'HH:mm' + $q + ', CultureInfo.InvariantCulture)'))) { if ($csFormat.IsMatch($s)) { throw "CHECK FAILED: the check of number formats refuses $s" } }
    foreach ($s in @(("`$x.ToString(" + "'0.0')"), ("'{0" + ":0.0}' -f `$x"))) { if (-not $psFormat.IsMatch($s)) { throw "CHECK FAILED: the check of number formats no longer sees $s" } }
    foreach ($s in @("`$b.ToString('x2')", "[guid]::NewGuid().ToString('N')")) { if ($psFormat.IsMatch($s)) { throw "CHECK FAILED: the check of number formats refuses $s" } }
    # and in the app's and the drivers' code: a number of a text the user reads goes through L.Num
    # (the language's mark), one of the log, the diagnostics or a UI test's report through the invariant culture - so a
    # format without a culture is wrong there either way. The page transition's report ("10,8 ms each" in the log's
    # Flight lines on a Turkish Windows), the --ui-record lines and a driver's time ("HH:mm:ss.fff": ":" is a culture's
    # time separator) had none.
    foreach ($f in @(Get-ChildItem -LiteralPath "$root\tools", "$root\docs", "$root\src", "$root\packages" -Recurse -Filter *.cs) + @(Get-ChildItem -LiteralPath "$root\build", "$root\tools" -Recurse -Filter *.ps1)) {
        $format = if ($f.Extension -eq '.cs') { $csFormat } else { $psFormat }
        $n = 0
        foreach ($l in [IO.File]::ReadAllLines($f.FullName)) { $n++; if ($l -notmatch '^\s*(?://|#)' -and $format.IsMatch($l)) { $said += ($f.FullName.Substring($root.Length + 1) + ":" + $n + " a number formatted in the system's culture") } }
    }
    # the two sentences name the scope the check has: all the C# and the
    # scripts - they said "a tool" and "the tools' and scripts' numbers", and a number of the app's code was reported so
    if ($said.Count -gt 0) { $said | ForEach-Object { "  " + $_ }; throw 'CHECK FAILED: a script ends with exit code 1 where it could not run, or the code formats a number in the system''s culture (the C# of the app, the drivers, the tools or the guides, or a script)' }
    'SCRIPTS OK (no Write-Error before an exit code; every number format of the C# - the app, the drivers, the tools, the guides - and of the scripts in the invariant culture)'
    # A comparison that sets case aside does so in no culture: in the Turkish one "I" is not the
    # capital of "i", and a case-insensitive pattern of the current culture missed "RAIDER 18" and "TITAN 18" on the
    # user's Windows (the build's rule for laptop models). Refused in the code of src, packages, tools and docs and in
    # the scripts: "(?i)" or IgnoreCase without CultureInvariant in the same statement (its line or the two after it),
    # ToLower() / ToUpper() without a culture, and PowerShell's -imatch, -ilike, -ireplace and -isplit. (PowerShell's
    # -match, -like, -replace, -split and Sort-Object -Unique set case aside in the current culture too: the scripts
    # use them only where both sides are written alike - the code's own text - or take -cmatch; a comparison meant to
    # set case aside is a [regex] with IgnoreCase, CultureInvariant.)
    # Each pattern's text in parentheses of its own: PowerShell's comma binds tighter than its
    # "+", so New-Object Regex('a' + 'b', 'CultureInvariant') made the pattern "ab CultureInvariant" with no options -
    # this check's own pattern was so, and "RegexOptions.IgnoreCase" without CultureInvariant passed it (the loop
    # self-test's fan words had one); the samples' list was one text for the same reason, and it held a "(?i)", so the
    # check of the check passed. The scripts are searched for that form below (Get-CommaBeforePlus).
    $caseless = New-Object Text.RegularExpressions.Regex(('\(\?[mnsx]*i[mnsx]*[:)]|(?<![A-Za-z])' + 'Ignore' + 'Case\b'), 'CultureInvariant')
    # a case change of the current culture: without a culture, or given Windows' own
    $lowered = New-Object Text.RegularExpressions.Regex('\.To(?:Lower|Upper)\((?:\s*(?:System\.Globalization\.)?CultureInfo\.Current(?:UI)?Culture\s*)?\)', 'CultureInvariant')
    # and a comparison of the current culture that sets case aside: StringComparison's and
    # StringComparer's CurrentCultureIgnoreCase, and string.Compare(a, b, true) without a culture. The pattern above
    # wants no letter before "IgnoreCase", so they passed it: a typed name was matched with a
    # translated one by the rules of Windows, not of the language shown (L.Compare has those). A place that means the
    # rules of the user's Windows is named in $windowsRules with its reason.
    $currentCaseless = New-Object Text.RegularExpressions.Regex(('Current' + 'CultureIgnoreCase\b|\b[Ss]tring\.Compare\([^;]*,\s*true\s*\)'), 'CultureInvariant')
    # (each place a pair of its own: "@(, @(...))" - a lone @(@(...)) would be the pair's two texts, not one pair)
    $windowsRules = @(, @('src\App\Lang.cs', 'packs.Sort('))   # the languages' names, each in its own language, sorted for the eye before one is chosen
    foreach ($w in $windowsRules) { if (@($w).Count -ne 2) { throw 'CHECK FAILED: a place of $windowsRules is not a pair of a file and its line''s text' } }
    $psCaseless = New-Object Text.RegularExpressions.Regex('(?<![\w-])-i(?:match|notmatch|like|notlike|replace|split)\b', 'IgnoreCase, CultureInvariant')
    $mustSee = @(@($caseless, ('new Regex(@"(?' + 'i)raider")')), @($caseless, ('Regex.Match(x, p, RegexOptions.Ignore' + 'Case)')), @($caseless, ('"(?' + 'i:lid)"')),
        @($lowered, ('name.ToLower' + '()')), @($lowered, ('name.ToUpper' + '(CultureInfo.CurrentCulture)')),
        @($currentCaseless, ('StringComparison.Current' + 'CultureIgnoreCase')), @($currentCaseless, ('string.Compare(a, b, ' + 'true)')))
    if ($mustSee.Count -ne 7) { throw "CHECK FAILED: the check of case-insensitive comparisons has $($mustSee.Count) samples, not 7 (each in parentheses of its own)" }
    foreach ($p in $mustSee) { if (-not $p[0].IsMatch($p[1])) { throw "CHECK FAILED: the check of case-insensitive comparisons no longer sees $($p[1])" } }
    if ($caseless.IsMatch('StringComparison.OrdinalIgnoreCase') -or $currentCaseless.IsMatch('string.Compare(a, b, true, _culture)') -or $lowered.IsMatch('name.ToLower(_culture)') -or -not $psCaseless.IsMatch('$a -i' + 'match $b')) { throw 'CHECK FAILED: the check of case-insensitive comparisons refuses an ordinal one or one given its culture, or misses PowerShell''s explicit case-insensitive operators' }
    $cultured = @()
    foreach ($f in @(Get-ChildItem -LiteralPath "$root\src", "$root\packages", "$root\tools", "$root\docs" -Recurse -Filter *.cs) + @(Get-ChildItem -LiteralPath "$root\build", "$root\tools" -Recurse -Filter *.ps1)) {
        $lines = [IO.File]::ReadAllLines($f.FullName)
        $rel = $f.FullName.Substring($root.Length + 1)
        $comment = if ($f.Extension -eq '.cs') { '^\s*//' } else { '^\s*#' }
        for ($i = 0; $i -lt $lines.Length; $i++) {
            if ($lines[$i] -match $comment) { continue }
            $statement = ($lines[$i..([Math]::Min($lines.Length - 1, $i + 2))]) -join ' '
            if ($caseless.IsMatch($lines[$i]) -and -not $statement.Contains('CultureInvariant')) { $cultured += ($rel + ":" + ($i + 1) + " " + $lines[$i].Trim()) }
            if ($lowered.IsMatch($lines[$i]) -or ($f.Extension -eq '.ps1' -and $psCaseless.IsMatch($lines[$i]))) { $cultured += ($rel + ":" + ($i + 1) + " " + $lines[$i].Trim()) }
            if ($currentCaseless.IsMatch($lines[$i])) {
                $meant = $false
                foreach ($w in $windowsRules) { if ($f.FullName.EndsWith('\' + $w[0], [StringComparison]::OrdinalIgnoreCase) -and $lines[$i].Contains($w[1])) { $meant = $true } }
                if (-not $meant) { $cultured += ($rel + ":" + ($i + 1) + " " + $lines[$i].Trim()) }
            }
        }
    }
    if ($cultured.Count -gt 0) { $cultured | ForEach-Object { "  " + $_ }; throw 'CHECK FAILED: a comparison sets case aside in the current culture (add RegexOptions.CultureInvariant, use ToLowerInvariant / -cmatch, or L.Compare for a text of the language shown)' }
    # the class of this check's own fault: in PowerShell a comma binds tighter than "+", so an
    # item of a list - New-Object's arguments, an array @( ) - made by "+" without parentheses of its own takes the
    # items after it into itself ('a' + 'b', 'c' is the one text "ab c"). Tried first on made-up lines (a list written
    # inside a text is no list: the made-up lines below are texts of this file).
    function Get-CommaBeforePlus([string]$Line) {
        $found = @()
        $inText = New-Object bool[] ($Line.Length + 1); $q = [char]0
        for ($i = 0; $i -lt $Line.Length; $i++) {
            $c = $Line[$i]
            if ($q -ne [char]0) { $inText[$i] = $true; if ($c -eq $q) { $q = [char]0 } }
            elseif ($c -eq "'" -or $c -eq '"') { $q = $c; $inText[$i] = $true }
        }
        foreach ($m in [regex]::Matches($Line, '@\(|New-Object\s+[\w.]+\s*\(')) {
            if ($inText[$m.Index]) { continue }
            $depth = 0; $i = $m.Index + $m.Length; $items = 1; $plus = $false; $q = [char]0
            while ($i -lt $Line.Length) {
                $c = $Line[$i]
                if ($q -ne [char]0) { if ($c -eq $q) { $q = [char]0 } }
                elseif ($c -eq "'" -or $c -eq '"') { $q = $c }
                elseif ('([{'.IndexOf($c) -ge 0) { $depth++ }
                elseif (')]}'.IndexOf($c) -ge 0) { if ($depth -eq 0) { break }; $depth-- }
                elseif ($depth -eq 0 -and $c -eq ',') { $items++ }
                elseif ($depth -eq 0 -and $c -eq '+') { $plus = $true }
                $i++
            }
            if ($items -gt 1 -and $plus) { $found += $Line.Substring($m.Index, [Math]::Min($Line.Length, $i + 1) - $m.Index) }
        }
        $found
    }
    $plusSamples = @(@(("New-Object Text.RegularExpressions.Regex('a' + " + "'b', 'CultureInvariant')"), 1), @(("@('x' + " + "'y', 'z')"), 1),
        @(("New-Object Text.RegularExpressions.Regex(('a' + 'b'), 'CultureInvariant')"), 0), @(("@(('x' + 'y'), 'z')"), 0), @(("@(`$a + `$b)"), 0), @(("@(Get-ChildItem 'a', 'b') + @('c')"), 0))
    foreach ($p in $plusSamples) { if (@(Get-CommaBeforePlus $p[0]).Count -ne $p[1]) { throw "CHECK FAILED: the check of a list item made with + (Get-CommaBeforePlus) is wrong on: $($p[0])" } }
    $plusItems = @()
    foreach ($f in @(Get-ChildItem -LiteralPath "$root\build", "$root\tools" -Recurse -Filter *.ps1)) {
        $n = 0
        foreach ($l in [IO.File]::ReadAllLines($f.FullName)) { $n++; if ($l -match '^\s*#') { continue }; foreach ($h in @(Get-CommaBeforePlus $l)) { $plusItems += ($f.FullName.Substring($root.Length + 1) + ":" + $n + " " + $h) } }
    }
    if ($plusItems.Count -gt 0) { $plusItems | ForEach-Object { "  " + $_ }; throw 'CHECK FAILED: an item of a list made with + without parentheses of its own takes the items after it (a comma binds tighter than + in PowerShell)' }
    'CASE OK (every case-insensitive pattern, comparison and case change in no culture; no list item made with + takes the next one)'
    # and a text's start or end is compared ordinally: string.StartsWith / EndsWith without a
    # StringComparison compare by the current culture's rules (the Turkish one on a Turkish Windows) - slower, and blind
    # to characters a culture weighs as nothing. The loop self-test had 70 such calls among 97 that said Ordinal, the app
    # nine (a color's "#", a file name's ".", a device name's "COM" among them). A call of one argument (a literal, a name,
    # a call with its own brackets) is refused in the C# of src, packages, docs (the guides' templates) and tools.
    $oneArgStart = New-Object Text.RegularExpressions.Regex('\.(?:StartsWith|EndsWith)\((?:@"(?:[^"]|"")*"|"(?:[^"\\]|\\.)*"|\((?:[^()"]|"(?:[^"\\]|\\.)*")*\)|[^()",])+\)', 'CultureInvariant')
    $q2 = [char]34
    foreach ($s in @(('x.StartsWith(' + $q2 + 'a' + $q2 + ')'), ('x.EndsWith(Path.GetFileName(y))'), ('x.StartsWith(self + ' + $q2 + '+' + $q2 + ')'))) { if (-not $oneArgStart.IsMatch($s)) { throw "CHECK FAILED: the check of ordinal starts and ends no longer sees $s" } }
    if ($oneArgStart.IsMatch('x.StartsWith(' + $q2 + 'a' + $q2 + ', StringComparison.Ordinal)')) { throw 'CHECK FAILED: the check of ordinal starts and ends refuses a call that names its comparison' }
    $cultureStarts = @()
    foreach ($f in @(Get-ChildItem -LiteralPath "$root\src", "$root\packages", "$root\docs", "$root\tools" -Recurse -Filter *.cs)) {
        $n = 0
        foreach ($l in [IO.File]::ReadAllLines($f.FullName)) { $n++; if ($l -notmatch '^\s*//' -and $oneArgStart.IsMatch($l)) { $cultureStarts += ($f.FullName.Substring($root.Length + 1) + ":" + $n + " " + $l.Trim()) } }
    }
    if ($cultureStarts.Count -gt 0) { $cultureStarts | Select-Object -First 30 | ForEach-Object { "  " + $_ }; throw 'CHECK FAILED: StartsWith / EndsWith without a StringComparison (add StringComparison.Ordinal)' }
    'ORDINAL OK (every StartsWith / EndsWith of the C# names its comparison)'
    # One spelling, the American "color", everywhere: the texts, the language pack's keys, the
    # comments, the guides, the scripts and the packages - the texts had it one way and the comments and helps the other
    # (63 labels against 375 helps). The British form is written here in two pieces, so this rule does not find itself;
    # the only lines that may name it are the effect self-test's two that say how GuideEffectNames finds it in a guide.
    $british = New-Object Text.RegularExpressions.Regex(('colo' + 'ur'), 'IgnoreCase, CultureInvariant')
    $namesIt = @(('("Colo' + 'ur cycle")'), ('"colo' + 'ur" and "color" count as one word'))
    $spelled = @()
    foreach ($f in @(Get-ChildItem -LiteralPath "$root\src", "$root\packages", "$root\tools", "$root\docs", "$root\build", "$root\languages", "$root\tests" -Recurse -File | Where-Object { @('.cs', '.ps1', '.json', '.md', '.txt', '.trace', '.manifest') -contains $_.Extension }) + @(Get-ChildItem -LiteralPath $root -File -Filter *.md)) {
        $n = 0
        foreach ($l in [IO.File]::ReadAllLines($f.FullName)) {
            $n++
            if (-not $british.IsMatch($l)) { continue }
            $named = $false
            foreach ($w in $namesIt) { if ($l.Contains($w)) { $named = $true } }
            if (-not $named) { $spelled += ($f.FullName.Substring($root.Length + 1) + ":" + $n + " " + $l.Trim()) }
        }
    }
    if ($spelled.Count -gt 0) { $spelled | Select-Object -First 20 | ForEach-Object { "  " + $_ }; throw 'CHECK FAILED: the British spelling of color ("color" everywhere)' }
    # The other words the British spell their own way, in the texts the app shows: the English of
    # the language pack's keys (every text the app shows is one: tools\lang-check.ps1) and the string literals of src and
    # of the drivers (the package rules' and the drawing data's sentences, the log). The pages said "Center X" over
    # "Horizontal centre of the wheel" and "Minimise to tray" for the code's MinimizeToTray - 49 texts in all. The
    # comments are not read by this rule. A literal that is data and no text - a stored setting's key, a JSON property of
    # a package's drawing - is named in $britishData with its file. ("towards" and "judgement" are American too, and
    # "analyses" is the plural of analysis.) And the words a package's or a driver's author
    # reads: the guides' prose and the JSON schema's descriptions said "centre", "grey", "neighbouring", "licence" and
    # "behaviour" beside "color". A guide's code - a fenced block, an inline code span - is left out (Get-GuideProse): it
    # holds data, such as the drawing's "centre" (KeyboardDrawingData reads that word).
    $britishWords = New-Object Text.RegularExpressions.Regex('\b(?:centr(?:e|es|ed|ing)|(?:minim|maxim|normal|serial|visual|initial|recogn|capital|organ|real|optim|synchron|custom|priorit|summar|final|util|categor|character|standard|author|random|stabil)is(?:e|ed|es|er|ers|ing|ation)|neighbour\w*|grey\w*|analys(?:e|er|ers|ed|ing)|travell(?:ed|er|ers|ing)|draughts?|ageing|motorways?|behaviour\w*|favour\w*|honour\w*|labell(?:ed|ing)|cancell(?:ed|ing)|modell(?:ed|ing)|licence|defence|offence|catalogue|programmes?|practis(?:e|ed|es|ing)|(?:kilo|centi|milli)?metres?|litres?|fibres?|theatres?|tyres?|aluminium|learnt|burnt|spelt|whilst|amongst|comes round)\b', 'IgnoreCase, CultureInvariant')
    foreach ($s in @('From the centre', 'Minimise to tray', 'Start minimised', 'neighbouring keys', '0 = greyscale', 'spectrum analyser', 'Ageing', 'as if in a draught', 'Where the spiral is centred.', 'comes round again')) { if (-not $britishWords.IsMatch($s)) { throw "CHECK FAILED: the check of British spellings no longer sees: $s" } }
    foreach ($s in @('Center X', 'From the center', 'toward the center', 'characteristic', 'optimistic', 'the analyses', 'categories', 'Minimize to tray', 'a round again', 'grayscale')) { if ($britishWords.IsMatch($s)) { throw "CHECK FAILED: the check of British spellings refuses: $s" } }
    $britishData = @(@('src\Engine\Effects\SoftwareEffects\LifeEffect.cs', '"ageing"'), @('src\Engine\Packages\KeyboardDrawingData.cs', '"centre"'))   # a profile's stored key; the drawing's "plate" property (package.schema.json)
    $britishFound = @()
    foreach ($m in [regex]::Matches([IO.File]::ReadAllText("$root\languages\tr.json", [Text.Encoding]::UTF8), '(?m)^\s*"((?:[^"\\]|\\.)*)"\s*:')) {
        if (-not $m.Groups[1].Value.StartsWith('_') -and $britishWords.IsMatch($m.Groups[1].Value)) { $britishFound += ("languages\tr.json: the key " + $m.Groups[1].Value) }
    }
    # a string literal, a character or a comment of C# (the last two skipped): a verbatim string may span lines
    $csToken = [regex]('@"(?:[^"]|"")*"|"(?:[^"\\\n]|\\.)*"|''(?:[^''\\\n]|\\.)*''|//[^\n]*|/\*[\s\S]*?\*/')
    foreach ($f in @(Get-ChildItem -LiteralPath "$root\src" -Recurse -Filter *.cs) + @(Get-ChildItem -LiteralPath "$root\packages" -Recurse -Filter *.cs | Where-Object { $_.FullName -match '\\driver\\' })) {
        $text = [IO.File]::ReadAllText($f.FullName)
        $rel = $f.FullName.Substring($root.Length + 1)
        foreach ($m in $csToken.Matches($text)) {
            if ($m.Value[0] -ne '"' -and $m.Value[0] -ne '@') { continue }
            if (-not $britishWords.IsMatch($m.Value)) { continue }
            $data = $false
            foreach ($d in $britishData) { if ($rel -eq $d[0] -and $m.Value -ceq $d[1]) { $data = $true } }
            if (-not $data) { $britishFound += ($rel + ":" + ($text.Substring(0, $m.Index) -split "`n").Count + " " + $m.Value) }
        }
    }
    # the guides' prose (a line without its inline code spans, outside the fenced blocks) and
    # the schema's descriptions; the prose is tried first on made-up lines.
    # And the Markdown files at the repository's root, read as a guide is: TRADEMARKS.md said "licence"
    # three times and "recognises" - beside its own "coloring" and the guides' "license" - and no rule read it. Its
    # words are tried first too, on made-up lines of its own sentences
    function Get-GuideProse([string]$Line) { return [regex]::Replace($Line, '`[^`]*`', '') }
    if ($britishWords.IsMatch((Get-GuideProse 'the plate''s `centre` and its `grey` rim')) -or -not $britishWords.IsMatch((Get-GuideProse 'its centre is the LED''s place, a `cap` away'))) {
        throw 'CHECK FAILED: the check of British spellings in the guides no longer tells their prose from their code'
    }
    foreach ($s in @('covered by the project''s licence (GNU GPL-3.0)', 'so that the user recognises the light')) { if (-not $britishWords.IsMatch((Get-GuideProse $s))) { throw "CHECK FAILED: the check of British spellings no longer sees: $s" } }
    foreach ($s in @('covered by the project''s license (GNU GPL-3.0)', 'so that the user recognizes the light', 'a licensed font')) { if ($britishWords.IsMatch((Get-GuideProse $s))) { throw "CHECK FAILED: the check of British spellings refuses: $s" } }
    $guideFiles = @(Get-ChildItem -LiteralPath "$root\docs\guides" -Recurse -Filter *.md)
    $rootFiles = @(Get-ChildItem -LiteralPath $root -File -Filter *.md)
    foreach ($md in @($guideFiles + $rootFiles)) {
        $inCode = $false; $n = 0
        foreach ($l in [IO.File]::ReadAllLines($md.FullName)) {
            $n++
            if ($l.TrimStart().StartsWith('```')) { $inCode = -not $inCode; continue }
            if ($inCode) { continue }
            foreach ($m in $britishWords.Matches((Get-GuideProse $l))) { $britishFound += ($md.FullName.Substring($root.Length + 1) + ":" + $n + " " + $m.Value) }
        }
    }
    $schemaText = [IO.File]::ReadAllText("$root\docs\schemas\package.schema.json", [Text.Encoding]::UTF8)
    $descriptions = [regex]::Matches($schemaText, '"description":\s*"((?:[^"\\]|\\.)*)"')
    if ($guideFiles.Count -lt 5 -or $rootFiles.Count -lt 1 -or $descriptions.Count -lt 50) { throw "CHECK FAILED: the check of British spellings read $($guideFiles.Count) guides, $($rootFiles.Count) Markdown files at the root (TRADEMARKS.md is one) and $($descriptions.Count) descriptions of the JSON schema - it no longer finds them" }
    foreach ($d in $descriptions) {
        foreach ($m in $britishWords.Matches($d.Groups[1].Value)) { $britishFound += ("docs\schemas\package.schema.json:" + ($schemaText.Substring(0, $d.Index) -split "`n").Count + " " + $m.Value) }
    }
    if ($britishFound.Count -gt 0) { $britishFound | Select-Object -First 30 | ForEach-Object { "  " + $_ }; throw 'CHECK FAILED: a text the app shows, a guide, a Markdown file at the root or the JSON schema spells a word the British way (the American way: center, minimize, neighbor, gray, analyzer, traveling, draft, aging, license, recognize ...)' }
    'SPELLING OK (color, the American way, in every text, key, comment, guide, script and package; center, minimize, neighbor, gray and the rest in every text the app shows, in the prose of the guides and of the Markdown files at the root, and in the JSON schema''s descriptions)'
    # A path a script is given and hands to .NET is made a full path against PowerShell's current
    # folder first ($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath): .NET resolves a relative
    # path against the process's folder, which Windows PowerShell does not keep in step with Set-Location. build.ps1's
    # -Out did it; make-icon.ps1's -Out ([IO.File]::Create) and lang-check.ps1's -Pack ([IO.File]::ReadAllText)
    # did not - after a Set-Location the icon went elsewhere and the check read another file.
    function Get-UnresolvedPaths([string]$Text) {
        $param = [regex]::Match($Text, '(?s)\bparam\((.*?)\)\s*\r?\n')
        foreach ($m in [regex]::Matches($param.Groups[1].Value, '\[string\]\$(\w+)')) {
            $name = $m.Groups[1].Value
            $toNet = [regex]::IsMatch($Text, '(?:\[(?:System\.)?IO\.\w+\]::\w+\(|New-Object\s+(?:System\.)?IO\.\w+\s*\(?)\s*\$' + $name + '\b', 'IgnoreCase, CultureInvariant')
            $resolved = [regex]::IsMatch($Text, '\$' + $name + '\s*=\s*\$ExecutionContext\.SessionState\.Path\.GetUnresolvedProviderPathFromPSPath\(\s*\$' + $name + '\s*\)', 'IgnoreCase, CultureInvariant')
            if ($toNet -and -not $resolved) { $name }
        }
    }
    $sample = "param([string]`$Out = '')`n`$fs = [IO.File]::Create(`$Out)`n"
    if (@(Get-UnresolvedPaths $sample).Count -ne 1 -or @(Get-UnresolvedPaths ($sample + "`$Out = `$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath(`$Out)`n")).Count -ne 0) { throw 'CHECK FAILED: the check of the scripts'' path parameters no longer tells a resolved path from one that is not' }
    $unresolved = @()
    foreach ($f in @(Get-ChildItem -LiteralPath "$root\build", "$root\tools" -Recurse -Filter *.ps1)) { foreach ($n in @(Get-UnresolvedPaths ([IO.File]::ReadAllText($f.FullName)))) { $unresolved += ($f.FullName.Substring($root.Length + 1) + ": -" + $n) } }
    if ($unresolved.Count -gt 0) { $unresolved | ForEach-Object { "  " + $_ }; throw 'CHECK FAILED: a script hands a path it is given to .NET without making it a full path first (GetUnresolvedProviderPathFromPSPath)' }
    # and a path goes to Get-ChildItem, Test-Path and Get-Item as -LiteralPath: given as
    # -Path it is a wildcard pattern, and in a repository whose folder has "[" or "]" in its name Test-Path said False and
    # Get-ChildItem found nothing, without an error - the build's MODULAR check passed on no file, its package check was
    # skipped, the self-tests said "Build the app first". Tried first on made-up lines (put together here: this file's own
    # lines are read too). A path meant as a pattern - this script's -Files - escapes the repository's part
    # (WildcardPattern.Escape), and its line is named in $patternLines with the made-up lines of other checks.
    # Every spelling: the name in any case, the aliases gci, ls, dir and gi,
    # a path in single quotes and one named -Path, and the other cmdlets that read -Path as a pattern (Resolve-Path,
    # Get-Content, Set-Content, Add-Content, Copy-Item, Move-Item, Remove-Item, Rename-Item). The guard saw one spelling -
    # the three names as written here, a path in double quotes, a variable or parentheses -, and its sentence spoke of
    # -Path; a variable named like an alias ($dir) is no call
    $positional = New-Object Text.RegularExpressions.Regex(('(?<![\w$-])(?:Get-ChildItem|gci|ls|dir|Get-Item|gi|Test-Path|Resolve-Path|Get-Content|Set-Content|Add-Content|Copy-Item|Move-Item|Remove-Item|Rename-Item)\s+(?:-Path\s+)?["''$(]'), 'IgnoreCase, CultureInvariant')
    $gci = 'Get-' + 'ChildItem'; $tp = 'Test-' + 'Path'
    $givenAsPattern = @(('if (' + $tp + ' "x") {'), ('@(' + $gci + ' $dir -Recurse)'), ($gci + ' (Join-Path $a b)'), ($tp + ' -Path $x'), ('get-' + 'childitem ''C:\x'''), ('g' + 'ci $x'), ('d' + 'ir "x"'))
    $givenLiterally = @(($gci + ' -LiteralPath $dir -Recurse'), ('Join-Path ' + '$di' + 'r $f.FullName'), ('$di' + 'r = 1'))
    foreach ($s in $givenAsPattern) { if (-not $positional.IsMatch($s)) { throw "CHECK FAILED: the check of literal paths no longer sees a path given as a pattern: $s" } }
    foreach ($s in $givenLiterally) { if ($positional.IsMatch($s)) { throw "CHECK FAILED: the check of literal paths takes this for a path given as a pattern: $s" } }
    $patternLines = @('$items = Get-ChildItem $p -Recurse', '"Get-ChildItem ${dollarEnv}:TEMP', '@(Get-ChildItem ''a'', ''b'')')   # -Files; made-up lines of the checks of temporary names and of list items made with +
    $patterned = @()
    foreach ($f in @(Get-ChildItem -LiteralPath "$root\build", "$root\tools" -Recurse -Filter *.ps1)) {
        $n = 0
        foreach ($l in [IO.File]::ReadAllLines($f.FullName)) {
            $n++
            if ($l -match '^\s*#' -or -not $positional.IsMatch($l)) { continue }
            $meant = $false
            foreach ($p in $patternLines) { if ($l.Contains($p)) { $meant = $true } }
            if (-not $meant) { $patterned += ($f.FullName.Substring($root.Length + 1) + ":" + $n + " " + $l.Trim()) }
        }
    }
    if ($patterned.Count -gt 0) { $patterned | ForEach-Object { "  " + $_ }; throw 'CHECK FAILED: a script hands Get-ChildItem, Get-Item, Test-Path or another cmdlet that reads -Path as a pattern (Resolve-Path, Get-Content, Set-Content, Add-Content, Copy-Item, Move-Item, Remove-Item, Rename-Item; the aliases gci, ls, dir, gi) a path by position or as -Path: give it as -LiteralPath' }
    'PATHS OK (every path parameter a script hands to .NET is made a full path against PowerShell''s current folder first; every path a script lists or tests is a literal one)'
}
# -All also looks for characters no one can see in the text files of the repository - the sources, tools, build scripts,
# docs, language packs, tests, .github and the files at its root (a byte order mark had slipped into
# two char literals as the character itself - it compiled, but a reader sees '' where the code compares with U+FEFF;
# This file's own pattern and a cache key's U+0001 separator were written the same way - the control
# characters are looked for too).
# Invisible or direction-changing characters belong in escapes (in a string or a pattern), never in the text.
# Every such character: the direction isolates U+2066-U+2069 (the "Trojan Source" attack,
# CVE-2021-42574) and the rest of U+2060-U+206F, the Arabic letter mark U+061C, the soft hyphen U+00AD and the line and
# paragraph separators U+2028 / U+2029 passed until then; so did the tests, the schema, the Markdown files, the
# manifest and the golden traces, which were never read. The code points are numbers here: this file holds none of them.
# One is part of the spelling in some languages: the zero width non-joiner U+200C between two letters
# (Telugu's loan words, Bengali, Persian). A language pack and a README page in such a language (docs\i18n) may have it
# there, and nothing else may.
if ($All) {
    $ranges = @(@(0x0000, 0x0008), @(0x000B, 0x000C), @(0x000E, 0x001F), @(0x007F, 0x007F), @(0x00AD, 0x00AD), @(0x061C, 0x061C),
        @(0x200B, 0x200F), @(0x2028, 0x202E), @(0x2060, 0x206F), @(0xFEFF, 0xFEFF))
    $escape = [string][char]92 + 'u'   # a regular expression's escape of a code point
    $invisible = [regex]('[' + (($ranges | ForEach-Object { $escape + $_[0].ToString('X4') + '-' + $escape + $_[1].ToString('X4') }) -join '') + ']')
    $spelled = [regex]('(?<=[\p{L}\p{M}])' + $escape + '200C(?=\p{L})')
    $utf8 = New-Object System.Text.UTF8Encoding($false)
    $bad = @(); $read = 0
    # and the line ends, in the same files: a language pack has CRLF on purpose, every other text
    # file LF (.gitattributes keeps the bytes as they are, so nothing else holds the rule; Git Bash's sed -i once turned
    # tr.json into LF). The place of the first line end that breaks the rule, or -1; tried on samples first.
    $crlfFiles = @(Get-ChildItem -LiteralPath "$root\languages" -Filter *.json | ForEach-Object { 'languages\' + $_.Name })
    function Get-LineEndFault([string]$Text, [bool]$Crlf) {
        if (-not $Crlf) { return $Text.IndexOf("`r") }
        $m = [regex]::Match($Text, '(?<!\r)\n|\r(?!\n)')   # an LF without its CR, or a CR without its LF
        if ($m.Success) { return $m.Index }
        return -1
    }
    if ((Get-LineEndFault "a`r`nb`r`n" $true) -ne -1 -or (Get-LineEndFault "a`r`nb`n" $true) -ne 4 -or (Get-LineEndFault "a`rb" $true) -ne 1 -or
        (Get-LineEndFault "a`nb`n" $false) -ne -1 -or (Get-LineEndFault "a`nb`r`n" $false) -ne 3) { throw 'CHECK FAILED: the check of the line ends no longer tells CRLF from LF' }
    $eolBad = @(); $crlfRead = 0
    # every file but the pictures: the kinds were named one by one, and the shell script (which Linux does not run
    # with a CR in it), the drawing of the banner, the projects and the files of .github were in none of them
    $texts = @(Get-ChildItem -LiteralPath $root -File | Where-Object { @('.md', '.csproj', '.props', '.config') -contains $_.Extension -or $_.Name -eq 'LICENSE' })
    foreach ($dir in @('.github', 'assets', 'build', 'docs', 'languages', 'packages', 'src', 'tests', 'tools')) {
        $texts += @(Get-ChildItem -LiteralPath "$root\$dir" -Recurse -File -Force | Where-Object { @('.ico', '.png', '.webp') -notcontains $_.Extension })
    }
    foreach ($f in $texts) {
        $text = [IO.File]::ReadAllText($f.FullName, $utf8); $read++
        if ($text.Length -gt 0 -and $text[0] -eq [char]0xFEFF) { $text = $text.Substring(1) }   # a file may start with one (the editor's choice)
        $seen = $text
        if (@("$root\languages", "$root\docs\i18n") -contains $f.DirectoryName) { $seen = $spelled.Replace($text, '-') }
        $m = $invisible.Match($seen)
        if ($m.Success) { $line = ($text.Substring(0, $m.Index) -split "`n").Count; $bad += ($f.FullName.Substring($root.Length + 1) + ":" + $line + " U+" + ([int][char]$m.Value).ToString("X4")) }
        $rel = $f.FullName.Substring($root.Length + 1)
        $crlf = $crlfFiles -contains $rel
        if ($crlf) { $crlfRead++ }
        $at = Get-LineEndFault $text $crlf
        if ($at -ge 0) { $eolBad += ($rel + ":" + ($text.Substring(0, $at) -split "`n").Count + $(if ($crlf) { ' a line end that is not CRLF' } else { ' a CR (this file''s line ends are LF)' })) }
    }
    if ($bad.Count -gt 0) { $bad | ForEach-Object { "  " + $_ }; throw 'CHECK FAILED: invisible characters in the sources (write them as escapes)' }
    "NO INVISIBLE CHARACTERS ($read text files)"
    if ($crlfRead -ne $crlfFiles.Count -or $crlfRead -lt 2) { throw ('CHECK FAILED: the check of the line ends did not find ' + ($crlfFiles -join ', ')) }
    if ($eolBad.Count -gt 0) { $eolBad | ForEach-Object { "  " + $_ }; throw 'CHECK FAILED: line ends that break the rule (the language packs CRLF, every other text file LF)' }
    "LINE ENDS OK ($crlfRead language packs CRLF, the other $($read - $crlfRead) text files LF)"
}
# -All also holds the notices of the license: every source file that takes comments begins with its
# copyright line and GPL-3.0-only (docs\guides\contributing.md).
if ($All) {
    $kinds = @('.cs', '.ps1', '.sh', '.svg', '.yml', '.csproj', '.props', '.config', '.manifest')
    $sources = @(Get-ChildItem -LiteralPath $root -File -Force)
    foreach ($dir in @('.github', 'assets', 'build', 'docs', 'packages', 'src', 'tools')) { $sources += @(Get-ChildItem -LiteralPath "$root\$dir" -Recurse -File -Force) }
    $sources = @($sources | Where-Object { $kinds -contains $_.Extension })
    $bare = @($sources | Where-Object { $head = [string]::Join("`n", @([IO.File]::ReadLines($_.FullName) | Select-Object -First 30)); $head -cnotmatch 'Copyright \(C\) \d{4}' -or -not $head.Contains('SPDX-License-Identifier: GPL-3.0-only') })
    if ($bare.Count -gt 0) { $bare | ForEach-Object { '  ' + $_.FullName.Substring($root.Length + 1) }; throw 'CHECK FAILED: a source file without the notice of the license at its top (docs\guides\contributing.md, The code)' }
    "LICENSE NOTICES OK ($($sources.Count) source files)"
}
# -All also looks for the pages a visitor of the repository expects, where GitHub finds them (the root, not docs\guides),
# and for the version of the app in the changelog.
if ($All) {
    $missing = @(@('README.md', 'LICENSE', 'CONTRIBUTING.md', 'SECURITY.md', 'CHANGELOG.md', 'DISCLAIMER.md', 'TRADEMARKS.md', 'THIRD-PARTY-NOTICES.md') | Where-Object { -not (Test-Path -LiteralPath "$root\$_") })
    if ($missing.Count -gt 0) { throw ('CHECK FAILED: missing at the root: ' + ($missing -join ', ')) }
    $appVersion = [regex]::Match([IO.File]::ReadAllText("$root\src\App\Installer.cs"), 'const string Version = "([^"]+)"').Groups[1].Value
    if (-not $appVersion -or -not [IO.File]::ReadAllText("$root\CHANGELOG.md").Contains("`n## [$appVersion]")) { throw "CHECK FAILED: CHANGELOG.md has no '## [$appVersion]'" }
    "ROOT PAGES OK (the changelog has $appVersion)"
}
# -All also looks for a lighting device's member that the app reads in a try of its own. The app's
# guards (RgbAppContext.StatusOf, PresentOf, CapsOf, DisclosureOf, TimingOf, LastCommitOf, BusyOf) take the fallbacks
# the engine takes (a Disclosure, which the engine never reads, is "not known") and write a lighting device's first
# failure to the log; a page with a guard of its own took another and kept what it caught - the Hardware card left out
# a line where the engine read a Caps that threw as "frames only", the test bench took "nothing". Only the guards
# themselves, in AppContext.cs, may do it. The whole body of every
# try is looked at, across its lines: the scan went line by line, and the start-up poll's block of four lines
# (MemoryWrites: Caps, LastCommit, IsBusy) passed it. Strings, characters and comments are skipped - their braces do not
# count. Name and Key are left out (words too common to look for; NameOf / KeyOf are what the pages use).
if ($All) {
    $members = 'Caps|Status|IsPresent|Disclosure|Timing|LastCommit|IsBusy'   # (the members the app has a guard for)
    $read = [regex]('\.(' + $members + ')\b')
    $helper = [regex]('^\s*return d\.(' + $members + ')\b')   # a guard's own body: "try { return d.Status; }"
    # the tokens that matter: a string, a character or a comment (skipped whole), the opening brace of a try, any other brace
    $token = [regex]('@"(?:[^"]|"")*"|"(?:[^"\\\n]|\\.)*"|''(?:[^''\\\n]|\\.)*''|//[^\n]*|/\*[\s\S]*?\*/|(?<try>\btry\s*\{)|(?<open>\{)|(?<close>\})')
    $guarded = @()
    foreach ($f in @(Get-ChildItem -LiteralPath "$root\src\App" -Recurse -Filter *.cs)) {
        $text = [IO.File]::ReadAllText($f.FullName)
        $open = New-Object System.Collections.Generic.Stack[int]   # per open brace: where the body of its try starts, -1 for no try
        foreach ($m in $token.Matches($text)) {
            if ($m.Groups['try'].Success) { $open.Push($m.Index + $m.Length); continue }
            if ($m.Groups['open'].Success) { $open.Push(-1); continue }
            if (-not $m.Groups['close'].Success -or $open.Count -eq 0) { continue }
            $start = $open.Pop()
            if ($start -lt 0) { continue }
            $body = $text.Substring($start, $m.Index - $start)
            if (-not $read.IsMatch($body)) { continue }
            if ($f.Name -eq 'AppContext.cs' -and $helper.IsMatch($body)) { continue }
            $guarded += ($f.FullName.Substring($root.Length + 1) + ":" + ($text.Substring(0, $start) -split "`n").Count)
        }
    }
    if ($guarded.Count -gt 0) { $guarded | ForEach-Object { "  " + $_ }; throw 'CHECK FAILED: a device member read with a guard of its own (use RgbAppContext.StatusOf / PresentOf / CapsOf / DisclosureOf / TimingOf / LastCommitOf / BusyOf)' }
}
# -All also looks at the LED mapping tool's controls: each box, button and list has its "?" text
# (Explain.Set - seven had none), a number box takes its limits from the package rules or the map (no written-out
# maximum: the Row box took rows 16-20 the rules refuse), and a control shown for a strip and a matrix alike does not
# explain the strip alone.
# "each box, button and list" is every field of the tool that holds a control the user works: made
# with new <type>( or by a method of the file whose type is one (Btn, Box, Number), the type a class of src\App that
# derives from Control or TextBox - not a label, a panel or a host. The rule named five types and three helpers, and a
# DarkButton, DarkTextBox or DarkListView without its text passed it.
if ($All) {
    $toolFile = "$root\src\App\Pages\LedMappingTool.cs"
    $tool = [IO.File]::ReadAllText($toolFile)
    $toolBad = @()
    $baseOf = @{}
    foreach ($f in @(Get-ChildItem -LiteralPath "$root\src\App" -Recurse -Filter *.cs)) {
        foreach ($m in [regex]::Matches([IO.File]::ReadAllText($f.FullName), '\bclass (\w+)\s*:\s*([\w.]+)')) { $baseOf[$m.Groups[1].Value] = $m.Groups[2].Value }
    }
    function Test-WorkedControl([string]$type) {
        for ($t = $type; $t; $t = $baseOf[$t]) {
            if (@('DarkLabel', 'Panel', 'ContainerControl', 'Form') -contains $t) { return $false }
            if (@('Control', 'TextBox') -contains $t) { return $true }
        }
        return $false
    }
    $madeBy = @{}
    foreach ($m in [regex]::Matches($tool, '(?m)^\s*(?:(?:static|private|public|internal)\s+)*(\w+) (\w+)\([^)]*\)\s*$')) { $madeBy[$m.Groups[2].Value] = $m.Groups[1].Value }
    $workedControls = 0
    foreach ($m in [regex]::Matches($tool, '(?<![\w.])(_\w+) = (?:new (\w+)|(\w+))\(')) {
        $name = $m.Groups[1].Value
        $type = if ($m.Groups[2].Success) { $m.Groups[2].Value } else { $madeBy[$m.Groups[3].Value] }
        if (-not $type -or -not (Test-WorkedControl $type)) { continue }
        $workedControls++
        if (-not $tool.Contains("Explain.Set($name,")) { $toolBad += "$name ($type) has no explanation (Explain.Set)" }
    }
    if ($workedControls -lt 30) { $toolBad += "only $workedControls controls of the tool were found: the pattern above no longer reads the file" }
    foreach ($m in [regex]::Matches($tool, '(_\w+)\.Maximum = \d|(_\w+) = Number\(\d+, \d+\)')) { $toolBad += "a written-out maximum: " + $m.Value }
    $line = [regex]::Match($tool, 'SetVisible\(line, ([^)]*)\)')
    foreach ($c in @($line.Groups[1].Value -split ',\s*')) {
        $e = [regex]::Match($tool, 'Explain\.Set\(' + [regex]::Escape($c) + ', L\.[TF]\("[^"]*"\), L\.[TF]\("((?:[^"\\]|\\.)*)"')
        if ($e.Success -and $e.Groups[1].Value -match '\bstrip\b|\b(left|right) end\b' -and $e.Groups[1].Value -notmatch '\bmatrix\b') { $toolBad += "$c is shown for a matrix too, but its explanation names the strip alone (its ends)" }
    }
    if (-not $line.Success) { $toolBad += "the list of the strip and matrix controls (SetVisible(line, ...)) is not there" }
    if ($toolBad.Count -gt 0) { $toolBad | ForEach-Object { "  " + $_ }; throw 'CHECK FAILED: the LED mapping tool''s controls (see above)' }
}
# -All also looks at the texts that name a key: they take KeyLabels.NameOf - the legend the views
# draw, else the key's label. KeyLabels.For, the legend alone ("" for a key that types a space), is the pictures'
# (KeyboardView): the check's lights named the space bar by its LED id once For gave it no legend.
if ($All) {
    $forUsers = @()
    foreach ($f in @(Get-ChildItem -LiteralPath "$root\src" -Recurse -Filter *.cs)) {
        if ($f.Name -eq 'KeyLabels.cs' -or $f.Name -eq 'KeyboardView.cs') { continue }
        $n = 0
        foreach ($l in [IO.File]::ReadAllLines($f.FullName)) { $n++; if ($l -match '\bKeyLabels\.For\(') { $forUsers += ($f.FullName.Substring($root.Length + 1) + ":" + $n + " " + $l.Trim()) } }
    }
    if ($forUsers.Count -gt 0) { $forUsers | ForEach-Object { "  " + $_ }; throw 'CHECK FAILED: a text names a key with KeyLabels.For (the legend alone) - name it with KeyLabels.NameOf' }
}
# -All also reads the words of the texts the user sees (8, 12, 14, 33): the English the app shows
# (the L.T / L.F literals of src\App) and languages\tr.json, keys and translations. Each rule below stands for a class
# of faults found in them once, and names it; a rule that fails prints the texts. The pack is read line by line (one
# entry per line, as the file is written): ConvertFrom-Json refuses keys that differ only in case ("Keyboard",
# "keyboard") in PowerShell 7, and this script runs under both PowerShells.
if ($All) {
    $packPairs = New-Object System.Collections.Generic.List[object]
    foreach ($m in [regex]::Matches([IO.File]::ReadAllText("$root\languages\tr.json", [Text.Encoding]::UTF8), '(?m)^\s*"((?:[^"\\]|\\.)*)"\s*:\s*"((?:[^"\\]|\\.)*)"')) {
        if ($m.Groups[1].Value.StartsWith('_')) { continue }
        $packPairs.Add(@([regex]::Unescape($m.Groups[1].Value), [regex]::Unescape($m.Groups[2].Value)))
    }
    if ($packPairs.Count -lt 1000) { throw "CHECK FAILED: only $($packPairs.Count) entries read from languages\tr.json - the pattern no longer reads the file" }
    $appTexts = New-Object System.Collections.Generic.List[string]
    foreach ($f in @(Get-ChildItem -LiteralPath "$root\src\App" -Recurse -Filter *.cs)) {
        foreach ($m in [regex]::Matches([IO.File]::ReadAllText($f.FullName), 'L\.[TF]\(\s*"((?:[^"\\]|\\.)*)"')) { $appTexts.Add([regex]::Unescape($m.Groups[1].Value)) }
    }
    # the sentences the package tools hand the app to show through the pack (Sentence: "new
    # Sentence(\"...\"" - wherever they are written, in the engine, the app or a driver) are app texts too: the rules below
    # never saw them
    $sentenceTexts = 0
    foreach ($f in @(Get-ChildItem -LiteralPath "$root\src" -Recurse -Filter *.cs) + @(Get-ChildItem -LiteralPath "$root\packages" -Recurse -Filter *.cs | Where-Object { $_.FullName -match '\\driver\\' })) {
        foreach ($m in [regex]::Matches([IO.File]::ReadAllText($f.FullName), 'new Sentence\(\s*"((?:[^"\\]|\\.)*)"')) { $appTexts.Add([regex]::Unescape($m.Groups[1].Value)); $sentenceTexts++ }
    }
    if ($sentenceTexts -lt 40) { throw "CHECK FAILED: only $sentenceTexts Sentence formats read - the pattern no longer reads the sources" }
    $wordFaults = @()
    # no text names an effect plug-in: the app loads none, and a layer whose effect it does not
    # know sent the user looking for "a missing plug-in?"
    foreach ($t in @($appTexts) + @($packPairs | ForEach-Object { $_[0]; $_[1] })) {
        if ([regex]::IsMatch($t, '\bplug-?ins?\b|eklenti', 'IgnoreCase, CultureInvariant')) { $wordFaults += "names a plug-in: $t" }
    }
    # every switch the command line takes is told: Program.cs's summaries name each one Main reads,
    # and UiTest.Machine's summary each made-up machine the
    # app knows - --show and --ui-machine none were left out
    $program = [IO.File]::ReadAllText("$root\src\App\Program.cs")
    $programDoc = (@([regex]::Matches($program, '(?m)^\s*///.*$') | ForEach-Object { $_.Value }) -join "`n")
    foreach ($m in [regex]::Matches($program, '\bs == "(--[a-z-]+)"')) { if ($programDoc -notmatch ([regex]::Escape($m.Groups[1].Value) + '(?![a-z-])')) { $wordFaults += "Program.cs reads $($m.Groups[1].Value), its summaries do not name it" } }
    $machineDoc = [regex]::Match($program, '(?s)--ui-machine &lt;name&gt;.*?public static string Machine').Value
    foreach ($f in @(Get-ChildItem -LiteralPath "$root\src\App" -Recurse -Filter *.cs)) {
        foreach ($m in [regex]::Matches([IO.File]::ReadAllText($f.FullName), 'UiTest\.Machine == "([a-z-]+)"')) { if (-not $machineDoc.Contains('"' + $m.Groups[1].Value + '"')) { $wordFaults += "UiTest.Machine's summary does not name the machine ""$($m.Groups[1].Value)"" ($($f.Name))" } }
    }
    # The Turkish words below are spelled with {c} {g} {i} {I} {o} {s} {u} for c-cedilla, g-breve, dotless i, capital
    # I with dot, o-umlaut, s-cedilla, u-umlaut (Turkish): this script was ASCII without a byte order mark until the notice
    # of the license came to its top, and its code still is.
    # every script of build and tools runs in the same Windows PowerShell: ASCII, or UTF-8
    # with a byte order mark (lang-check.ps1 and make-icon.ps1 hold Turkish letters and signs) - build.ps1 had an
    # ellipsis in a comment and no mark, which Windows PowerShell on a Turkish Windows reads as three other characters
    $scripts = 0
    foreach ($f in @(Get-ChildItem -LiteralPath "$root\build", "$root\tools" -Recurse -Filter *.ps1)) {
        $scripts++
        $bytes = [IO.File]::ReadAllBytes($f.FullName)
        if ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF) { continue }
        for ($i = 0; $i -lt $bytes.Length; $i++) { if ($bytes[$i] -gt 127) { $wordFaults += "$($f.FullName.Substring($root.Length + 1)) is neither ASCII nor marked as UTF-8 (a byte order mark): byte $($bytes[$i]) at offset $i"; break } }
    }
    if ($scripts -lt 6) { $wordFaults += "the check of the scripts' encoding read $scripts scripts of build and tools (at least 6 are there)" }
    function Turkish([string]$s) { return $s.Replace('{c}', [string][char]0xE7).Replace('{g}', [string][char]0x11F).Replace('{i}', [string][char]0x131).Replace('{I}', [string][char]0x130).Replace('{o}', [string][char]0xF6).Replace('{s}', [string][char]0x15F).Replace('{u}', [string][char]0xFC) }
    # the Turkish pack says one thing with one word, and a button that throws edits away is never a word for
    # Cancel: "Kaydet | Vazgec | Iptal" put two words for "back out" side by side - the second threw every edit away, the
    # third went back to editing (Windows' Turkish: Kaydet | Kaydetme | Iptal). Cancel's word is Cancel's alone and
    # "Vazgec" no button's; a package that names a laptop "adlandirir" (the Hardware tab used the verb "anmak", the
    # mapping tool "adlandirmak"); "Unsaved edits" are the "kaydedilmemis degisiklikler" of the question's title (the
    # language change and the mapping tool said "duzenlemeler")
    $packMap = New-Object 'System.Collections.Generic.Dictionary[string,string]'
    foreach ($p in $packPairs) { $packMap[$p[0]] = $p[1] }
    $backOut = Turkish 'Vazge{c}'; $cancelWord = Turkish '{I}ptal'
    # the verb's stem with any ending: the forms written out missed "anmad{i}{g}{i}nda", "and{i}{g}{i}nda",
    # "an{i}lm{i}yor", "an{i}yordu" ("an" + {i}yor, {i}l, ar, an, d{i}, ma, m{i}: no other word of the pack starts so)
    $anmak = Turkish '(?<!\p{L})an({i}yor|{i}l|ar|an|d{i}|ma|m{i})\p{L}*'
    $unsaved = Turkish 'kaydedilmemi{s} de{g}i{s}iklik'
    # "a write" is no noun to be in Turkish: "her de{g}i{s}iklik belle{g}ine bir yazmad{i}r" ("every
    # change is a writing") reads as a word-for-word copy - "belle{g}ine yaz{i}l{i}r" (is written), "yaz{i}lmas{i} gerekirdi"
    $aWrite = Turkish 'bir yazma(d{i}r| olur)'
    foreach ($p in $packPairs) {
        if ($p[1] -ceq $backOut -or ($p[1] -ceq $cancelWord -and $p[0] -cne 'Cancel')) { $wordFaults += "a button that reads like Cancel: ""$($p[0])"" = ""$($p[1])""" }
        if ($p[1] -match $anmak) { $wordFaults += "says ""anmak"" where the pack says ""adlandirmak"": $($p[1])" }
        if ($p[1] -match $aWrite) { $wordFaults += "a write said as a noun (""bir yazmadir"", ""bir yazma olurdu""): $($p[1])" }
        if ($p[0] -match '\bunsaved (edits|changes)\b' -and -not [regex]::IsMatch($p[1], $unsaved, 'IgnoreCase, CultureInvariant')) { $wordFaults += "unsaved edits are ""kaydedilmemis degisiklikler"": $($p[1])" }
        # a word alone that joins two controls ("to" between the id boxes: "Kimlikler 0x00 ile 0xFF") takes its sense
        # from a sentence the pack never sees
        if ($p[0] -cmatch '^(to|from|of|by|with)$') { $wordFaults += "a preposition alone, translated without its sentence: ""$($p[0])"" = ""$($p[1])""" }
    }
    # a row - of a zone's LEDs, keys or cells, of a list, of a table - is "satir"; "sira"
    # is the sequence layer's word and an order: the key groups' "Number row" was "Rakam sirasi", a strip "duz bir LED
    # sirasi". An entry whose English speaks of a row has "satir" in its Turkish and no "rakam / LED / tus / hucre sirasi".
    # The effects' own texts are checked where they are written (effect-selftest's pack words), with their rows of things
    # that are no rows of the zone (the pendulums, the steel balls); here the pack's other entries.
    $effectTexts = New-Object System.Collections.Generic.HashSet[string]
    foreach ($f in @(Get-ChildItem -LiteralPath "$root\src\Engine\Effects" -Recurse -Filter *.cs)) {
        foreach ($m in [regex]::Matches([IO.File]::ReadAllText($f.FullName), '"((?:[^"\\]|\\.)*)"')) { [void]$effectTexts.Add($m.Groups[1].Value.Replace('\"', '"').Replace('\\', '\')) }
    }
    $satir = Turkish 'sat{i}r'
    $rowSira = Turkish '\b(rakam|LED|tu{s}|h{u}cre)\s+s{i}ra'   # (matched with IgnoreCase, CultureInvariant below)
    $rowEntries = 0
    foreach ($p in $packPairs) {
        if ($effectTexts.Contains($p[0]) -or -not [regex]::IsMatch($p[0], '\brows?\b', 'IgnoreCase, CultureInvariant')) { continue }
        $rowEntries++
        if (-not [regex]::IsMatch($p[1], $satir, 'IgnoreCase, CultureInvariant') -or [regex]::IsMatch($p[1], $rowSira, 'IgnoreCase, CultureInvariant')) { $wordFaults += "a row is ""satir"" in the pack (""sira"" is the sequence, and an order): ""$($p[0])"" = ""$($p[1])""" }
    }
    if ($rowEntries -lt 10) { $wordFaults += "only $rowEntries pack entries about a row were read: the rule no longer finds them" }
    # two numbers joined by a bare comma read as one decimal number in Turkish ("3,2 hucresi"): no text puts
    # two placeholders so, and no source joins two numbers so for the eye
    foreach ($t in @($appTexts) + @($packPairs | ForEach-Object { $_[0]; $_[1] })) { if ($t -match '\{\d+\},\{\d+\}') { $wordFaults += "two numbers joined by a bare comma: $t" } }
    foreach ($f in @(Get-ChildItem -LiteralPath "$root\src\App", "$root\src\Engine\Packages" -Recurse -Filter *.cs)) {
        $n = 0
        foreach ($l in [IO.File]::ReadAllLines($f.FullName)) { $n++; if ($l -match '\)\s*\+\s*","\s*\+\s*\(') { $wordFaults += "two numbers joined by a bare comma: $($f.Name):$n $($l.Trim())" } }
    }
    # a zone whose package translates its name itself has no entry of that name in the app's pack: the
    # package's own is read first (ZoneText), and the pack kept the built-in packages' names as if the app knew them
    foreach ($d in @(Get-ChildItem -LiteralPath "$root\packages" -Directory)) {
        $manifest = Join-Path $d.FullName 'package.json'
        if (-not (Test-Path -LiteralPath $manifest)) { continue }
        $pk = [IO.File]::ReadAllText($manifest, [Text.Encoding]::UTF8) | ConvertFrom-Json
        foreach ($z in @($pk.zones)) {
            if ($z -eq $null -or -not $z.name -or $z.names -eq $null -or -not $z.names.tr) { continue }
            if ($packMap.ContainsKey([string]$z.name)) { $wordFaults += "the pack translates ""$($z.name)"", a zone name its package ($($d.Name)) translates itself" }
        }
    }
    # a list of zones goes where one zone's genitive stands ("{1} bolgesinin 53 LED'i" - "the 53 LEDs of the
    # zone {1}" - with {1} = "Matrix bar, Kapak logosu"): a text given the driver test bench's zone list (ZoneNames)
    # does not put that genitive after it - nor a result's sentence given the list as a sentence of
    # its own (ZoneList: the zones' words on the page, their ids in the English report)
    $bench = [IO.File]::ReadAllText("$root\src\App\Pages\DriverTestBench.cs")
    $genitive = Turkish ' b{o}lgesinin'
    $listCalls = 0
    foreach ($m in [regex]::Matches($bench, '(?:L\.F|new Sentence)\("((?:[^"\\]|\\.)*)",([^;\r\n]*(?:ZoneNames|ZoneList)\(\)[^;\r\n]*)')) {
        $listCalls++
        $callArgs = New-Object System.Collections.Generic.List[string]; $depth = 0; $cur = ''
        foreach ($ch in $m.Groups[2].Value.ToCharArray()) {
            if ($ch -eq '(') { $depth++ } elseif ($ch -eq ')') { if ($depth -eq 0) { break }; $depth-- }
            if ($ch -eq ',' -and $depth -eq 0) { $callArgs.Add($cur.Trim()); $cur = '' } else { $cur += $ch }
        }
        $callArgs.Add($cur.Trim())
        $at = $callArgs.IndexOf('ZoneNames()'); if ($at -lt 0) { $at = $callArgs.IndexOf('ZoneList()') }
        $key = [regex]::Unescape($m.Groups[1].Value)
        if ($at -ge 0 -and $packMap.ContainsKey($key) -and $packMap[$key].Contains('{' + $at + '}' + $genitive)) { $wordFaults += "a list of zones where one zone is named: ""$key"" = ""$($packMap[$key])""" }
    }
    if ($listCalls -lt 2) { $wordFaults += "the driver test bench's texts with the list of its zones (ZoneNames, ZoneList) are no longer where the check reads them" }
    # the readings a source lists ("reads processor temperature, charging state, ...") are nouns: SignalWord
    # gave "charging", "sound muted", "camera in use" - states - in English and in Turkish ("sarj oluyor", "ses kapali")
    $words = [regex]::Matches([IO.File]::ReadAllText("$root\src\App\Pages\SettingsHardware.cs"), 'case SignalNames\.\w+: return L\.T\("([^"]+)"\)')
    if ($words.Count -lt 20) { $wordFaults += "SignalWord's words are no longer where the check reads them" }
    $stateWords = Turkish '(oluyor|kapal{i}|a{c}{i}k|kullan{i}mda)$'
    foreach ($m in $words) {
        $w = $m.Groups[1].Value
        if ([regex]::IsMatch($w, '(\bmuted|\bin use|ing)$', 'IgnoreCase, CultureInvariant')) { $wordFaults += "a reading named by its state, not a noun: $w" }
        if ($packMap.ContainsKey($w) -and $packMap[$w] -match $stateWords) { $wordFaults += "a reading named by its state, not a noun: $w = $($packMap[$w])" }
    }
    # a zone is no device: one device can drive several zones, and a selection, a layer, the master's reach
    # are the zone's ("every key selected = the whole device", "Remove every layer of this device?", "Exclude that device");
    # and so is what the zone cannot show - its shape as much as its device ("Not supported on this
    # device", "This effect cannot be shown on this device: needs the keys of a keyboard", on the bar's page)
    foreach ($t in $appTexts) { if ([regex]::IsMatch($t, '\bwhole device\b|\blayers? of (this|that) device\b|\bexclude (this|that) device\b|\b(not supported|cannot be shown) on this device\b', 'IgnoreCase, CultureInvariant')) { $wordFaults += "calls a zone a device: $t" } }
    # the words a sentence is given: a zone's row label or full name (ZoneText.Label / Long / Card, capitalized:
    # "Lid logo") starts the sentence or stands alone - inside one it is ZoneText.InSentence ("copied to the Lid logo",
    # "Your Lid logo uses ..."); and a name that carries parentheses of its own (a package's or a driver's: DisplayName,
    # PackageName, HardwareText.Join of them) is not put in parentheses ("found (SteelSeries KLC (...)):").
    # A local given one of those words (string zn = ZoneText.Label(z)) is that word too: the test bench asked
    # "Did the light go through Lid logo ..." through one - locals are followed within their file.
    $formatCalls = 0
    foreach ($f in @(Get-ChildItem -LiteralPath "$root\src\App" -Recurse -Filter *.cs)) {
        $zoneLocals = @{}
        foreach ($m in [regex]::Matches([IO.File]::ReadAllText($f.FullName), '\bstring (\w+) = ZoneText\.(Label|Long|Card)\(')) { $zoneLocals[$m.Groups[1].Value] = $true }
        foreach ($m in [regex]::Matches([IO.File]::ReadAllText($f.FullName), 'L\.F\("((?:[^"\\]|\\.)*)",([^;\r\n]*)')) {
            $formatCalls++
            $format = [regex]::Unescape($m.Groups[1].Value)
            $callArgs = New-Object System.Collections.Generic.List[string]; $depth = 0; $cur = ''
            foreach ($ch in $m.Groups[2].Value.ToCharArray()) {
                if ($ch -eq '(') { $depth++ } elseif ($ch -eq ')') { if ($depth -eq 0) { break }; $depth-- }
                if ($ch -eq ',' -and $depth -eq 0) { $callArgs.Add($cur.Trim()); $cur = '' } else { $cur += $ch }
            }
            $callArgs.Add($cur.Trim())
            for ($i = 0; $i -lt $callArgs.Count; $i++) {
                if (($callArgs[$i] -match '^ZoneText\.(Label|Long|Card)\(' -or $zoneLocals.ContainsKey($callArgs[$i])) -and -not $format.StartsWith('{' + $i + '}')) { $wordFaults += "a zone's capitalized word inside a sentence ($($f.Name)): $format" }
                if ($callArgs[$i] -match 'DisplayName\(|PackageName\(|HardwareText\.Join\(' -and $format.Contains('({' + $i + '})')) { $wordFaults += "a name with parentheses of its own put in parentheses ($($f.Name)): $format" }
            }
        }
    }
    if ($formatCalls -lt 150) { $wordFaults += "only $formatCalls L.F calls were read: the pattern no longer reads the sources" }
    # the package tools' own sentences reach the user in the user's language (Sentence, through the pack): a
    # plain sentence is shown as it is, so none is written out in the code - Sentence.Plain takes a package rule's
    # sentence or an exception's message only
    foreach ($f in @(Get-ChildItem -LiteralPath "$root\src" -Recurse -Filter *.cs)) {
        $n = 0
        foreach ($l in [IO.File]::ReadAllLines($f.FullName)) {
            $n++
            if ($l -match '^\s*//') { continue }
            if ($l -match 'Sentence\.Plain\(\s*"(?:[^"\\]|\\.)*"\s*\)') { $wordFaults += "a sentence of the code's own shown as it is (Sentence.Plain of a literal): $($f.Name):$n" }
        }
    }
    # the app says nothing of one machine as if of every one: the reference keyboard's three navigation keys
    # as the name of the group every keyboard package defines ("PrtSc Ins Del" selected nine keys on a full-size one), the
    # MSI embedded controller's size in the EC tool's text ("256 bytes"), USB and "as many as the controllers show" in the
    # frame rate's; and its code does not call every signal reading the embedded controller's (NeedsEc) nor every
    # memory write the reference controllers' "table"
    foreach ($t in @($appTexts) + @($packPairs | ForEach-Object { $_[0] })) { if ([regex]::IsMatch($t, '\bPrtSc Ins Del\b|\b256 bytes\b|\bUSB traffic\b|as many as the controllers show', 'IgnoreCase, CultureInvariant')) { $wordFaults += "one machine's word in a text of every machine: $t" } }
    foreach ($f in @(Get-ChildItem -LiteralPath "$root\src\App" -Recurse -Filter *.cs)) {
        $n = 0
        foreach ($l in [IO.File]::ReadAllLines($f.FullName)) { $n++; if ($l -notmatch '^\s*//' -and $l -match '\bNeedsEc\b|\bneedEc\b|tables written|table write seen|"PrtSc Ins Del"') { $wordFaults += "one machine's word for every machine's keys, reading or memory write: $($f.Name):$n" } }
    }
    if ($wordFaults.Count -gt 0) { $wordFaults | Sort-Object -Unique | ForEach-Object { "  " + $_ }; throw 'CHECK FAILED: the words of the user texts (see above)' }
    "TEXT WORDS OK ($($appTexts.Count) app texts, $($packPairs.Count) pack entries)"
}
# The app, then the spine alone - the engine and the drivers without the app (build\spine.csproj): the layer rule (Core, then
# the engine, then the drivers, which use those two alone, then the app). -All compiled the
# spine together with the app until then, and a driver or an engine file that leaned on the app passed every step the
# guides ask for after a change. -All builds every tool of tools\ and the Linux packages' maker (build\linux) as well: the loop self-test's project builds the guides'
# drivers with the app, the terminal's command (src\Terminal) is built with the app.
$projects = @("$root\rgb-manager-for-msi-laptops.csproj", "$root\build\spine.csproj")
if ($All) { $projects += @(Get-ChildItem -LiteralPath "$root\tools" -Filter *.csproj | ForEach-Object { $_.FullName }) + @("$root\build\linux\make-packages.csproj") }
foreach ($proj in $projects) {
    $said = @(Build-Project $proj (Join-Path $outDir ([IO.Path]::GetFileNameWithoutExtension($proj) + '-build')))
    if ($LASTEXITCODE -ne 0) {
        $said | ForEach-Object { "  " + $_ }
        if ($proj -like '*spine.csproj') { throw "CHECK FAILED: the engine and the drivers do not build without the app (src\App, src\Ui, src\Cli) - a driver or an engine file uses it" }
        throw "CHECK FAILED: $([IO.Path]::GetFileName($proj)) does not build (see above)"
    }
}
# THIRD-PARTY-NOTICES.md names every library the app is built with, in the version it was just built with
if ($All) {
    $notices = [IO.File]::ReadAllText("$root\THIRD-PARTY-NOTICES.md", [Text.Encoding]::UTF8)
    $libraries = ([IO.File]::ReadAllText("$root\obj\rgb-manager-for-msi-laptops\project.assets.json", [Text.Encoding]::UTF8) | ConvertFrom-Json).libraries.PSObject.Properties
    $unnamed = @($libraries | Where-Object { $_.Value.type -eq 'package' } | ForEach-Object { $_.Name } | Where-Object {
        $id, $v = $_ -split '/'
        # (what is part of the build alone, and the files of SkiaSharp and HarfBuzzSharp for one system: named with them)
        $id -ne 'Avalonia.BuildServices' -and $id -notlike '*.NativeAssets.*' -and -not ($notices -cmatch ('(?m)^\| .*\b' + [regex]::Escape($id) + '(?![\w.])') -and $notices.Contains(($v -replace '\.\d{8}$', '')))
    })
    if ($unnamed.Count -gt 0) { $unnamed | ForEach-Object { '  ' + $_ }; throw 'CHECK FAILED: THIRD-PARTY-NOTICES.md does not name a library of the app, or not in this version' }
    "THIRD PARTY OK ($(@($libraries).Count) libraries)"
}
Remove-Item -LiteralPath $outDir -Recurse -Force -ErrorAction SilentlyContinue
"CHECK OK ($($projects.Count) projects: the app, the engine and the drivers without it$(if ($All) { ', the tools' }))"
