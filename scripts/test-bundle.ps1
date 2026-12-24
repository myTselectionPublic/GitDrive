param([string]$PackageDirectory = 'artifacts/win-x64', [string]$ArchivePath,
    [string]$InstallerDirectory)
$ErrorActionPreference = 'Stop'
$packageRoot = [IO.Path]::GetFullPath($PackageDirectory)
$root = [IO.Path]::GetFullPath("$PSScriptRoot/..")
$probeRoot = Join-Path $root ('.tools/bundle-probes/GitDrive space-' + [char]0x00E9 + '-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $probeRoot | Out-Null
# Relocate the entire package; do not rely on the build machine's tool installations.
$portableApps = $ArchivePath -like '*.paf.exe'
if ($portableApps) {
    if (!$InstallerDirectory) { throw 'Provide the PortableApps.com Installer folder for its 7-Zip extractor.' }
    & "$InstallerDirectory/App/7zip/7z.exe" x -y "-o$probeRoot" $ArchivePath | Out-Null
    if ($LASTEXITCODE) { throw 'PortableApps extraction failed.' }
    foreach ($file in 'App/AppInfo/appinfo.ini','App/AppInfo/appicon.ico','App/AppInfo/appicon_256.png','App/GitDrive/GitDrive.PortableApps','Other/Source/GitDrivePortable.nsi','help.html') {
        if (!(Test-Path -LiteralPath (Join-Path $probeRoot $file))) { throw "Missing $file" }
    }
    if (Test-Path "$probeRoot/Data/profiles.json") { throw 'Installer contains user profiles.' }
} elseif ($ArchivePath) {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::ExtractToDirectory([IO.Path]::GetFullPath($ArchivePath), $probeRoot)
} else {
    Get-ChildItem -LiteralPath $packageRoot -Force | Copy-Item -Destination $probeRoot -Recurse -Force
}
& "$PSScriptRoot/check-package-size.ps1" -PackageDirectory $probeRoot
$app = if ($portableApps) { "$probeRoot/App/GitDrive" } else { $probeRoot }
$state = if ($portableApps) { "$probeRoot/Data" } else { $probeRoot }
$executable = if ($portableApps) { "$probeRoot/GitDrivePortable.exe" } else { "$app/GitDrive.Desktop.exe" }
foreach ($relative in @('age-licenses.txt','tools/gitdrive-age.exe','README.md','CHANGELOG.md','docs/GUIDE.md','site/assets/gitdrive.svg','site/assets/overview.png','site/assets/recovery.png','site/assets/setup.png','site/assets/safety.png','site/assets/dashboard.png','site/assets/dashboard-dark.png','site/assets/capacity.png','site/assets/storage.png','site/assets/profiles.png','site/assets/sync-options.png','site/assets/portability.png','site/assets/schedule.png','site/assets/backups.png','site/assets/diagnostics.png')) {
    if (-not (Test-Path -LiteralPath (Join-Path $app $relative) -PathType Leaf)) { throw "Missing portable documentation file $relative" }
}
$report = Join-Path $probeRoot 'toolchain-report.json'
function Invoke-Package([string[]]$Arguments, [int]$TimeoutSeconds, [int]$ExpectedExit = 0) {
    $start = New-Object System.Diagnostics.ProcessStartInfo
    $start.FileName = $executable
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    # ProcessStartInfo.ArgumentList is unavailable on Windows PowerShell 5.1; these paths cannot contain quotes.
    $start.Arguments = ($Arguments | ForEach-Object { '"' + $_ + '"' }) -join ' '
    $start.EnvironmentVariables['PATH'] = "$env:SystemRoot\System32;$env:SystemRoot"
    $start.EnvironmentVariables['GIT_EXEC_PATH'] = 'Z:\not-installed\git'
    $process = [Diagnostics.Process]::Start($start)
    if (-not $process.WaitForExit($TimeoutSeconds * 1000)) { $process.Kill(); throw 'Bundled package check timed out.' }
    if ($process.ExitCode -ne $ExpectedExit) { throw "Bundled package check failed ($($process.ExitCode)). Report: $report" }
    $process.Dispose()
}
Invoke-Package @('--verify-tools', $report) 480
$result = Get-Content -LiteralPath $report -Raw | ConvertFrom-Json
if (-not $result.success -or -not $result.bundled -or -not $result.localSynchronization -or -not $result.shellToolResolution) { throw 'Incomplete toolchain verification.' }
foreach ($tool in $result.tools) {
    if (-not $tool.executable.StartsWith($probeRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { throw 'A system tool was selected.' }
    Write-Output "$($tool.tool): $($tool.version) (bundled)"
    $component = (Get-Content -LiteralPath (Join-Path $app 'tools/toolchain.json') -Raw | ConvertFrom-Json).components | Where-Object { $_.id -eq $tool.tool }
    if (-not $tool.version.Contains($component.version)) { throw 'A bundled tool does not match its pinned version.' }
}
Write-Output "GCM: $($result.credentialManagerVersion) (bundled)"
$retired = Join-Path $probeRoot 'retired-profile'
Invoke-Package @('--background', '--data-dir', $retired) 60 2
if ((Test-Path $retired) -or (Test-Path "$state/profiles.json")) { throw 'Obsolete shortcut started a profile.' }
if (Test-Path (Join-Path $probeRoot 'profiles.json')) { throw 'Packaged profile data detected.' }
Invoke-Package @('--smoke-test', (Join-Path $probeRoot 'portable-smoke.png')) 180
if (!(Test-Path "$state/GitDriveData/shortcut-test")) { throw 'Wrong default profile location.' }
if ($portableApps -and (Test-Path "$app/GitDriveData")) { throw 'State leaked into the replaceable App directory.' }
foreach ($relative in @('profiles.png','create-repository-codeberg-review.png','safety.png','review.png','recovery.png','dashboard.png','dashboard-dark.png','timeline.png','issues.png','key-management.png','encryption.png','browser.png','performance.png','updates.png','preferences.png','capacity.png','storage.png','duplicates.png','integrity.png','connection.png','activity.png','sync-options.png','schedule.png','diagnostics.png','backups.png','portability.png','conflicts.png','startup.png','repair.png','removal.png','tray-Ready.png','tray-Current.png','tray-Syncing.png','tray-Paused.png','tray-Review.png','tray-Error.png')) {
    if (-not (Test-Path -LiteralPath (Join-Path $probeRoot $relative))) { throw "Missing smoke output $relative" }
}
$incompleteRoot = Join-Path $probeRoot 'incomplete-package'
New-Item -ItemType Directory -Path $incompleteRoot | Out-Null
Copy-Item -LiteralPath "$app/GitDrive.Desktop.exe" -Destination $incompleteRoot
$executable = Join-Path $incompleteRoot 'GitDrive.Desktop.exe'
$negativeReport = Join-Path $incompleteRoot 'missing-tools.json'
Invoke-Package @('--verify-tools', $negativeReport) 120 1
$rejected = Get-Content -LiteralPath $negativeReport -Raw | ConvertFrom-Json
if ($rejected.success -ne $false -or $rejected.error -notlike '*bundled tools are incomplete*') { throw 'A published executable without its tools did not fail closed.' }
Write-Output "Relocated no-system-tools package/UI checks passed: $probeRoot"
