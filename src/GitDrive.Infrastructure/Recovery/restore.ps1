param([Parameter(Mandatory = $true)][string]$Destination)
$ErrorActionPreference = 'Stop'

# Standalone recovery: Windows PowerShell 5.1 or PowerShell 7; no GitDrive assemblies.
function Assert-PlainPath([string]$Path) {
    $current = [IO.Path]::GetFullPath($Path)
    while ($current) {
        if (([IO.File]::Exists($current) -or [IO.Directory]::Exists($current)) -and
            (([IO.File]::GetAttributes($current) -band [IO.FileAttributes]::ReparsePoint) -ne 0)) { throw "Links are unsupported: $current" }
        $current = [IO.Path]::GetDirectoryName($current)
    }
}
function Resolve-DataPath([string]$Root, [string]$Relative) {
    if (!$Relative -or $Relative.Length -gt 30000 -or $Relative.Contains('\') -or $Relative.StartsWith('/')) { throw 'Invalid relative file path.' }
    foreach ($segment in $Relative.Split('/')) {
        if (!$segment -or $segment.Length -gt 240 -or $segment -in '.', '..' -or $segment -match '[<>:"\\|?*\x00-\x1f]' -or
            $segment.EndsWith('.') -or $segment.EndsWith(' ') -or $segment -ieq '.git' -or $segment.StartsWith('.gitdrive-tmp-', [StringComparison]::OrdinalIgnoreCase) -or
            $segment -match '^(?i:CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|COM[1-9\u00b9\u00b2\u00b3]|LPT[1-9\u00b9\u00b2\u00b3])(?:\.|$)') { throw "Invalid file name: $segment" }
    }
    $prefix = [IO.Path]::GetFullPath($Root).TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
    $full = [IO.Path]::GetFullPath([IO.Path]::Combine($prefix, $Relative.Replace('/', [IO.Path]::DirectorySeparatorChar)))
    if (!$full.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) { throw 'File path escapes the destination.' }
    Assert-PlainPath $full
    return $full
}
function Get-StreamHash([IO.Stream]$InputStream) {
    $hash = [Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($hash.ComputeHash($InputStream))).Replace('-', '').ToLowerInvariant() }
    finally { $hash.Dispose() }
}
function Export-Verified([IO.Stream]$InputStream, [string]$Relative, [long]$Length, [string]$Sha256) {
    $target = Resolve-DataPath $outputRoot $Relative
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target)) | Out-Null
    $temporary = [IO.Path]::Combine($outputRoot, '.gitdrive-tmp-' + [Guid]::NewGuid().ToString('N'))
    $output = [IO.File]::Open($temporary, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
    try {
        $buffer = New-Object byte[] (128 * 1024)
        [long]$total = 0
        while (($read = $InputStream.Read($buffer, 0, $buffer.Length)) -gt 0) {
            if ($read -gt ($Length - $total)) { throw "Content exceeds declared size: $Relative" }
            $output.Write($buffer, 0, $read)
            $total += $read
        }
        $output.Flush($true)
        $output.Dispose()
        $verified = [IO.File]::OpenRead($temporary)
        try { $actualHash = Get-StreamHash $verified } finally { $verified.Dispose() }
        if ($total -ne $Length -or $actualHash -cne $Sha256) { throw "File integrity check failed: $Relative" }
        [IO.File]::Move($temporary, $target) # Never overwrite existing output.
    } finally {
        $output.Dispose()
        if ([IO.File]::Exists($temporary)) { [IO.File]::Delete($temporary) }
    }
}

$sourceRoot = [IO.Path]::GetFullPath([IO.Path]::GetDirectoryName($PSScriptRoot)).TrimEnd([IO.Path]::DirectorySeparatorChar)
$outputRoot = [IO.Path]::GetFullPath($Destination).TrimEnd([IO.Path]::DirectorySeparatorChar)
Assert-PlainPath $sourceRoot
Assert-PlainPath $outputRoot
$separator = [IO.Path]::DirectorySeparatorChar
if ($outputRoot -ieq $sourceRoot -or $outputRoot.StartsWith($sourceRoot + $separator, [StringComparison]::OrdinalIgnoreCase) -or
    $sourceRoot.StartsWith($outputRoot + $separator, [StringComparison]::OrdinalIgnoreCase)) { throw 'Choose an output folder separate from the repository.' }
