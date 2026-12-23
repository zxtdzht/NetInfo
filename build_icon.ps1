# 由 res\icon.png 生成多尺寸 res\icon.ico
# 小尺寸用 32 位 BMP 帧（兼容性最好），大尺寸用 PNG 帧（体积小）
param(
    [string]$Source = "$PSScriptRoot\res\icon.png",
    [string]$Target = "$PSScriptRoot\res\icon.ico"
)

Add-Type -AssemblyName System.Drawing

$src = [System.Drawing.Bitmap]::FromFile($Source)

# 1. 裁掉透明留白并取正方形
$rect = New-Object System.Drawing.Rectangle 0, 0, $src.Width, $src.Height
$data = $src.LockBits($rect, [System.Drawing.Imaging.ImageLockMode]::ReadOnly, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$stride = $data.Stride
$buf = New-Object byte[] ($stride * $src.Height)
[System.Runtime.InteropServices.Marshal]::Copy($data.Scan0, $buf, 0, $buf.Length)
$src.UnlockBits($data)

$minX = $src.Width; $minY = $src.Height; $maxX = -1; $maxY = -1
for ($y = 0; $y -lt $src.Height; $y++) {
    $row = $y * $stride
    for ($x = 0; $x -lt $src.Width; $x++) {
        if ($buf[$row + $x * 4 + 3] -gt 8) {
            if ($x -lt $minX) { $minX = $x }
            if ($x -gt $maxX) { $maxX = $x }
            if ($y -lt $minY) { $minY = $y }
            if ($y -gt $maxY) { $maxY = $y }
        }
    }
}
if ($maxX -lt 0) { $minX = 0; $minY = 0; $maxX = $src.Width - 1; $maxY = $src.Height - 1 }

$cropW = $maxX - $minX + 1
$cropH = $maxY - $minY + 1
$side = [Math]::Max($cropW, $cropH)
$cx = $minX + [int]($cropW / 2)
$cy = $minY + [int]($cropH / 2)
$sx = [Math]::Max(0, $cx - [int]($side / 2))
$sy = [Math]::Max(0, $cy - [int]($side / 2))
if ($sx + $side -gt $src.Width) { $side = $src.Width - $sx }
if ($sy + $side -gt $src.Height) { $side = $src.Height - $sy }
$square = New-Object System.Drawing.Rectangle $sx, $sy, $side, $side
Write-Host "crop: $($square.X),$($square.Y) $side x $side (source $($src.Width)x$($src.Height))"

function New-ScaledBitmap([int]$s) {
    $bmp = New-Object System.Drawing.Bitmap $s, $s, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)
    $dest = New-Object System.Drawing.Rectangle 0, 0, $s, $s
    $g.DrawImage($script:src, $dest, $script:square, [System.Drawing.GraphicsUnit]::Pixel)
    $g.Dispose()
    return $bmp
}

