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

# Builds the headless loop self-test from the sources (tools\loop-selftest.csproj, with the app and the guides' drivers) and
# runs it: fake devices, no hardware; what it checks: the header of loop-selftest.cs. Names of its tests run those alone
# ("loop-selftest.ps1 InstallTests"). Exit code 0 = every check passed, 1 = a check failed (a test that crashed or ran
# past its time limit is a failed check too), 2 = it could not run (no .NET SDK, the test did not build, or its folder
# could not be made).
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
# the SDK, the self-tests' runner: build\BuildCommon.ps1, shared with the build and the checks
. "$root\build\BuildCommon.ps1"
# (the other tools are built beside it: it reads their IL - the test hooks - and runs the package checker's own code)
exit (Invoke-SelfTest $root 'loop-selftest' $args @('effect-selftest', 'golden-trace', 'package-check'))
