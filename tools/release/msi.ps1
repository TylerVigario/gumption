<#
.SYNOPSIS
    Makes an MSI that vpk built the same, byte for byte, every time it is built from the
    same files at the same version.

.DESCRIPTION
    Built twice from one folder, Velopack's MSI differs in four places. This sets each from
    what the build is given instead, so a rebuild from a release's tag matches the MSI the
    release published (D11):

    1. Its ProductCode and its package code, random GUIDs, become GUIDs made from the
       package's ID and version. A new version still gets new codes, which is what
       Windows Installer needs to replace an older version.
    2. Its summary information's creation and save times become the given time.
    3. The time Windows stamps on the file's root storage when it saves it becomes the
       given time.
    4. The time of every file in its embedded cabinets becomes the given time. vpk takes
       them from the folder it packs, and writes three files of its own at the moment it
       packs.

    Velopack's issue 1219 (github.com/velopack/velopack/issues/1219) asks vpk to do this
    itself; once it does, this script goes.

    Steps 1 and 2 go through Windows Installer's own interface. Steps 3 and 4 change bytes
    in place, in the compound file the MSI is, which leaves its size and everything else
    as they were.

.PARAMETER Msi
    The MSI to change in place.

.PARAMETER PackId
    The package's ID, as given to vpk's -u.

.PARAMETER Version
    The version, as given to vpk's -v.

.PARAMETER Time
    The time to give everything that records one: the release's time.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Msi,
    [Parameter(Mandatory)] [string] $PackId,
    [Parameter(Mandatory)] [string] $Version,
    [Parameter(Mandatory)] [datetime] $Time
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$Msi = (Resolve-Path $Msi).Path
$utc = [datetime]::SpecifyKind($Time.ToUniversalTime(), [DateTimeKind]::Utc)

# A GUID made from text, in the form Windows Installer writes: braces and capitals.
function New-NamedGuid([string] $text) {
    $bytes = [Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($text))[0..15]
    $bytes[7] = ($bytes[7] -band 0x0F) -bor 0x50   # a name-based GUID
    $bytes[8] = ($bytes[8] -band 0x3F) -bor 0x80   # RFC 4122's variant
    '{' + ([guid]::new([byte[]]$bytes)).ToString().ToUpperInvariant() + '}'
}
$productCode = New-NamedGuid "${PackId}:${Version}:ProductCode"
$packageCode = New-NamedGuid "${PackId}:${Version}:PackageCode"

# 1 and 2, through Windows Installer.
function Invoke-Com($target, [string] $name, [Reflection.BindingFlags] $kind, [object[]] $arguments) {
    $target.GetType().InvokeMember($name, $kind, $null, $target, $arguments)
}
$installer = New-Object -ComObject WindowsInstaller.Installer
$database = $view = $summary = $null
try {
    $database = Invoke-Com $installer 'OpenDatabase' InvokeMethod @($Msi, 1)   # msiOpenDatabaseModeTransact
    $view = Invoke-Com $database 'OpenView' InvokeMethod @("UPDATE ``Property`` SET ``Value`` = '$productCode' WHERE ``Property`` = 'ProductCode'")
    [void] (Invoke-Com $view 'Execute' InvokeMethod $null)
    [void] (Invoke-Com $view 'Close' InvokeMethod $null)
    $summary = Invoke-Com $database 'SummaryInformation' GetProperty @([int]4)
    $local = $utc.ToLocalTime()   # the interface takes local time, and stores it as UTC
    Invoke-Com $summary 'Property' SetProperty @([int]9, $packageCode)   # PID_REVNUMBER: the package code
    Invoke-Com $summary 'Property' SetProperty @([int]12, $local)        # PID_CREATE_DTM
    Invoke-Com $summary 'Property' SetProperty @([int]13, $local)        # PID_LASTSAVE_DTM
    [void] (Invoke-Com $summary 'Persist' InvokeMethod $null)
    [void] (Invoke-Com $database 'Commit' InvokeMethod $null)
}
finally {
    foreach ($o in @($view, $summary, $database, $installer)) {
        if ($null -ne $o) { [void] [Runtime.InteropServices.Marshal]::FinalReleaseComObject($o) }
    }
    [GC]::Collect(); [GC]::WaitForPendingFinalizers()
}

# 3 and 4, in the compound file's bytes.
$file = [IO.File]::ReadAllBytes($Msi)
if ([BitConverter]::ToString($file, 0, 8) -ne 'D0-CF-11-E0-A1-B1-1A-E1') { throw "$Msi is not a compound file" }
$sectorSize = 1 -shl [BitConverter]::ToUInt16($file, 30)
$miniCutoff = [BitConverter]::ToUInt32($file, 56)
# From 0xFFFFFFFA up, a sector number marks the end of a chain or a sector's kind. Written in
# decimal, since PowerShell reads 0xFFFFFFFA as a negative 32-bit number.
$special = [uint32] 4294967290
function Get-SectorOffset([uint32] $sector) { ([int64]$sector + 1) * $sectorSize }

