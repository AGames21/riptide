# Draws the Larp Launcher icon (dark rounded square, blue rim, blue play triangle) and writes
# a multi-size .ico plus a 256 px preview .png.
param([string]$OutIco = (Join-Path $PSScriptRoot 'larp-launcher.ico'), [string]$OutPng = (Join-Path $PSScriptRoot 'larp-launcher.png'))
Add-Type -AssemblyName System.Drawing

function Get-Color([string]$hex) { [System.Drawing.ColorTranslator]::FromHtml($hex) }
function New-RoundRect([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
  $p = New-Object System.Drawing.Drawing2D.GraphicsPath
  $d = $r * 2
  $p.AddArc($x, $y, $d, $d, 180, 90)
  $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
  $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
  $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
  $p.CloseFigure()
  $p
}
function New-Gradient([float]$x1, [float]$y1, [float]$x2, [float]$y2, [string]$c1, [string]$c2) {
  New-Object System.Drawing.Drawing2D.LinearGradientBrush((New-Object System.Drawing.PointF($x1, $y1)), (New-Object System.Drawing.PointF($x2, $y2)), (Get-Color $c1), (Get-Color $c2))
}

function New-IconBitmap([int]$S) {
  $bmp = New-Object System.Drawing.Bitmap($S, $S, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'; $g.CompositingQuality = 'HighQuality'
  $g.Clear([System.Drawing.Color]::Transparent)
  $u = $S / 256.0

  # Blue rim: rounded square with a diagonal blue gradient.
  $outer = New-RoundRect (6 * $u) (6 * $u) (244 * $u) (244 * $u) (56 * $u)
  $g.FillPath((New-Gradient 0 0 $S $S '#79c0ff' '#1a3a9e'), $outer)

  # Dark face (GitHub dark colours).
  $rim = [Math]::Max(1.0, 14 * $u)
  $inner = New-RoundRect (6 * $u + $rim) (6 * $u + $rim) (244 * $u - 2 * $rim) (244 * $u - 2 * $rim) ([Math]::Max(1.0, 56 * $u - $rim))
  $g.FillPath((New-Gradient 0 0 0 $S '#1c2330' '#0d1117'), $inner)

  # Soft blue glow behind the triangle (skipped at tiny sizes).
  if ($S -ge 48) {
    $glow = New-Object System.Drawing.Drawing2D.GraphicsPath
    $glow.AddEllipse(48 * $u, 48 * $u, 160 * $u, 160 * $u)
    $pg = New-Object System.Drawing.Drawing2D.PathGradientBrush($glow)
    $pg.CenterColor = [System.Drawing.Color]::FromArgb(90, 47, 129, 247)
    $pg.SurroundColors = @([System.Drawing.Color]::FromArgb(0, 47, 129, 247))
    $g.FillPath($pg, $glow)
  }

  # Play triangle with rounded corners.
  $pts = New-Object 'System.Drawing.PointF[]' 3
  $pts[0] = New-Object System.Drawing.PointF([float](100 * $u), [float](76 * $u))
  $pts[1] = New-Object System.Drawing.PointF([float](100 * $u), [float](180 * $u))
  $pts[2] = New-Object System.Drawing.PointF([float](186 * $u), [float](128 * $u))
  $tri = New-Object System.Drawing.Drawing2D.GraphicsPath
  $tri.AddPolygon([System.Drawing.PointF[]]$pts)
  $brush = New-Gradient (70 * $u) (50 * $u) (210 * $u) (200 * $u) '#a5d6ff' '#2f81f7'
  $brush.WrapMode = 'TileFlipXY'
  $g.FillPath($brush, $tri)
  $pen = New-Object System.Drawing.Pen($brush, [Math]::Max(1.0, 20 * $u))
  $pen.LineJoin = 'Round'
  $g.DrawPath($pen, $tri)

  $g.Dispose()
  $bmp
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
# 256 px is stored as PNG; smaller sizes as classic 32-bit DIBs, which every Windows reader handles.
function ConvertTo-IconDib($b) {
  $S = $b.Width
  $ms = New-Object System.IO.MemoryStream
  $w = New-Object System.IO.BinaryWriter($ms)
  $w.Write([uint32]40); $w.Write([int32]$S); $w.Write([int32]($S * 2)); $w.Write([uint16]1); $w.Write([uint16]32)
  $w.Write([uint32]0); $w.Write([uint32]0); $w.Write([int32]0); $w.Write([int32]0); $w.Write([uint32]0); $w.Write([uint32]0)
  $rect = New-Object System.Drawing.Rectangle(0, 0, $S, $S)
  $data = $b.LockBits($rect, 'ReadOnly', [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
  $px = New-Object byte[] ($data.Stride * $S)
  [System.Runtime.InteropServices.Marshal]::Copy($data.Scan0, $px, 0, $px.Length)
  $b.UnlockBits($data)
  for ($y = $S - 1; $y -ge 0; $y--) { $w.Write($px, $y * $data.Stride, $S * 4) }   # bottom-up BGRA
  $maskRow = [int]([Math]::Ceiling($S / 32.0) * 4)
  $w.Write((New-Object byte[] ($maskRow * $S)))                                      # AND mask: alpha does the work
  $w.Flush()
  $ms.ToArray()
}

$pngs = foreach ($s in $sizes) {
  $b = New-IconBitmap $s
  if ($s -eq 256) {
    $ms = New-Object System.IO.MemoryStream
    $b.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $b.Save($OutPng, [System.Drawing.Imaging.ImageFormat]::Png)
    $bytes = $ms.ToArray()
  } else { $bytes = ConvertTo-IconDib $b }
  $b.Dispose()
  , $bytes
}

$fs = [System.IO.File]::Create($OutIco)
$bw = New-Object System.IO.BinaryWriter($fs)
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
  $dim = if ($sizes[$i] -ge 256) { 0 } else { $sizes[$i] }
  $bw.Write([byte]$dim); $bw.Write([byte]$dim); $bw.Write([byte]0); $bw.Write([byte]0)
  $bw.Write([uint16]1); $bw.Write([uint16]32)
  $bw.Write([uint32]$pngs[$i].Length); $bw.Write([uint32]$offset)
  $offset += $pngs[$i].Length
}
foreach ($p in $pngs) { $bw.Write([byte[]]$p) }
$bw.Close()
"wrote $OutIco ($((Get-Item $OutIco).Length) bytes, $($sizes.Count) sizes) and $OutPng"
