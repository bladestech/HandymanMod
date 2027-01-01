param([string]$Game='D:\SteamLibrary\steamapps\common\7 Days To Die')
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
& .\build-mod.ps1 -Game $Game
& .\unit-tests.ps1
& .\build-app.ps1 -Test
# Everything in the mod folder ships. A list written by hand once left out loot.xml, and fridges did not work.
$root=(Resolve-Path Handyman).Path
$files=@(Get-ChildItem Handyman -Recurse -File|Where-Object {$_.Extension -ne '.pdb'}|ForEach-Object {$_.FullName.Substring($root.Length+1)})
$odd=@($files|Where-Object {$_ -notmatch '\.(xml|dll|csv|glb|jpg|png|wav)$'})
if($odd){throw "Unexpected files in the mod folder: $odd"}
foreach($name in git ls-files Handyman){if($files -notcontains $name.Substring(9).Replace('/','\')){throw "Missing $name"}}
# Every item and block shows an icon of its own.
foreach($m in [regex]::Matches((Get-Content Handyman\Config\blocks.xml,Handyman\Config\items.xml -Raw),'name="CustomIcon" value="(\w+)"')){
    if($files -notcontains "UIAtlases\ItemIconAtlas\$($m.Groups[1].Value).png"){throw "Missing icon $($m.Groups[1].Value)"}
}
foreach($face in 'dials.jpg','climate.jpg','dials_new.jpg','climate_new.jpg','cold.jpg','cold_new.jpg','digits.jpg','flame.jpg','duct_albedo.jpg','duct_normal.jpg','duct_surface.jpg'){if($files -notcontains "Models\$face"){throw "Missing $face"}}
# Every container a block names must be in loot.xml.
$loot=(Get-Content Handyman\Config\loot.xml -Raw)
foreach($m in [regex]::Matches((Get-Content Handyman\Config\blocks.xml -Raw),'name="LootList" value="(hm\w+)"')){if($loot -notmatch "lootcontainer name=`"$($m.Groups[1].Value)`""){throw "Missing container $($m.Groups[1].Value)"}}
# A block that hums needs all three parts of its sound.
foreach($m in [regex]::Matches((Get-Content Handyman\Config\blocks.xml -Raw),'name="HmSound" value="(\w+),')){
    foreach($part in 'start','loop','stop'){if($files -notcontains "Sounds\$($m.Groups[1].Value)_$part.wav"){throw "Missing sound $($m.Groups[1].Value)_$part"}}
}
if(@($files -like 'Config\XUi_InGame\*').Count -ne 2 -or @($files -like 'UIAtlases\*').Count -lt 8){throw 'Missing screens or their icons'}
# Every block that names an original model must ship with it.
foreach($m in [regex]::Matches((Get-Content Handyman\Config\blocks.xml -Raw),'value="hm:(\w+)"')){
    foreach($part in '.glb','_albedo.jpg','_normal.jpg','_surface.jpg'){
        $name=$m.Groups[1].Value;if($part -eq '.glb'){$name=$name -replace '_new$',''} # Both finishes share one mesh.
        if($files -notcontains "Models\$name$part"){throw "Missing model file $name$part"}
    }
}
# Each factory-new block needs its worn twin's maps in the new finish.
foreach($m in [regex]::Matches((Get-Content Handyman\Config\blocks.xml -Raw),'(?s)<block name="(hm\w+)New">')){
    $model=[regex]::Match((Get-Content Handyman\Config\blocks.xml -Raw),'(?s)<block name="'+$m.Groups[1].Value+'">.*?value="hm:(\w+)"').Groups[1].Value
    foreach($part in 'albedo','normal','surface'){if($files -notcontains "Models\${model}_new_$part.jpg"){throw "Missing new finish $model $part"}}
}
$stage=New-Item -ItemType Directory "run\release-$([guid]::NewGuid().ToString('N'))"
New-Item -ItemType Directory -Force "$stage\Handyman\Config\XUi_InGame","$stage\Handyman\Models","$stage\Handyman\Sounds","$stage\Handyman\UIAtlases\UIAtlas","$stage\Handyman\UIAtlases\ItemIconAtlas" | Out-Null
foreach($name in $files){
    $path=Join-Path 'Handyman' $name
    if($name.EndsWith('.xml')){[xml]$doc=Get-Content $path -Raw}
    New-Item -ItemType Directory -Force (Split-Path "$stage\Handyman\$name")|Out-Null
    Copy-Item $path "$stage\Handyman\$name"
}
Copy-Item README.md,LICENSE,NOTICE,'run\app\Handyman Manager.exe' $stage.FullName
Copy-Item LICENSE,NOTICE "$stage\Handyman"
[xml]$meta=Get-Content Handyman\ModInfo.xml -Raw
$version=$meta.xml.Version.value
New-Item -ItemType Directory -Force dist | Out-Null
$zip=Join-Path $PSScriptRoot "dist\Handyman-$version.zip"
Compress-Archive -Path "$stage\Handyman","$stage\README.md","$stage\LICENSE","$stage\NOTICE","$stage\Handyman Manager.exe" -DestinationPath $zip -Force
$test=Join-Path $stage 'extracted'
Expand-Archive -LiteralPath $zip -DestinationPath $test
foreach($name in $files){
    if((Get-FileHash "$test\Handyman\$name").Hash -ne (Get-FileHash "Handyman\$name").Hash){throw "Mismatch $name"}
}
if((Get-FileHash "$test\Handyman Manager.exe").Hash -ne (Get-FileHash 'run\app\Handyman Manager.exe').Hash){throw 'Mismatch manager'}
Get-FileHash $zip
