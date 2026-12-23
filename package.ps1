param([string]$Game='D:\SteamLibrary\steamapps\common\7 Days To Die')
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
& .\build-mod.ps1 -Game $Game
& .\unit-tests.ps1
$files=@('ModInfo.xml','Handyman.dll','Config\blocks.xml','Config\items.xml','Config\recipes.xml','Config\Localization.csv')
$stage=New-Item -ItemType Directory "run\release-$([guid]::NewGuid().ToString('N'))"
New-Item -ItemType Directory -Force "$stage\Handyman\Config" | Out-Null
foreach($name in $files){
    $path=Join-Path 'Handyman' $name
    if($name.EndsWith('.xml')){[xml]$doc=Get-Content $path -Raw}
    Copy-Item $path "$stage\Handyman\$name"
}
Copy-Item README.md $stage.FullName
[xml]$meta=Get-Content Handyman\ModInfo.xml -Raw
$version=$meta.xml.Version.value
New-Item -ItemType Directory -Force dist | Out-Null
$zip=Join-Path $PSScriptRoot "dist\Handyman-$version.zip"
Compress-Archive -Path "$stage\Handyman","$stage\README.md" -DestinationPath $zip -Force
$test=Join-Path $stage 'extracted'
Expand-Archive -LiteralPath $zip -DestinationPath $test
foreach($name in $files){
    if((Get-FileHash "$test\Handyman\$name").Hash -ne (Get-FileHash "Handyman\$name").Hash){throw "Mismatch $name"}
}
Get-FileHash $zip
