param([string]$Out)
Add-Type -AssemblyName System.Drawing
$sizes = 256, 64, 48, 32, 24, 16
$images = foreach ($size in $sizes) {
  $bitmap = New-Object Drawing.Bitmap $size, $size
  $g = [Drawing.Graphics]::FromImage($bitmap)
  $g.SmoothingMode = 'AntiAlias'
  $u = $size / 32.0
  $tile = New-Object Drawing.Drawing2D.GraphicsPath
  $r = 14 * $u; $e = $size - $r
  $tile.AddArc(0, 0, $r, $r, 180, 90); $tile.AddArc($e, 0, $r, $r, 270, 90)
  $tile.AddArc($e, $e, $r, $r, 0, 90); $tile.AddArc(0, $e, $r, $r, 90, 90); $tile.CloseFigure()
  $g.FillPath((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(24, 24, 24))), $tile)
  $pen = New-Object Drawing.Pen ([Drawing.Color]::White), (2.6 * $u)
  $pen.LineJoin = 'Round'
  $points = [Drawing.PointF[]]@((New-Object Drawing.PointF (16 * $u), (6.5 * $u)), (New-Object Drawing.PointF (26 * $u), (24 * $u)), (New-Object Drawing.PointF (6 * $u), (24 * $u)))
  $g.DrawPolygon($pen, $points)
  $g.FillEllipse([Drawing.Brushes]::White, 13.4 * $u, 15.2 * $u, 5.2 * $u, 5.2 * $u)
  $stream = New-Object IO.MemoryStream
  $bitmap.Save($stream, 'Png')
  , $stream.ToArray()
}
$file = New-Object IO.BinaryWriter ([IO.File]::Create($Out))
$file.Write([uint16]0); $file.Write([uint16]1); $file.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
  $edge = [byte]($sizes[$i] % 256)
  $file.Write($edge); $file.Write($edge); $file.Write([byte]0); $file.Write([byte]0)
  $file.Write([uint16]1); $file.Write([uint16]32); $file.Write([uint32]$images[$i].Length); $file.Write([uint32]$offset)
  $offset += $images[$i].Length
}
foreach ($image in $images) { $file.Write([byte[]]$image) }
$file.Close()
