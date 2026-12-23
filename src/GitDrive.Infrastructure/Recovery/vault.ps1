param([Parameter(Mandatory)][string]$Tool, [Parameter(Mandatory)][string]$Key,
    [Parameter(Mandatory)][string]$Destination, [string]$Select)
$ErrorActionPreference = 'Stop'
if ($Tool -notmatch '^[A-Za-z]:[\\/]') { throw 'Specify an absolute path to the trusted gitdrive-age.exe.' }
$arguments = @('restore',(Split-Path -Parent $PSScriptRoot),$Key,$Destination)
if ($Select) { $arguments += $Select }
& $Tool @arguments
if ($LASTEXITCODE) { throw 'Recovery failed. Verify the key and selected snapshot.' }
