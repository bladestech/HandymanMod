$ErrorActionPreference='Stop'
$managed='D:\SteamLibrary\steamapps\common\7 Days To Die\7DaysToDie_Data\Managed'
$out=New-Item -ItemType Directory -Force run\data\Mods\ChunkProbe
'<xml><Name value="ChunkProbe"/><DisplayName value="Chunk Probe"/><Description value="Isolated electrical test"/><Author value="Handyman"/><Version value="1.0.0"/></xml>' | Set-Content "$out\ModInfo.xml"
& C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /noconfig /nologo /target:library /nostdlib "/lib:$managed" "/r:$managed\mscorlib.dll,$managed\System.dll,$managed\System.Core.dll,Assembly-CSharp.dll,UnityEngine.CoreModule.dll,$managed\netstandard.dll" "/out:$out\Probe.dll" Probe.cs
