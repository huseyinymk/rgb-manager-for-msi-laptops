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

# Generates build/app.ico (multi-size, PNG-compressed entries) with System.Drawing — no external tools.
# The icon: a dark rounded square with three glowing RGB bars - a sign for lighting, not the zones of one laptop.
param([string]$Out = "$PSScriptRoot\app.ico")
$ErrorActionPreference = 'Stop'
# -Out is made a full path against PowerShell's current folder first, as build.ps1 does: .NET
# ([IO.File]::Create below) resolves a relative path against the process's folder, which Windows PowerShell does not keep
# in step with Set-Location - the icon went elsewhere, and Get-Item at the end did not find it
$Out = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Out)
Add-Type -AssemblyName System.Drawing

function Draw-IconBitmap([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.Clear([System.Drawing.Color]::Transparent)
    $pad = [Math]::Max(1, [int]($size * 0.04))
    $r = $size - 2 * $pad
    $radius = [Math]::Max(2, $size * 0.22)
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $radius * 2
    $path.AddArc($pad, $pad, $d, $d, 180, 90)
    $path.AddArc($pad + $r - $d, $pad, $d, $d, 270, 90)
    $path.AddArc($pad + $r - $d, $pad + $r - $d, $d, $d, 0, 90)
    $path.AddArc($pad, $pad + $r - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    $bg = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 20, 22, 29))
    $g.FillPath($bg, $path)
    # three glowing bars: red, green, blue with a soft gradient. Their size keeps the icon from reading as a dark one:
    # Windows 11 draws an app's icon INVERTED in its notifications when it takes it for a dark icon (a
    # contrast aid meant for black-and-white icons) - the user's "still running in the tray" notification showed a white
    # square with inverted bars. Measured with test notifications on Windows 11 (dark theme): bars of 0.16 x 0.62
    # (until then; about 70 % of the square dark ground) came out inverted, 0.18 x 0.67 and 0.20 x 0.72 did not - the
    # larger of the two keeps a margin
    $barH = $r * 0.20
    $gap = $r * 0.08
    $barW = $r * 0.72
    $x = $pad + ($r - $barW) / 2
    $y0 = $pad + ($r - (3 * $barH + 2 * $gap)) / 2
    $colors = @(
        @([System.Drawing.Color]::FromArgb(255, 255, 60, 70), [System.Drawing.Color]::FromArgb(255, 255, 140, 60)),
        @([System.Drawing.Color]::FromArgb(255, 60, 230, 120), [System.Drawing.Color]::FromArgb(255, 60, 220, 220)),
        @([System.Drawing.Color]::FromArgb(255, 70, 130, 255), [System.Drawing.Color]::FromArgb(255, 190, 80, 255))
    )
    for ($i = 0; $i -lt 3; $i++) {
        $y = $y0 + $i * ($barH + $gap)
        $rect = New-Object System.Drawing.RectangleF $x, $y, $barW, $barH
        $lg = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect, $colors[$i][0], $colors[$i][1], 0
        $bp = New-Object System.Drawing.Drawing2D.GraphicsPath
        $rr = [Math]::Max(1, $barH / 2)
        $dd = $rr * 2
        $bp.AddArc($x, $y, $dd, $dd, 90, 180)
        $bp.AddArc($x + $barW - $dd, $y, $dd, $dd, 270, 180)
        $bp.CloseFigure()
        $g.FillPath($lg, $bp)
        $lg.Dispose(); $bp.Dispose()
    }
    $g.Dispose(); $bg.Dispose(); $path.Dispose()
    return $bmp
}

$sizes = @(16, 24, 32, 48, 64, 128, 256)
$pngs = @()
foreach ($s in $sizes) {
    $bmp = Draw-IconBitmap $s
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngs += ,$ms.ToArray()
    $bmp.Dispose(); $ms.Dispose()
}

# ICO container: header (6) + 16-byte directory entries + PNG blobs
$fs = [System.IO.File]::Create($Out)
$bw = New-Object System.IO.BinaryWriter $fs
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]
    $bw.Write([byte]$(if ($s -ge 256) { 0 } else { $s }))
    $bw.Write([byte]$(if ($s -ge 256) { 0 } else { $s }))
    $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32)
    $bw.Write([uint32]$pngs[$i].Length)
    $bw.Write([uint32]$offset)
    $offset += $pngs[$i].Length
}
foreach ($p in $pngs) { $bw.Write($p) }
$bw.Flush(); $bw.Dispose(); $fs.Dispose()
"icon written: $Out ($((Get-Item -LiteralPath $Out).Length) bytes)"
