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

# Tells which foundations of the app are not the newest: .NET, the libraries of rgb-manager-for-msi-laptops.csproj, and the actions of
# .github/workflows, whose commit must also be the one of the version written beside it.
# Exit code 1 when one is not. Run it before a release.
# Usage: pwsh tools/check-versions.ps1 (Windows PowerShell too)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$script:old = 0
function Show-Version([string]$Name, [string]$Used, [string]$Newest) {
    if ($Used -eq $Newest) { "ok   $Name $Used"; return }
    $script:old++
    "OLD  $Name $Used -> $Newest"
}

$used = [regex]::Match([IO.File]::ReadAllText("$root/Directory.Build.props"), '<TargetFramework>net([\d.]+)<').Groups[1].Value
$channels = (Invoke-RestMethod 'https://builds.dotnet.microsoft.com/dotnet/release-metadata/releases-index.json').'releases-index'
Show-Version '.NET' $used @($channels | Where-Object { $_.'support-phase' -eq 'active' })[0].'channel-version'

foreach ($m in [regex]::Matches([IO.File]::ReadAllText("$root/rgb-manager-for-msi-laptops.csproj"), '<PackageReference Include="([^"]+)" Version="\[([^\]]+)\]"')) {
    $all = (Invoke-RestMethod "https://api.nuget.org/v3-flatcontainer/$($m.Groups[1].Value.ToLowerInvariant())/index.json").versions
    Show-Version $m.Groups[1].Value $m.Groups[2].Value @($all | Where-Object { $_ -match '^[\d.]+$' })[-1]   # (no "-beta")
}

$workflows = (Get-ChildItem -LiteralPath "$root/.github/workflows" -Filter *.yml | ForEach-Object { [IO.File]::ReadAllText($_.FullName) }) -join "`n"
foreach ($line in @([regex]::Matches($workflows, 'uses: *(.+)') | ForEach-Object { $_.Groups[1].Value.Trim() } | Sort-Object -Unique)) {
    $m = [regex]::Match($line, '^([\w-]+/[\w-]+)@([0-9a-f]{40}) # (v\d+\.\d+\.\d+)$')
    if (-not $m.Success) { $script:old++; "OLD  $line is not named by a commit with its version beside it"; continue }
    $tags = @(git ls-remote --tags --refs --sort=-v:refname "https://github.com/$($m.Groups[1].Value)" 'v*.*.*' | Where-Object { $_ -match 'refs/tags/v\d+\.\d+\.\d+$' })
    if ($tags -notcontains "$($m.Groups[2].Value)`trefs/tags/$($m.Groups[3].Value)") { $script:old++; "OLD  $line is another commit than that version's" }
    Show-Version $m.Groups[1].Value $m.Groups[3].Value ($tags[0] -split '/')[-1]
}
if ($script:old -gt 0) { "VERSIONS OLD ($script:old)"; exit 1 }
'VERSIONS OK'