if ([IO.Directory]::Exists($outputRoot) -and [IO.Directory]::EnumerateFileSystemEntries($outputRoot).GetEnumerator().MoveNext()) { throw 'The output folder must be empty.' }
[IO.Directory]::CreateDirectory($outputRoot) | Out-Null
$manifestPath = [IO.Path]::Combine($PSScriptRoot, 'manifest.json')
Assert-PlainPath $manifestPath
if (([IO.FileInfo]$manifestPath).Length -gt 128000000) { throw 'Manifest is too large.' }
$manifest = [IO.File]::ReadAllText($manifestPath) | ConvertFrom-Json
if ($manifest.format -cne 'gitdrive' -or $manifest.version -ne 2 -or $null -eq $manifest.files) { throw 'Unsupported GitDrive manifest.' }
$raw = New-Object 'Collections.Generic.Dictionary[string,string]' ([StringComparer]::Ordinal)
$seen = New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
$pending = New-Object 'Collections.Generic.Stack[string]'
$pending.Push($sourceRoot)
while ($pending.Count -gt 0) {
    $directory = $pending.Pop()
    foreach ($path in [IO.Directory]::EnumerateFileSystemEntries($directory)) {
        if ($directory -eq $sourceRoot -and [IO.Path]::GetFileName($path) -in '.git', '.gitdrive') { continue }
        Assert-PlainPath $path
        if ([IO.Directory]::Exists($path)) { $pending.Push($path); continue }
        $relative = $path.Substring($sourceRoot.Length + 1).Replace('\', '/')
        $null = Resolve-DataPath $outputRoot $relative
        if (!$seen.Add($relative)) { throw 'Case-colliding file names.' }
        $raw.Add($relative, $path)
    }
}
$archives = @($manifest.files.PSObject.Properties | Where-Object { $_.Value.encoding -eq 'gzip' -and !$raw.ContainsKey($_.Name) })
foreach ($property in $archives) {
    $null = Resolve-DataPath $outputRoot $property.Name
    if ($property.Name.Split('/')[0] -ieq '.gitdrive' -or !$seen.Add($property.Name)) { throw 'Invalid archive destination.' }
    $entry = $property.Value
    if ($entry.sha256 -cnotmatch '^[0-9a-f]{64}$' -or $entry.length -le 80000000 -or @($entry.parts).Count -lt 1 -or @($entry.parts).Count -gt 100000) { throw 'Invalid archive metadata.' }
}
foreach ($relative in $seen) {
    $ancestor = $relative.LastIndexOf('/')
    while ($ancestor -ge 0) {
        if ($seen.Contains($relative.Substring(0, $ancestor))) { throw 'File/directory collision.' }
        $ancestor = $relative.LastIndexOf('/', $ancestor - 1)
    }
}
$count = 0
foreach ($item in $raw.GetEnumerator()) {
    $inputFile = [IO.File]::Open($item.Value, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
    try {
        $hash = Get-StreamHash $inputFile
        $inputFile.Position = 0
        Export-Verified $inputFile $item.Key $inputFile.Length $hash
        $count++
    } finally { $inputFile.Dispose() }
}
foreach ($property in $archives) {
    $entry = $property.Value
    $joinedPath = [IO.Path]::Combine($outputRoot, '.gitdrive-tmp-' + [Guid]::NewGuid().ToString('N'))
    $joined = [IO.File]::Open($joinedPath, [IO.FileMode]::CreateNew, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
    try {
        for ($index = 0; $index -lt $entry.parts.Count; $index++) {
            $part = $entry.parts[$index]
            if ($part.length -lt 0 -or $part.length -gt 50000000 -or $part.sha256 -cnotmatch '^[0-9a-f]{64}$') { throw 'Invalid part metadata.' }
            $relative = '.gitdrive/archives/' + $entry.sha256 + '/content.gitdrive.gz.' + ($index + 1).ToString('D6')
            $partPath = Resolve-DataPath $sourceRoot $relative
            $inputPart = [IO.File]::Open($partPath, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
            try {
                if ($inputPart.Length -ne $part.length -or (Get-StreamHash $inputPart) -cne $part.sha256) { throw 'Archive part integrity check failed.' }
                $inputPart.Position = 0
                $inputPart.CopyTo($joined)
            } finally { $inputPart.Dispose() }
        }
        $joined.Position = 0
        $gzip = New-Object IO.Compression.GZipStream $joined, ([IO.Compression.CompressionMode]::Decompress), $true
        try { Export-Verified $gzip $property.Name ([long]$entry.length) $entry.sha256; $count++ }
        finally { $gzip.Dispose() }
    } finally { $joined.Dispose(); [IO.File]::Delete($joinedPath) }
}
Write-Output "Recovered $count file(s) to $outputRoot"
