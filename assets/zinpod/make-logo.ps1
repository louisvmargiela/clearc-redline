# Draws Hayden's zinpod can: the lid in front, the open can and its pouches behind. Every shape is made here with true curves: no font, no outside art.
param([string]$Out = $PSScriptRoot)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, WindowsBase
$ci = [Globalization.CultureInfo]::InvariantCulture
function Num($v) { ([Math]::Round($v, 3)).ToString($ci) }
function Oval($x, $y, $a, $b) { "M$(Num ($x-$a)),$(Num $y) A$(Num $a),$(Num $b) 0 1 1 $(Num ($x+$a)),$(Num $y) A$(Num $a),$(Num $b) 0 1 1 $(Num ($x-$a)),$(Num $y) Z" }

# ---- where things sit, in a 1200 box ----
$lx = 506; $ly = 640; $lrx = 462; $lry = 430; $lside = 74      # lid
$bx = 806; $by = 384; $brx = 356; $bry = 318; $bside = 150     # open can
$wordWide = 628; $gapLine = 24
# ---- letters: x-height 210, stems 66, every bowl the same circle ----
$stem = 66; $hole = 105 - $stem
$gap = 26; $round = 18
$zi = 180
$at = @{ z = 0 }
$at.i = $at.z + $zi + $gap
$at.n = $at.i + $stem + $gap
$at.p = $at.n + 196 + $gap
$at.o = $at.p + 210 + $round
$at.d = $at.o + 210 + $round
$wide = $at.d + 210
$s = $wordWide / $wide; $sy = $s * 0.96     # tipped back with the lid
$left = $lx - $wordWide / 2; $top = $ly - 78 - 105 * $sy
$script:o = 0
function Get-Pt([double]$x, [double]$y) { "$(Num ($left + ($script:o + $x) * $s)),$(Num ($top + $y * $sy))" }
function Get-Rad([double]$a, [double]$b) { "$(Num ($a * $s)),$(Num ($b * $sy))" }
function Ball([double]$x, [double]$y, [double]$a) { Oval ($left + ($script:o + $x) * $s) ($top + $y * $sy) ($a * $s) ($a * $sy) }

$w = @()
$script:o = $at.z
$w += "M$(Get-Pt 0 0) L$(Get-Pt 180 0) L$(Get-Pt 180 56) L$(Get-Pt 87 150) L$(Get-Pt 180 150) L$(Get-Pt 180 210) L$(Get-Pt 0 210) L$(Get-Pt 0 154) L$(Get-Pt 93 60) L$(Get-Pt 0 60) Z"
$script:o = $at.i
$w += "M$(Get-Pt 0 0) L$(Get-Pt 66 0) L$(Get-Pt 66 210) L$(Get-Pt 0 210) Z"
$w += Ball 33 -64 40
$script:o = $at.n
$w += "M$(Get-Pt 0 0) L$(Get-Pt 98 0) A$(Get-Rad 98 98) 0 0 1 $(Get-Pt 196 98) L$(Get-Pt 196 210) L$(Get-Pt 130 210) L$(Get-Pt 130 98) A$(Get-Rad 32 32) 0 0 0 $(Get-Pt 66 98) L$(Get-Pt 66 210) L$(Get-Pt 0 210) Z"
$script:o = $at.p
$w += "M$(Get-Pt 0 0) L$(Get-Pt 105 0) A$(Get-Rad 105 105) 0 0 1 $(Get-Pt 105 210) L$(Get-Pt 66 210) L$(Get-Pt 66 314) L$(Get-Pt 0 314) Z"
$w += Ball 105 105 $hole
$script:o = $at.o
$w += Ball 105 105 105
$w += Ball 105 105 $hole
$script:o = $at.d
$w += "M$(Get-Pt 210 -104) L$(Get-Pt 210 210) L$(Get-Pt 105 210) A$(Get-Rad 105 105) 0 0 1 $(Get-Pt 105 0) L$(Get-Pt 144 0) L$(Get-Pt 144 -104) Z"
$w += Ball 105 105 $hole

