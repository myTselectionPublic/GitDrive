$ErrorActionPreference = 'Stop'
& "$PSScriptRoot/build-age.ps1"
. "$PSScriptRoot/dotnet.ps1"
Push-Location "$PSScriptRoot/.."
try {
    & (Get-GitDriveDotnet) run --project tests/GitDrive.Tests --configuration Release
    if ($LASTEXITCODE -ne 0) { throw 'Validation failed.' }
} finally { Pop-Location }
