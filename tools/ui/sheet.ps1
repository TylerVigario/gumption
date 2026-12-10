param(
    [Parameter(Mandatory)] [string] $Dir,
    [Parameter(Mandatory)] [string] $View,
    [Parameter(Mandatory)] [string] $Out,
    # Each screenshot is drawn at this fraction of its size, so sizes stay comparable.
    [double] $Scale = 0.33,
    [int] $Columns = 4
)

# One picture of a view at every screen size audited: each screenshot at the same
# scale, labelled with its screen.
Add-Type -AssemblyName System.Drawing
$files = Get-ChildItem $Dir -Filter "$View-*.png" | Where-Object { $_.BaseName -match "^$([regex]::Escape($View))-\d+x\d+$" } | Sort-Object { $w, $h = ($_.BaseName -replace "^$([regex]::Escape($View))-", '') -split 'x'; [int]$w * 10000 + [int]$h }
if (-not $files) { throw "no screenshots for $View" }
$imgs = $files | ForEach-Object { [System.Drawing.Image]::FromFile($_.FullName) }
$cellW = [int](($imgs | ForEach-Object Width | Measure-Object -Maximum).Maximum * $Scale) + 16
$rows = [Math]::Ceiling($imgs.Count / $Columns)
$rowHeights = for ($r = 0; $r -lt $rows; $r++) { [int](($imgs[($r * $Columns)..([Math]::Min($imgs.Count, ($r + 1) * $Columns) - 1)] | ForEach-Object Height | Measure-Object -Maximum).Maximum * $Scale) + 30 }
$sheet = New-Object System.Drawing.Bitmap ($cellW * [Math]::Min($Columns, $imgs.Count)), (($rowHeights | Measure-Object -Sum).Sum)
$g = [System.Drawing.Graphics]::FromImage($sheet)
$g.Clear([System.Drawing.Color]::FromArgb(60, 60, 60))
$g.InterpolationMode = 'HighQualityBicubic'
$font = New-Object System.Drawing.Font 'Segoe UI', 11, ([System.Drawing.FontStyle]::Bold)
$y = 0
for ($r = 0; $r -lt $rows; $r++) {
    for ($c = 0; $c -lt $Columns; $c++) {
        $i = $r * $Columns + $c
        if ($i -ge $imgs.Count) { break }
        $img = $imgs[$i]
        $x = $c * $cellW + 8
        $g.DrawString(($files[$i].BaseName -replace "^$([regex]::Escape($View))-", ''), $font, [System.Drawing.Brushes]::White, $x, $y + 4)
        $g.DrawImage($img, $x, $y + 26, [int]($img.Width * $Scale), [int]($img.Height * $Scale))
    }
    $y += $rowHeights[$r]
}
$g.Dispose()
$sheet.Save($Out, [System.Drawing.Imaging.ImageFormat]::Png)
$sheet.Dispose()
$imgs | ForEach-Object Dispose
"sheet $Out"
