$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent $PSScriptRoot
$assetsDir = Join-Path $root 'assets'
if (-not (Test-Path $assetsDir)) { New-Item -ItemType Directory -Path $assetsDir | Out-Null }

function New-RoundRectPath([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $path.AddArc($x, $y, $d, $d, 180, 90)
    $path.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $path.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $path.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

function Render-IconBitmap([int]$size) {
    $master = 512
    $bmpMaster = New-Object System.Drawing.Bitmap($master, $master, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmpMaster)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)

    # 1. Outer dark obsidian squircle
    $pad = 22
    $box = $master - $pad * 2
    $squircle = New-RoundRectPath $pad $pad $box $box 112

    $bgBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        (New-Object System.Drawing.PointF(0, $pad)),
        (New-Object System.Drawing.PointF(0, ($master - $pad))),
        [System.Drawing.Color]::FromArgb(255, 28, 36, 48),
        [System.Drawing.Color]::FromArgb(255, 11, 15, 22)
    )
    $g.FillPath($bgBrush, $squircle)

    # Clip inner effects to squircle
    $g.SetClip($squircle)

    # Soft radial emerald ambient glow
    $glowPath = New-Object System.Drawing.Drawing2D.GraphicsPath
    $glowPath.AddEllipse(40, 40, 432, 432)
    $pgb = New-Object System.Drawing.Drawing2D.PathGradientBrush($glowPath)
    $pgb.CenterColor = [System.Drawing.Color]::FromArgb(62, 34, 197, 94)
    $pgb.SurroundColors = @([System.Drawing.Color]::FromArgb(0, 34, 197, 94))
    $g.FillPath($pgb, $glowPath)

    # Subtle top specular rim sheen (keep fill strictly inside gradient span to avoid GDI+ wrap seam)
    $topSheen = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        (New-Object System.Drawing.PointF(0, $pad)),
        (New-Object System.Drawing.PointF(0, 210)),
        [System.Drawing.Color]::FromArgb(26, 255, 255, 255),
        [System.Drawing.Color]::FromArgb(0, 255, 255, 255)
    )
    $g.FillRectangle($topSheen, $pad, $pad, $box, 180)
    $g.ResetClip()

    # Crisp outer metallic border
    $rimBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        (New-Object System.Drawing.PointF(0, $pad)),
        (New-Object System.Drawing.PointF(0, ($master - $pad))),
        [System.Drawing.Color]::FromArgb(255, 68, 84, 108),
        [System.Drawing.Color]::FromArgb(255, 28, 36, 48)
    )
    $rimPen = New-Object System.Drawing.Pen($rimBrush, 6)
    $g.DrawPath($rimPen, $squircle)

    # 2. Clock / Speedometer Gauge Arc (240 deg sweep: start 150, sweep 240)
    $arcMargin = 96
    $arcSize = $master - $arcMargin * 2
    $arcRect = New-Object System.Drawing.RectangleF($arcMargin, $arcMargin, $arcSize, $arcSize)

    # Track background arc
    $trackPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 36, 46, 62), 30)
    $trackPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $trackPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawArc($trackPen, $arcRect, 150, 240)

    # Subtle outer glow for active arc (150 -> +155 deg, right past 12 o'clock sweet spot)
    $glowArcPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(65, 34, 197, 94), 48)
    $glowArcPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $glowArcPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawArc($glowArcPen, $arcRect, 150, 150)

    # Active vivid emerald-to-cyan gradient arc
    $arcGrad = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        (New-Object System.Drawing.PointF($arcMargin, ($master - $arcMargin))),
        (New-Object System.Drawing.PointF(($master - $arcMargin), $arcMargin)),
        [System.Drawing.Color]::FromArgb(255, 16, 185, 129),
        [System.Drawing.Color]::FromArgb(255, 74, 222, 128)
    )
    $activePen = New-Object System.Drawing.Pen($arcGrad, 30)
    $activePen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $activePen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawArc($activePen, $arcRect, 150, 150)

    # Glowing limit cap dot at 300 deg (end of active arc)
    $rad = 300.0 * [Math]::PI / 180.0
    $rArc = $arcSize / 2.0
    $cx = $master / 2.0
    $cy = $master / 2.0
    $dx = $cx + $rArc * [Math]::Cos($rad)
    $dy = $cy + $rArc * [Math]::Sin($rad)
    $dotBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 240, 253, 244))
    $g.FillEllipse($dotBrush, [float]($dx - 11), [float]($dy - 11), 22, 22)

    # 3. Minimalist GPU Chip + Lock Emblem in Center
    # Chip pins (subtle metallic ticks around center square)
    $pinPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(210, 74, 222, 128), 10)
    $pinPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pinPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    foreach ($offset in @(-32, 0, 32)) {
        # Left & right pins
        $g.DrawLine($pinPen, 168, $cy + 26 + $offset, 184, $cy + 26 + $offset)
        $g.DrawLine($pinPen, 328, $cy + 26 + $offset, 344, $cy + 26 + $offset)
    }

    # Padlock shackle (clean rounded arch)
    $shacklePen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 226, 232, 240), 20)
    $shacklePen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $shacklePen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawArc($shacklePen, 212, 174, 88, 92, 180, 180)
    $g.DrawLine($shacklePen, 212, 220, 212, 240)
    $g.DrawLine($shacklePen, 300, 220, 300, 240)

    # Padlock / GPU Die body (crisp rounded rectangle)
    $bodyPath = New-RoundRectPath 192 234 128 104 24
    $bodyGrad = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        (New-Object System.Drawing.PointF(192, 234)),
        (New-Object System.Drawing.PointF(192, 338)),
        [System.Drawing.Color]::FromArgb(255, 241, 245, 249),
        [System.Drawing.Color]::FromArgb(255, 203, 213, 225)
    )
    $g.FillPath($bodyGrad, $bodyPath)

    # Inner glowing emerald core / keyhole accent
    $coreBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 22, 163, 74))
    $g.FillEllipse($coreBrush, 240, 266, 32, 32)
    $slotPath = New-RoundRectPath 249 286 14 28 6
    $g.FillPath($coreBrush, $slotPath)

    $g.Dispose()

    if ($size -eq $master) { return $bmpMaster }

    $outBmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g2 = [System.Drawing.Graphics]::FromImage($outBmp)
    $g2.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g2.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g2.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g2.DrawImage($bmpMaster, 0, 0, $size, $size)
    $g2.Dispose()
    $bmpMaster.Dispose()
    return $outBmp
}

