param(
    [Parameter(Mandatory=$true)][string]$PackageDirectory,
    [string]$ReportPath
)
$ErrorActionPreference = 'Stop'
# Inspect the entire payload so renamed or extensionless binaries cannot evade the check.
$root = (Get-Item -LiteralPath $PackageDirectory).FullName.TrimEnd('\','/')
$rows = @(foreach ($file in Get-ChildItem -LiteralPath $root -File -Recurse -Force) {
    $status = if ($file.Length -ge 100000000) { 'fail' }
              elseif ($file.Length -gt 90000000) { 'warning' }
              else { 'ok' }
    [pscustomobject]@{
        Path = $file.FullName.Substring($root.Length + 1).Replace('\','/')
        Bytes = $file.Length
        Status = $status
    }
})
if (!$rows.Count) { throw 'Empty package. No files checked.' }
$rows = @($rows | Sort-Object -Property @{Expression='Bytes'; Descending=$true},Path)
if ($ReportPath) {
    $csvOptions = @{}
    if ($PSVersionTable.PSVersion.Major -lt 6) { $csvOptions.NoTypeInformation = $true }
    $rows | Export-Csv -LiteralPath $ReportPath -Encoding UTF8 @csvOptions
    Write-Output "Package size report: $ReportPath"
}
foreach ($row in $rows) {
    if ($row.Status -eq 'warning') { Write-Warning "$($row.Path) exceeds 90 MB ($($row.Bytes) bytes)." }
}
$failed = @($rows | Where-Object Status -eq 'fail')
if ($failed.Count) {
    $details = $failed | ForEach-Object { "$($_.Path) ($($_.Bytes) bytes)" }
    throw "Each installed file must be below 100,000,000 bytes. Oversized files: $($details -join ', ')"
}
Write-Output "Checked $($rows.Count) files. Largest: $($rows[0].Path) ($($rows[0].Bytes) bytes)."
