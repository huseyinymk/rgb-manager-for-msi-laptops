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

# Makes a new driver package from the guides' template: the template's folder copied to packages\<id>\ with
# the id, the name, the namespace, the classes and the comments that speak of "the template" changed. It builds and runs
# as it is, reads or drives nothing yet, and its TODO comments say what to fill in.
#   powershell -ExecutionPolicy Bypass -File tools\new-driver.ps1 -Kind signal -Id acme-sensors -Name "Acme sensors" -Author you
#   powershell -ExecutionPolicy Bypass -File tools\new-driver.ps1 -Kind light -Id acme-keyboard -Name "Acme keyboard controller"
# -Kind   signal = a source of readings (docs\guides\signal-drivers.md), light = a lighting controller (docs\guides\light-drivers.md)
# -Id     the package's id: small letters, digits and dashes, at most 60; the part's name, not a laptop's
# -Name   what people read in Settings > Hardware, in English
# -Into   the folder the package's folder is made in, packages of the repository unless another is named (build\check.ps1 -All
#         tries both kinds in a temporary folder and compiles them)
# Nothing that exists is touched: an id that is there already is refused. Data packages (a keyboard's LEDs, an EC map) need
# no script: the app writes them (the LED mapping tool, the EC dump tool).
param(
    [Parameter(Mandatory = $true)][ValidateSet('signal', 'light')][string]$Kind,
    [Parameter(Mandatory = $true)][string]$Id,
    [Parameter(Mandatory = $true)][string]$Name,
    [string]$Author = 'your-name',
    [string]$Into = ''
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if ($Into -eq '') { $Into = Join-Path $root 'packages' }
else { $Into = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Into) }

function Stop-With([string]$why) { Write-Output "NOT MADE: $why"; exit 1 }

# -cnotmatch, and the letters written out: in the Turkish culture a class of letters matched without case takes no "I"
if ($Id -cnotmatch '^[a-z0-9]+(-[a-z0-9]+)*$' -or $Id.Length -gt 60) { Stop-With "the id `"$Id`" - an id is small letters, digits and single dashes, at most 60 (acme-sensors)" }
if ($Name.Trim().Length -eq 0 -or $Name.Trim().Length -gt 80 -or $Name -match '["\\]') { Stop-With 'the name is 1 to 80 characters, without quotation marks and backslashes' }
if ($Author.Trim().Length -eq 0 -or $Author -match '["\\]') { Stop-With 'the author is a text without quotation marks and backslashes' }

# the id taken by a package, or by the former id of one
foreach ($d in @(Get-ChildItem -LiteralPath (Join-Path $root 'packages') -Directory)) {
    try { $p = [IO.File]::ReadAllText((Join-Path $d.FullName 'package.json'), [Text.Encoding]::UTF8) | ConvertFrom-Json }
    catch { Stop-With "packages\$($d.Name)\package.json cannot be read ($($_.Exception.Message.Split([char]10)[0].Trim()))" }
    if ($p.id -ceq $Id -or @($p.formerly) -ccontains $Id) { Stop-With "the id `"$Id`" belongs to packages\$($d.Name)" }
}
$target = Join-Path $Into $Id
if (Test-Path -LiteralPath $target) { Stop-With "$target is there already" }

# acme-sensors -> AcmeSensors: the namespace's last word and the classes' first one (a C# name begins with a letter)
$word = -join @($Id -split '-' | ForEach-Object { $_.Substring(0, 1).ToUpperInvariant() + $_.Substring(1) })
if ($word -cmatch '^[0-9]') { $word = 'Device' + $word }
$class = $word -creplace 'Driver$', ''
if ($class -eq '') { $class = $word }
$taken = @(Get-ChildItem -LiteralPath (Join-Path $root 'packages') -Recurse -Filter *.cs | Where-Object { [IO.File]::ReadAllText($_.FullName) -cmatch ('namespace RgbManagerForMsiLaptops\.Packages\.' + $class + '\b') })
if ($taken.Count -gt 0) { Stop-With "the namespace RgbManagerForMsiLaptops.Packages.$class is another package's ($($taken[0].Directory.Parent.Name)): choose another id" }

