<#
.SYNOPSIS
    Installs the test servers and starts them, for RealServerTests: FTP, SFTP, WebDAV and S3,
    on this computer only.

.DESCRIPTION
    Makes a Python environment in <Folder>\venv and installs build.txt, then requirements.txt,
    each package at the version written there and held to its hashes. Every package is
    installed as a built wheel, so no package's own install code runs, except pyftpdlib, which
    comes only as source: it is built with build.txt's setuptools, and pip fetches nothing else
    to build it. Then it starts serve.py on <Folder>\servers, waits until it has written its
    list of servers, and returns the list's path and the servers' process.

    The servers run until that process is stopped. README.md beside this script says how CI
    and a developer use it.

.PARAMETER Folder
    A folder of its own, not there yet or empty, for the environment, the servers' files and
    their log.

.PARAMETER Python
    The Python to make the environment with: python on the path when not given. It must be
    the version .python-version names, which requirements.txt was resolved for.

.PARAMETER TimeoutSeconds
    How long to wait for the servers to start.

.EXAMPLE
    $servers = & tools/test-servers/start.ps1 -Folder out/test-servers
    $env:GUMPTION_TEST_REMOTES = $servers.Remotes
    dotnet test --project tests/Gumption.Core.Tests --filter-class '*RealServerTests'
    Stop-Process -Id $servers.Process.Id
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Folder,
    [string] $Python = 'python',
    [int] $TimeoutSeconds = 60
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$Folder = [IO.Path]::GetFullPath($Folder)
if ((Test-Path -LiteralPath $Folder) -and (Get-ChildItem -LiteralPath $Folder -Force | Select-Object -First 1)) {
    throw "$Folder is not empty: give a folder of its own, made new for each run."
}
$null = New-Item -ItemType Directory -Force -Path $Folder

$wanted = (Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot '.python-version')).Trim()
$version = (& $Python -c 'import sys; print(f"{sys.version_info[0]}.{sys.version_info[1]}")' | Out-String).Trim()
if ($LASTEXITCODE) { throw "$Python could not be run." }
if ($version -ne $wanted) {
    throw "$Python is Python $version, not $wanted, which .python-version names: requirements.txt was resolved for $wanted, and another can need other packages. Give -Python the path of a Python $wanted."
}

# What pip and the servers print goes to the host, not into what this script returns, where a
# caller that keeps the result would lose it.
$venv = Join-Path $Folder 'venv'
& $Python -m venv $venv | Out-Host
if ($LASTEXITCODE) { throw "No Python environment could be made in $venv." }
$py = Join-Path $venv 'Scripts/python.exe'
$pip = @('-m', 'pip', 'install', '--disable-pip-version-check', '--no-input', '--require-hashes', '--only-binary', ':all:')
& $py @pip -r (Join-Path $PSScriptRoot 'build.txt') | Out-Host
if ($LASTEXITCODE) { throw 'build.txt could not be installed. pip says why above.' }
& $py @pip --no-binary pyftpdlib --no-build-isolation -r (Join-Path $PSScriptRoot 'requirements.txt') | Out-Host
if ($LASTEXITCODE) { throw 'requirements.txt could not be installed. pip says why above.' }

$servers = Join-Path $Folder 'servers'
$log = Join-Path $Folder 'serve.log'
$serve = Join-Path $PSScriptRoot 'serve.py'
# serve.py writes its log itself: Start-Process would redirect it, but then the servers inherit
# this script's own output as well. GitHub's runner waits five seconds after a step for its
# output to close, then kills every process the step started, and the servers with them.
$process = Start-Process -FilePath $py -ArgumentList @('-I', "`"$serve`"", "`"$servers`"", "`"$log`"") `
    -WindowStyle Hidden -PassThru
$remotes = Join-Path $servers 'remotes.json'
$deadline = [DateTime]::UtcNow.AddSeconds($TimeoutSeconds)
while (-not (Test-Path -LiteralPath $remotes)) {
    if ($process.HasExited -or [DateTime]::UtcNow -gt $deadline) {
        $why = if ($process.HasExited) { "stopped, with exit code $($process.ExitCode)" } else { "did not start within $TimeoutSeconds seconds" }
        if (-not $process.HasExited) { Stop-Process -Id $process.Id }
        Get-Content -LiteralPath $log -ErrorAction SilentlyContinue | Select-Object -Last 40 | Out-Host
        throw "The test servers $why. The end of their log is above."
    }
    Start-Sleep -Milliseconds 250
}

foreach ($server in Get-Content -Raw -LiteralPath $remotes | ConvertFrom-Json) {
    Write-Host "Serving $($server.location)"
}
[pscustomobject]@{ Remotes = $remotes; Process = $process }
