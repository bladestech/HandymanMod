param([switch]$Restart,[switch]$New,[ValidateSet("Lab","Survey","Dynamic","Reset","Shared","Pool","Models","Screens","Plant","Breakers","Icons","Climate","Manager","Transfer","Crew","Kitchen","Chain")][string]$Suite="Lab",[ValidatePattern("^[a-zA-Z0-9_-]+$")][string]$Trial="alpha01",[ValidateRange(20000,60000)][int]$Port=27955,[switch]$NoBuild,[switch]$Graphics,[string]$Owner='Local_PlantOwner')
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$dir=Join-Path $PSScriptRoot "run\$Trial"
$p='D:\SteamLibrary\steamapps\common\7 Days To Die'
if(!$Restart){
    if(Test-Path "$dir\server.xml"){throw 'Use -Restart to preserve the existing fixture'}
    . .\build-mod.ps1 -Game $p -SkipCompile:$NoBuild
    $managed="$p\7DaysToDie_Data\Managed"
    $out=New-Item -ItemType Directory -Force "$dir\data\Mods\Z_Lab"
    '<xml><Name value="Z_Lab"/><DisplayName value="Lab"/><Description value="Vanilla relay test"/><Author value="Handyman"/><Version value="1.0.0"/></xml>' | Set-Content "$out\ModInfo.xml"
    if($Suite -eq 'Manager'){
        .\build-app.ps1 -Test
        & .\run\mgr\cases.exe "$PSScriptRoot\Handyman" "$dir\data" lab
        if($LASTEXITCODE){throw 'The manager could not prepare the server'}
    }else{Copy-Item $(if($env:HM_MOD){$env:HM_MOD}else{"Handyman"}) "$dir\data\Mods\Handyman" -Recurse}
    $files=if($Suite -eq "Dynamic"){ @("/define:DYNAMIC","tests\Lab.cs","tests\Dynamic.cs","tests\UserFlow.cs") }else{ @("tests\$Suite.cs") }
    if($New){
        # The same test with every machine placed as its factory-new twin, and the smart thermostat on the wall.
        $gear=([regex]::Matches((Get-Content Handyman\Config\blocks.xml -Raw),'<block name="(hm\w+)New"')|ForEach-Object {$_.Groups[1].Value}) -join '|'
        $files=@($files|ForEach-Object {
            if($_ -notlike '*.cs'){return $_}
            $text=[IO.File]::ReadAllText("$PSScriptRoot\$_") -replace '"hmThermostat"','"hmSmartThermostat"' -replace "`"($gear)`"",'"$1New"'
            $copy="$out\$(Split-Path $_ -Leaf)";[IO.File]::WriteAllText($copy,$text);$copy
        })
    }
    & $compiler /noconfig /nologo /nowarn:1701 /target:library /nostdlib "/r:$refs,$PSScriptRoot\Handyman\Handyman.dll,$managed\UnityEngine.ParticleSystemModule.dll,$managed\NGUI.dll" "/out:$out\Lab.dll" $files
    if($LASTEXITCODE){throw 'Build failed'}
    if($Suite -eq 'Icons'){Set-Content "$out\icons.txt" "$PSScriptRoot\run\art\icons"}
    # The show plant belongs to whoever is named here, so its owner can work it after joining.
    if($Suite -eq 'Plant'){Set-Content "$out\owner.txt" $Owner}
    [xml]$x=Get-Content "$p\serverconfig.xml" -Raw
    $opts=@{ServerName='HandymanAlphaLab';ServerVisibility='0';ServerPort="$Port";ServerPassword=[guid]::NewGuid().ToString('N').Substring(0,12);GameName=$(if($Suite -eq 'Plant'){'HandymanPowerPlant'}else{'HandymanAlphaLab'});EACEnabled='false';TelnetEnabled='false';ServerMaxPlayerCount='1';WebDashboardEnabled='false';GameWorld='Navezgane';MaxSpawnedZombies='0'}
    foreach($key in $opts.Keys){$x.SelectSingleNode("/ServerSettings/property[@name='$key']").SetAttribute('value',$opts[$key])}
    $x.Save("$dir\server.xml")
}
$env:SteamAppId='251570'
$env:SteamGameId='251570'
$log="$dir\$(Get-Date -Format yyyyMMdd-HHmmss).log"
$proc=Start-Process "$p\7DaysToDie.exe" -WorkingDirectory $p -WindowStyle Hidden -ArgumentList "-logfile `"$log`" -quit -batchmode $(if(!$Graphics){'-nographics'}) -configfile=`"$dir\server.xml`" -UserDataFolder=`"$dir\data`" -dedicated" -PassThru
if(!$proc.WaitForExit(360000)){ $proc.Kill(); throw 'Lab timeout' }
Select-String '\[lab\] (?!inventory)|\[Handyman\]' $log | ForEach-Object Line
if($proc.ExitCode -or !(Select-String '^\[lab\] PASS' $log)){throw "Failed lab run. Inspect $log"}
