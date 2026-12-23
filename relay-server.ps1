param([switch]$Restart)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$dir=Join-Path $PSScriptRoot 'run\relay'
$p='D:\SteamLibrary\steamapps\common\7 Days To Die'
if(!$Restart){
    if(Test-Path "$dir\server.xml"){throw 'Use -Restart to preserve the existing fixture'}
    $managed="$p\7DaysToDie_Data\Managed"
    $out=New-Item -ItemType Directory -Force "$dir\data\Mods\RelayProbe"
    '<xml><Name value="RelayProbe"/><DisplayName value="Relay Probe"/><Description value="Vanilla relay test"/><Author value="Handyman"/><Version value="1.0.0"/></xml>' | Set-Content "$out\ModInfo.xml"
    & C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /noconfig /nologo /target:library /nostdlib "/lib:$managed" "/r:$managed\mscorlib.dll,$managed\System.dll,$managed\System.Core.dll,Assembly-CSharp.dll,UnityEngine.CoreModule.dll,$managed\netstandard.dll" "/out:$out\RelayProbe.dll" RelayProbe.cs
    if($LASTEXITCODE){throw 'Build failed'}
    [xml]$x=Get-Content "$p\serverconfig.xml" -Raw
    $opts=@{ServerName='HandymanRelay';ServerVisibility='0';ServerPort='27942';ServerPassword=[guid]::NewGuid().ToString('N').Substring(0,12);GameName='HandymanRelay';EACEnabled='false';TelnetEnabled='false';ServerMaxPlayerCount='1';WebDashboardEnabled='false';GameWorld='Navezgane';MaxSpawnedZombies='0'}
    foreach($key in $opts.Keys){$x.SelectSingleNode("/ServerSettings/property[@name='$key']").SetAttribute('value',$opts[$key])}
    $x.Save("$dir\server.xml")
}
$env:SteamAppId='251570'
$env:SteamGameId='251570'
$log="$dir\$(Get-Date -Format yyyyMMdd-HHmmss).log"
$proc=Start-Process "$p\7DaysToDie.exe" -WorkingDirectory $p -WindowStyle Hidden -ArgumentList "-logfile `"$log`" -quit -batchmode -nographics -configfile=`"$dir\server.xml`" -UserDataFolder=`"$dir\data`" -dedicated" -PassThru
$proc.Id
$proc.WaitForExit()
$proc.ExitCode