# The allocation table, from the sectors the header and the DIFAT chain list.
$fatSectors = [Collections.Generic.List[uint32]]::new()
for ($i = 0; $i -lt 109; $i++) { $s = [BitConverter]::ToUInt32($file, 76 + 4 * $i); if ($s -lt $special) { $fatSectors.Add($s) } }
$difat = [BitConverter]::ToUInt32($file, 68)
while ($difat -lt $special) {
    $at = Get-SectorOffset $difat
    for ($i = 0; $i -lt $sectorSize / 4 - 1; $i++) { $s = [BitConverter]::ToUInt32($file, $at + 4 * $i); if ($s -lt $special) { $fatSectors.Add($s) } }
    $difat = [BitConverter]::ToUInt32($file, $at + $sectorSize - 4)
}
$perSector = $sectorSize / 4
$fat = [uint32[]]::new($fatSectors.Count * $perSector)
for ($f = 0; $f -lt $fatSectors.Count; $f++) {
    [Buffer]::BlockCopy($file, (Get-SectorOffset $fatSectors[$f]), $fat, $f * $sectorSize, $sectorSize)
}
function Get-Chain([uint32] $start) {
    $chain = [Collections.Generic.List[uint32]]::new()
    for ($s = $start; $s -lt $special; $s = $fat[$s]) { $chain.Add($s); if ($chain.Count -gt $fat.Length) { throw 'a sector chain loops' } }
    , $chain.ToArray()
}

$filetime = [BitConverter]::GetBytes($utc.ToFileTimeUtc())
$dosDate = [uint16]((($utc.Year - 1980) -shl 9) -bor ($utc.Month -shl 5) -bor $utc.Day)
$dosTime = [uint16](($utc.Hour -shl 11) -bor ($utc.Minute -shl 5) -bor [int][math]::Floor($utc.Second / 2))

$directory = Get-Chain ([BitConverter]::ToUInt32($file, 48))
$entriesPerSector = $sectorSize / 128
$cabinets = 0; $cabinetFiles = 0
for ($e = 0; $e -lt $directory.Length * $entriesPerSector; $e++) {
    $at = (Get-SectorOffset $directory[[math]::Floor($e / $entriesPerSector)]) + 128 * ($e % $entriesPerSector)
    $type = $file[$at + 66]
    if ($type -eq 5) {
        # The root storage: Windows stamps its modified time when it saves the file.
        [Array]::Copy($filetime, 0, $file, $at + 108, 8)
        continue
    }
    if ($type -ne 2) { continue }
    $size = [BitConverter]::ToUInt64($file, $at + 120)
    if ($size -lt $miniCutoff) { continue }   # a cabinet is never that small
    $chain = Get-Chain ([BitConverter]::ToUInt32($file, $at + 116))
    # A byte of the stream, by its place in the stream.
    $offsetOf = { param([int64] $n) (Get-SectorOffset $chain[[math]::Floor($n / $sectorSize)]) + ($n % $sectorSize) }
    $first = & $offsetOf 0
    if ([Text.Encoding]::ASCII.GetString($file, $first, 4) -ne 'MSCF') { continue }

    # A cabinet: CFHEADER names where its CFFILE entries start, and how many there are.
    # (A byte shifted in PowerShell stays a byte, so each is made an int first.)
    $read16 = { param([int64] $n) [uint16]([int]$file[(& $offsetOf $n)] -bor ([int]$file[(& $offsetOf ($n + 1))] -shl 8)) }
    $read32 = { param([int64] $n) [uint32](& $read16 $n) -bor ([uint32](& $read16 ($n + 2)) -shl 16) }
    $write16 = { param([int64] $n, [uint16] $v) $file[(& $offsetOf $n)] = [byte]($v -band 0xFF); $file[(& $offsetOf ($n + 1))] = [byte]($v -shr 8) }
    if ((& $read16 30) -band 4) { throw "$Msi has a cabinet with reserved fields, which vpk has not written before (D11)" }
    $entry = [int64](& $read32 16)   # coffFiles
    $count = & $read16 28              # cFiles
    $data = [int64](& $read32 36)      # the first CFFOLDER's coffCabStart: the data, after the files
    for ($i = 0; $i -lt $count; $i++) {
        # CFFILE: cbFile(4) uoffFolderStart(4) iFolder(2) date(2) time(2) attribs(2) szName
        & $write16 ($entry + 10) $dosDate
        & $write16 ($entry + 12) $dosTime
        $n = $entry + 16
        while ($file[(& $offsetOf $n)] -ne 0) { $n++ }
        $entry = $n + 1
    }
    if ($entry -ne $data) { throw "$Msi's cabinet was misread: its $count files end at $entry, not at $data where its data starts" }
    $cabinets++; $cabinetFiles += $count
}
if ($cabinets -eq 0) { throw "$Msi has no embedded cabinet: vpk has changed how it builds its MSI (D11)" }
[IO.File]::WriteAllBytes($Msi, $file)
Write-Host "$([IO.Path]::GetFileName($Msi)): ProductCode $productCode, package code $packageCode, $cabinetFiles files in $cabinets cabinets, all at $($utc.ToString('u'))."
