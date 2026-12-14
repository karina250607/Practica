Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = 'Stop'
$dir = Split-Path -Parent $MyInvocation.MyCommand.Path

# Icon design: light blue rounded square (colour of the original forms)
# with two swoosh lines from the AUTOCAR logo: dark red and black.
function New-IconBitmap([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)
    $s = [double]$size
    $r = $s * 0.22
    $d = $r * 2
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc(0, 0, $d, $d, 180, 90)
    $path.AddArc($s - $d, 0, $d, $d, 270, 90)
    $path.AddArc($s - $d, $s - $d, $d, $d, 0, 90)
    $path.AddArc(0, $s - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    $rect = New-Object System.Drawing.RectangleF 0, 0, ([single]$s), ([single]$s)
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect, ([System.Drawing.Color]::FromArgb(236, 243, 250)), ([System.Drawing.Color]::FromArgb(153, 180, 209)), ([single]90)
    $g.FillPath($brush, $path)

    $red = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(142, 27, 31)), ([single]($s * 0.095))
    $red.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $red.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawBezier($red,
        (New-Object System.Drawing.PointF ([single]($s * 0.14)), ([single]($s * 0.58))),
        (New-Object System.Drawing.PointF ([single]($s * 0.30)), ([single]($s * 0.28))),
        (New-Object System.Drawing.PointF ([single]($s * 0.66)), ([single]($s * 0.18))),
        (New-Object System.Drawing.PointF ([single]($s * 0.88)), ([single]($s * 0.36))))

    $black = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(30, 30, 30)), ([single]($s * 0.06))
    $black.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $black.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawBezier($black,
        (New-Object System.Drawing.PointF ([single]($s * 0.22)), ([single]($s * 0.76))),
        (New-Object System.Drawing.PointF ([single]($s * 0.40)), ([single]($s * 0.62))),
        (New-Object System.Drawing.PointF ([single]($s * 0.62)), ([single]($s * 0.60))),
        (New-Object System.Drawing.PointF ([single]($s * 0.80)), ([single]($s * 0.68))))
    $g.Dispose()
    return $bmp
}

$images = @()
foreach ($size in 16, 32, 48, 256) {
    $bmp = New-IconBitmap $size
    $stream = New-Object System.IO.MemoryStream
    $bmp.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
    $images += [pscustomobject]@{ Size = $size; Data = $stream.ToArray() }
    if ($size -eq 256) { $bmp.Save((Join-Path $dir 'autocar_icon_preview.png'), [System.Drawing.Imaging.ImageFormat]::Png) }
    $bmp.Dispose()
}

$out = New-Object System.IO.MemoryStream
$writer = New-Object System.IO.BinaryWriter $out
$writer.Write([uint16]0)
$writer.Write([uint16]1)
$writer.Write([uint16]$images.Count)
$offset = 6 + 16 * $images.Count
foreach ($image in $images) {
    $w = if ($image.Size -ge 256) { 0 } else { $image.Size }
    $writer.Write([byte]$w)
    $writer.Write([byte]$w)
    $writer.Write([byte]0)
    $writer.Write([byte]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]32)
    $writer.Write([uint32]$image.Data.Length)
    $writer.Write([uint32]$offset)
    $offset += $image.Data.Length
}
foreach ($image in $images) { $writer.Write($image.Data) }
$writer.Flush()
[System.IO.File]::WriteAllBytes((Join-Path $dir 'autocar.ico'), $out.ToArray())
Write-Host ('Icon created: ' + (Join-Path $dir 'autocar.ico'))
