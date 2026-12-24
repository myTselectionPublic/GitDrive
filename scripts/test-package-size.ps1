$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath("$PSScriptRoot/../.tools")
$probe = Join-Path $root ("size-test-" + [Guid]::NewGuid().ToString('N'))
$package = Join-Path $probe 'Portable app'
$nested = Join-Path $package 'App/tools'
$report = Join-Path $probe 'sizes.csv'
$target = Join-Path $nested 'extensionless'
New-Item -ItemType Directory -Path $nested -Force | Out-Null
try {
    [IO.File]::WriteAllBytes((Join-Path $package 'launcher.exe'),[byte[]]@(1))
    foreach ($bytes in 90000000,90000001,99999999,100000000,100000001) {
        $stream = [IO.File]::OpenWrite($target)
        try { $stream.SetLength($bytes) } finally { $stream.Dispose() }
        $failure = $null
        $messages = @()
        try {
            $messages = @(& "$PSScriptRoot/check-package-size.ps1" -PackageDirectory $package -ReportPath $report 3>&1)
        } catch { $failure = $_.Exception.Message }
        $rows = @(Import-Csv -LiteralPath $report)
        if ($rows.Count -ne 2 -or $rows[0].Path -ne 'App/tools/extensionless' -or
            [long]$rows[0].Bytes -ne $bytes -or $rows[1].Path -ne 'launcher.exe') {
            throw "Incorrect size report for $bytes bytes."
        }
        if ($bytes -ge 100000000) {
            if ($failure -notlike '*Oversized files: App/tools/extensionless*' -or $rows[0].Status -ne 'fail') {
                throw "Expected a publishing failure for $bytes bytes."
            }
        } else {
            if ($failure) { throw $failure }
            $warnings = @($messages | Where-Object { $_ -is [System.Management.Automation.WarningRecord] })
            if ($warnings.Count -ne [int]($bytes -gt 90000000)) { throw "Unexpected warnings for $bytes bytes." }
        }
    }
    Write-Output 'Package size limits and CSV report passed all five boundary checks.'
} finally {
    # Delete only the generated fixtures. Directory.Delete refuses nonempty folders.
    foreach ($file in $target,(Join-Path $package 'launcher.exe'),$report) { [IO.File]::Delete($file) }
    foreach ($dir in $nested,(Join-Path $package 'App'),$package,$probe) { [IO.Directory]::Delete($dir) }
}