# ---- shapes ----
$tol = [Windows.Media.ToleranceType]::Absolute
function Geo([string]$p, [string]$rule = 'F1') { [Windows.Media.Geometry]::Parse("$rule $p") }
function Join-Geo($a, $b, [string]$how) { [Windows.Media.Geometry]::Combine($a, $b, $how, $null, 0.02, $tol) }
function Grow($g, [double]$by) { $pen = New-Object Windows.Media.Pen ([Windows.Media.Brushes]::Black), ($by * 2); $pen.LineJoin = 'Round'; Join-Geo $g ($g.GetWidenedPathGeometry($pen, 0.02, $tol)) 'Union' }
function Drum($x, $y, $a, $b, $h) { Geo "M$(Num ($x-$a)),$(Num $y) A$(Num $a),$(Num $b) 0 0 1 $(Num ($x+$a)),$(Num $y) V$(Num ($y+$h)) A$(Num $a),$(Num $b) 0 0 1 $(Num ($x-$a)),$(Num ($y+$h)) Z" }
# A thin line round the front of a drum, under its top edge.
function Seam($x, $y, $a, $b, $h) { Geo "M$(Num ($x-$a-9)),$(Num $y) A$(Num ($a+9)),$b 0 0 0 $(Num ($x+$a+9)),$(Num $y) V$(Num ($y+$h)) A$(Num ($a+9)),$b 0 0 1 $(Num ($x-$a-9)),$(Num ($y+$h)) Z" }
# One pouch: a soft little pillow with a pressed seam at each end.
function Pouch([double]$x, [double]$y, [double]$w, [double]$h, [double]$turn, [double]$cut) {
    $p = Geo "M$(Num -$w),$(Num -$h) Q0,$(Num (-$h*1.5)) $(Num $w),$(Num -$h) Q$(Num ($w*0.93)),0 $(Num $w),$(Num $h) Q0,$(Num ($h*1.5)) $(Num -$w),$(Num $h) Q$(Num (-$w*0.93)),0 $(Num -$w),$(Num -$h) Z"
    $p = Grow $p 9
    foreach ($side in -1, 1) {
        $m = $side * $w * 0.70
        $p = Join-Geo $p (Geo "M$(Num ($m-$cut/2)),$(Num (-$h*0.66)) H$(Num ($m+$cut/2)) V$(Num ($h*0.66)) H$(Num ($m-$cut/2)) Z") 'Exclude'
    }
    $g = New-Object Windows.Media.TransformGroup
    $g.Children.Add((New-Object Windows.Media.RotateTransform $turn)); $g.Children.Add((New-Object Windows.Media.TranslateTransform $x, $y))
    [Windows.Media.Geometry]::Combine($p, [Windows.Media.Geometry]::Empty, 'Union', $g, 0.02, $tol)
}

# The open can: wall, dark inside, pouches, and the line under its rim.
$can = Drum $bx $by $brx $bry $bside
$inside = Geo (Oval $bx $by ($brx - 44) ($bry - 42))
$canInk = Join-Geo (Join-Geo $can $inside 'Exclude') (Seam $bx ($by + 34) $brx $bry $gapLine) 'Exclude'
$room = Geo (Oval $bx $by ($brx - 66) ($bry - 64))
$pile = [Windows.Media.Geometry]::Empty
foreach ($q in @(@(716, 196, 98, 58, -20), @(912, 246, 98, 58, 30), @(1012, 440, 98, 58, 82))) {
    $one = Pouch $q[0] $q[1] $q[2] $q[3] $q[4] 11
    $pile = Join-Geo (Join-Geo $pile (Grow (Pouch $q[0] $q[1] $q[2] $q[3] $q[4] 0.01) 15) 'Exclude') $one 'Union'
}
$canInk = Join-Geo $canInk (Join-Geo $pile $room 'Intersect') 'Union'

# The lid: wide plain rim, then the label set into it. Name on top, a pouch underneath.
$lid = Drum $lx $ly $lrx $lry $lside
$label = Geo (Oval $lx $ly ($lrx - 74) ($lry - 70))
$under = Join-Geo (Geo (Oval $lx $ly ($lrx - 98) ($lry - 93))) (Geo "M0,$($ly+66) H1200 V1200 H0 Z") 'Intersect'
$under = Join-Geo $under (Pouch $lx ($ly + 190) 104 58 0 13) 'Exclude'
$name = Geo ($w -join ' ') 'F0'
$lidInk = Join-Geo (Join-Geo $lid (Seam $lx ($ly + 14) $lrx $lry 17) 'Exclude') $label 'Exclude'
$lidInk = Join-Geo (Join-Geo $lidInk $under 'Union') $name 'Union'

function Tip($g) { [Windows.Media.Geometry]::Combine($g, [Windows.Media.Geometry]::Empty, 'Union', (New-Object Windows.Media.RotateTransform -5, $lx, $ly), 0.02, $tol) }
$lid = Tip $lid; $lidInk = Tip $lidInk
$logo = (Join-Geo (Join-Geo $canInk (Grow $lid $gapLine) 'Exclude') $lidInk 'Union').GetFlattenedPathGeometry(0.02, $tol)

