# Generates the application icon (multi-size .ico) using System.Drawing.
Add-Type -AssemblyName System.Drawing
$outDir = Join-Path $PSScriptRoot '..\src\DuplicateFileFinder\Assets'
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
$outFile = Join-Path $outDir 'app.ico'

function New-RoundedRectPath([System.Drawing.RectangleF]$r, [single]$radius) {
    $p = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $d = $radius * 2
    $p.AddArc($r.X, $r.Y, $d, $d, 180, 90)
    $p.AddArc($r.Right - $d, $r.Y, $d, $d, 270, 90)
    $p.AddArc($r.Right - $d, $r.Bottom - $d, $d, $d, 0, 90)
    $p.AddArc($r.X, $r.Bottom - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    return $p
}

function Draw-Icon([int]$size) {
    $s = [single]($size / 256.0)
    $bmp = [System.Drawing.Bitmap]::new($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)

    # Background rounded square with gradient
    $pad = 10 * $s
    $bgRect = [System.Drawing.RectangleF]::new($pad, $pad, $size - 2 * $pad, $size - 2 * $pad)
    $bgPath = New-RoundedRectPath $bgRect (52 * $s)
    $grad = [System.Drawing.Drawing2D.LinearGradientBrush]::new($bgRect, [System.Drawing.Color]::FromArgb(255, 56, 160, 255), [System.Drawing.Color]::FromArgb(255, 9, 92, 200), [single]55.0)
    $g.FillPath($grad, $bgPath)

    # Soft highlight
    $hl = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(26, 255, 255, 255))
    $g.FillEllipse($hl, -60 * $s, -90 * $s, 300 * $s, 260 * $s)

    # Back sheet (outline)
    $backPen = [System.Drawing.Pen]::new([System.Drawing.Color]::FromArgb(150, 255, 255, 255), [single](13 * $s))
    $backPen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    $backPath = New-RoundedRectPath ([System.Drawing.RectangleF]::new(98 * $s, 42 * $s, 92 * $s, 116 * $s)) (14 * $s)
    $g.DrawPath($backPen, $backPath)

    # Front sheet
    $white = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::White)
    $frontPath = New-RoundedRectPath ([System.Drawing.RectangleF]::new(60 * $s, 62 * $s, 100 * $s, 128 * $s)) (14 * $s)
    $g.FillPath($white, $frontPath)

    # Text lines on front sheet
    $lineBrush = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(255, 40, 122, 220))
    for ($i = 0; $i -lt 3; $i++) {
        $y = (90 + $i * 25) * $s
        $w = if ($i -eq 2) { 34 * $s } else { 56 * $s }
        $lp = New-RoundedRectPath ([System.Drawing.RectangleF]::new(82 * $s, $y, $w, 11 * $s)) (5.5 * $s)
        $g.FillPath($lineBrush, $lp)
    }

    # Magnifying glass handle
    $handlePen = [System.Drawing.Pen]::new([System.Drawing.Color]::FromArgb(255, 10, 49, 110), [single](26 * $s))
    $handlePen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $handlePen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawLine($handlePen, [single](174 * $s), [single](178 * $s), [single](222 * $s), [single](226 * $s))

    # Lens shadow, fill and ring
    $lensShadow = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(60, 0, 30, 80))
    $g.FillEllipse($lensShadow, [single](110 * $s), [single](102 * $s), [single](112 * $s), [single](112 * $s))
    $lensRect = [System.Drawing.RectangleF]::new(118 * $s, 108 * $s, 100 * $s, 100 * $s)
    $lensFill = [System.Drawing.Drawing2D.LinearGradientBrush]::new($lensRect, [System.Drawing.Color]::FromArgb(255, 214, 240, 255), [System.Drawing.Color]::FromArgb(255, 108, 196, 255), [single]45.0)
    $g.FillEllipse($lensFill, $lensRect)
    $ringPen = [System.Drawing.Pen]::new([System.Drawing.Color]::White, [single](17 * $s))
    $g.DrawEllipse($ringPen, [single](118 * $s), [single](108 * $s), [single](100 * $s), [single](100 * $s))

    $g.Dispose()
    return $bmp
}

$sizes = 256, 128, 64, 48, 32, 16
$pngs = @()
foreach ($sz in $sizes) {
    $bmp = Draw-Icon $sz
    $ms = [System.IO.MemoryStream]::new()
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngs += , @($sz, $ms.ToArray())
    $ms.Dispose(); $bmp.Dispose()
}

$fs = [System.IO.File]::Create($outFile)
$bw = [System.IO.BinaryWriter]::new($fs)
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$pngs.Count)
$offset = 6 + 16 * $pngs.Count
foreach ($p in $pngs) {
    $sz = $p[0]; $data = $p[1]
    $dim = if ($sz -ge 256) { 0 } else { $sz }
    $bw.Write([byte]$dim); $bw.Write([byte]$dim); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32)
    $bw.Write([uint32]$data.Length); $bw.Write([uint32]$offset)
    $offset += $data.Length
}
foreach ($p in $pngs) { $bw.Write($p[1]) }
$bw.Flush(); $bw.Dispose(); $fs.Dispose()
Write-Host "Icon written: $outFile ($((Get-Item $outFile).Length) bytes)"
