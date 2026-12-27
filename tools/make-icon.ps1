# 由一张方形 PNG 生成多尺寸 Windows 图标（PNG 压缩条目的 .ico）和 256px PNG
#   pwsh -File tools\make-icon.ps1 -Source icon.png
param(
    [Parameter(Mandatory = $true)][string]$Source,
    [string]$OutDir = ""
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent $PSScriptRoot
if (-not $OutDir) { $OutDir = Join-Path $root "MiniLauncher\Assets" }
New-Item -ItemType Directory -Force $OutDir | Out-Null

$sizes = @(16, 24, 32, 48, 64, 128, 256)
$src = [System.Drawing.Image]::FromFile((Resolve-Path $Source).Path)
$pngs = @()

foreach ($s in $sizes) {
    $bmp = New-Object System.Drawing.Bitmap($s, $s)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)
    $g.DrawImage($src, 0, 0, $s, $s)
    $g.Dispose()

    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    $pngs += , @{ size = $s; bytes = $ms.ToArray() }
    $ms.Dispose()
}

# 顺手存一张 256 的 png，GitHub 社交预览 / 文档里能直接用
$b256 = New-Object System.Drawing.Bitmap(256, 256)
$g = [System.Drawing.Graphics]::FromImage($b256)
$g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
$g.Clear([System.Drawing.Color]::Transparent)
$g.DrawImage($src, 0, 0, 256, 256)
$g.Dispose()
$b256.Save((Join-Path $OutDir "icon-256.png"), [System.Drawing.Imaging.ImageFormat]::Png)
$b256.Dispose()
$src.Dispose()

$icoPath = Join-Path $OutDir "app.ico"
$fs = [System.IO.File]::Create($icoPath)
$bw = New-Object System.IO.BinaryWriter($fs)

$bw.Write([UInt16]0)             # reserved
$bw.Write([UInt16]1)             # type = icon
$bw.Write([UInt16]$pngs.Count)   # 图像数

$offset = 6 + 16 * $pngs.Count
foreach ($p in $pngs) {
    $s = $p.size
    $bw.Write([Byte]($(if ($s -ge 256) { 0 } else { $s })))   # 宽（0 表示 256）
    $bw.Write([Byte]($(if ($s -ge 256) { 0 } else { $s })))   # 高
    $bw.Write([Byte]0)           # 调色板色数
    $bw.Write([Byte]0)           # reserved
    $bw.Write([UInt16]1)         # 色彩平面
    $bw.Write([UInt16]32)        # 位深
    $bw.Write([UInt32]$p.bytes.Length)
    $bw.Write([UInt32]$offset)
    $offset += $p.bytes.Length
}
foreach ($p in $pngs) { $bw.Write($p.bytes) }

$bw.Flush(); $bw.Dispose(); $fs.Dispose()

Write-Host ("图标已生成：{0}（{1:N0} 字节，{2} 个尺寸）" -f $icoPath, (Get-Item $icoPath).Length, $pngs.Count)
