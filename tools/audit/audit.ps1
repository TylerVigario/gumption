<#
.SYNOPSIS
    Fails on every known vulnerability in the packages Gumption restores, and in the Python
    packages its test servers install, that set-aside.jsonc does not set aside, and on every
    entry there that is not a valid answer.

.DESCRIPTION
    CI's "Every known vulnerability is fixed or set aside", and the release's gate. README.md
    beside this script says why it works as it does.

    Restores the solution, then asks NuGet for every package each project restores, indirect
    ones included, that an advisory names, at any severity. Then it asks GitHub's advisory
    database, through gh, for every Python package the test servers pin (tools/test-servers),
    at the version pinned. Each advisory found needs an entry
    in set-aside.jsonc: the advisory, why the code it affects is not reached in Gumption, and a
    date at most three months out. An entry whose date has passed fails, whether or not the
    advisory is still found.

    Exits 0 when every advisory found is set aside by a valid entry and every entry is valid;
    1 otherwise, naming each advisory.

.PARAMETER Report
    A report written by `dotnet list package --vulnerable --include-transitive --format json`,
    read instead of restoring and asking NuGet. For proving the script.

.PARAMETER Requirements
    The pip requirements files whose pins are read: the test servers' when not given.

.PARAMETER PythonReport
    What `gh api advisories` answered for those pins, one advisory a line as this script asks
    for them, read instead of asking. For proving the script.

.PARAMETER Today
    The date the entries are judged by, as yyyy-MM-dd. Today in UTC when not given. For
    proving the script.

.EXAMPLE
    pwsh tools/audit/audit.ps1
