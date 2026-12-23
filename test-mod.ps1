param([switch]$Restart,[ValidateSet("Lab","Survey","Dynamic","Reset")][string]$Suite="Lab",[ValidatePattern("^[a-zA-Z0-9_-]+$")][string]$Trial="alpha01")
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$dir=Join-Path $PSScriptRoot "run\$Trial"
$p='D:\SteamLibrary\steamapps\common\7 Days To Die'
if(!$Restart){
    if(Test-Path "$dir\server.xml"){throw 'Use -Restart to preserve the existing fixture'}
    . .\build-mod.ps1 -Game $p
    $managed="$p\7DaysToDie_Data\Managed"
    $out=New-Item -ItemType Directory -Force "$dir\data\Mods\Z_Lab"
    '<xml><Name value="Z_Lab"/><DisplayName value="Lab"/><Description value="Vanilla relay test"/><Author value="Handyman"/><Version value="1.0.0"/></xml>' | Set-Content "$out\ModInfo.xml"
    Copy-Item Handyman "$dir\data\Mods\Handyman" -Recurse
    $files=if($Suite -eq "Dynamic"){ @("/define:DYNAMIC","tests\Lab.cs","tests\Dynamic.cs","tests\UserFlow.cs") }else{ @("tests\$Suite.cs") }
    & $compiler /noconfig /nologo /target:library /nostdlib "/r:$refs,$PSScriptRoot\Handyman\Handyman.dll" "/out:$out\Lab.dll" $files
    if($LASTEXITCODE){throw 'Build failed'}
    [xml]$x=Get-Content "$p\serverconfig.xml" -Raw
    $opts=@{ServerName='HandymanAlphaLab';ServerVisibility='0';ServerPort='27955';ServerPassword=[guid]::NewGuid().ToString('N').Substring(0,12);GameName='HandymanAlphaLab';EACEnabled='false';TelnetEnabled='false';ServerMaxPlayerCount='1';WebDashboardEnabled='false';GameWorld='Navezgane';MaxSpawnedZombies='0'}
    foreach($key in $opts.Keys){$x.SelectSingleNode("/ServerSettings/property[@name='$key']").SetAttribute('value',$opts[$key])}
    $x.Save("$dir\server.xml")
}
$env:SteamAppId='251570'
$env:SteamGameId='251570'
$log="$dir\$(Get-Date -Format yyyyMMdd-HHmmss).log"
$proc=Start-Process "$p\7DaysToDie.exe" -WorkingDirectory $p -WindowStyle Hidden -ArgumentList "-logfile `"$log`" -quit -batchmode -nographics -configfile=`"$dir\server.xml`" -UserDataFolder=`"$dir\data`" -dedicated" -PassThru
if(!$proc.WaitForExit(360000)){ $proc.Kill(); throw 'Lab timeout' }
Select-String '\[lab\] (?!inventory)|\[Handyman\]' $log | ForEach-Object Line
if($proc.ExitCode -or !(Select-String '^\[lab\] PASS' $log)){throw "Failed lab run. Inspect $log"}
