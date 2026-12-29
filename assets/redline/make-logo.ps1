# Draws the ClearC Redline logo: a speedometer with the needle in the red. No font, no outside art.
param([string]$Out = $PSScriptRoot)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, WindowsBase
$ci = [Globalization.CultureInfo]::InvariantCulture
$red = '#FF1020'; $dark = '#0A0A0C'
$script:cx = 600.0; $script:cy = 730.0

function Get-Num([double]$v) { ([Math]::Round($v, 3)).ToString($ci) }
# A point by angle and distance from the hub. 0 is right, 270 is straight up.
function Get-Spot([double]$deg, [double]$dist) {
    $a = $deg * [Math]::PI / 180
    "$(Get-Num ($script:cx + $dist * [Math]::Cos($a))),$(Get-Num ($script:cy + $dist * [Math]::Sin($a)))"
}
# A piece of the ring.
function Get-Band([double]$from, [double]$to, [double]$inner, [double]$outer) {
    $big = if (($to - $from) -gt 180) { 1 } else { 0 }
    "M$(Get-Spot $from $outer) A$(Get-Num $outer),$(Get-Num $outer) 0 $big 1 $(Get-Spot $to $outer) L$(Get-Spot $to $inner) A$(Get-Num $inner),$(Get-Num $inner) 0 $big 0 $(Get-Spot $from $inner) Z"
}
function Get-Disc([double]$r) {
    "M$(Get-Spot 180 $r) A$(Get-Num $r),$(Get-Num $r) 0 1 1 $(Get-Spot 0 $r) A$(Get-Num $r),$(Get-Num $r) 0 1 1 $(Get-Spot 180 $r) Z"
}
# Needle: wide at the hub, narrow at the tip.
function Get-Needle([double]$deg, [double]$long, [double]$wide, [double]$tip) {
    $a = $deg * [Math]::PI / 180; $c = [Math]::Cos($a); $s = [Math]::Sin($a)
    $pts = foreach ($p in @(@(0, -$wide), @($long, -$tip), @($long, $tip), @(0, $wide))) {
        $u = [double]$p[0]; $v = [double]$p[1]
        "$(Get-Num ($script:cx + $u * $c - $v * $s)),$(Get-Num ($script:cy + $u * $s + $v * $c))"
    }
    "M$($pts -join ' L') Z"
}

# Dial runs from 150 to 390 degrees. The red starts at 312. The needle is buried in it, on the last white gap at 364.75.
function Get-Parts([bool]$small) {
    if ($small) {
        return @{
            white = @((Get-Band 150 303 350 520), (Get-Needle 364.75 330 74 26), (Get-Disc 112))
            red   = @(, (Get-Band 314 390 350 520))
            hole  = $null
        }
    }
    $w = @((Get-Band 150 308 412 520))
    foreach ($t in 152.6, 190.8, 229, 267.2, 305.4) { $w += Get-Band ($t - 2.6) ($t + 2.6) 316 382 }
    $r = @((Get-Band 312 336.5 412 520), (Get-Band 340 363 412 520), (Get-Band 366.5 390 412 520))
    $w += Get-Needle 364.75 392 50 11
    $w += Get-Disc 92
    @{ white = $w; red = $r; hole = (Get-Disc 38) }
}
$full = Get-Parts $false; $tiny = Get-Parts $true

function Get-Shape($list) {
    # Flattened very finely first, so big pictures have smooth curves.
    [Windows.Media.Geometry]::Parse("F1 " + ($list -join ' ')).GetFlattenedPathGeometry(0.01, [Windows.Media.ToleranceType]::Absolute)
}
function Get-Brush($hex) { $b = New-Object Windows.Media.SolidColorBrush ([Windows.Media.ColorConverter]::ConvertFromString($hex)); $b.Freeze(); $b }

