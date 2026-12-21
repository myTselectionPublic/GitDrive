param([string]$OutputDirectory = 'artifacts/win-x64', [switch]$SkipArchive)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/dotnet.ps1"
Push-Location "$PSScriptRoot/.."
try {
    if ((Test-Path -LiteralPath (Join-Path $OutputDirectory 'GitDriveData')) -or (Test-Path -LiteralPath (Join-Path $OutputDirectory 'portable.txt'))) {
        throw 'Publish to a fresh directory. This one contains a portable profile or marker.'
    }
    $sdkExecutable = Get-GitDriveDotnet
    & $sdkExecutable publish src/GitDrive.Desktop --configuration Release --runtime win-x64 --self-contained true '-p:PublishSingleFile=true' '-p:IncludeNativeLibrariesForSelfExtract=true' '-p:RequireBundledTools=true' '-p:DebugType=None' --output $OutputDirectory
    if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }
    & "$PSScriptRoot/bundle-tools.ps1" -OutputDirectory $OutputDirectory
    Copy-Item -LiteralPath LICENSE -Destination (Join-Path $OutputDirectory 'LICENSE.txt')
    Copy-Item -LiteralPath README.md -Destination (Join-Path $OutputDirectory 'README.md')
    $sdkDirectory = Split-Path -Parent $sdkExecutable
    foreach ($notice in @('LICENSE.txt', 'ThirdPartyNotices.txt')) {
        $noticePath = Join-Path $sdkDirectory $notice
        if (Test-Path -LiteralPath $noticePath) { Copy-Item -LiteralPath $noticePath -Destination (Join-Path $OutputDirectory "DOTNET-$notice") }
    }
    Copy-Item -LiteralPath docs/THIRD_PARTY.md -Destination (Join-Path $OutputDirectory 'THIRD-PARTY-NOTICES.md')
    if (-not $SkipArchive) {
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $outputRoot = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\', '/')
        $version = ([xml](Get-Content -LiteralPath Directory.Build.props -Raw)).Project.PropertyGroup.Version
        $archive = Join-Path (Split-Path -Parent $outputRoot) "GitDrive-$version-win-x64.zip"
        if (Test-Path -LiteralPath $archive) { Remove-Item -LiteralPath $archive -Force }
        [IO.Compression.ZipFile]::CreateFromDirectory($outputRoot, $archive, [IO.Compression.CompressionLevel]::Optimal, $false)
        Write-Output "Complete Windows package: $archive"
    }
    Write-Output "Portable build: $OutputDirectory/GitDrive.Desktop.exe"
} finally { Pop-Location }
