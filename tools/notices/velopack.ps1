<#
.SYNOPSIS
    Writes third_party/velopack/THIRD-PARTY-NOTICES.txt: the libraries compiled into
    Velopack's own executables, which come with Gumption, and the parts of the WiX
    Toolset that Gumption's MSI shows (D11).

.DESCRIPTION
    Velopack's installer (Setup), its Update.exe, the stub that starts Gumption, and the
    code in Gumption's MSI are Rust programs. Velopack publishes no list of what they are
    built from, so this makes one, for the Velopack version Gumption ships:

    1. Velopack's source at its tag, and cargo's resolution of it as Velopack's release
       build of the x86 executables resolves it (its .github/workflows/build-rust.yml):
       the whole workspace but its Python library, for i686-win7-windows-msvc. Kept: what
       is under velopack_bins (Setup, Update.exe, the stub) and velopack_wix (the MSI's
       code), as compiled in. Left out: Velopack's own crates, under its MIT licence in
       THIRD-PARTY-NOTICES.txt, and what only builds the executables, build scripts and
       procedural macros, whose code is not in them.
    2. Rust's standard library, which that build compiles in from source. Velopack does
       not record which nightly Rust it used, so the library is read as it stood in the
       Rust repository on the day Velopack's tag was made. On Windows with MSVC, it takes
       cfg-if, hashbrown and rustc-demangle from crates.io (library/std/Cargo.toml); if
       a new Velopack is built with a library that takes others, add them here.
    3. Each library's licence files, from its published package: the copyright they
       state, and, where it offers no MIT and no Apache-2.0, its own licence text.
    4. The WiX Toolset's parts of the MSI, which are under WiX's licence, MS-RL, and
       which that licence asks be named with their source. Velopack builds the MSI with
       its own build of WiX, from dialogs it keeps in its source: those whose files carry
       WiX's licence are listed, and its pictures and English wording are compared with
       WiX's own at the WiX version Velopack names (vendor/THIRD_PARTY_NOTICES.md). It
       stops if the MSI embeds anything else, or is built with a WiX extension, which
       could put WiX's own code in it; either needs a look before a release.

    Run it from anywhere when Velopack's version changes; a test fails until it has been.
    It needs cargo, from Rust's stable toolchain, and the network: GitHub and crates.io.
    It runs no code from what it downloads: cargo only resolves, and builds nothing.

.EXAMPLE
    pwsh tools/notices/velopack.ps1
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$root = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path
$out = Join-Path $root 'third_party' 'velopack' 'THIRD-PARTY-NOTICES.txt'

# The Velopack Gumption ships: its library, and vpk, which writes its executables. They are one version.
[xml] $props = Get-Content (Join-Path $root 'Directory.Packages.props')
$version = $props.SelectSingleNode("//PackageVersion[@Include='Velopack']")?.GetAttribute('Version')
$vpk = (Get-Content (Join-Path $root '.config' 'dotnet-tools.json') -Raw | ConvertFrom-Json).tools.vpk.version
if (-not $version -or $version -ne $vpk) {
    throw "Velopack is $version in Directory.Packages.props but vpk is $vpk in .config/dotnet-tools.json; they move together."
}

$cargo = Get-Command cargo -ErrorAction SilentlyContinue
if (-not $cargo) { throw 'cargo is not installed: install Rust from https://rustup.rs and run this again.' }
$cargoHome = if ($env:CARGO_HOME) { $env:CARGO_HOME } else { Join-Path $HOME '.cargo' }

$work = Join-Path ([IO.Path]::GetTempPath()) "gumption-velopack-notices-$([guid]::NewGuid().ToString('N').Substring(0, 8))"
New-Item -ItemType Directory $work | Out-Null

# What Rust's standard library takes from crates.io on Windows with MSVC (step 2).
$stdCrates = @('cfg-if', 'hashbrown', 'rustc-demangle')

$mitText = @'
Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
'@

function Get-Text([string] $url) {
    (Invoke-WebRequest $url -UseBasicParsing).Content
}

