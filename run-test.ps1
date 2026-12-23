$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
. .\build.ps1
if ($LASTEXITCODE) {throw 'Build failed'}
$p=Split-Path (Split-Path $managed)
$dir=New-Item -ItemType Directory "run\$(Get-Date -Format yyyyMMdd-HHmmss)"
New-Item -ItemType Directory "$dir\data\Mods" -Force | Out-Null
Copy-Item run\data\Mods\ChunkProbe "$dir\data\Mods\ChunkProbe" -Recurse -Force
[xml]$x=Get-Content "$p\serverconfig.xml" -Raw
$opts=@{ServerName='HandymanProbe';ServerVisibility='0';ServerPort='27942';ServerPassword=[guid]::NewGuid().ToString('N');GameName='HandymanProbe';TelnetEnabled='false';ServerMaxPlayerCount='1';WebDashboardEnabled='false';GameWorld='Navezgane'}
foreach($key in $opts.Keys){
    $node=$x.SelectSingleNode("/ServerSettings/property[@name='$key']")
    if(!$node){throw "Missing setting $key"}
    $node.SetAttribute('value',$opts[$key])
}
$x.Save("$dir\probe.xml")
$env:SteamAppId='251570'
$env:SteamGameId='251570'
Write-Host "Server log at $dir\probe.log"
$proc=Start-Process "$p\7DaysToDie.exe" -WorkingDirectory $p -WindowStyle Hidden -ArgumentList "-logfile `"$dir\probe.log`" -quit -batchmode -nographics -configfile=`"$dir\probe.xml`" -UserDataFolder=`"$dir\data`" -dedicated" -PassThru
if(!$proc.WaitForExit(360000)){
    $proc.Kill()
    throw 'Test server timed out'
}
$lines=Select-String '^\[probe\]' "$dir\probe.log" | Select-Object -ExpandProperty Line
$lines
if($lines -notcontains '[probe] complete'){throw 'Probe failed to finish'}

& "$PSScriptRoot\verify.ps1" -Lines $lines
