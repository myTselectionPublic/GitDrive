function Get-GitDriveDotnet {
    $sdkVersion = (Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot '../global.json') | ConvertFrom-Json).sdk.version
    foreach ($relativePath in @("../.tools/dotnet-$sdkVersion/dotnet.exe", '../.tools/dotnet/dotnet.exe')) {
        $localSdk = Join-Path $PSScriptRoot $relativePath
        if (Test-Path -LiteralPath $localSdk) { return (Resolve-Path -LiteralPath $localSdk).Path }
    }
    return (Get-Command dotnet -ErrorAction Stop).Source
}
