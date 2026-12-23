param([string]$Integration='alpha3',[string]$Dynamic='dynamic4',[string]$Survey='survey2')
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
function Get-LabEvidence([string]$trial,[int]$count){
    if($trial -notmatch '^[A-Za-z0-9_-]+$'){throw 'Invalid trial ID'}
    $logs=@(Get-ChildItem -LiteralPath "run\$trial" -Filter '*.log'|Sort-Object Name)
    if($logs.Count -lt $count){throw "Missing $trial log"}
    $dir="run\$trial\data\Saves\Navezgane\HandymanAlphaLab"
    foreach($pair in 'items:hmLineTool','blocks:hmIndustrialGenerator','blocks:hmServiceMeter','recipes:hmIndustrialGenerator','recipes:hmServiceMeter','recipes:hmLineTool'){
        $file,$key=$pair.Split(':')
        if(!(Select-String -Quiet -SimpleMatch ('name="'+$key+'"') "$dir\ConfigsDump\$file.xml")){throw "Missing $pair"}
    }
    foreach($log in $logs|Select-Object -First $count){
        $lines=@(Select-String '^\[(lab|Handyman)\]' $log.FullName|ForEach-Object Line)
        if($lines -notcontains '[lab] PASS' -or ($lines -match 'FAIL|disabled|suspended')){throw "Failed $trial"}
        $lines
    }
}
$main=Get-LabEvidence $Integration 2
$dyn=Get-LabEvidence $Dynamic 1
$sites=Get-LabEvidence $Survey 1
foreach($test in 'ok cold 0','ok starting total 700','ok meter excludes overhead 1400','ok buyer ledger','ok seller ledger','ok plant status'){
    if($main -notcontains "[lab] $test"){throw "Missing $test"}
}
foreach($test in 'ok separate sibling','ok no stale charges','ok bank destruction removes plant registration','ok 800 variable load and outage ticks','ok switch accounting'){
    if($dyn -notcontains "[lab] $test"){throw "Missing $test"}
}
if(@($sites -match '^\[lab\] report').Count -ne 2){throw 'Expected two utility locations'}
$main|Set-Content research\integration.txt
$dyn|Set-Content research\dynamic.txt
$sites|Set-Content research\survey.txt
Write-Output 'Verified merged definitions, integration and restart, changing loads and site surveys.'
