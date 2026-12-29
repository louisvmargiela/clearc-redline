# Draws the pictures on the GitHub page: the moving banner, the headings and the download button.
# The car shapes are read from src\Racer.cs, so the page and the app always match.
# -Frames joins pictures from the test copy into one moving picture. None of this goes into the app.
param([Parameter(Mandatory)][string]$Out, [string]$Frames)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, WindowsBase, System.Drawing
$root = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path))
New-Item -ItemType Directory -Force $Out | Out-Null
$inv = [Globalization.CultureInfo]::InvariantCulture
$face = [Windows.Media.Fonts]::GetTypefaces("$root\assets\font\Michroma.ttf") | Select-Object -First 1
if (-not $face) { throw 'Font not found' }

# Words become shapes, so everyone sees the right font without downloading it.
function Get-Word([string]$text, [double]$size, [double]$x, [double]$y) {
    $f = New-Object Windows.Media.FormattedText $text, $inv, 'LeftToRight', $face, $size, ([Windows.Media.Brushes]::White), 1.0
    $g = $f.BuildGeometry((New-Object Windows.Point $x, ($y - $f.Baseline)))
    $p = $g.GetFlattenedPathGeometry(0.08, 'Absolute').ToString($inv) -replace '^F1', ''
    $p = [regex]::Replace($p, '-?\d+\.\d+', { param($m) ([math]::Round([double]::Parse($m.Value, $inv), 1)).ToString($inv) })
    [pscustomobject]@{ Path = $p; Width = $f.WidthIncludingTrailingWhitespace }
}
function Save-Svg($name, $text) { [IO.File]::WriteAllText("$Out\$name", $text.Replace("`r`n", "`n"), (New-Object Text.UTF8Encoding $false)); "$name $([math]::Round($text.Length/1KB,1)) KB" }

