# Превращает кадры терминала с ANSI-цветом (*.ansi, построчно) в PNG —
# чтобы смотреть интерфейс без терминала. Кадры генерирует tests/OneCAdmin.Tui.Tests/PreviewTests.cs.
#
#   powershell -File tools\ansi2png.ps1 -InputDir "$env:TEMP\1cadmin_preview" [-FontSize 18] [-Font "Terminess Nerd Font Mono"]
param(
    [Parameter(Mandatory = $true)][string]$InputDir,
    [int]$FontSize = 18,
    # $FontName, а не $Font: в PowerShell переменные регистронезависимы —
    # $Font столкнулась бы с локальной $font ниже.
    [string]$FontName = 'Terminess Nerd Font Mono',
    [double]$LineHeight = 1.2
)

Add-Type -AssemblyName System.Drawing

function Parse-AnsiLine([string]$line) {
    $runs = New-Object System.Collections.ArrayList
    $fg = @(204, 204, 204); $bg = @(12, 12, 12); $bold = $false
    $sb = New-Object System.Text.StringBuilder
    $i = 0
    while ($i -lt $line.Length) {
        $ch = $line[$i]
        if ($ch -eq [char]27 -and $i + 1 -lt $line.Length -and $line[$i + 1] -eq '[') {
            $j = $i + 2
            while ($j -lt $line.Length -and -not [char]::IsLetter($line[$j])) { $j++ }
            if ($j -lt $line.Length -and $line[$j] -eq 'm') {
                if ($sb.Length -gt 0) { [void]$runs.Add(@{ Text = $sb.ToString(); Fg = $fg; Bg = $bg; Bold = $bold }); [void]$sb.Clear() }
                $params = $line.Substring($i + 2, $j - $i - 2).Split(';')
                for ($k = 0; $k -lt $params.Count; $k++) {
                    $p = $params[$k]
                    if ($p -eq '' ) { $p = '0' }
                    switch ($p) {
                        '0' { $fg = @(204, 204, 204); $bg = @(12, 12, 12); $bold = $false }
                        '1' { $bold = $true }
                        '22' { $bold = $false }
                        '38' { if ($params[$k + 1] -eq '2') { $fg = @([int]$params[$k + 2], [int]$params[$k + 3], [int]$params[$k + 4]); $k += 4 } }
                        '48' { if ($params[$k + 1] -eq '2') { $bg = @([int]$params[$k + 2], [int]$params[$k + 3], [int]$params[$k + 4]); $k += 4 } }
                        '39' { $fg = @(204, 204, 204) }
                        '49' { $bg = @(12, 12, 12) }
                    }
                }
                $i = $j + 1
                continue
            }
            $i = $j
            continue
        }
        [void]$sb.Append($ch)
        $i++
    }
    if ($sb.Length -gt 0) { [void]$runs.Add(@{ Text = $sb.ToString(); Fg = $fg; Bg = $bg; Bold = $bold }) }
    return ,$runs
}

function Get-VisibleLength($runs) {
    $len = 0
    foreach ($r in $runs) { $len += $r.Text.Length }
    return $len
}

function New-Brush($rgb) {
    return New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb($rgb[0], $rgb[1], $rgb[2]))
}

$utf8 = New-Object System.Text.UTF8Encoding($false)
$font = New-Object System.Drawing.Font($FontName, $FontSize, [System.Drawing.FontStyle]::Regular, [System.Drawing.GraphicsUnit]::Pixel)
$fontBold = New-Object System.Drawing.Font($FontName, $FontSize, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
$probe = New-Object System.Drawing.Bitmap(10, 10)
$pg = [System.Drawing.Graphics]::FromImage($probe)
$fmt = New-Object System.Drawing.StringFormat([System.Drawing.StringFormat]::GenericTypographic)
$cellW = [int][Math]::Ceiling($pg.MeasureString('M', $font, 10000, $fmt).Width) + 1
$fontH = [int][Math]::Ceiling($font.GetHeight($pg))
$cellH = [int][Math]::Ceiling($fontH * $LineHeight)
$dy = [int][Math]::Floor(($cellH - $fontH) / 2)   # текст по центру строки
$pg.Dispose(); $probe.Dispose()
$pad = 12
$defaultBg = [System.Drawing.Color]::FromArgb(12, 12, 12)

Get-ChildItem -Path $InputDir -Filter *.ansi | ForEach-Object {
    $lines = [System.IO.File]::ReadAllLines($_.FullName, $utf8)
    $parsed = @($lines | ForEach-Object { Parse-AnsiLine $_ })
    $cols = 1
    foreach ($runs in $parsed) { $l = Get-VisibleLength $runs; if ($l -gt $cols) { $cols = $l } }

    $bmp = New-Object System.Drawing.Bitmap(($cols * $cellW + 2 * $pad), ($parsed.Count * $cellH + 2 * $pad))
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
    $g.Clear($defaultBg)

    for ($y = 0; $y -lt $parsed.Count; $y++) {
        $col = 0
        foreach ($r in $parsed[$y]) {
            $x = $pad + $col * $cellW
            $top = $pad + $y * $cellH
            $w = $r.Text.Length * $cellW
            if (($r.Bg -join ',') -ne '12,12,12') {
                $bgBrush = New-Brush $r.Bg
                $g.FillRectangle($bgBrush, $x, $top, $w, $cellH)
                $bgBrush.Dispose()
            }
            if ($r.Text.Trim().Length -gt 0) {
                $brush = New-Brush $r.Fg
                $f = $(if ($r.Bold) { $fontBold } else { $font })
                # РїРѕ РѕРґРЅРѕРјСѓ СЃРёРјРІРѕР»Сѓ РІ С‚РѕС‡РЅРѕР№ РєРѕР»РѕРЅРєРµ: GDI+ РЅРµС‚РѕС‡РЅРѕ СЂР°СЃСЃС‚Р°РІР»СЏРµС‚ РїСЂРѕР±РµР»С‹ РІ С†РµР»СЊРЅРѕР№ СЃС‚СЂРѕРєРµ
                for ($k = 0; $k -lt $r.Text.Length; $k++) {
                    $cx = $x + $k * $cellW
                    $g.DrawString([string]$r.Text[$k], $f, $brush, [single]$cx, [single]($top + $dy), $fmt)
                }
                $brush.Dispose()
            }
            $col += $r.Text.Length
        }
    }
    $g.Dispose()
    $out = [System.IO.Path]::ChangeExtension($_.FullName, '.png')
    $bmp.Save($out, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    Write-Output $out
}
$font.Dispose(); $fontBold.Dispose()
