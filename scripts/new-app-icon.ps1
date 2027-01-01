param(
    [string]$OutputPath = (Join-Path $PSScriptRoot '..\src\DComEasy.App\Assets\AppIcon.ico'),
    [string]$PreviewPath = ''
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

# DComEasy artwork: the approved DC monogram used by the product shell.
# The blue tile matches UiTheme.Accent; no success-state badges.
# Render each frame from vector geometry, then downsample for clean small icons.
function New-RoundedPath([single]$X, [single]$Y, [single]$Width, [single]$Height, [single]$Radius) {
    $path = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $diameter = 2 * $Radius
    $path.AddArc($X, $Y, $diameter, $diameter, 180, 90)
    $path.AddArc($X + $Width - $diameter, $Y, $diameter, $diameter, 270, 90)
    $path.AddArc($X + $Width - $diameter, $Y + $Height - $diameter, $diameter, $diameter, 0, 90)
    $path.AddArc($X, $Y + $Height - $diameter, $diameter, $diameter, 90, 90)
    $path.CloseFigure()
    return $path
}

function New-IconBitmap([int]$Size) {
    $canvas = [System.Drawing.Bitmap]::new(1024, 1024)
    $graphics = [System.Drawing.Graphics]::FromImage($canvas)
    $background = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(22, 119, 255))
    $white = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::White)
    $tile = New-RoundedPath 8 8 240 240 48
    $monogramFont = [System.Drawing.Font]::new('Segoe UI', 126, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
    $monogramFormat = [System.Drawing.StringFormat]::new()
    $monogramFormat.Alignment = [System.Drawing.StringAlignment]::Center
    $monogramFormat.LineAlignment = [System.Drawing.StringAlignment]::Center
    try {
        $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $graphics.ScaleTransform(4, 4)
        $graphics.FillPath($background, $tile)

        $graphics.DrawString('DC', $monogramFont, $white,
            [System.Drawing.RectangleF]::new(8, 4, 240, 240), $monogramFormat)

        $result = [System.Drawing.Bitmap]::new($Size, $Size)
        $scaled = [System.Drawing.Graphics]::FromImage($result)
        try {
            $scaled.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
            $scaled.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
            $scaled.DrawImage($canvas, [System.Drawing.Rectangle]::new(0, 0, $Size, $Size))
        } finally { $scaled.Dispose() }
        return $result
    } finally {
        $monogramFormat.Dispose(); $monogramFont.Dispose(); $tile.Dispose()
        $white.Dispose(); $background.Dispose(); $graphics.Dispose(); $canvas.Dispose()
    }
}

$sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)
$frames = @()
foreach ($size in $sizes) {
    $bitmap = New-IconBitmap $size
    $stream = [System.IO.MemoryStream]::new()
    try {
        $bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
        $frames += ,$stream.ToArray()
    } finally { $stream.Dispose(); $bitmap.Dispose() }
}
$output = [System.IO.MemoryStream]::new()
$writer = [System.IO.BinaryWriter]::new($output)
try {
    $writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$sizes.Count)
    $offset = 6 + 16 * $sizes.Count
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $dimension = if ($sizes[$i] -eq 256) { 0 } else { $sizes[$i] }
        $writer.Write([byte]$dimension); $writer.Write([byte]$dimension)
        $writer.Write([byte]0); $writer.Write([byte]0)
        $writer.Write([uint16]1); $writer.Write([uint16]32)
        $writer.Write([uint32]$frames[$i].Length); $writer.Write([uint32]$offset)
        $offset += $frames[$i].Length
    }
    foreach ($frame in $frames) { $writer.Write([byte[]]$frame) }
    [System.IO.File]::WriteAllBytes([System.IO.Path]::GetFullPath($OutputPath), $output.ToArray())
} finally { $writer.Dispose(); $output.Dispose() }

if ($PreviewPath) {
    $preview = [System.Drawing.Bitmap]::new(960, 520)
    $graphics = [System.Drawing.Graphics]::FromImage($preview)
    $titleFont = [System.Drawing.Font]::new('Segoe UI', 24, [System.Drawing.FontStyle]::Bold)
    $labelFont = [System.Drawing.Font]::new('Segoe UI', 12)
    $textBrush = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(32, 43, 59))
    $mutedBrush = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(82, 97, 115))
    $darkBrush = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(24, 32, 45))
    try {
        $graphics.Clear([System.Drawing.Color]::FromArgb(243, 245, 247))
        $hero = New-IconBitmap 256
        try { $graphics.DrawImageUnscaled($hero, 48, 36) } finally { $hero.Dispose() }
        $graphics.DrawString('DComEasy', $titleFont, $textBrush, 352, 76)
        $graphics.DrawString('COMMUNICATION CONFIGURATION', $labelFont, $mutedBrush, 354, 134)
        $graphics.DrawString('Two endpoints. One adjustable channel.', $labelFont, $mutedBrush, 354, 172)
        $graphics.FillRectangle($darkBrush, 0, 404, 960, 116)
        $graphics.DrawString('NATIVE SIZES / LIGHT', $labelFont, $mutedBrush, 48, 342)
        $graphics.DrawString('NATIVE SIZES / DARK', $labelFont, [System.Drawing.Brushes]::White, 48, 448)
        $x = 344
        foreach ($size in @(64, 48, 40, 32, 24, 20, 16)) {
            $bitmap = New-IconBitmap $size
            try {
                $graphics.DrawImageUnscaled($bitmap, $x, 316 + (64 - $size) / 2)
                $graphics.DrawImageUnscaled($bitmap, $x, 424 + (64 - $size) / 2)
            } finally { $bitmap.Dispose() }
            $x += 80
        }
        $preview.Save($PreviewPath, [System.Drawing.Imaging.ImageFormat]::Png)
    } finally {
        $darkBrush.Dispose(); $mutedBrush.Dispose(); $textBrush.Dispose()
        $labelFont.Dispose(); $titleFont.Dispose(); $graphics.Dispose(); $preview.Dispose()
    }
}
Write-Output "Created application icon: $OutputPath"
