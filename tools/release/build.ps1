<#
.SYNOPSIS
    Builds a release's files from a commit: the station, packaged with Velopack as Setup,
    the MSI, the portable zip and the update feed (D11).

.DESCRIPTION
    The release runs this, every pull request runs it twice to show its files come out the
    same, and anyone can run it on a release's tag to check that what the release
    published is what its source builds. Given the same commit and version, the same SDK
    and the same vpk, it writes the same bytes on any machine, from any folder:

    - It builds the commit, not the working tree: a fresh copy of it, with every file's
      line ends as the repository stores them. A checkout's line ends follow the
      machine's settings, and they reach the station through its licence, its starter
      and the source files its debug files record.
    - The paths its debug files record start at the copy, as /_/, not at the folder the
      copy is in. And the build asks git nothing: the copy may be inside another
      repository, such as this one's out\, whose root the SDK would otherwise map the
      paths from, and whose ignored files it would embed whole.
    - A release names itself by its version alone. The SDK would add the commit to the
      version, but a release is built from the commit before the one its tag names, which
      records it, so a rebuild from the tag would name another.
    - Every time the MSI records is the time of the commit the release was built from
      (tools/release/msi.ps1), and so is each built file's, which the MSI is made from.
      Given a release's own commit, the one that records it, the time is its parent's.
      Velopack's zips give every entry one fixed date of their own, 1 January 1980.

    The SDK must be exactly the one global.json names, as CI installs it: global.json lets
    everyday builds roll forward to a newer SDK, and a newer compiler writes different
    assemblies. vpk is the one .config/dotnet-tools.json names.

.PARAMETER Version
    The version, without the tag's v: 1.2.0.

.PARAMETER Commit
    The commit to build: a hash, a branch or a tag. HEAD if not given.

.PARAMETER Out
    The folder to write to, emptied first: source\ has the copy of the commit, publish\
    the station, and release\ what a release publishes.

.PARAMETER AnySdk
    Builds with whichever SDK global.json selects, for a trial on a machine without the
    exact one. Its files will not match a release's.

.EXAMPLE
    git checkout v1.2.0; pwsh tools/release/build.ps1 -Version 1.2.0 -Out out/rebuild
    Rebuilds release 1.2.0 with the build the release itself ran, to compare with what it
    published.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Version,
    [string] $Commit = 'HEAD',
    [string] $Out = (Join-Path $PSScriptRoot '..' '..' 'out' 'release-build'),
    [switch] $AnySdk
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$PSNativeCommandUseErrorActionPreference = $true

$root = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path
$packId = 'Gumption'
if ($Version -notmatch '^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$') { throw "$Version is not a version: 1.2.0, without the tag's v" }

$sha = (git -C $root rev-parse --verify "$Commit^{commit}").Trim()

# The commit the files take their time from: the release's own commit records the release
# its parent built.
function Get-Recorded([string] $rev) {
    $props = git -C $root show "${rev}:Directory.Build.props" | Out-String
    if ($props -match '<ReleasedVersion>([^<]*)</ReleasedVersion>') { $Matches[1] } else { '' }
}
$built = $sha
if ((Get-Recorded $sha) -eq $Version -and (git -C $root rev-list --parents -n 1 $sha).Split(' ').Count -eq 2 -and (Get-Recorded "$sha^") -ne $Version) {
    $built = (git -C $root rev-parse "$sha^").Trim()
}
$time = [DateTimeOffset]::FromUnixTimeSeconds([long](git -C $root log -1 --format=%ct $built)).UtcDateTime

New-Item -ItemType Directory $Out -Force | Out-Null
$Out = (Resolve-Path $Out).Path
$source = Join-Path $Out 'source'
$publish = Join-Path $Out 'publish'
$release = Join-Path $Out 'release'
foreach ($d in $source, $publish, $release) {
    Remove-Item -Recurse -Force $d -ErrorAction SilentlyContinue
    New-Item -ItemType Directory $d | Out-Null
}

# The copy, with LF line ends as stored: core.eol would otherwise give text CRLF on Windows.
$tar = Join-Path $Out 'source.tar'
git -C $root -c core.autocrlf=false -c core.eol=lf archive --format=tar -o $tar $sha
& (Join-Path $env:SystemRoot 'System32' 'tar.exe') -xf $tar -C $source
Remove-Item $tar

Push-Location $source
try {
    $wanted = (Get-Content global.json -Raw | ConvertFrom-Json).sdk.version
    $sdk = (dotnet --version).Trim()
    if ($sdk -ne $wanted) {
        if (-not $AnySdk) { throw "This is SDK $sdk; a release is built by exactly $wanted, as global.json names it. Install that one, or pass -AnySdk for a trial whose files will not match a release's." }
        Write-Warning "Building with SDK $sdk, not ${wanted}: the files will not match a release's."
    }
    dotnet tool restore | Out-Null
    dotnet publish src/Gumption.Station -p:PublishProfile=station-win-x86 "-p:PublishDir=$publish\" `
        "-p:MinVerVersionOverride=$Version" -p:IncludeSourceRevisionInInformationalVersion=false `
        -p:ContinuousIntegrationBuild=true -p:EnableSourceControlManagerQueries=false -p:EnableSourceLink=false `
        -p:EmbedUntrackedSources=false -p:DeterministicSourcePaths=false "-p:PathMap=$source\=/_/" -nologo -v:q
    Get-ChildItem $publish -Recurse | ForEach-Object { $_.LastWriteTimeUtc = $time }

    # --icon is Setup's own icon, and the one Windows lists the installed program by;
    # Gumption.exe carries the same mark (D13).
    dotnet vpk pack -u $packId -v $Version -p $publish -e Gumption.exe -r win-x86 `
        --icon (Join-Path $source 'assets' 'mark' 'gumption.ico') `
        --msi --instLocation PerMachine -o $release
    & (Join-Path $source 'tools' 'release' 'msi.ps1') -Msi (Join-Path $release "$packId-win.msi") -PackId $packId -Version $Version -Time $time
    # vpk's list of what it just wrote, for its own upload command, in whatever order its
    # parallel steps finished. Nothing installed reads it, and a release uploads its files
    # itself, so it is not published and not kept.
    Remove-Item (Join-Path $release 'assets.win.json')

    # Gumption's licence and the notices of what ships with it go beside the files as well
    # as inside them. A copy taken from a release's page never sees the tree, and the MSI
    # holds the WiX Toolset's dialogs, whose licence asks that its notice go with them (D11).
    Copy-Item (Join-Path $publish 'LICENSE.txt'), (Join-Path $publish 'THIRD-PARTY-NOTICES.txt') $release
    Copy-Item (Join-Path $publish 'notices' '*') $release
}
finally { Pop-Location }

Write-Host "Gumption $Version from $($sha.Substring(0, 12)), its files at $($time.ToString('u')) (the time of $($built.Substring(0, 12))):"
Get-ChildItem $release -File | Sort-Object Name | ForEach-Object {
    [pscustomobject]@{ File = $_.Name; Bytes = $_.Length; SHA256 = (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant() }
} | Format-Table -AutoSize | Out-String -Width 200 | Write-Host
