$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot/..").Path
$compiler = "$root/.tools/go1275/go/bin/go.exe"
if (!(Test-Path $compiler)) { $compiler = (Get-Command go -ErrorAction Stop).Source }
$env:GOPATH = "$root/.tools/go-path"
$env:GOCACHE = "$root/.tools/go-cache"
$env:GOTOOLCHAIN = 'local'
$env:GOENV = 'off'
$env:CGO_ENABLED = '0'
Push-Location "$root/src/agebridge"
try {
    $notices = "$root/.tools/age-licenses.txt"
    $goRoot = & $compiler env GOROOT
    Get-Content -LiteralPath "$goRoot/LICENSE" | Set-Content -LiteralPath $notices -Encoding UTF8
    $modules = & $compiler list -mod=readonly -deps -f '{{with .Module}}{{.Dir}}{{end}}' . | Sort-Object -Unique
    if ($LASTEXITCODE) { throw 'Cannot list age dependencies' }
    foreach ($module in $modules) {
        if (!$module -or $module -eq $PWD.Path) { continue }
        Add-Content -LiteralPath $notices -Value ("`n" + (Split-Path $module -Leaf)) -Encoding UTF8
        Get-Content -LiteralPath "$module/LICENSE" | Add-Content -LiteralPath $notices -Encoding UTF8
    }
    & $compiler build -mod=readonly -trimpath -buildvcs=false -o "$root/.tools/gitdrive-age.exe" .
    if ($LASTEXITCODE) { throw 'age helper build failed' }
} finally { Pop-Location }
