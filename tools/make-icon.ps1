Add-Type -AssemblyName System.Drawing

# Draws a Minecraft grass block with a chat bubble, at a 16x16 pixel grid,
# then derives every icon size from the 256px master.
$master = 256
$cell = $master / 16

$bmpMaster = New-Object System.Drawing.Bitmap($master, $master)
$g = [System.Drawing.Graphics]::FromImage($bmpMaster)
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::None
$g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
$g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::Half

$path = New-Object System.Drawing.Drawing2D.GraphicsPath
$r = 34
$path.AddArc(0, 0, $r*2, $r*2, 180, 90)
$path.AddArc($master-$r*2, 0, $r*2, $r*2, 270, 90)
$path.AddArc($master-$r*2, $master-$r*2, $r*2, $r*2, 0, 90)
$path.AddArc(0, $master-$r*2, $r*2, $r*2, 90, 90)
$path.CloseFigure()
$g.SetClip($path)

function Brush([string]$hex) {
  $c = [System.Drawing.ColorTranslator]::FromHtml($hex)
  New-Object System.Drawing.SolidBrush($c)
}

function FillCell([int]$cx, [int]$cy, [string]$hex) {
  $b = Brush $hex
  $g.FillRectangle($b, [int]($cx*$cell), [int]($cy*$cell), [int][Math]::Ceiling($cell), [int][Math]::Ceiling($cell))
  $b.Dispose()
}

# --- dirt body ---
for ($y = 0; $y -lt 16; $y++) {
  for ($x = 0; $x -lt 16; $x++) {
    FillCell $x $y '#8B5A2B'
  }
}

# Dirt speckles (deterministic so every build looks the same).
$speckleDark = @(
  @(1,6),@(3,8),@(6,7),@(9,9),@(12,7),@(14,10),@(2,11),@(5,12),
  @(8,11),@(11,13),@(13,12),@(0,9),@(4,14),@(7,15),@(10,14),@(15,8)
)
foreach ($p in $speckleDark) { FillCell $p[0] $p[1] '#6E4620' }

$speckleLight = @(
  @(2,7),@(7,9),@(10,8),@(13,10),@(1,13),@(6,11),@(9,12),@(12,14),@(4,9),@(15,12)
)
foreach ($p in $speckleLight) { FillCell $p[0] $p[1] '#9E6B36' }

# --- grass cap ---
for ($x = 0; $x -lt 16; $x++) {
  FillCell $x 0 '#77D45F'
  FillCell $x 1 '#5DBB4A'
  FillCell $x 2 '#4CA23C'
  FillCell $x 3 '#4CA23C'
}

# Jagged grass/dirt boundary.
$jag = @(2,3,2,1,2,3,2,1,2,2,3,2,1,2,3,2)
for ($x = 0; $x -lt 16; $x++) {
  for ($i = 0; $i -lt $jag[$x]; $i++) {
    FillCell $x (4+$i) '#3A7F2E'
  }
}

# Subtle inner shading so the block reads as a solid object.
$shadow = Brush '#40000000'
$g.FillRectangle($shadow, 0, [int]($master-($cell*2)), $master, [int]($cell*2))
$shadow.Dispose()
$light = Brush '#33FFFFFF'
$g.FillRectangle($light, 0, 0, $master, [int]($cell*0.7))
$light.Dispose()

# --- chat bubble (MOTD) ---
$bubbleX = 132; $bubbleY = 128; $bubbleW = 104; $bubbleH = 62
$tail = New-Object System.Drawing.Drawing2D.GraphicsPath
$tailPoints = New-Object 'System.Drawing.Point[]' 3
$tailPoints[0] = New-Object System.Drawing.Point(($bubbleX+22), ($bubbleY+$bubbleH-6))
$tailPoints[1] = New-Object System.Drawing.Point(($bubbleX+14), ($bubbleY+$bubbleH+22))
$tailPoints[2] = New-Object System.Drawing.Point(($bubbleX+50), ($bubbleY+$bubbleH-6))
$tail.AddPolygon($tailPoints)

