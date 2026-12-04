$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = Split-Path $PSScriptRoot -Parent
$assets = Join-Path $root 'assets'
$docs = Join-Path $root 'docs'
[IO.Directory]::CreateDirectory($assets) | Out-Null
[IO.Directory]::CreateDirectory($docs) | Out-Null
$sizes = @(16,20,24,32,48,64,256)
$frames = @()
$source = [Drawing.Image]::FromFile((Join-Path $assets 'logo.png'))
$preview = New-Object Drawing.Bitmap(1120, 430)
$pg = [Drawing.Graphics]::FromImage($preview)
$pg.Clear([Drawing.Color]::FromArgb(239,243,248))
$darkBrush = New-Object Drawing.SolidBrush([Drawing.Color]::FromArgb(23,29,39))
$pg.FillRectangle($darkBrush,0,215,1120,215)
$navy = [Drawing.Color]::FromArgb(30,53,88)
$label = New-Object Drawing.Font('Malgun Gothic', 10)
$brush = New-Object Drawing.SolidBrush($navy)
try {
 foreach ($size in $sizes) {
  $b = New-Object Drawing.Bitmap($size,$size)
  $g = [Drawing.Graphics]::FromImage($b)
  try {
   $g.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
   $g.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
   $g.PixelOffsetMode = [Drawing.Drawing2D.PixelOffsetMode]::HighQuality
   $g.CompositingQuality = [Drawing.Drawing2D.CompositingQuality]::HighQuality
   $g.DrawImage($source,[Drawing.Rectangle]::new(0,0,$size,$size))
  } finally { $g.Dispose() }
  $ms = New-Object IO.MemoryStream
  $b.Save($ms,[Drawing.Imaging.ImageFormat]::Png)
  $frames += ,@{ Size=$size; Bytes=$ms.ToArray() }
  $ms.Dispose()
  $index = $frames.Count - 1
  $x = 28 + $index * 156
  $pg.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
  $pg.DrawImage($b,[Drawing.Rectangle]::new($x,38,96,96))
  $pg.DrawString("$size px",$label,$brush,$x,145)
  $pg.DrawImage($b,[Drawing.Rectangle]::new($x,255,96,96))
  $pg.DrawString("$size px",$label,[Drawing.Brushes]::White,$x,365)
  if ($size -le 64) { $pg.DrawImageUnscaled($b,$x,170) }
  $b.Dispose()
 }
 $preview.Save((Join-Path $docs 'icon-sizes.png'),[Drawing.Imaging.ImageFormat]::Png)
 $stream = [IO.File]::Create((Join-Path $assets 'app.ico'))
 $writer = New-Object IO.BinaryWriter($stream)
 try {
  $writer.Write([uint16]0);$writer.Write([uint16]1);$writer.Write([uint16]$frames.Count)
  $offset = 6 + 16 * $frames.Count
  foreach ($frame in $frames) {
   $dimension = if ($frame.Size -eq 256) { 0 } else { $frame.Size }
   $writer.Write([byte]$dimension);$writer.Write([byte]$dimension);$writer.Write([byte]0);$writer.Write([byte]0)
   $writer.Write([uint16]1);$writer.Write([uint16]32);$writer.Write([uint32]$frame.Bytes.Length);$writer.Write([uint32]$offset)
   $offset += $frame.Bytes.Length
  }
  foreach ($frame in $frames) { $writer.Write([byte[]]$frame.Bytes) }
 } finally { $writer.Dispose();$stream.Dispose() }
} finally { $pg.Dispose();$preview.Dispose();$label.Dispose();$brush.Dispose();$darkBrush.Dispose();$source.Dispose() }