function Expand-Download([string] $url, [string] $to) {
    $file = Join-Path $work ([guid]::NewGuid().ToString('N'))
    Invoke-WebRequest $url -OutFile $file -UseBasicParsing
    New-Item -ItemType Directory $to -Force | Out-Null
    # Windows' own tar: another on the PATH, such as Git's, reads C: as a remote host.
    & (Join-Path $env:SystemRoot 'System32' 'tar.exe') -xzf $file -C $to --strip-components=1
    if ($LASTEXITCODE) { throw "could not unpack $url" }
}

# A package's licence files: licence, copying, copyright, notice and unlicence, by name.
function Get-LicenceFiles([string] $folder) {
    @(Get-ChildItem $folder -File | Where-Object { $_.Name -match '^(licen[cs]e|copying|copyright|notice|unlicense)' } | Sort-Object Name)
}

# The copyright lines a package's licence files state, without the licences' own words about copyright.
function Get-Copyright([object[]] $files) {
    $lines = foreach ($file in $files) {
        foreach ($line in Get-Content $file.FullName) {
            $t = $line.Trim().TrimStart('#', '*', '/', '-', ' ').Trim()
            # "(c)" only before a year: Apache-2.0's section 4(c) starts a line with it too.
            if ($t -match '^(copyright\b|©|\(c\)\s*\d{4})' -and $t -notmatch '(?i)notice|holder|owner|assignment|\[yyyy\]|\{yyyy\}|<year>|\[year\]|copyright and license|copyright,? patent|license|statement') {
                $t
            }
        }
    }
    @($lines | Select-Object -Unique)
}

# Its authors, as its package names them, without their e-mail addresses.
function Get-Authors([string] $folder) {
    $toml = Get-Content (Join-Path $folder 'Cargo.toml') -Raw
    $authors = if ($toml -match '(?ms)^authors\s*=\s*\[(.*?)\]') { [regex]::Matches($Matches[1], '"([^"]*)"') | ForEach-Object { ($_.Groups[1].Value -replace '\s*<[^>]*>', '').Trim() } } else { @() }
    $repository = if ($toml -match '(?m)^repository\s*=\s*"([^"]+)"') { $Matches[1] } else { $null }
    [pscustomobject]@{ Authors = @($authors | Where-Object { $_ }); Repository = $repository }
}