if ($Kind -eq 'signal') {
    $template = 'template-signal-driver'; $guide = 'signal-drivers.md'; $says = 'What it reads, and the laptops it was tested on.'
    $names = @(@('TemplateSignalDriver', "${class}Driver"), @('RgbManagerForMsiLaptops.Packages.TemplateSignal', "RgbManagerForMsiLaptops.Packages.$class"))
}
else {
    $template = 'template-driver'; $guide = 'light-drivers.md'; $says = 'Which controller it drives, and the laptops it was tested on.'
    $names = @(@('TemplateDriver', "${class}Driver"), @('TemplateDevice', "${class}Device"), @('RgbManagerForMsiLaptops.Packages.Template', "RgbManagerForMsiLaptops.Packages.$class"), @('Template device', $Name.Trim()))
}
$from = Join-Path $root "docs\guides\$template"
$utf8 = New-Object System.Text.UTF8Encoding($false)
$files = @(Get-ChildItem -LiteralPath $from -Recurse -File)
foreach ($f in $files) {
    $text = [IO.File]::ReadAllText($f.FullName, [Text.Encoding]::UTF8)
    $file = $f.Name   # (not $name: PowerShell's variables have no case, and $Name is the driver's)
    foreach ($n in $names) { $text = $text.Replace($n[0], $n[1]); $file = $file.Replace($n[0], $n[1]) }
    $text = $text.Replace($template, $Id)
    if ($file -eq 'package.json') {
        $text = [regex]::Replace($text, '"name": "Template [^"]*"', ('"name": "' + $Name.Trim() + '"').Replace('$', '$$'))
        $text = $text.Replace('"author": "your-name"', '"author": "' + $Author.Trim() + '"')
        $text = [regex]::Replace($text, '"description": "[^"]*"', '"description": "' + $says + '"')
    }
    else {
        # the template's words about itself: how to copy it (a paragraph of its own), what it is (its first words), the id
        # this script has written, and "the template" for the driver - also where a line ends between the two words
        $text = [regex]::Replace($text, '(?s)\n *///\n */// Copy the folder to packages/.*?(?=\n */// </summary>)', '')
        $text = [regex]::Replace($text, 'TEMPLATE(?: \([^)]*\))?: ', "TODO: say here what yours is (docs/guides/$guide). Made from the guides' template, it is`n    /// ")
        $text = $text.Replace("TODO: your driver's id", "your driver's id")
        $text = [regex]::Replace($text, '\bThe(\s+(?:/// )?)template\b', 'This$1driver')
        $text = [regex]::Replace($text, '\bthe(\s+(?:/// )?)template\b', 'this$1driver')
    }
    $to = Join-Path $target ($f.DirectoryName.Substring($from.Length).TrimStart('\') + '\' + $file).TrimStart('\')
    New-Item -ItemType Directory -Force (Split-Path -Parent $to) | Out-Null
    [IO.File]::WriteAllText($to, $text, $utf8)
}

"MADE $target"
$todo = @()
foreach ($f in @(Get-ChildItem -LiteralPath $target -Recurse -Filter *.cs)) {
    $n = 0
    foreach ($l in [IO.File]::ReadAllLines($f.FullName)) { $n++; if ($l.Contains('TODO')) { $todo += "  $($f.Name):$n  " + ($l.Trim() -replace '^/+\s*', '' -replace '^<summary>', '') } }
}
"What to fill in:"
if ($Kind -eq 'light') { '  package.json  "match": your controller''s vendor and product id, its interface and report length (the app shows them in developer mode: Settings > Developers > Hardware information)' }
else { '  package.json  "readings": what your source has beside the standard signals - or take the entry out' }
$todo
"Then: build\build.ps1 -Run (a development run), build\check.ps1 -All, and - once its content is settled - build\check.ps1 -RecordPackageVersions."
"The guide: docs\guides\$guide"
