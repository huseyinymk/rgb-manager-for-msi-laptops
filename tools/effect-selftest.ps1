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

# Builds the headless effect self-test from the sources (tools\effect-selftest.csproj, with the app) and runs it. Touches no
# hardware, and reads no sound, screen, WMI or performance counter of the machine (what it holds still and what stays
# live: the header of effect-selftest.cs). Exit code 0 = every check passed (what it checks: the header of
# effect-selftest.cs), 1 = a check failed (a section that crashed or ran past its time limit is a failed check too), 2 =
# it could not run (no .NET SDK, a project did not build, or its folder could not be made).
# The checks of the effects' own code tell the app's uses of a member from the self-tests':
# the other tools that reach the effects - the loop self-test with the guides' template drivers, and the golden trace - are
# built beside it for their IL only (never run), and named to it.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
# the SDK, the self-tests' runner: build\BuildCommon.ps1, shared with the build and the checks
. "$root\build\BuildCommon.ps1"
exit (Invoke-SelfTest $root 'effect-selftest' @('loop-selftest.dll', 'golden-trace.dll') @('loop-selftest', 'golden-trace'))