try {
    # 1. Velopack's source at its tag, resolved as its release build resolves it.
    $source = Join-Path $work 'velopack'
    Expand-Download "https://github.com/velopack/velopack/archive/refs/tags/$version.tar.gz" $source
    Push-Location $source
    try {
        $tree = & cargo tree --locked --workspace --exclude velopack_python --features windows --target i686-win7-windows-msvc `
            -e normal,no-proc-macro --no-dedupe --prefix depth --format '{p}|{l}'
        if ($LASTEXITCODE) { throw 'cargo tree failed' }
    }
    finally { Pop-Location }

    $crates = [ordered]@{}
    $keep = $false
    foreach ($line in $tree) {
        if ($line -notmatch '^(\d+)(\S+) v(\S+)(?: \(([^)]*)\))?(?: \(\*\))?\|(.*)$') { continue }
        $depth, $name, $ver, $path, $declared = [int]$Matches[1], $Matches[2], $Matches[3], $Matches[4], $Matches[5].Trim()
        if ($depth -eq 0) { $keep = $name -in 'velopack_bins', 'velopack_wix'; continue }
        if (-not $keep -or $path) { continue }  # a path is one of Velopack's own crates
        $crates["$name $ver"] = [pscustomobject]@{ Name = $name; Version = $ver; Declared = $declared; Folder = $null }
    }
    $registry = @(Get-ChildItem (Join-Path $cargoHome 'registry' 'src') -Directory -Filter 'index.crates.io-*')[0].FullName
    foreach ($c in $crates.Values) { $c.Folder = Join-Path $registry "$($c.Name)-$($c.Version)" }

    # 2. Rust's standard library on the day of Velopack's tag.
    $tagged = (Invoke-RestMethod "https://api.github.com/repos/velopack/velopack/commits/$version").commit.committer.date
    $tagDate = ([datetimeoffset]$tagged).UtcDateTime.ToString('yyyy-MM-ddTHH:mm:ssZ')
    $rust = @(Invoke-RestMethod "https://api.github.com/repos/rust-lang/rust/commits?sha=main&until=$tagDate&per_page=1")[0].sha
    $lock = Get-Text "https://raw.githubusercontent.com/rust-lang/rust/$rust/library/Cargo.lock"
    $std = @(foreach ($name in $stdCrates) {
        if ($lock -notmatch "(?m)^name = `"$([regex]::Escape($name))`"\r?\nversion = `"([^`"]+)`"") { throw "$name is not in the standard library's Cargo.lock at $rust" }
        $ver = $Matches[1]
        $folder = Join-Path $work 'std' "$name-$ver"
        Expand-Download "https://static.crates.io/crates/$name/$name-$ver.crate" $folder
        $declared = if ((Get-Content (Join-Path $folder 'Cargo.toml') -Raw) -match '(?m)^license\s*=\s*"([^"]+)"') { $Matches[1] } else { '' }
        [pscustomobject]@{ Name = $name; Version = $ver; Declared = $declared; Folder = $folder }
    })

    # 4. The WiX Toolset's parts of the MSI.
    $msi = Join-Path $source 'src' 'vpk' 'Velopack.Packaging.Windows' 'Msi'
    $msiSource = "https://github.com/velopack/velopack/tree/$version/src/vpk/Velopack.Packaging.Windows/Msi"
    if (-not (Test-Path (Join-Path $msi 'Templates' 'MsiTemplate.hbs'))) {
        throw "Velopack $version keeps its MSI somewhere new: find how vpk builds it now, and what of WiX it carries (D11)."
    }
    $embedded = @([regex]::Matches((Get-Content (Join-Path $msi 'Templates' 'MsiTemplate.hbs') -Raw), '<Binary Id="([^"]+)"') | ForEach-Object { $_.Groups[1].Value })
    $unknown = @($embedded | Where-Object { $_ -notin 'RustDll', 'WixUI_Bmp_Banner', 'WixUI_Bmp_Dialog', 'WixUI_Ico_Exclam', 'WixUI_Bmp_Up', 'WixUI_Bmp_New' })
    if ($unknown.Count) { throw "Velopack $version's MSI also embeds $($unknown -join ', '): find what each is and whose, and list it here (D11)." }
    $templates = @(Get-ChildItem (Join-Path $msi 'Templates') -File) + @(Get-Item (Join-Path $msi 'MsiBuilder.cs'))
    $extended = @($templates | Where-Object { (Get-Content $_.FullName -Raw) -match '\.wixext|wixtoolset\.org/schemas/v4/wxs/\w' })
    if ($extended.Count) { throw "Velopack $version builds its MSI with a WiX extension ($($extended.Name -join ', ')), which can put WiX's own code in it: find what, and list it here (D11)." }
    $dialogs = @($templates | Where-Object { $_.Extension -eq '.wxs' -and ((Get-Content $_.FullName -TotalCount 3) -join ' ') -match 'Microsoft Reciprocal License' } | ForEach-Object Name | Sort-Object)
    if ($dialogs.Count -eq 0) { throw "None of Velopack $version's MSI dialogs carries WiX's licence any more: find whose they are now, and change this section (D11)." }

    if ((Get-Content (Join-Path $source 'vendor' 'THIRD_PARTY_NOTICES.md') -Raw) -notmatch 'WiX Toolset Code v(\d+\.\d+\.\d+)') {
        throw "Velopack $version no longer names the WiX it builds from in vendor/THIRD_PARTY_NOTICES.md: find it, and read it here (D11)."
    }
    $wix = $Matches[1]
    $wixPictures = @{}
    # Into a variable first: Invoke-RestMethod hands a JSON array on as one object.
    $listed = Invoke-RestMethod "https://api.github.com/repos/wixtoolset/wix/contents/src/ext/UI/wixlib/Bitmaps?ref=v$wix"
    foreach ($p in $listed) { $wixPictures[$p.sha] = $p.name }
    if ($wixPictures.Count -lt 2) { throw "could not read WiX $wix's pictures from GitHub" }
    $pictures = @(foreach ($file in Get-ChildItem (Join-Path $msi 'Bitmaps') -File | Sort-Object Name) {
        # Git's name for a file's bytes, which GitHub gives for WiX's.
        $bytes = [IO.File]::ReadAllBytes($file.FullName)
        $blob = [byte[]]([Text.Encoding]::ASCII.GetBytes("blob $($bytes.Length)`0") + $bytes)
        $sha = -join ([Security.Cryptography.SHA1]::HashData($blob) | ForEach-Object { $_.ToString('x2') })
        if ($wixPictures.ContainsKey($sha)) { "$($file.Name) (WiX's $($wixPictures[$sha]))" } else { "$($file.Name) (not WiX's: Velopack's own)" }
    })
    $wixWording = [Collections.Generic.HashSet[string]]::new()
    $wxl = Get-Text "https://raw.githubusercontent.com/wixtoolset/wix/v$wix/src/ext/UI/wixlib/WixUI_en-us.wxl"
    foreach ($m in [regex]::Matches($wxl, '<String Id="[^"]+"[^>]*? Value="([^"]*)"')) {
        [void] $wixWording.Add(([Net.WebUtility]::HtmlDecode($m.Groups[1].Value) -replace '^\{\\[^}]*\}', '').Trim())
    }
    $wording = @(Get-Content (Join-Path $source 'locales' 'en-US.ftl') | Where-Object { $_ -match '^msi-[\w-]+ = ' } |
        ForEach-Object { ($_ -replace '^msi-[\w-]+ = ', '' -replace '\{ \$app_title \}', '[ProductName]').Trim() })
    $sameWording = @($wording | Where-Object { $wixWording.Contains($_) }).Count
    $msRl = Get-Text "https://raw.githubusercontent.com/wixtoolset/wix/v$wix/LICENSE.TXT"

    # 3. Each library's licence, copyright and texts.
    $inline = [ordered]@{}   # a licence text given whole, by its content: the first library that carries it
    function Write-Entry([System.Text.StringBuilder] $sb, $c) {
        $options = @($c.Declared -split '\s*(?:/|\bOR\b)\s*' | Where-Object { $_ })
        $files = @(Get-LicenceFiles $c.Folder)
        $taken = if ($options -contains 'MIT') { 'MIT' } elseif ($c.Declared -notmatch '\bAND\b' -and $options -contains 'Apache-2.0') { 'Apache-2.0' } else { $null }
        [void] $sb.AppendLine("$($c.Name) $($c.Version)")
        [void] $sb.AppendLine("  Declared:  $($c.Declared)")
        if ($taken) {
            [void] $sb.AppendLine("  Taken as:  $taken")
            $copyright = @(Get-Copyright $files)
            if ($copyright.Count -eq 0) {
                $who = Get-Authors $c.Folder
                $copyright = @(if ($who.Authors.Count) { "its authors, as its package names them: $($who.Authors -join ', ')" } else { "its authors, as its repository records them: $($who.Repository)" })
            }
            [void] $sb.AppendLine("  Copyright: $($copyright[0])")
            foreach ($more in $copyright | Select-Object -Skip 1) { [void] $sb.AppendLine("             $more") }
            # Apache-2.0 asks that a NOTICE file go with every copy.
            foreach ($notice in $files | Where-Object { $taken -eq 'Apache-2.0' -and $_.Name -match '^notice' }) {
                $inline[(Get-FileHash $notice.FullName).Hash] ??= [pscustomobject]@{ Heading = "$($c.Name) $($c.Version), $($notice.Name)"; File = $notice.FullName }
                [void] $sb.AppendLine("  Notice:    $($inline[(Get-FileHash $notice.FullName).Hash].Heading), below")
            }
        }
        else {
            if ($files.Count -eq 0) { throw "$($c.Name) $($c.Version) declares $($c.Declared) but its package has no licence file to give" }
            foreach ($file in $files) {
                $hash = (Get-FileHash $file.FullName).Hash
                $inline[$hash] ??= [pscustomobject]@{ Heading = "$($c.Name) $($c.Version), $($file.Name)"; File = $file.FullName }
                [void] $sb.AppendLine("  Licence:   $($inline[$hash].Heading), below")
            }
        }
        [void] $sb.AppendLine()
    }

    # A list after an entry's label, wrapped to the file's width, its later lines under its first.
    function Write-List([System.Text.StringBuilder] $sb, [string] $label, [string[]] $items) {
        $indent = ' ' * 13
        $line = $label
        foreach ($item in $items) {
            $next = if ($line -eq $label) { "$line$item" } else { "$line, $item" }
            if ($next.Length -gt 88 -and $line -ne $label) { [void] $sb.AppendLine("$line,"); $line = $indent + $item }
            else { $line = $next }
        }
        [void] $sb.AppendLine($line)
    }

    $sb = [System.Text.StringBuilder]::new()
    [void] $sb.AppendLine("VELOPACK $version`: THIRD-PARTY NOTICES OF ITS EXECUTABLES AND MSI")
    [void] $sb.AppendLine()
    [void] $sb.AppendLine("Velopack's own executables come with Gumption: its installer, Setup; Update.exe and")
    [void] $sb.AppendLine("the stub that starts Gumption, beside the program; and the code in Gumption's MSI.")
    [void] $sb.AppendLine("Velopack writes them in Rust, under its MIT licence (THIRD-PARTY-NOTICES.txt, beside")
    [void] $sb.AppendLine("this folder), and compiles into them Rust's standard library and the libraries below.")
    [void] $sb.AppendLine("Each is listed with its version, the licence it declares, the licence it is taken")
    [void] $sb.AppendLine("under where it offers a choice, and the copyright its licence files state, or, where")
    [void] $sb.AppendLine("they state none, its authors. After them come the parts of the WiX Toolset that")
    [void] $sb.AppendLine("Gumption's MSI shows. The licences follow: MIT and Apache-2.0 once each, every other")
    [void] $sb.AppendLine("licence as its library words it, and WiX's.")
    [void] $sb.AppendLine()
    [void] $sb.AppendLine("Listed by tools/notices/velopack.ps1, from Velopack's source at its tag $version, as its")
    [void] $sb.AppendLine("release build of the x86 executables resolves it, and from Rust's standard library as")
    [void] $sb.AppendLine("it stood on the day of that tag, at commit $rust of")
    [void] $sb.AppendLine("https://github.com/rust-lang/rust. Not listed: what only builds them, such as build")
    [void] $sb.AppendLine("scripts and procedural macros, whose code is not in the executables.")
    [void] $sb.AppendLine()
    [void] $sb.AppendLine()
    [void] $sb.AppendLine('RUST''S STANDARD LIBRARY')
    [void] $sb.AppendLine()
    [void] $sb.AppendLine('core, alloc, std, panic_abort, unwind, std_detect and windows-link')
    [void] $sb.AppendLine('  Declared:  MIT OR Apache-2.0')
    [void] $sb.AppendLine('  Taken as:  MIT')
    [void] $sb.AppendLine('  Copyright: Copyright (c) The Rust Project Contributors')
    [void] $sb.AppendLine()
    [void] $sb.AppendLine('compiler_builtins')
    [void] $sb.AppendLine('  Declared:  MIT AND Apache-2.0 WITH LLVM-exception AND (MIT OR Apache-2.0)')
    [void] $sb.AppendLine('  Taken as:  MIT, and Apache-2.0 with the LLVM exception, which asks nothing of a')
    [void] $sb.AppendLine('             program the code is compiled into')
    [void] $sb.AppendLine('  Copyright: Copyright (c) The Rust Project Contributors')
    [void] $sb.AppendLine()
    foreach ($c in $std | Sort-Object Name, Version) { Write-Entry $sb $c }
    [void] $sb.AppendLine()
    [void] $sb.AppendLine('LIBRARIES')
    [void] $sb.AppendLine()
    foreach ($c in $crates.Values | Sort-Object Name, { [version]($_.Version -replace '[-+].*$', '') }) { Write-Entry $sb $c }
    [void] $sb.AppendLine()
    [void] $sb.AppendLine('THE WIX TOOLSET, IN GUMPTION''S MSI')
    [void] $sb.AppendLine()
    [void] $sb.AppendLine("Gumption-win.msi, which installs Gumption for every account on a computer, is built")
    [void] $sb.AppendLine("with Velopack's own build of the WiX Toolset $wix, from dialogs Velopack keeps in its")
    [void] $sb.AppendLine("source. Those listed here, and the pictures that are WiX's, are the WiX Toolset's,")
    [void] $sb.AppendLine("adapted by Velopack, under WiX's licence: the Microsoft Reciprocal License (MS-RL),")
    [void] $sb.AppendLine("below. Their source is Velopack's, at the tag Gumption's MSI is built with.")
    [void] $sb.AppendLine()
    [void] $sb.AppendLine('  Copyright: Copyright (c) .NET Foundation and contributors')
    [void] $sb.AppendLine('  Licence:   Microsoft Reciprocal License (MS-RL), for the WiX Toolset, below')
    [void] $sb.AppendLine("  Source:    $msiSource")
    Write-List $sb '  Dialogs:   ' (@("in Templates/: $($dialogs[0])") + @($dialogs | Select-Object -Skip 1))
    Write-List $sb '  Pictures:  ' (@("in Bitmaps/: $($pictures[0])") + @($pictures | Select-Object -Skip 1))
    [void] $sb.AppendLine("  Wording:   $sameWording of the MSI's $($wording.Count) English phrases in Velopack's locales/en-US.ftl")
    [void] $sb.AppendLine("             are WiX's own, word for word (WixUI_en-us.wxl). Velopack compiles them")
    [void] $sb.AppendLine("             into the MSI's code, listed above, under its MIT licence.")
    [void] $sb.AppendLine()
    [void] $sb.AppendLine()
    [void] $sb.AppendLine('LICENCES')
    [void] $sb.AppendLine()
    [void] $sb.AppendLine('---- MIT ----')
    [void] $sb.AppendLine()
    [void] $sb.AppendLine($mitText.TrimEnd())
    [void] $sb.AppendLine()
    [void] $sb.AppendLine('---- Apache-2.0 ----')
    [void] $sb.AppendLine()
    $apache = Get-Text 'https://www.apache.org/licenses/LICENSE-2.0.txt'
    [void] $sb.AppendLine(($apache -replace "`r`n", "`n").Trim("`n"))
    foreach ($text in $inline.Values) {
        [void] $sb.AppendLine()
        [void] $sb.AppendLine("---- $($text.Heading) ----")
        [void] $sb.AppendLine()
        [void] $sb.AppendLine(((Get-Content $text.File -Raw) -replace "`r`n", "`n").Trim("`n"))
    }
    [void] $sb.AppendLine()
    [void] $sb.AppendLine("---- Microsoft Reciprocal License (MS-RL), for the WiX Toolset $wix ----")
    [void] $sb.AppendLine()
    [void] $sb.AppendLine(($msRl -replace "`r`n", "`n").TrimStart([char]0xFEFF).Trim("`n"))

    New-Item -ItemType Directory (Split-Path $out) -Force | Out-Null
    [IO.File]::WriteAllText($out, ($sb.ToString() -replace "`r`n", "`n"), [Text.UTF8Encoding]::new($false))
    Write-Host "Wrote $out`: $($crates.Count) libraries, the standard library's $($std.Count), $($inline.Count) licence texts given whole; WiX $wix's $($dialogs.Count) dialogs, $(@($pictures | Where-Object { $_ -match "WiX's" }).Count) of $($pictures.Count) pictures, $sameWording of $($wording.Count) phrases."
}
finally {
    Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue
}