$src = [IO.File]::ReadAllText("$root\src\Racer.cs")
$car = @{}; foreach ($n in 'Body', 'Glass', 'Seams', 'Front', 'Back', 'Wing', 'Lip') { $car[$n] = [regex]::Match($src, "const string $n = `"([^`"]+)`"").Groups[1].Value; if (-not $car[$n]) { throw "No $n" } }

$defs = @'
<pattern id="c" width="8" height="8" patternUnits="userSpaceOnUse"><rect width="8" height="8" fill="#0b0b0d"/><path d="M0,0h4v4h-4zM4,4h4v4h-4z" fill="#141417"/><path d="M0,0h4v1h-4zM4,4h4v1h-4z" fill="#1d1d21"/></pattern>
<pattern id="f" width="8" height="8" patternUnits="userSpaceOnUse"><rect width="8" height="8" fill="#060607"/><path d="M0,0h4v4h-4zM4,4h4v4h-4z" fill="#f4f4f4"/></pattern>
<linearGradient id="r" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#ff2a3a"/><stop offset="1" stop-color="#a80614"/></linearGradient>
<linearGradient id="t" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#33353b"/><stop offset="1" stop-color="#0b0b0d"/></linearGradient>
<linearGradient id="s" x1="0" x2="1"><stop offset="0" stop-color="#ff0a1e" stop-opacity="0"/><stop offset="1" stop-color="#ff0a1e"/></linearGradient>
'@
function Get-Wheel($x) {
    $s = ''; for ($i = 0; $i -lt 5; $i++) { $a = $i * [math]::PI * 2 / 5; $s += "M0,0L$(([math]::Cos($a)*12).ToString('0.#',$inv)),$(([math]::Sin($a)*12).ToString('0.#',$inv))" }
    "<g transform=`"translate($x,64)`"><circle r=`"17`" fill=`"#060607`"/><g class=`"w`"><circle r=`"12`" fill=`"none`" stroke=`"#e4e5ea`" stroke-width=`"2.2`"/><path d=`"$s`" stroke=`"#e4e5ea`" stroke-width=`"2.4`"/></g><circle r=`"2.6`" fill=`"#ff0a1e`"/></g>"
}

# The banner. The car goes by once every seven seconds. It stands still for anyone who asked for less motion.
$logo = [Drawing.Image]::FromFile("$root\assets\redline\redline-clear.png")
$small = New-Object Drawing.Bitmap 220, 220
$g = [Drawing.Graphics]::FromImage($small); $g.InterpolationMode = 'HighQualityBicubic'; $g.DrawImage($logo, 0, 0, 220, 220); $g.Dispose(); $logo.Dispose()
$m = New-Object IO.MemoryStream; $small.Save($m, [Drawing.Imaging.ImageFormat]::Png); $small.Dispose(); $png = [Convert]::ToBase64String($m.ToArray())
$a = Get-Word 'CLEARC' 60 206 98; $b = Get-Word 'REDLINE' 60 (206 + $a.Width + 22) 98
$tag = Get-Word 'CLEAN IT. TUNE IT. UNDO IT.' 21 209 140
$free = Get-Word 'FREE. NO ADS. NO ACCOUNT. NO BLOAT.' 14 210 170
Save-Svg 'banner.svg' @"
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 1200 340" role="img" aria-label="ClearC Redline. Clean it. Tune it. Undo it. Free, no ads, no account, no bloat.">
<defs>$defs<clipPath id="k"><path d="M0,0H1172L1200,28V340H28L0,312Z"/></clipPath></defs>
<style>.go{animation:go 7s cubic-bezier(.45,0,.8,.6) infinite}.w{animation:sp .35s linear infinite}@keyframes go{0%{transform:translateX(-640px)}26%,100%{transform:translateX(1500px)}}@keyframes sp{to{transform:rotate(360deg)}}@media (prefers-reduced-motion:reduce){.go{animation:none;transform:translateX(800px)}.w{animation:none}}</style>
<g clip-path="url(#k)"><rect width="1200" height="340" fill="url(#c)"/><rect width="1200" height="4" fill="#ff0a1e"/>
<image x="34" y="26" width="156" height="156" href="data:image/png;base64,$png"/>
<path d="$($a.Path)" fill="#fff"/><path d="$($b.Path)" fill="#ff0a1e"/><path d="$($tag.Path)" fill="#fff"/><path d="$($free.Path)" fill="#b4b4ba"/>
<rect y="206" width="1200" height="134" fill="#060607"/><path d="M0,206H1200" stroke="#ff0a1e" stroke-width="2"/><path d="M0,308H1200" stroke="#2a2a2e" stroke-width="2"/>
<g class="go"><g fill="url(#s)"><rect x="-330" y="232" width="320" height="3"/><rect x="-250" y="246" width="240" height="3"/><rect x="-400" y="260" width="385" height="3"/><rect x="-210" y="275" width="196" height="3"/><rect x="-300" y="290" width="285" height="3"/></g>
<g transform="translate(0,213) scale(1.17)"><rect x="36" y="52" width="192" height="16" fill="#060607"/><path d="$($car.Wing)" fill="url(#r)" stroke="#060607"/><path d="$($car.Body)" fill="url(#r)" stroke="#060607" stroke-width="1.6"/><path d="$($car.Lip)" fill="#e4e5ea"/><path d="$($car.Glass)" fill="url(#t)"/><path d="$($car.Seams)" fill="none" stroke="#060607"/><path d="$($car.Front)" fill="#fff" stroke="#060607" stroke-width=".8"/><path d="$($car.Back)" fill="#ff0a1e" stroke="#060607" stroke-width=".8"/>$(Get-Wheel 56)$(Get-Wheel 207)</g></g>
<rect y="324" width="1200" height="16" fill="url(#f)"/></g></svg>
"@

# Headings: a cut corner plate on a checkered line, like the tabs in the app.
$heads = [ordered]@{ 'we-never-ask' = 'WE NEVER ASK FOR YOUR INFO'; 'the-pages' = 'WHAT YOU GET'; 'zero-bloat' = 'ZERO BLOAT, MEASURED'; 'left-out' = 'WHAT WE LEFT OUT'; 'get-it' = 'HOW TO GET IT'; 'good-to-know' = 'GOOD TO KNOW'; 'get-help' = 'GET HELP'; 'build-it' = 'BUILD IT YOURSELF'; 'credits' = 'CREDITS' }
foreach ($h in $heads.GetEnumerator()) {
    $w = Get-Word $h.Value 25 38 38
    Save-Svg "head-$($h.Key).svg" @"
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 1200 64" role="img" aria-label="$($h.Value)"><defs>$defs<clipPath id="k"><path d="M0,0H1184L1200,16V64H16L0,48Z"/></clipPath></defs><g clip-path="url(#k)"><rect width="1200" height="64" fill="url(#c)"/><rect width="14" height="56" fill="#ff0a1e"/><path d="$($w.Path)" fill="#fff"/><rect x="$(($w.Width+66).ToString('0',$inv))" y="27" width="1200" height="4" fill="url(#r)"/><rect y="54" width="1200" height="2" fill="#ff0a1e"/><rect y="56" width="1200" height="8" fill="url(#f)"/></g></svg>
"@
}
$d = Get-Word 'DOWNLOAD FREE' 26 40 47; $dw = [math]::Ceiling($d.Width + 80)
Save-Svg 'download.svg' "<svg xmlns=`"http://www.w3.org/2000/svg`" viewBox=`"0 0 $dw 82`" role=`"img`" aria-label=`"Download free`"><defs>$defs<clipPath id=`"k`"><path d=`"M0,0H$($dw-18)L$dw,18V82H18L0,64Z`"/></clipPath></defs><g clip-path=`"url(#k)`"><rect width=`"$dw`" height=`"82`" fill=`"url(#r)`"/><path d=`"$($d.Path)`" fill=`"#fff`"/><rect y=`"70`" width=`"$dw`" height=`"12`" fill=`"url(#f)`"/></g></svg>"

if ($Frames) {
    # A moving PNG: full colour, no video player, no outside site. The frames play at the app's own speed.
    Add-Type -TypeDefinition @'
using System; using System.IO; using System.Collections.Generic;
public static class Apng {
  static uint[] t; static uint Crc(byte[] b){ if(t==null){t=new uint[256];for(uint i=0;i<256;i++){uint c=i;for(int k=0;k<8;k++)c=(c&1)!=0?0xEDB88320u^(c>>1):c>>1;t[i]=c;}} uint r=0xFFFFFFFFu;foreach(byte x in b)r=t[(r^x)&255]^(r>>8);return r^0xFFFFFFFFu; }
  static byte[] Be(uint v){return new byte[]{(byte)(v>>24),(byte)(v>>16),(byte)(v>>8),(byte)v};}
  static byte[] Join(params byte[][] a){MemoryStream m=new MemoryStream();foreach(byte[] x in a)m.Write(x,0,x.Length);return m.ToArray();}
  static void Chunk(Stream o,string n,byte[] d){byte[] b=Join(System.Text.Encoding.ASCII.GetBytes(n),d);o.Write(Be((uint)d.Length),0,4);o.Write(b,0,b.Length);o.Write(Be(Crc(b)),0,4);}
  public static void Make(List<byte[]> pics,int[] ms,string file){
    using(FileStream o=File.Create(file)){ o.Write(pics[0],0,8); uint seq=0; bool head=false;
      for(int i=0;i<pics.Count;i++){ byte[] p=pics[i],hd=null; MemoryStream id=new MemoryStream();
        for(int at=8;at<p.Length;){int len=(p[at]<<24)|(p[at+1]<<16)|(p[at+2]<<8)|p[at+3];string n=System.Text.Encoding.ASCII.GetString(p,at+4,4);if(n=="IHDR"){hd=new byte[len];Array.Copy(p,at+8,hd,0,len);}if(n=="IDAT")id.Write(p,at+8,len);at+=12+len;}
        if(!head){Chunk(o,"IHDR",hd);Chunk(o,"acTL",Join(Be((uint)pics.Count),Be(0)));head=true;}
        byte[] wh=new byte[8];Array.Copy(hd,wh,8);
        Chunk(o,"fcTL",Join(Be(seq++),wh,Be(0),Be(0),new byte[]{(byte)(ms[i]>>8),(byte)ms[i],3,232,0,0}));
        if(i==0)Chunk(o,"IDAT",id.ToArray());else Chunk(o,"fdAT",Join(Be(seq++),id.ToArray())); }
      Chunk(o,"IEND",new byte[0]); } } }
'@
    $pics = New-Object 'Collections.Generic.List[byte[]]'; $ms = @()
    foreach ($id in 'clean', 'tune') {
        $files = @(Get-ChildItem "$Frames\film-$id-*.png" | Sort-Object Name) + (Get-Item "$Frames\still-$id.png")
        for ($i = 0; $i -lt $files.Count; $i++) {
            $im = [Drawing.Image]::FromFile($files[$i].FullName); $bmp = New-Object Drawing.Bitmap 600, 374, ([Drawing.Imaging.PixelFormat]::Format24bppRgb)
            $g = [Drawing.Graphics]::FromImage($bmp); $g.InterpolationMode = 'HighQualityBicubic'
            # The bottom strip is cut off, because only the test copy says NOT ADMIN there.
            $g.DrawImage($im, (New-Object Drawing.Rectangle 0, 0, 600, 374), (New-Object Drawing.Rectangle 0, 0, 1260, 786), 'Pixel'); $g.Dispose(); $im.Dispose()
            $mem = New-Object IO.MemoryStream; $bmp.Save($mem, [Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose(); $pics.Add($mem.ToArray())
            $ms += if ($i -eq $files.Count - 1) { 2000 } else { 34 }
        }
    }
    # Start with the car halfway, so a PC that does not play moving pictures still sees it.
    $go = @(8..($pics.Count - 1)) + @(0..7); $turn = New-Object 'Collections.Generic.List[byte[]]'; foreach ($i in $go) { $turn.Add($pics[$i]) }
    [Apng]::Make($turn, [int[]]@($go | ForEach-Object { $ms[$_] }), "$Out\race.png")
    "race.png $([math]::Round((Get-Item "$Out\race.png").Length/1MB,2)) MB, $($pics.Count) frames"
}
