# Renders the "K" brand mark (vector, same geometry as Ui/KLogo.cs) into
# Assets/DS4Kiri.ico (multi-size, PNG entries) and Assets/DS4Kiri.png (512 px).
# Run from Windows PowerShell:  .\Tools\Make-Icon.ps1
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

$assets = Join-Path (Split-Path $PSScriptRoot -Parent) "Assets"

function New-Points([float[]]$xy) {
    $pts = New-Object 'System.Drawing.PointF[]' ($xy.Length / 2)
    for ($i = 0; $i -lt $pts.Length; $i++) { $pts[$i] = New-Object System.Drawing.PointF $xy[2 * $i], $xy[2 * $i + 1] }
    return ,$pts
}

$light = New-Points @(148, 114, 222, 114, 193, 247, 110, 338)
$main  = New-Points @(343, 114, 432, 114, 155, 398, 81, 398)
$leg   = New-Points @(275, 295, 324, 241, 410, 398, 320, 398)

$bgColor    = [System.Drawing.Color]::FromArgb(11, 10, 16)
$lightColor = [System.Drawing.Color]::FromArgb(199, 170, 255)
$mainColor  = [System.Drawing.Color]::FromArgb(166, 124, 255)
$legColor   = [System.Drawing.Color]::FromArgb(244, 240, 255)

function Render-Logo([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)

    # Rounded-square background (slightly larger corner radius at tiny sizes reads better).
    $r = [float]$size * 0.22
    $d = $r * 2
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc(0, 0, $d, $d, 180, 90)
    $path.AddArc($size - $d - 0.01, 0, $d, $d, 270, 90)
    $path.AddArc($size - $d - 0.01, $size - $d - 0.01, $d, $d, 0, 90)
    $path.AddArc(0, $size - $d - 0.01, $d, $d, 90, 90)
    $path.CloseFigure()
    $g.FillPath((New-Object System.Drawing.SolidBrush $bgColor), $path)

    $s = [float]$size / 512
    $g.ScaleTransform($s, $s)
    $g.FillPolygon((New-Object System.Drawing.SolidBrush $lightColor), $light)
    $g.FillPolygon((New-Object System.Drawing.SolidBrush $mainColor), $main)
    $g.FillPolygon((New-Object System.Drawing.SolidBrush $legColor), $leg)
    $g.Dispose()
    return $bmp
}

# 512 px PNG (README / branding).
$big = Render-Logo 512
$big.Save((Join-Path $assets "DS4Kiri.png"), [System.Drawing.Imaging.ImageFormat]::Png)
$big.Dispose()

# Multi-size ICO with PNG-compressed entries (supported since Windows Vista).
$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$images = foreach ($sz in $sizes) {
    $bmp = Render-Logo $sz
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    ,$ms.ToArray()
}

$out = New-Object System.IO.MemoryStream
$w = New-Object System.IO.BinaryWriter $out
$w.Write([UInt16]0); $w.Write([UInt16]1); $w.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $sz = $sizes[$i]
    $dim = if ($sz -ge 256) { 0 } else { $sz }
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([UInt16]1); $w.Write([UInt16]32)
    $w.Write([UInt32]$images[$i].Length); $w.Write([UInt32]$offset)
    $offset += $images[$i].Length
}
foreach ($img in $images) { $w.Write($img) }
$w.Flush()
[System.IO.File]::WriteAllBytes((Join-Path $assets "DS4Kiri.ico"), $out.ToArray())
Write-Host "Icon written to $assets"
