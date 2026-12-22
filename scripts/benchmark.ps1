param(
    [ValidateRange(1,200000)][int]$Files = 1000,
    [ValidateRange(1,10)][int]$Profiles = 1,
    [ValidateRange(0,200000)][int]$Rename = 0,
    [ValidateRange(0,5000)][int]$LargeMB = 0
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/dotnet.ps1"
if ($Rename -gt $Files) { throw 'Rename count exceeds file count.' }
$space = $Profiles * (5L * $LargeMB * 1000000 + 10000L * $Files) + 500000000
if ((Get-Location).Drive.Free -lt $space) { throw 'Insufficient space on benchmark volume.' }
& (Get-GitDriveDotnet) run --project "$PSScriptRoot/../tests/GitDrive.Tests" -c Release -- --benchmark $Files $Profiles $Rename $LargeMB
if ($LASTEXITCODE) { throw 'Benchmark failed.' }
