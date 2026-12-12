#Requires -Version 7
<#
.SYNOPSIS
    Makes assets/mark/gumption.ico, Gumption's icon, from the mark's SVGs (D13).

.DESCRIPTION
    Windows picks an icon's size by the display's scale: 16, 20, 24 and 32 px for small
    icons, 40 and 48 for larger ones, 64 and 256 for Explorer's big views. A size the file
    lacks, Windows scales from another, and blurs. Each is drawn here from the SVG made for
    it: gumption-16.svg at 16, gumption-24.svg at 20 and 24, gumption-32.svg at 32 and 40,
    and gumption.svg from 48 up. The small ones are drawn on their own pixel grids, since
    the mark scaled down to 16 px blurs every edge.

    Microsoft Edge renders each, headless, on a transparent background, and each size is
    stored as a PNG, which Windows reads in icons since Vista. Another version of Edge may
    smooth an edge differently, so the file is made again only when the mark changes, and
    committed: nothing in the build makes it.

.PARAMETER Edge
    The path to msedge.exe, when it is not where Windows installs it.
#>
param([string] $Edge)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$mark = Join-Path $root 'assets' 'mark'

if (-not $Edge) {
    $Edge = @(
        (Join-Path ${env:ProgramFiles(x86)} 'Microsoft\Edge\Application\msedge.exe'),
        (Join-Path $env:ProgramFiles 'Microsoft\Edge\Application\msedge.exe')
    ) | Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $Edge) { throw 'Microsoft Edge was not found; give its path with -Edge.' }
}

# Each size, from the SVG drawn for it.
$sizes = @(
    @{ Size = 16; Svg = 'gumption-16.svg' }
    @{ Size = 20; Svg = 'gumption-24.svg' }
    @{ Size = 24; Svg = 'gumption-24.svg' }
    @{ Size = 32; Svg = 'gumption-32.svg' }
    @{ Size = 40; Svg = 'gumption-32.svg' }
    @{ Size = 48; Svg = 'gumption.svg' }
    @{ Size = 64; Svg = 'gumption.svg' }
    @{ Size = 256; Svg = 'gumption.svg' }
)

$work = Join-Path ([IO.Path]::GetTempPath()) "gumption-icon-$([guid]::NewGuid())"
New-Item -ItemType Directory -Path $work | Out-Null
try {
    $images = foreach ($entry in $sizes) {
        $size = $entry.Size
        $svg = Join-Path $mark $entry.Svg
        if (-not (Test-Path -PathType Leaf $svg)) { throw "$svg is missing." }
        $png = Join-Path $work "$size.png"
        # An SVG with no width or height fills the window, so the window is the icon's size.
        # The pipe makes PowerShell wait for Edge, which it does not for a windowed program.
        & $Edge --headless=new --disable-gpu --hide-scrollbars --force-device-scale-factor=1 `
            --default-background-color=00000000 "--window-size=$size,$size" `
            "--user-data-dir=$(Join-Path $work 'profile')" "--screenshot=$png" ([Uri]$svg).AbsoluteUri 2>&1 | Out-Null
        if (-not (Test-Path $png)) { throw "Edge wrote no picture of $($entry.Svg) at $size px." }

        $bytes = [IO.File]::ReadAllBytes($png)
        # A PNG's width and height are the first fields of its header chunk, big-endian.
        # Each byte is widened first: PowerShell shifts a byte as a byte, and 1 -shl 8 is 0.
        $bigEndian = { param([int] $at) ([long]$bytes[$at] -shl 24) -bor ([long]$bytes[$at + 1] -shl 16) -bor ([long]$bytes[$at + 2] -shl 8) -bor [long]$bytes[$at + 3] }
        $width = & $bigEndian 16
        $height = & $bigEndian 20
        if ($width -ne $size -or $height -ne $size) { throw "Edge drew $($entry.Svg) at $width x $height, not $size x $size." }
        [pscustomobject]@{ Size = $size; Bytes = $bytes }
    }

    # An icon file: a header, one 16-byte entry per image, then the images. A size of 256
    # is written as 0, since the entry holds it in a byte.
    $stream = [IO.MemoryStream]::new()
    $writer = [IO.BinaryWriter]::new($stream)
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$images.Count)
    $offset = 6 + 16 * $images.Count
    foreach ($image in $images) {
        $side = [byte]($image.Size -ge 256 ? 0 : $image.Size)
        $writer.Write($side)
        $writer.Write($side)
        $writer.Write([byte]0)
        $writer.Write([byte]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([uint32]$image.Bytes.Length)
        $writer.Write([uint32]$offset)
        $offset += $image.Bytes.Length
    }
    foreach ($image in $images) { $writer.Write($image.Bytes) }
    $writer.Flush()

    $ico = Join-Path $mark 'gumption.ico'
    [IO.File]::WriteAllBytes($ico, $stream.ToArray())
    Write-Output "Wrote $ico`: $(($images | ForEach-Object Size) -join ', ') px, $($stream.Length) bytes."
}
finally {
    Remove-Item -Recurse -Force -LiteralPath $work -ErrorAction SilentlyContinue
}
