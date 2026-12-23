param([string]$Integration='alpha5',[string]$Dynamic='dynamic16',[string]$Survey='survey3',[string]$Reset='reset3')
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
function Get-LabEvidence([string]$trial,[int]$count){
    if($trial -notmatch '^[A-Za-z0-9_-]+$'){throw 'Invalid trial ID'}
    $logs=@(Get-ChildItem -LiteralPath "run\$trial" -Filter '*.log'|Sort-Object Name)
    if($logs.Count -ne $count){throw "Expected exactly $count logs for $trial"}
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
$exterior=Get-LabEvidence $Reset 2
foreach($test in 'ok cold 0','ok starting total 700','ok meter excludes overhead 1400','ok buyer ledger','ok seller ledger','ok plant status'){
    if($main -notcontains "[lab] $test"){throw "Missing $test"}
}
foreach($test in 'ok separate sibling',
    'ok no stale charges',
    'ok bank destruction removes plant registration',
    'ok 800 variable load and outage ticks',
    'ok switch accounting',
    'ok battery cutoff tracks light, refresh True',
    'ok battery cutoff tracks light, refresh False',
    'ok two customers isolated through overload, reversal and reconnect',
    'ok 100 mixed trigger cases',
    'ok private price preview leaves usage unchanged',
    'ok 48 fuel cutoff forecasts',
    'ok preview preserves wiring',
    'ok series switches 0',
    'ok series switches 1',
    'ok series switches 2',
    'ok series switches 3',
    'ok insufficient charging input',
    'ok charging stopped, battery first True',
    'ok charging stopped, battery first False'){
    if($dyn -notcontains "[lab] $test"){throw "Missing $test"}
}
if(@($sites -match '^\[lab\] report .*Quest resets can affect chunks').Count -ne 2){throw 'Expected two utility locations with chunk bounds'}
foreach($test in 'ok separate exterior chunk','ok reset replaced interior block','ok service after reset','ok service after cold restart','ok station outage reported'){
    if($exterior -notcontains "[lab] $test"){throw "Missing $test"}
}
$main|Set-Content research\integration.txt
$dyn|Set-Content research\dynamic.txt
$sites|Set-Content research\survey.txt
$exterior|Where-Object { $_ -like '[[]lab]*' }|Set-Content research\reset-exterior.txt
Write-Output 'Verified definitions, integration, switches, charging, site surveys, reset and restart.'
