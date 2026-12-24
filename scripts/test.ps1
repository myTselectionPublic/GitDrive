param([string]$Filter)
$ErrorActionPreference = 'Stop'
& "$PSScriptRoot/test-package-size.ps1"
& "$PSScriptRoot/build-age.ps1"
. "$PSScriptRoot/dotnet.ps1"
Push-Location "$PSScriptRoot/.."
try {
    $compiler = "$PWD/.tools/go1275/go/bin/go.exe"
    if (!(Test-Path $compiler)) { $compiler = (Get-Command go -ErrorAction Stop).Source }
    $env:GITDRIVE_RECOVERY_TEST = "$PWD/.tools/recovery-test.exe"
    & $compiler -C src/agebridge test -mod=readonly -c -o $env:GITDRIVE_RECOVERY_TEST .
    if ($LASTEXITCODE) { throw 'Go recovery tests did not compile.' }
    $selection = @()
    if ($Filter) { $selection = @('--', $Filter) }
    & (Get-GitDriveDotnet) run --project tests/GitDrive.Tests --configuration Release @selection
    if ($LASTEXITCODE -ne 0) { throw 'Validation failed.' }
} finally { Remove-Item Env:GITDRIVE_RECOVERY_TEST -ErrorAction SilentlyContinue; Pop-Location }