#>
[CmdletBinding()]
param(
    [string] $Solution = (Join-Path $PSScriptRoot '../../Gumption.slnx'),
    [string] $SetAside = (Join-Path $PSScriptRoot 'set-aside.jsonc'),
    [string] $Report,
    [string[]] $Requirements = @(
        (Join-Path $PSScriptRoot '../test-servers/requirements.txt'),
        (Join-Path $PSScriptRoot '../test-servers/build.txt')),
    [string] $PythonReport,
    [string] $Today
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$script:failed = $false
function Write-Failure([string] $Message) {
    Write-Output "::error::$Message"
    $script:failed = $true
}

# A property's value as a list, empty when it is missing or null. @() around a call collects
# what it writes; a missing value writes nothing, where returning $null would make a list of one.
function Get-List($Object, [string] $Name) {
    $property = $Object.PSObject.Properties[$Name]
    if ($property -and $null -ne $property.Value) { $property.Value }
}

function Get-Text($Object, [string] $Name) {
    $property = $Object.PSObject.Properties[$Name]
    if ($property -and $null -ne $property.Value) { [string] $property.Value } else { '' }
}

function ConvertTo-Date([string] $Text) {
    $date = [datetime]::MinValue
    $parsed = [datetime]::TryParseExact($Text, 'yyyy-MM-dd', [Globalization.CultureInfo]::InvariantCulture,
        [Globalization.DateTimeStyles]::None, [ref] $date)
    if ($parsed) { $date } else { $null }
}

$now = if ($Today) { ConvertTo-Date $Today } else { [datetime]::UtcNow.Date }
if ($null -eq $now) { throw "-Today is a date written yyyy-MM-dd, not '$Today'." }
$latest = $now.AddMonths(3)
$file = 'tools/audit/set-aside.jsonc'

# What NuGet finds. Restored first: the report reads what restore wrote. A known vulnerability is
# a warning at restore (Directory.Build.props), so restore fails only where it cannot restore,
# or cannot read the advisories.
if ($Report) {
    $json = Get-Content -Raw -LiteralPath $Report
} else {
    dotnet restore $Solution
    if ($LASTEXITCODE) {
        Write-Failure "dotnet restore failed, so no package was checked. Its output above says why."
        exit 1
    }
    $json = dotnet list $Solution package --vulnerable --include-transitive --format json | Out-String
}
$data = $json | ConvertFrom-Json

foreach ($problem in @(Get-List $data 'problems')) {
    Write-Failure "dotnet list package: $(Get-Text $problem 'text')"
}
$projects = @(Get-List $data 'projects')
if ($projects.Count -eq 0) {
    Write-Failure 'dotnet list package reported no project, so no package was checked.'
}

# Each advisory found, with every package and project it is found in.
$found = [ordered]@{}
foreach ($project in $projects) {
    $name = [IO.Path]::GetFileNameWithoutExtension((Get-Text $project 'path'))
    foreach ($problem in @(Get-List $project 'problems')) {
        Write-Failure "dotnet list package, ${name}: $(Get-Text $problem 'text')"
    }
    foreach ($framework in @(Get-List $project 'frameworks')) {
        foreach ($kind in 'topLevelPackages', 'transitivePackages') {
            $how = if ($kind -eq 'topLevelPackages') { 'direct' } else { 'indirect' }
            foreach ($package in @(Get-List $framework $kind)) {
                $where = "$(Get-Text $package 'id') $(Get-Text $package 'resolvedVersion') ($how, in $name)"
                foreach ($vulnerability in @(Get-List $package 'vulnerabilities')) {
                    $advisory = Get-Text $vulnerability 'advisoryurl'
                    if (-not $found.Contains($advisory)) {
                        $found[$advisory] = [pscustomobject]@{
                            Severity = (Get-Text $vulnerability 'severity').ToLowerInvariant()
                            Where    = [Collections.Generic.SortedSet[string]]::new([StringComparer]::Ordinal)
                        }
                    }
                    [void] $found[$advisory].Where.Add($where)
                }
            }
        }
    }
}

# The test servers' Python packages, which CI installs to run RealServerTests. pip writes no
# report of the advisories against what it installs, as NuGet does, so GitHub's advisory
# database, the one NuGet's report reads, is asked for each version pinned, all in one request.
$pins = @(foreach ($list in $Requirements) {
    foreach ($line in Get-Content -LiteralPath $list) {
        if ($line -match '^([A-Za-z0-9][A-Za-z0-9._-]*)==([^\s;\\]+)') {
            [pscustomobject]@{
                Name    = $Matches[1].ToLowerInvariant() -replace '[-_.]+', '-'
                Version = $Matches[2]
                File    = Split-Path -Leaf $list
            }
        }
    }
})
if ($pins.Count -eq 0) {
    Write-Failure "No package is pinned in $($Requirements -join ', '), so no Python package was checked."
}
$advisories = @()
if ($PythonReport) {
    $advisories = Get-Content -LiteralPath $PythonReport
} elseif ($pins.Count) {
    $affects = ($pins | ForEach-Object { "$($_.Name)@$($_.Version)" }) -join ','
    $answer = gh api -X GET advisories --paginate -f ecosystem=pip -f "affects=$affects" -f per_page=100 `
        -q '.[] | {advisory: .html_url, severity: .severity, packages: [.vulnerabilities[].package.name]} | tojson'
    if ($LASTEXITCODE) {
        # What gh wrote then is GitHub's error, not advisories.
        Write-Failure "GitHub's advisory database could not be asked about the test servers' packages, so none was checked; gh says why above. It needs gh signed in, or GH_TOKEN set, as CI sets it."
    } else {
        $advisories = $answer
    }
}
foreach ($line in @($advisories | Where-Object { $_ })) {
    $advisory = $line | ConvertFrom-Json
    $url = Get-Text $advisory 'advisory'
    foreach ($name in @(Get-List $advisory 'packages')) {
        foreach ($pin in @($pins | Where-Object Name -EQ ($name.ToLowerInvariant() -replace '[-_.]+', '-'))) {
            if (-not $found.Contains($url)) {
                $found[$url] = [pscustomobject]@{
                    Severity = (Get-Text $advisory 'severity').ToLowerInvariant()
                    Where    = [Collections.Generic.SortedSet[string]]::new([StringComparer]::Ordinal)
                }
            }
            [void] $found[$url].Where.Add("$($pin.Name) $($pin.Version) (test servers, in $($pin.File))")
        }
    }
}

# The entries, each judged on its own, whether or not its advisory is found.
$entries = @(Get-List (Get-Content -Raw -LiteralPath $SetAside | ConvertFrom-Json) 'setAside')
$answered = @{}
foreach ($entry in $entries) {
    $advisory = Get-Text $entry 'advisory'
    $reason = (Get-Text $entry 'reason').Trim()
    $until = Get-Text $entry 'until'
    $date = ConvertTo-Date $until
    $present = $found.Contains($advisory)

    if ($advisory -cnotmatch '^https://github\.com/advisories/GHSA(-[0-9a-z]{4}){3}$') {
        Write-Failure "An entry in $file names '$advisory', which is not a GitHub advisory's address (https://github.com/advisories/GHSA-xxxx-xxxx-xxxx), the form NuGet reports."
        continue
    }
    if ($answered.Contains($advisory)) {
        Write-Failure "$advisory is set aside twice in $file. One entry, one reason."
        continue
    }
    $answered[$advisory] = $null
    if (-not $reason) {
        Write-Failure "$advisory is set aside in $file with no reason. Say why the code it affects is not reached in Gumption."
    }
    if ($null -eq $date) {
        Write-Failure "$advisory is set aside in $file until '$until', which is not a date written yyyy-MM-dd."
    } elseif ($date -lt $now) {
        if ($present) {
            Write-Failure "$advisory was set aside until $until, which has passed. Read it again: update the package, or write why the code it affects is still not reached, with a new date."
        } else {
            Write-Failure "$advisory was set aside until $until, which has passed, and no package Gumption restores or installs is affected by it now: remove the entry."
        }
    } elseif ($date -gt $latest) {
        Write-Failure "$advisory is set aside until $until, more than three months out. The latest an entry written today may give is $($latest.ToString('yyyy-MM-dd'))."
    } elseif ($reason) {
        $answered[$advisory] = $entry
    }
    if (-not $present -and $null -ne $answered[$advisory]) {
        Write-Output "::warning::$advisory is set aside in $file, and no package Gumption restores or installs is affected by it now: remove the entry."
    }
}

# Each advisory found: set aside, or not answered.
foreach ($advisory in $found.Keys) {
    $finding = $found[$advisory]
    $where = $finding.Where -join '; '
    if (-not $answered.Contains($advisory)) {
        Write-Failure "$advisory, $($finding.Severity) severity, in $where. Not answered: update the package to a version the advisory does not name, or set it aside in $file with why the code it affects is not reached in Gumption and a date at most three months out."
    } elseif ($null -ne $answered[$advisory]) {
        $entry = $answered[$advisory]
        Write-Output "Set aside until $(Get-Text $entry 'until'): $advisory, $($finding.Severity) severity, in $where. $((Get-Text $entry 'reason').Trim())"
    }
}

if ($script:failed) { exit 1 }
$checked = "the packages the $($projects.Count) projects restore and the test servers' $($pins.Count) Python packages"
if ($found.Count -eq 0) {
    Write-Output "No known vulnerability in $checked."
} else {
    Write-Output "Every known vulnerability in $checked is set aside, each until a date."
}
