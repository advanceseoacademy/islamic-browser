# Generates src\app.ico and src\logo.png (crescent & star on green)
Add-Type -AssemblyName System.Drawing
$out = Join-Path $PSScriptRoot '..\src'
function Draw([int]$n) {
  $bmp = New-Object System.Drawing.Bitmap $n,$n
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.SmoothingMode='AntiAlias'; $g.Clear([System.Drawing.Color]::Transparent)
  $rect = New-Object System.Drawing.RectangleF 0,0,$n,$n
  # background: rounded square with green gradient
  $r = $n*0.22; $d=$r*2
  $p = New-Object System.Drawing.Drawing2D.GraphicsPath
  $p.AddArc(0,0,$d,$d,180,90); $p.AddArc($n-$d,0,$d,$d,270,90); $p.AddArc($n-$d,$n-$d,$d,$d,0,90); $p.AddArc(0,$n-$d,$d,$d,90,90); $p.CloseFigure()
  $bg = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect,([System.Drawing.Color]::FromArgb(255,0x1B,0x8A,0x6B)),([System.Drawing.Color]::FromArgb(255,0x07,0x2F,0x23)),55
  $g.FillPath($bg,$p)
  # thin gold inner ring
  $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(110,0xD4,0xAF,0x37)), ([Math]::Max(1,$n*0.012))
  $m=$n*0.07; $g.DrawEllipse($pen,$m,$m,$n-2*$m,$n-2*$m)
  # crescent = big circle minus offset circle
  $gold = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect,([System.Drawing.Color]::FromArgb(255,0xF6,0xDF,0x8A)),([System.Drawing.Color]::FromArgb(255,0xC9,0x9A,0x1E)),45
  $cx=$n*0.47; $cy=$n*0.52; $R=$n*0.30
  $a = New-Object System.Drawing.Drawing2D.GraphicsPath; $a.AddEllipse($cx-$R,$cy-$R,2*$R,2*$R)
  $b = New-Object System.Drawing.Drawing2D.GraphicsPath; $R2=$R*0.82; $b.AddEllipse($cx+$R*0.34-$R2,$cy-$R*0.06-$R2,2*$R2,2*$R2)
  $reg = New-Object System.Drawing.Region $a; $reg.Exclude($b)
  $g.FillRegion($gold,$reg)
  # five-point star in the opening
  $sx=$n*0.68; $sy=$n*0.42; $so=$n*0.085; $si=$so*0.42
  $pts = for($i=0;$i -lt 10;$i++){ $rad= if($i%2 -eq 0){$so}else{$si}; $ang=[Math]::PI*($i*36-90)/180
    New-Object System.Drawing.PointF ([single]($sx+$rad*[Math]::Cos($ang))),([single]($sy+$rad*[Math]::Sin($ang))) }
  $g.FillPolygon($gold,[System.Drawing.PointF[]]$pts)
  $g.Dispose(); return $bmp
}
$sizes = 16,24,32,48,64,128,256
$pngs = foreach($s in $sizes){ $bmp=Draw $s; $ms=New-Object System.IO.MemoryStream; $bmp.Save($ms,[System.Drawing.Imaging.ImageFormat]::Png); ,$ms.ToArray() }
(Draw 512).Save((Join-Path $out 'logo.png'),[System.Drawing.Imaging.ImageFormat]::Png)
$fs=[System.IO.File]::Create((Join-Path $out 'app.ico')); $w=New-Object System.IO.BinaryWriter $fs
$w.Write([UInt16]0); $w.Write([UInt16]1); $w.Write([UInt16]$sizes.Count)
$off=6+16*$sizes.Count
for($i=0;$i -lt $sizes.Count;$i++){ $s=$sizes[$i]; $dim= if($s -ge 256){0}else{$s}
  $w.Write([byte]$dim);$w.Write([byte]$dim);$w.Write([byte]0);$w.Write([byte]0);$w.Write([UInt16]1);$w.Write([UInt16]32)
  $w.Write([UInt32]$pngs[$i].Length);$w.Write([UInt32]$off); $off+=$pngs[$i].Length }
foreach($p in $pngs){ $w.Write($p) }
$w.Close(); Write-Host "icon created"
