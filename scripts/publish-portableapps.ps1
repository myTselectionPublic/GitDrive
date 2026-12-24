param(
    [Parameter(Mandatory=$true)][string]$InstallerDirectory,
    [string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath("$PSScriptRoot/..")
$version = ([xml](Get-Content "$root/Directory.Build.props" -Raw)).Project.PropertyGroup.Version
if (!$OutputDirectory) { $OutputDirectory = "$root/artifacts/v$version/PortableApps" }
$output = [IO.Path]::GetFullPath($OutputDirectory)
$installer = (Resolve-Path -LiteralPath $InstallerDirectory).Path
$compiler = Join-Path $installer 'App/nsis/makensis.exe'
$builder = Join-Path $installer 'PortableApps.comInstaller.exe'
if (!(Test-Path $compiler) -or !(Test-Path $builder)) { throw 'Specify the PortableApps.com Installer folder including its NSIS compiler.' }
$package = Join-Path $output 'GitDrivePortable'
if (Test-Path -LiteralPath $package) { throw 'Choose a fresh output directory to avoid packaging user data.' }
$bin = "$package/App/GitDrive"
& "$PSScriptRoot/publish.ps1" -OutputDirectory $bin -SkipArchive

$info = "$package/App/AppInfo"
$source = "$package/Other/Source"
$template = "$root/packaging/PortableApps"
New-Item -ItemType Directory -Path $info,$source,"$package/Data" -Force | Out-Null
Set-Content -LiteralPath "$bin/GitDrive.PortableApps" -Value 'GitDrivePortable' -Encoding ASCII
Copy-Item "$template/help.html" $package
Copy-Item "$root/LICENSE" "$source/License.txt"
foreach ($dest in "$info/appinfo.ini","$source/GitDrivePortable.nsi") {
    $text = Get-Content -LiteralPath (Join-Path $template (Split-Path $dest -Leaf)) -Raw
    Set-Content -LiteralPath $dest -Value $text.Replace('@VERSION@',$version) -Encoding ASCII
}
$assets = "$root/src/GitDrive.Desktop/Assets"
Copy-Item "$assets/GitDrive.ico" "$info/appicon.ico"
Add-Type -AssemblyName System.Drawing
$icon = [Drawing.Image]::FromFile("$assets/GitDrive.png")
try {
    foreach ($size in 16,32,75,128,256) {
        $bitmap = [Drawing.Bitmap]::new($icon,$size,$size)
        try { $bitmap.Save("$info/appicon_$size.png",[Drawing.Imaging.ImageFormat]::Png) }
        finally { $bitmap.Dispose() }
    }
} finally { $icon.Dispose() }

& $compiler /V2 "$source/GitDrivePortable.nsi"
if ($LASTEXITCODE -or !(Test-Path "$package/GitDrivePortable.exe")) { throw 'Portable launcher compilation failed.' }
& "$PSScriptRoot/check-package-size.ps1" -PackageDirectory $package -ReportPath "$output/GitDrivePortable-$version-sizes.csv"
$process = Start-Process -FilePath $builder -ArgumentList ('"{0}"' -f $package) -WindowStyle Hidden -PassThru
if (!$process.WaitForExit(1200000)) { throw "Packaging timed out. Check $output and the PortableApps installer log." }
$artifact = Get-ChildItem -LiteralPath $output -Filter "GitDrivePortable_$version*.paf.exe" -File
if ($process.ExitCode -or @($artifact).Count -ne 1 -or $artifact.Length -lt 1000000) { throw "PortableApps installer generation failed. Check $output." }
# A truncated installer can have a normal builder exit code on a full disk.
& "$installer/App/7zip/7z.exe" t $artifact.FullName | Out-Null
if ($LASTEXITCODE) { throw 'PortableApps archive verification failed. Check free disk space before publishing.' }
Write-Output "PortableApps installer: $($artifact.FullName)"