# Save 256px PNG preview
$png256 = Render-IconBitmap 256
$pngPath = Join-Path $assetsDir 'icon-256.png'
$png256.Save($pngPath, [System.Drawing.Imaging.ImageFormat]::Png)
$png256.Dispose()

# Build multi-resolution PNG-compressed Windows ICO (256, 128, 64, 48, 32, 16)
$sizes = @(256, 128, 64, 48, 32, 16)
$pngBlobs = @()
foreach ($sz in $sizes) {
    $bmp = Render-IconBitmap $sz
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngBlobs += ,($ms.ToArray())
    $ms.Dispose()
    $bmp.Dispose()
}

$icoPath = Join-Path $assetsDir 'app.ico'
$fs = New-Object System.IO.FileStream($icoPath, [System.IO.FileMode]::Create, [System.IO.FileAccess]::Write)
$bw = New-Object System.IO.BinaryWriter($fs)

# ICONDIR header (6 bytes)
$bw.Write([UInt16]0)
$bw.Write([UInt16]1)
$bw.Write([UInt16]$sizes.Count)

$offset = 6 + (16 * $sizes.Count)
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $sz = $sizes[$i]
    $bSz = if ($sz -ge 256) { [Byte]0 } else { [Byte]$sz }
    $blob = $pngBlobs[$i]
    $bw.Write($bSz)                # width
    $bw.Write($bSz)                # height
    $bw.Write([Byte]0)             # color count
    $bw.Write([Byte]0)             # reserved
    $bw.Write([UInt16]1)           # planes
    $bw.Write([UInt16]32)          # bpp
    $bw.Write([UInt32]$blob.Length)# bytes in resource
    $bw.Write([UInt32]$offset)     # image offset
    $offset += $blob.Length
}
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $bw.Write($pngBlobs[$i])
}
$bw.Close()
$fs.Close()

Write-Output ("Generated PNG: {0} ({1:N1} KB)" -f $pngPath, ((Get-Item $pngPath).Length / 1KB))
Write-Output ("Generated ICO: {0} ({1:N1} KB)" -f $icoPath, ((Get-Item $icoPath).Length / 1KB))
