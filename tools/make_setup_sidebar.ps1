# Paints a Workstation-setup-style purple brand rail for the installer welcome/finish pages.
# ASCII-only source; the generated BMP lives in ignored .work\icons.
[CmdletBinding()]
param([string]$OutFile = '')

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
if (-not $OutFile) { $OutFile = Join-Path (Split-Path -Parent $PSScriptRoot) '.work\icons\setup-sidebar.bmp' }
$outDir = Split-Path -Parent $OutFile
if (-not (Test-Path -LiteralPath $outDir)) { New-Item -ItemType Directory -Path $outDir -Force | Out-Null }

$width = 164
$height = 314
$bmp = New-Object System.Drawing.Bitmap($width, $height, [System.Drawing.Imaging.PixelFormat]::Format24bppRgb)
$g = [System.Drawing.Graphics]::FromImage($bmp)
try {
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
    $rect = New-Object System.Drawing.Rectangle(0, 0, $width, $height)
    $p1 = New-Object System.Drawing.Point(0, 0)
    $p2 = New-Object System.Drawing.Point(0, $height)
    $gradient = New-Object System.Drawing.Drawing2D.LinearGradientBrush($p1, $p2, [System.Drawing.Color]::FromArgb(112, 83, 164), [System.Drawing.Color]::FromArgb(82, 57, 137))
    $g.FillRectangle($gradient, $rect)

    $deco = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(45, 218, 209, 246), 1.2)
    $g.DrawBezier($deco, -12, 212, 40, 186, 88, 206, 174, 160)
    $g.DrawBezier($deco, -14, 232, 44, 204, 94, 224, 176, 180)
    $g.DrawLine($deco, -4, 256, 112, 174)
    $g.DrawLine($deco, 20, 270, 134, 190)

    $brandFont = New-Object System.Drawing.Font('Segoe UI', 15, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Point)
    $byFont = New-Object System.Drawing.Font('Segoe UI', 5.5, [System.Drawing.FontStyle]::Regular, [System.Drawing.GraphicsUnit]::Point)
    $productFont = New-Object System.Drawing.Font('Segoe UI', 9.3, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Point)
    $patchFont = New-Object System.Drawing.Font('Microsoft YaHei UI', 10.5, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Point)
    $patchBodyFont = New-Object System.Drawing.Font('Microsoft YaHei UI', 8.5, [System.Drawing.FontStyle]::Regular, [System.Drawing.GraphicsUnit]::Point)
    $white = [System.Drawing.Brushes]::White
    $soft = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(230, 244, 241, 255))

    $g.DrawString('vmware', $brandFont, $white, 9, 12)
    $g.DrawString('by Broadcom', $byFont, $white, 12, 35)
    $g.DrawString('WORKSTATION', $productFont, $white, 8, 60)
    $trademark = [string][char]0x2122
    $g.DrawString(('PRO{0} 26H2' -f $trademark), $productFont, $white, 8, 75)
    # Unicode labels are decoded from base64 to keep this source ASCII-only.
    $patchTitle = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('566A5L2T5Lit5paH6KGl5LiB'))
    $patchBody = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('6Z2e5a6Y5pa5'))
    $g.DrawString($patchTitle, $patchFont, $white, 9, 249)
    $g.DrawString($patchBody, $patchBodyFont, $soft, 10, 274)

    $bmp.Save($OutFile, [System.Drawing.Imaging.ImageFormat]::Bmp)
} finally {
    $g.Dispose()
    $bmp.Dispose()
}
Write-Host ("Setup sidebar written: {0} ({1} bytes)" -f $OutFile, (Get-Item -LiteralPath $OutFile).Length)