# 生成 32 位 BMP 帧（BITMAPINFOHEADER + BGRA + AND 掩码）
function Get-BmpFrame([System.Drawing.Bitmap]$bmp) {
    $s = $bmp.Width
    $ms = New-Object System.IO.MemoryStream
    $bw = New-Object System.IO.BinaryWriter $ms
    $bw.Write([UInt32]40)
    $bw.Write([Int32]$s)
    $bw.Write([Int32]($s * 2))
    $bw.Write([UInt16]1)
    $bw.Write([UInt16]32)
    $bw.Write([UInt32]0)
    $bw.Write([UInt32]($s * $s * 4))
    $bw.Write([Int32]0); $bw.Write([Int32]0)
    $bw.Write([UInt32]0); $bw.Write([UInt32]0)

    $r = New-Object System.Drawing.Rectangle 0, 0, $s, $s
    $data = $bmp.LockBits($r, [System.Drawing.Imaging.ImageLockMode]::ReadOnly, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $stride = $data.Stride
    $buf = New-Object byte[] ($stride * $s)
    [System.Runtime.InteropServices.Marshal]::Copy($data.Scan0, $buf, 0, $buf.Length)
    $bmp.UnlockBits($data)

    # XOR：自下而上
    for ($y = $s - 1; $y -ge 0; $y--) {
        $bw.Write($buf, $y * $stride, $s * 4)
    }
    # AND 掩码：全 0（透明度由 alpha 通道表达），每行 4 字节对齐
    $maskStride = [int]([Math]::Ceiling($s / 32.0) * 4)
    $zero = New-Object byte[] $maskStride
    for ($y = 0; $y -lt $s; $y++) { $bw.Write($zero, 0, $maskStride) }

    $bw.Flush()
    $bytes = $ms.ToArray()
    $bw.Close(); $ms.Close()
    return $bytes
}

function Get-PngFrame([System.Drawing.Bitmap]$bmp) {
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bytes = $ms.ToArray()
    $ms.Dispose()
    return $bytes
}

# 小尺寸图标直接用矢量绘制，避免缩放后糊成一团
function New-SmallBitmap([int]$s) {
    $bmp = New-Object System.Drawing.Bitmap $s, $s, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)

    # 圆角方块底
    $pad = [Math]::Max(0.0, $s * 0.02)
    $r = New-Object System.Drawing.RectangleF $pad, $pad, ($s - 2 * $pad), ($s - 2 * $pad)
    $rad = [float]($s * 0.22)
    $d = $rad * 2
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc($r.X, $r.Y, $d, $d, 180, 90)
    $path.AddArc($r.Right - $d, $r.Y, $d, $d, 270, 90)
    $path.AddArc($r.Right - $d, $r.Bottom - $d, $d, $d, 0, 90)
    $path.AddArc($r.X, $r.Bottom - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    $c1 = [System.Drawing.Color]::FromArgb(29, 78, 216)
    $c2 = [System.Drawing.Color]::FromArgb(59, 130, 246)
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush $r, $c1, $c2, 45.0
    $g.FillPath($brush, $path)
    $brush.Dispose(); $path.Dispose()

    # 中心节点 + 三个外围节点 + 连线
    $cx = $s * 0.5; $cy = $s * 0.56
    $rc = $s * 0.115; $rn = $s * 0.088; $orbit = $s * 0.33
    $white = [System.Drawing.Brushes]::White
    $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::White), ([float][Math]::Max(1.0, $s * 0.07))
    $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $angles = @(-90.0, 210.0, 330.0)
    foreach ($ang in $angles) {
        $a = $ang * [Math]::PI / 180.0
        $nx = $cx + [Math]::Cos($a) * $orbit
        $ny = $cy + [Math]::Sin($a) * $orbit
        $g.DrawLine($pen, [float]$cx, [float]$cy, [float]$nx, [float]$ny)
    }
    $pen.Dispose()
    $g.FillEllipse($white, [float]($cx - $rc), [float]($cy - $rc), [float]($rc * 2), [float]($rc * 2))
    foreach ($ang in $angles) {
        $a = $ang * [Math]::PI / 180.0
        $nx = $cx + [Math]::Cos($a) * $orbit
        $ny = $cy + [Math]::Sin($a) * $orbit
        $g.FillEllipse($white, [float]($nx - $rn), [float]($ny - $rn), [float]($rn * 2), [float]($rn * 2))
    }
    $g.Dispose()
    return $bmp
}

$bmpSizes = @(16, 20, 24, 32, 40, 48, 64)
$pngSizes = @(96, 128, 256)
$frames = @()   # @{ Size = n; Bytes = []; Png = bool }

foreach ($s in $bmpSizes) {
    if ($s -le 24) {
        $bmp = New-SmallBitmap $s      # 小尺寸用矢量绘制，保证清晰
    } else {
        $bmp = New-ScaledBitmap $s
    }
    $frames += @{ Size = $s; Bytes = (Get-BmpFrame $bmp); Png = $false }
    $bmp.Dispose()
}
foreach ($s in $pngSizes) {
    $bmp = New-ScaledBitmap $s
    $frames += @{ Size = $s; Bytes = (Get-PngFrame $bmp); Png = $true }
    $bmp.Dispose()
}
$src.Dispose()

Write-Host ("frames: " + (($frames | ForEach-Object { "$($_.Size)=$($_.Bytes.Length)" }) -join " "))

$fs = [System.IO.File]::Create($Target)
$bw = New-Object System.IO.BinaryWriter $fs
$bw.Write([UInt16]0)
$bw.Write([UInt16]1)
$bw.Write([UInt16]$frames.Count)
$offset = 6 + 16 * $frames.Count
foreach ($f in $frames) {
    $dim = if ($f.Size -ge 256) { 0 } else { $f.Size }
    $bw.Write([Byte]$dim)
    $bw.Write([Byte]$dim)
    $bw.Write([Byte]0)
    $bw.Write([Byte]0)
    $bw.Write([UInt16]1)
    $bw.Write([UInt16]32)
    $bw.Write([UInt32]$f.Bytes.Length)
    $bw.Write([UInt32]$offset)
    $offset += $f.Bytes.Length
}
foreach ($f in $frames) { $bw.Write([byte[]]$f.Bytes) }
$bw.Flush(); $bw.Close(); $fs.Close()
Write-Host ("icon written: {0} ({1:N0} 字节, {2} 帧)" -f $Target, (Get-Item $Target).Length, $frames.Count)