# Slide it to the exact middle of the box, at the size that leaves an even edge.
$bb = $logo.Bounds; $fit = 1104 / [Math]::Max($bb.Width, $bb.Height)
$m = New-Object Windows.Media.Matrix $fit, 0, 0, $fit, (600 - $fit * ($bb.X + $bb.Width / 2)), (600 - $fit * ($bb.Y + $bb.Height / 2))
$place = New-Object Windows.Media.MatrixTransform $m
$logo = [Windows.Media.Geometry]::Combine($logo, [Windows.Media.Geometry]::Empty, 'Union', $place, 0.02, $tol)
# The whole can as one shape. The solid versions fill it and add a thin edge, so they show up on any color.
$bodyShape = [Windows.Media.Geometry]::Combine($can, (Grow $lid 0.5), 'Union', $place, 0.02, $tol)
function Get-PathText($g) {
    $sb = New-Object Text.StringBuilder
    foreach ($f in $g.GetFlattenedPathGeometry(0.06, $tol).Figures) {
        [void]$sb.Append("M$([Math]::Round($f.StartPoint.X,1).ToString($ci)),$([Math]::Round($f.StartPoint.Y,1).ToString($ci))")
        foreach ($q in $f.Segments) { $pts = if ($q -is [Windows.Media.PolyLineSegment]) { $q.Points } else { @($q.Point) }; foreach ($n in $pts) { [void]$sb.Append("L$([Math]::Round($n.X,1).ToString($ci)),$([Math]::Round($n.Y,1).ToString($ci))") } }
        [void]$sb.Append('Z')
    }
    $sb.ToString()
}
$path = Get-PathText $logo; $tin = Get-PathText $bodyShape
$body = $bodyShape
$edge = 28
# ---- files ----
function Save-Svg($name, $ink, $paper, $solid) {
    $under = if ($solid) { "<path fill=`"$solid`" stroke=`"$solid`" stroke-width=`"$edge`" stroke-linejoin=`"round`" d=`"$tin`"/>" } elseif ($paper) { "<rect width=`"1200`" height=`"1200`" fill=`"$paper`"/>" }
    $svg = "<svg xmlns=`"http://www.w3.org/2000/svg`" viewBox=`"0 0 1200 1200`" role=`"img`" aria-label=`"zinpod`">$under<path fill=`"$ink`" fill-rule=`"evenodd`" d=`"$path`"/></svg>"
    [IO.File]::WriteAllText((Join-Path $Out $name), $svg, (New-Object Text.UTF8Encoding $false))
}
function Save-Png($name, $ink, $paper, $size, $solid) {
    $v = New-Object Windows.Media.DrawingVisual
    $d = $v.RenderOpen()
    $d.PushTransform((New-Object Windows.Media.ScaleTransform ($size / 1200), ($size / 1200)))
    if ($paper) { $d.DrawRectangle($paper, $null, (New-Object Windows.Rect 0, 0, 1200, 1200)) }
    if ($solid) { $pen = New-Object Windows.Media.Pen $solid, $edge; $pen.LineJoin = 'Round'; $d.DrawGeometry($solid, $pen, $body) }
    $d.DrawGeometry($ink, $null, $logo)
    $d.Close()
    $b = New-Object Windows.Media.Imaging.RenderTargetBitmap $size, $size, 96, 96, ([Windows.Media.PixelFormats]::Pbgra32)
    $b.Render($v)
    $e = New-Object Windows.Media.Imaging.PngBitmapEncoder
    $e.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($b))
    $f = [IO.File]::Create((Join-Path $Out $name)); $e.Save($f); $f.Close()
}
$k = [Windows.Media.Brushes]::Black; $wh = [Windows.Media.Brushes]::White
Save-Svg 'zinpod-black-on-white.svg' '#000' '#fff'
Save-Svg 'zinpod-white-on-black.svg' '#fff' '#000'
Save-Png 'zinpod-black-on-white.png' $k $wh 2048
Save-Png 'zinpod-white-on-black.png' $wh $k 2048
Save-Png 'zinpod-black-clear.png' $k $null 2048
Save-Png 'zinpod-white-clear.png' $wh $null 2048
Save-Svg 'zinpod-black-clear.svg' '#000'
Save-Svg 'zinpod-white-clear.svg' '#fff'
Save-Svg 'zinpod-white-solid.svg' '#fff' $null '#000'
Save-Svg 'zinpod-black-solid.svg' '#000' $null '#fff'
Save-Png 'zinpod-white-solid.png' $wh $null 2048 $k
Save-Png 'zinpod-black-solid.png' $k $null 2048 $wh
Save-Png 'zinpod-white-solid-small.png' $wh $null 512 $k
Save-Png 'zinpod-black-solid-small.png' $k $null 512 $wh
"Logo box: $($logo.Bounds)"
