# assets/icon.ico 를 다시 만드는 스크립트 (16~256px 여러 크기를 PNG 로 담은 ICO)
param([string]$Out = (Join-Path $PSScriptRoot "..\assets\icon.ico"))
Add-Type -AssemblyName System.Drawing

function New-IconFrame([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $s = $size / 64.0
    $r = 16 * $s; $m = 2 * $s; $w = $size - 2 * $m
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc($m, $m, $r, $r, 180, 90)
    $path.AddArc($m + $w - $r, $m, $r, $r, 270, 90)
    $path.AddArc($m + $w - $r, $m + $w - $r, $r, $r, 0, 90)
    $path.AddArc($m, $m + $w - $r, $r, $r, 90, 90)
    $path.CloseFigure()
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Object System.Drawing.PointF 0, 0), (New-Object System.Drawing.PointF $size, $size), ([System.Drawing.Color]::FromArgb(84, 132, 255)), ([System.Drawing.Color]::FromArgb(124, 88, 250))
    $g.FillPath($brush, $path)
    # 흐름을 나타내는 선 두 개 + 재생 삼각형
    $pen = [System.Drawing.Pen]::new([System.Drawing.Color]::FromArgb(200, 255, 255, 255), [single][Math]::Max(1.5, 4 * $s))
    $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round; $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawLine($pen, 12 * $s, 24 * $s, 22 * $s, 24 * $s)
    $g.DrawLine($pen, 9 * $s, 40 * $s, 22 * $s, 40 * $s)
    $tri = [System.Drawing.PointF[]]@((New-Object System.Drawing.PointF (28 * $s), (16 * $s)), (New-Object System.Drawing.PointF (28 * $s), (48 * $s)), (New-Object System.Drawing.PointF (54 * $s), (32 * $s)))
    $g.FillPolygon([System.Drawing.Brushes]::White, $tri)
    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    return ,$ms.ToArray()
}

$sizes = 16, 24, 32, 48, 64, 128, 256
$frames = @(); foreach ($sz in $sizes) { $frames += ,(New-IconFrame $sz) }
$fs = [System.IO.File]::Create($Out)
$bw = New-Object System.IO.BinaryWriter $fs
$bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $sz = $sizes[$i]; $data = $frames[$i]
    $bw.Write([byte]($(if ($sz -ge 256) { 0 } else { $sz }))); $bw.Write([byte]($(if ($sz -ge 256) { 0 } else { $sz })))
    $bw.Write([byte]0); $bw.Write([byte]0); $bw.Write([UInt16]1); $bw.Write([UInt16]32)
    $bw.Write([UInt32]$data.Length); $bw.Write([UInt32]$offset)
    $offset += $data.Length
}
foreach ($data in $frames) { $bw.Write($data) }
$bw.Close()
[System.IO.File]::WriteAllBytes((Join-Path (Split-Path $Out) "logo.png"), $frames[$sizes.IndexOf(128)])
"icon written: $Out"