$outlinePen = New-Object System.Drawing.Pen([System.Drawing.ColorTranslator]::FromHtml('#12301A'), 7)
$outlinePen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round

$rect = New-Object System.Drawing.RectangleF($bubbleX, $bubbleY, $bubbleW, $bubbleH)
$bubblePath = New-Object System.Drawing.Drawing2D.GraphicsPath
$br = 16
$bubblePath.AddArc($bubbleX, $bubbleY, $br*2, $br*2, 180, 90)
$bubblePath.AddArc($bubbleX+$bubbleW-$br*2, $bubbleY, $br*2, $br*2, 270, 90)
$bubblePath.AddArc($bubbleX+$bubbleW-$br*2, $bubbleY+$bubbleH-$br*2, $br*2, $br*2, 0, 90)
$bubblePath.AddArc($bubbleX, $bubbleY+$bubbleH-$br*2, $br*2, $br*2, 90, 90)
$bubblePath.CloseFigure()

$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$g.FillPath((Brush '#F7FBF4'), $tail)
$g.DrawPath($outlinePen, $tail)
$g.FillPath((Brush '#F7FBF4'), $bubblePath)
$g.DrawPath($outlinePen, $bubblePath)

# Three dots inside the bubble.
$dot = Brush '#2F7D3A'
foreach ($dx in 24, 46, 68) {
  $g.FillEllipse($dot, $bubbleX+$dx, $bubbleY+26, 14, 14)
}
$dot.Dispose()
$outlinePen.Dispose()

$g.ResetClip()
$g.Dispose()

# --- derive icon sizes ---
$sizes = 16, 20, 24, 32, 40, 48, 64, 96, 128, 256
$images = @()
foreach ($s in $sizes) {
  $small = New-Object System.Drawing.Bitmap($s, $s)
  $sg = [System.Drawing.Graphics]::FromImage($small)
  $sg.InterpolationMode = if ($s -le 32) { [System.Drawing.Drawing2D.InterpolationMode]::NearestNeighbor } else { [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic }
  $sg.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
  $sg.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
  $sg.Clear([System.Drawing.Color]::Transparent)
  # tiny padding keeps the rounded corners visible at small sizes
  $sg.DrawImage($bmpMaster, 0, 0, $s, $s)
  $sg.Dispose()
  $ms = New-Object System.IO.MemoryStream
  $small.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
  $images += ,@{ Size = $s; Data = $ms.ToArray() }
  if ($s -eq 256) { $small.Save('C:\Users\minec\Documents\MC Tools\src\MotdViewer\Assets\app-preview.png', [System.Drawing.Imaging.ImageFormat]::Png) }
  $ms.Dispose(); $small.Dispose()
}

$out = New-Object System.IO.MemoryStream
$bw = New-Object System.IO.BinaryWriter($out)
$bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]$images.Count)
$offset = 6 + 16 * $images.Count
foreach ($img in $images) {
  $s = $img.Size
  $dim = if ($s -ge 256) { 0 } else { $s }
  $bw.Write([Byte]$dim); $bw.Write([Byte]$dim)
  $bw.Write([Byte]0); $bw.Write([Byte]0)
  $bw.Write([UInt16]1); $bw.Write([UInt16]32)
  $bw.Write([UInt32]$img.Data.Length); $bw.Write([UInt32]$offset)
  $offset += $img.Data.Length
}
foreach ($img in $images) { $bw.Write($img.Data) }
$bw.Flush()
[System.IO.File]::WriteAllBytes('C:\Users\minec\Documents\MC Tools\src\MotdViewer\Assets\app.ico', $out.ToArray())
$bw.Dispose(); $out.Dispose()
$bmpMaster.Dispose()

Write-Output "ico: $((Get-Item 'C:\Users\minec\Documents\MC Tools\src\MotdViewer\Assets\app.ico').Length) bytes, $($images.Count) sizes"
