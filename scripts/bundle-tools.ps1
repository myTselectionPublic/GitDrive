param(
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [string]$DownloadDirectory = "$PSScriptRoot/../.tools/tool-downloads"
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$workspaceRoot = [IO.Path]::GetFullPath("$PSScriptRoot/..").TrimEnd('\', '/')
$outputRoot = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\', '/')
$downloadRoot = [IO.Path]::GetFullPath($DownloadDirectory)
$toolsRoot = Join-Path $outputRoot 'tools'
$stagingParent = Join-Path $workspaceRoot '.tools/toolchains'
$stagingRoot = Join-Path $stagingParent ([Guid]::NewGuid().ToString('N'))
$manifestPath = Join-Path $PSScriptRoot 'tools-win-x64.json'
$manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json

function Assert-Contained([string]$Candidate, [string]$Parent, [bool]$CheckParents = $true) {
    $target = [IO.Path]::GetFullPath($Candidate)
    $prefix = [IO.Path]::GetFullPath($Parent).TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
    if (-not $target.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) { throw "Tool path escapes its intended directory: $target" }
    if (-not $CheckParents) { return }
    $cursor = $target
    while ($cursor) {
        if (Test-Path -LiteralPath $cursor) {
            if ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Linked tool paths are not supported: $cursor" }
        }
        $cursor = Split-Path -Parent $cursor
    }
}
function Remove-OwnedTree([string]$Target, [string]$Parent) {
    Assert-Contained $Target $Parent
    if (-not (Test-Path -LiteralPath $Target)) { return }
    foreach ($entry in Get-ChildItem -LiteralPath $Target -Recurse -Force) {
        if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Refusing to remove a linked tool entry: $($entry.FullName)" }
    }
    Remove-Item -LiteralPath $Target -Recurse -Force
}

Assert-Contained $toolsRoot $outputRoot
Assert-Contained $stagingRoot $stagingParent
New-Item -ItemType Directory -Force -Path $downloadRoot,$stagingRoot | Out-Null
try {
    foreach ($component in $manifest.components) {
        if ($component.id -notin @('git', 'gh', 'glab') -or $component.sha256 -notmatch '^[a-f0-9]{64}$') { throw 'Invalid pinned tool manifest.' }
        $archivePath = Join-Path $downloadRoot ($component.id + '-' + $component.version + '.zip')
        Assert-Contained $archivePath $downloadRoot
        if (-not (Test-Path -LiteralPath $archivePath)) {
            $partial = $archivePath + '.' + [Guid]::NewGuid().ToString('N') + '.download'
            Write-Output "Downloading $($component.name) $($component.version)..."
            try {
                Invoke-WebRequest -UseBasicParsing -Uri $component.url -OutFile $partial
                if ((Get-FileHash -LiteralPath $partial -Algorithm SHA256).Hash -ne $component.sha256) { throw "Checksum mismatch for $($component.id)." }
                Move-Item -LiteralPath $partial -Destination $archivePath
            } finally { if (Test-Path -LiteralPath $partial) { Remove-Item -LiteralPath $partial -Force } }
        }
        if ((Get-FileHash -LiteralPath $archivePath -Algorithm SHA256).Hash -ne $component.sha256) { throw "Checksum mismatch for cached $($component.id). No tool was extracted or run from this archive." }
        $destination = Join-Path $stagingRoot $component.id
        Assert-Contained $destination $stagingRoot
        $zip = [IO.Compression.ZipFile]::OpenRead($archivePath)
        try {
            foreach ($entry in $zip.Entries) {
                $entryPath = Join-Path $destination ($entry.FullName.Replace('/', [IO.Path]::DirectorySeparatorChar))
                # The destination is a new, checked private directory; archive links are rejected below.
                Assert-Contained $entryPath $destination $false
                if (($entry.ExternalAttributes -shr 16 -band 0xF000) -eq 0xA000) { throw 'Linked archive entries are unsupported.' }
            }
        } finally { $zip.Dispose() }
        [IO.Compression.ZipFile]::ExtractToDirectory($archivePath, $destination)
        if (-not (Test-Path -LiteralPath (Join-Path $stagingRoot $component.executable)) -or -not (Test-Path -LiteralPath (Join-Path $stagingRoot $component.license))) { throw "Incomplete $($component.id) archive." }
    }
    # Keep upstream distributions intact. Use a separate app-specific system config without installed-Git includes.
    "[credential]`n`thelper = manager`n" | Set-Content -LiteralPath (Join-Path $stagingRoot 'gitdrive.gitconfig') -Encoding UTF8
    Copy-Item -LiteralPath $manifestPath -Destination (Join-Path $stagingRoot 'toolchain.json')
    Copy-Item -LiteralPath (Join-Path $workspaceRoot 'docs/THIRD_PARTY.md') -Destination (Join-Path $stagingRoot 'THIRD-PARTY-NOTICES.md')
    if (Test-Path -LiteralPath $toolsRoot) {
        $previousManifest = Join-Path $toolsRoot 'toolchain.json'
        if (-not (Test-Path -LiteralPath $previousManifest) -or (Get-Content -LiteralPath $previousManifest -Raw | ConvertFrom-Json).format -ne 'gitdrive-toolchain') { throw 'Refusing to replace an unowned tools directory.' }
        Remove-OwnedTree $toolsRoot $outputRoot
    }
    New-Item -ItemType Directory -Force -Path $outputRoot | Out-Null
    Assert-Contained $toolsRoot $outputRoot
    Move-Item -LiteralPath $stagingRoot -Destination $toolsRoot
    Write-Output "Bundled tools: $toolsRoot"
} finally {
    if (Test-Path -LiteralPath $stagingRoot) { Remove-OwnedTree $stagingRoot $stagingParent }
}