function Get-Png($parts, [int]$size, $ink, $paper, [double]$corner, [double]$zoom) {
    $v = New-Object Windows.Media.DrawingVisual
    $d = $v.RenderOpen()
    $d.PushTransform((New-Object Windows.Media.ScaleTransform ($size / 1200), ($size / 1200)))
    if ($paper) { $d.DrawRoundedRectangle((Get-Brush $paper), $null, (New-Object Windows.Rect 0, 0, 1200, 1200), $corner, $corner) }
    $d.PushTransform((New-Object Windows.Media.ScaleTransform $zoom, $zoom, 600, 600))
    $d.DrawGeometry((Get-Brush $ink), $null, (Get-Shape $parts.white))
    $d.DrawGeometry((Get-Brush $red), $null, (Get-Shape $parts.red))
    if ($parts.hole) { $d.DrawGeometry((Get-Brush $red), $null, (Get-Shape @($parts.hole))) }
    $d.Close()
    $b = New-Object Windows.Media.Imaging.RenderTargetBitmap $size, $size, 96, 96, ([Windows.Media.PixelFormats]::Pbgra32)
    $b.Render($v)
    $e = New-Object Windows.Media.Imaging.PngBitmapEncoder
    $e.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($b))
    $m = New-Object IO.MemoryStream; $e.Save($m)
    , $m.ToArray()
}
function Save-Svg($name, $ink, $paper) {
    $svg = "<svg xmlns=`"http://www.w3.org/2000/svg`" viewBox=`"0 0 1200 1200`" role=`"img`" aria-label=`"ClearC Redline`"><rect width=`"1200`" height=`"1200`" fill=`"$paper`"/><path fill=`"$ink`" d=`"$($full.white -join ' ')`"/><path fill=`"$red`" d=`"$($full.red -join ' ') $($full.hole)`"/></svg>"
    [IO.File]::WriteAllText((Join-Path $Out $name), $svg, (New-Object Text.UTF8Encoding $false))
}

Save-Svg 'redline-on-black.svg' '#FFFFFF' $dark
Save-Svg 'redline-on-white.svg' $dark '#FFFFFF'
[IO.File]::WriteAllBytes((Join-Path $Out 'redline-on-black.png'), (Get-Png $full 2048 '#FFFFFF' $dark 0 1))
[IO.File]::WriteAllBytes((Join-Path $Out 'redline-on-white.png'), (Get-Png $full 2048 $dark '#FFFFFF' 0 1))
[IO.File]::WriteAllBytes((Join-Path $Out 'redline-clear.png'), (Get-Png $full 1024 '#FFFFFF' $null 0 1))

# Icon pictures below 256 are stored as plain bitmaps, which every Windows program can read.
function Get-IconBits([byte[]]$png, [int]$n) {
    $in = New-Object IO.MemoryStream (, $png)
    $f = [Windows.Media.Imaging.BitmapFrame]::Create($in, "None", "OnLoad")
    $c = New-Object Windows.Media.Imaging.FormatConvertedBitmap $f, ([Windows.Media.PixelFormats]::Bgra32), $null, 0
    $px = New-Object byte[] ($n * $n * 4); $c.CopyPixels($px, $n * 4, 0)
    $o = New-Object IO.MemoryStream; $q = New-Object IO.BinaryWriter $o
    $q.Write([int]40); $q.Write([int]$n); $q.Write([int]($n * 2)); $q.Write([int16]1); $q.Write([int16]32)
    foreach ($z in 1..6) { $q.Write([int]0) }
    for ($y = $n - 1; $y -ge 0; $y--) { $q.Write($px, $y * $n * 4, $n * 4) }
    $q.Write((New-Object byte[] ([int][Math]::Ceiling($n / 32) * 4 * $n)))
    , $o.ToArray()
}

# Windows icon: a dark tile, so it shows on light and dark. Small sizes use the simpler drawing.
$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$pics = foreach ($s in $sizes) { if ($s -le 40) { , (Get-Png $tiny $s '#FFFFFF' $dark 220 1.0) } else { , (Get-Png $full $s '#FFFFFF' $dark 220 0.94) } }
$pics = for ($i = 0; $i -lt $sizes.Count; $i++) { if ($sizes[$i] -lt 256) { , (Get-IconBits $pics[$i] $sizes[$i]) } else { , $pics[$i] } }
$m = New-Object IO.MemoryStream; $w = New-Object IO.BinaryWriter $m
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$at = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $n = [byte]($sizes[$i] % 256)
    $w.Write($n); $w.Write($n); $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$pics[$i].Length); $w.Write([uint32]$at); $at += $pics[$i].Length
}
foreach ($p in $pics) { $w.Write([byte[]]$p) }
[IO.File]::WriteAllBytes((Join-Path $Out 'redline.ico'), $m.ToArray())
"Done: $($sizes.Count) icon sizes"
