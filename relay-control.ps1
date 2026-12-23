param([Parameter(Mandatory)][ValidateSet('none','all','ends','load','source','break','stop')]$Mode)
$ErrorActionPreference='Stop'
$root=Join-Path $PSScriptRoot 'run\relay\data\Mods\RelayProbe'
Set-Content "$root\next" $Mode -Encoding ascii
Move-Item -LiteralPath "$root\next" -Destination "$root\command"
