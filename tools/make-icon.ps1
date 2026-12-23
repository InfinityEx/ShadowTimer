# Generates assets/App.ico from the same vector motif used by the runtime tray icon.
param(
    [string]$Output = (Join-Path $PSScriptRoot '..\assets\App.ico')
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$outPath = [IO.Path]::GetFullPath($Output)
[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($outPath)) | Out-Null
$sizes = @(16, 24, 32, 48, 64, 128, 256)
$images = [System.Collections.Generic.List[object]]::new()

foreach ($size in $sizes) {
    $bitmap = [Drawing.Bitmap]::new($size, $size, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [Drawing.Graphics]::FromImage($bitmap)
    $g.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([Drawing.Color]::Transparent)
    $s = [single]($size / 256.0)

    # Rounded square background
    $x = [single](8 * $s); $y = [single](8 * $s); $w = [single](240 * $s); $h = [single](240 * $s)
    $r = [single](58 * $s); $d = [single](2 * $r)
    $path = [Drawing.Drawing2D.GraphicsPath]::new()
    $path.AddArc($x, $y, $d, $d, 180, 90)
    $path.AddArc(($x + $w - $d), $y, $d, $d, 270, 90)
    $path.AddArc(($x + $w - $d), ($y + $h - $d), $d, $d, 0, 90)
    $path.AddArc($x, ($y + $h - $d), $d, $d, 90, 90)
    $path.CloseFigure()
    $rect = [Drawing.RectangleF]::new($x, $y, $w, $h)
    $fill = [Drawing.Drawing2D.LinearGradientBrush]::new($rect, [Drawing.Color]::FromArgb(28, 57, 84), [Drawing.Color]::FromArgb(10, 24, 43), [single]45)
    $border = [Drawing.Pen]::new([Drawing.Color]::FromArgb(74, 112, 143), [single](5 * $s))
    $g.FillPath($fill, $path)
    $g.DrawPath($border, $path)
    $fill.Dispose(); $border.Dispose(); $path.Dispose()

    # Teal dial ring
    $cx = [single](128 * $s); $cy = [single](128 * $s); $radius = [single](65 * $s)
    $ring = [Drawing.Pen]::new([Drawing.Color]::FromArgb(94, 234, 212), [single](19 * $s))
    $ring.StartCap = [Drawing.Drawing2D.LineCap]::Round
    $ring.EndCap = [Drawing.Drawing2D.LineCap]::Round
    $g.DrawEllipse($ring, ($cx - $radius), ($cy - $radius), [single](2 * $radius), [single](2 * $radius))
    $ring.Dispose()

    # Clock hands
    $minute = [Drawing.Pen]::new([Drawing.Color]::FromArgb(248, 250, 252), [single](17 * $s))
    $second = [Drawing.Pen]::new([Drawing.Color]::FromArgb(253, 186, 116), [single](15 * $s))
    $minute.StartCap = [Drawing.Drawing2D.LineCap]::Round
    $minute.EndCap = [Drawing.Drawing2D.LineCap]::Round
    $second.StartCap = [Drawing.Drawing2D.LineCap]::Round
    $second.EndCap = [Drawing.Drawing2D.LineCap]::Round
    $g.DrawLine($minute, $cx, $cy, $cx, ($cy - 38 * $s))
    $g.DrawLine($second, $cx, $cy, ($cx + 36 * $s), ($cy + 17 * $s))
    $minute.Dispose(); $second.Dispose()

    # Hub
    $hub = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(248, 250, 252))
    $g.FillEllipse($hub, ($cx - 11 * $s), ($cy - 11 * $s), [single](22 * $s), [single](22 * $s))
    $hub.Dispose(); $g.Dispose()

    $stream = [IO.MemoryStream]::new()
    $bitmap.Save($stream, [Drawing.Imaging.ImageFormat]::Png)
    $bytes = $stream.ToArray()
    $stream.Dispose(); $bitmap.Dispose()
    $images.Add([pscustomobject]@{ Size = $size; Bytes = $bytes })
}

$streamOut = [IO.File]::Create($outPath)
$writer = [IO.BinaryWriter]::new($streamOut)
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$images.Count)
    $offset = 6 + 16 * $images.Count
    foreach ($image in $images) {
        $dimension = if ($image.Size -eq 256) { 0 } else { $image.Size }
        $writer.Write([byte]$dimension)
        $writer.Write([byte]$dimension)
        $writer.Write([byte]0)
        $writer.Write([byte]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([uint32]$image.Bytes.Length)
        $writer.Write([uint32]$offset)
        $offset += $image.Bytes.Length
    }
    foreach ($image in $images) { $writer.Write($image.Bytes) }
}
finally {
    $writer.Dispose()
    $streamOut.Dispose()
}

Write-Output "Created $outPath ($($images.Count) sizes)"
