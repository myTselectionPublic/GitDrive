$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/dotnet.ps1"
Push-Location "$PSScriptRoot/.."
try {
    $sdkExecutable = Get-GitDriveDotnet
    & $sdkExecutable publish src/GitDrive.Desktop --configuration Release --runtime win-x64 --self-contained true '-p:PublishSingleFile=true' '-p:IncludeNativeLibrariesForSelfExtract=true' '-p:DebugType=None' --output artifacts/win-x64
    if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }
    Copy-Item -LiteralPath LICENSE -Destination artifacts/win-x64/LICENSE.txt
    Copy-Item -LiteralPath README.md -Destination artifacts/win-x64/README.md
    $sdkDirectory = Split-Path -Parent $sdkExecutable
    foreach ($notice in @('LICENSE.txt', 'ThirdPartyNotices.txt')) {
        $noticePath = Join-Path $sdkDirectory $notice
        if (Test-Path -LiteralPath $noticePath) { Copy-Item -LiteralPath $noticePath -Destination "artifacts/win-x64/DOTNET-$notice" }
    }
    Write-Output 'Portable build: artifacts/win-x64/GitDrive.Desktop.exe'
} finally { Pop-Location }
