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

# Golden traces of the reference machine's behaviour (see tools\golden-trace.cs; the machine: tools\reference-machine.cs).
# Builds the tool from the sources (tools\golden-trace.csproj, with the app) and runs it.
#   powershell -ExecutionPolicy Bypass -File tools\golden-trace.ps1 compare            (against tests\golden)
#   powershell -ExecutionPolicy Bypass -File tools\golden-trace.ps1 record <dir>
#   powershell -ExecutionPolicy Bypass -File tools\golden-trace.ps1 dump <scenario> <from> <to>
# Exit code 0 = every scenario gives the golden trace line for line, 1 = one does not, 2 = it could not run (no .NET
# SDK, or the tool did not build).
param([Parameter(Position = 0)][string]$Command = 'compare', [Parameter(Position = 1)][string]$Arg1 = '', [Parameter(Position = 2)][string]$Arg2 = '', [Parameter(Position = 3)][string]$Arg3 = '')
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
# tests\golden is the folder of "compare" alone: "record" without a folder wrote the build's
# traces over the golden ones without a word - and the next "compare" passed, the change shown by git diff alone
if ($Command -eq 'record' -and $Arg1 -eq '') { Write-Output 'usage: golden-trace.ps1 record <dir> - the folder the traces go to (tests\golden only when that is meant)'; exit 2 }
if ($Command -eq 'compare' -and $Arg1 -eq '') { $Arg1 = Join-Path $root 'tests\golden' }

# the SDK, the self-tests' runner: build\BuildCommon.ps1, shared with the build and the checks
. "$root\build\BuildCommon.ps1"
# (a folder given is a full path first, against PowerShell's current folder: the tool runs in a folder of its own)
if ($Command -ne 'dump' -and $Arg1 -ne '') { $Arg1 = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Arg1) }
$argsList = @($Command)
if ($Arg1 -ne '') { $argsList += $Arg1 }
if ($Arg2 -ne '') { $argsList += $Arg2 }
if ($Arg3 -ne '') { $argsList += $Arg3 }
$code = Invoke-SelfTest $root 'golden-trace' $argsList
# (the runner's 0 / 1 / 2 are the tool's own codes)
exit $code
