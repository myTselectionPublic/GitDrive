param([string]$OutputDirectory = 'artifacts/win-x64', [switch]$SkipArchive)
$ErrorActionPreference = 'Stop'
& "$PSScriptRoot/build-age.ps1"
. "$PSScriptRoot/dotnet.ps1"
Push-Location "$PSScriptRoot/.."
try {
    if ((Test-Path -LiteralPath (Join-Path $OutputDirectory 'profiles.json')) -or (Test-Path -LiteralPath (Join-Path $OutputDirectory 'Files')) -or (Test-Path -LiteralPath (Join-Path $OutputDirectory 'GitDriveData')) -or (Test-Path -LiteralPath (Join-Path $OutputDirectory 'portable.txt'))) {
        throw 'Publish to a fresh directory. This one contains a portable profile or marker.'
    }
    $sdkExecutable = Get-GitDriveDotnet
    & $sdkExecutable publish src/GitDrive.Desktop --configuration Release --runtime win-x64 --self-contained true '-p:PublishSingleFile=true' '-p:EnableCompressionInSingleFile=true' '-p:IncludeNativeLibrariesForSelfExtract=true' '-p:RequireBundledTools=true' '-p:DebugType=None' --output $OutputDirectory
    if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }
    & "$PSScriptRoot/bundle-tools.ps1" -OutputDirectory $OutputDirectory
    $toolFolder = (Resolve-Path (Join-Path $OutputDirectory 'tools')).Path
    Copy-Item -LiteralPath .tools/age-licenses.txt -Destination $OutputDirectory
    Copy-Item -LiteralPath .tools/gitdrive-age.exe -Destination $toolFolder
    $inventory = foreach ($binary in Get-ChildItem -LiteralPath $toolFolder -File -Recurse) {
        [ordered]@{ path = $binary.FullName.Substring($toolFolder.Length + 1).Replace('\','/'); sha256 = (Get-FileHash -LiteralPath $binary.FullName -Algorithm SHA256).Hash }
    }
    $inventory | ConvertTo-Json -Compress | Set-Content -LiteralPath (Join-Path $OutputDirectory 'tools.sha256.json') -Encoding utf8
    Copy-Item -LiteralPath LICENSE -Destination (Join-Path $OutputDirectory 'LICENSE.txt')
    # Keep the illustrated README and its user guide usable offline. Source-only links point to GitHub.
    $source = 'https://github.com/myTselectionPublic/GitDrive/blob/main/'
    New-Item -ItemType Directory -Force -Path (Join-Path $OutputDirectory 'site/assets'),(Join-Path $OutputDirectory 'docs') | Out-Null
    foreach ($asset in 'gitdrive.svg','overview.png','performance.png','setup.png','safety.png','recovery.png','dashboard.png','dashboard-dark.png','capacity.png','storage.png','profiles.png','encryption.png','connection.png','sync-options.png','portability.png','schedule.png','diagnostics.png') {
        Copy-Item -LiteralPath "site/assets/$asset" -Destination (Join-Path $OutputDirectory "site/assets/$asset")
    }
    Copy-Item -LiteralPath CHANGELOG.md -Destination (Join-Path $OutputDirectory 'CHANGELOG.md')
    $readme = Get-Content -LiteralPath README.md -Raw -Encoding UTF8
    $readme = $readme.Replace('](LICENSE)', '](LICENSE.txt)').Replace('](docs/THIRD_PARTY.md)', '](THIRD-PARTY-NOTICES.md)')
    $readme = $readme -creplace '\]\((?=docs/(?!GUIDE\.md)|global\.json|src/)', ('](' + $source)
    Set-Content -LiteralPath (Join-Path $OutputDirectory 'README.md') -Value $readme -Encoding UTF8
    $guide = Get-Content -LiteralPath docs/GUIDE.md -Raw -Encoding UTF8
    $guide = $guide.Replace('](../LICENSE)', '](../LICENSE.txt)').Replace('](THIRD_PARTY.md)', '](../THIRD-PARTY-NOTICES.md)')
    $guide = $guide -creplace '\]\(\.\./(?=AGENTS\.md)', ('](' + $source)
    $guide = $guide -creplace '\]\((?=[A-Z_]+\.md\))', ('](' + $source + 'docs/')
    Set-Content -LiteralPath (Join-Path $OutputDirectory 'docs/GUIDE.md') -Value $guide -Encoding UTF8
    $sdkDirectory = Split-Path -Parent $sdkExecutable
    foreach ($notice in @('LICENSE.txt', 'ThirdPartyNotices.txt')) {
        $noticePath = Join-Path $sdkDirectory $notice
        if (Test-Path -LiteralPath $noticePath) { Copy-Item -LiteralPath $noticePath -Destination (Join-Path $OutputDirectory "DOTNET-$notice") }
    }
    Copy-Item -LiteralPath docs/THIRD_PARTY.md -Destination (Join-Path $OutputDirectory 'THIRD-PARTY-NOTICES.md')
    $outputRoot = (Get-Item -LiteralPath $OutputDirectory).FullName
    $version = ([xml](Get-Content -LiteralPath Directory.Build.props -Raw)).Project.PropertyGroup.Version
    if ($SkipArchive) {
        & "$PSScriptRoot/check-package-size.ps1" -PackageDirectory $outputRoot
    } else {
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $sizeReport = Join-Path (Split-Path -Parent $outputRoot) "GitDrive-$version-win-x64-sizes.csv"
        & "$PSScriptRoot/check-package-size.ps1" -PackageDirectory $outputRoot -ReportPath $sizeReport
        $archive = Join-Path (Split-Path -Parent $outputRoot) "GitDrive-$version-win-x64.zip"
        if (Test-Path -LiteralPath $archive) { Remove-Item -LiteralPath $archive -Force }
        [IO.Compression.ZipFile]::CreateFromDirectory($outputRoot, $archive, [IO.Compression.CompressionLevel]::Optimal, $false)
        Write-Output "Complete Windows package: $archive"
    }
    Write-Output "Portable build: $OutputDirectory/GitDrive.Desktop.exe"
} finally { Pop-Location }
