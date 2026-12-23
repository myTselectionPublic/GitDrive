param([ValidateSet('Debug', 'Release')][string]$Configuration = 'Release')
$ErrorActionPreference = 'Stop'
& "$PSScriptRoot/build-age.ps1"
. "$PSScriptRoot/dotnet.ps1"
Push-Location "$PSScriptRoot/.."
try {
    & (Get-GitDriveDotnet) build GitDrive.sln --configuration $Configuration
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
} finally { Pop-Location }
