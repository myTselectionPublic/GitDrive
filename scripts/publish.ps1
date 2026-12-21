param([string]$OutputDirectory = 'artifacts/win-x64')
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/dotnet.ps1"
Push-Location "$PSScriptRoot/.."
try {
    $sdkExecutable = Get-GitDriveDotnet
    & $sdkExecutable publish src/GitDrive.Desktop --configuration Release --runtime win-x64 --self-contained true '-p:PublishSingleFile=true' '-p:IncludeNativeLibrariesForSelfExtract=true' '-p:DebugType=None' --output $OutputDirectory
    if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }
    Copy-Item -LiteralPath LICENSE -Destination (Join-Path $OutputDirectory 'LICENSE.txt')
    Copy-Item -LiteralPath README.md -Destination (Join-Path $OutputDirectory 'README.md')
    $sdkDirectory = Split-Path -Parent $sdkExecutable
    foreach ($notice in @('LICENSE.txt', 'ThirdPartyNotices.txt')) {
        $noticePath = Join-Path $sdkDirectory $notice
        if (Test-Path -LiteralPath $noticePath) { Copy-Item -LiteralPath $noticePath -Destination (Join-Path $OutputDirectory "DOTNET-$notice") }
    }
    Write-Output "Portable build: $OutputDirectory/GitDrive.Desktop.exe"
} finally { Pop-Location }
