param([string]$Integration='alpha5',[string]$New='',[string]$Dynamic='dynamic16',[string]$Survey='survey3',[string]$Reset='reset3',[string]$Shared='shared1',[string]$Pool='pool1',[string]$Kitchen='kitchen1',[string]$Models='models1',[string]$Screens='screens1',[string]$Show='show1',[string]$Breakers='breakers1',[string]$Climate='climate1',[string]$Manager='manager1',[string]$Transfer='transfer1',[string]$Chain='chain1',[string]$Crew='crew1')
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
function Get-LabEvidence([string]$trial,[int]$count,[string]$save='HandymanAlphaLab'){
    if($trial -notmatch '^[A-Za-z0-9_-]+$'){throw 'Invalid trial ID'}
    $logs=@(Get-ChildItem -LiteralPath "run\$trial" -Filter '*.log'|Sort-Object Name)
    if($logs.Count -ne $count){throw "Expected exactly $count logs for $trial"}
    $dir="run\$trial\data\Saves\Navezgane\$save"
    foreach($pair in 'items:hmLineTool','blocks:hmIndustrialGenerator','blocks:hmServiceMeter','recipes:hmIndustrialGenerator','recipes:hmServiceMeter','recipes:hmLineTool'){
        $file,$key=$pair.Split(':')
        if(!(Select-String -Quiet -SimpleMatch ('name="'+$key+'"') "$dir\ConfigsDump\$file.xml")){throw "Missing $pair"}
    }
    foreach($log in $logs|Select-Object -First $count){
        $lines=@(Select-String '^\[(lab|Handyman)\]' $log.FullName|ForEach-Object Line)
        if($lines -notcontains '[lab] PASS' -or ($lines -notmatch '^\[lab\] ok ' -cmatch '\bFAIL\b|[Dd]isabled|[Ss]uspended')){throw "Failed $trial"}
        $lines
    }
}
$main=Get-LabEvidence $Integration 2
$dyn=Get-LabEvidence $Dynamic 1
$sites=Get-LabEvidence $Survey 1
$exterior=Get-LabEvidence $Reset 2
$branches=Get-LabEvidence $Shared 3
$plant=Get-LabEvidence $Pool 2
$trips=Get-LabEvidence $Breakers 2
$rooms=Get-LabEvidence $Climate 2
$app=Get-LabEvidence $Manager 1
if((Get-LabEvidence $Models 1) -notcontains '[lab] ok every placed machine has its own finish'){throw 'Finishes get mixed up when placed'}
$cold=Get-LabEvidence $Kitchen 2
foreach($line in 'both plug themselves in','a freezer loses nothing','food spoils in a warm fridge','the owner hears about both once','moving the clock spoils nothing','turned off, nothing spoils','plugs survive a restart','the food is still there'){
    if($cold -notcontains "[lab] ok $line"){throw "Kitchen: $line"}
}
$staff=Get-LabEvidence $Crew 3
foreach($line in "the crew's machines and meter belong to the company",'the crew gets the controls, strangers do not','the crew can switch a meter but not price it','an admin sells for the company and can still sign up','what they built stays with the company','and the plant runs','you are not your own customer','the whole plant changed hands','a company with a plant cannot close','after a restart the machines still belong to their company'){
    if($staff -notcontains "[lab] ok $line"){throw "Crew: $line"}
}
$long=Get-LabEvidence $Chain 2
foreach($line in 'the house layout reads right for 20,000 updates, panel first','500 more changes after the restart'){
    if($long -notcontains "[lab] ok $line"){throw "Chain: $line"}
}
$swap=Get-LabEvidence $Transfer 2
# The same tests again, with every machine placed as its factory-new twin.
if($New){foreach($n in 'shared','pool','brk','clim','xfer'){$null=Get-LabEvidence "new$n$New" $(if($n -eq 'shared'){3}else{2})}}
foreach($line in 'the house moves to its own power','the grid is no longer billed or loaded','at the reserve it buys, with the engine still resting','batteries take over within a second','then the engine carries the house','no Dukes: the house runs on its own power','400 random changes, billed on the right side every time','a removed switch leaves nothing behind','both wires survive a restart'){
    if($swap -notcontains "[lab] ok $line"){throw "Transfer switch: $line"}
}
foreach($line in 'the installed copy loads','a switched off mod does not','roof protection is 22','the comfort bonus is off','seasons are on','seasons last 14 days'){
    if($app -notcontains "[lab] ok manager: $line"){throw "Manager: $line"}
}
$looks=Get-LabEvidence $Models 1
$pages=Get-LabEvidence $Screens 1
$station=Get-LabEvidence $Show 2 'HandymanPowerPlant'
foreach($when in 'built','after restart'){
    if($station -notcontains "[lab] ok ${when}: every machine is in the plant"){throw "Show plant incomplete $when"}
}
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
foreach($test in 'ok ledger before power after restart','ok ledger during outage','ok outage persisted','ok ledger interrupted restart',
    'ok ledger outage after restart','ok ledger reconnect alone','ok ledger after reconnect','ok limit ends billing and switches the line off','ok no Dukes, no power, no overdraft','ok paying turns it back on',
    'ok both parties told, third party not','ok low fuel delivered once','ok dry bank delivered'){
    if($branches -notcontains "[lab] $test"){throw "Missing $test"}
}
foreach($test in 'ok array does not shade its own sensor','ok stock generator stays outside the plant','ok surplus solar charges at 80 percent',
    'ok engines idle in sunlight','ok battery fills the gap','ok generator covers the rest','ok sunset under load','ok no supply','ok supply returns','ok overload',
    'ok separately wired generator serves its own line','ok generator rejoins','ok ledger before power after restart','ok dispatch order after restart',
    'ok no fuel burned while the battery holds'){
    if($plant -notcontains "[lab] $test"){throw "Missing $test"}
}
if(@($looks -match 'ok hm\w+ collider').Count -ne 39){throw 'Expected 39 original models'}
foreach($test in 'ok wall panel works on an ordinary generator','ok rides out a short surge','ok only the overloaded line trips','ok never resets by itself',
    'ok tripped line is not billed','ok trips again while overloaded','ok supplier and customer are told','ok no billing while the supply breaker is open',
    'ok shortage is not a trip','ok breakers survive a restart','ok nothing billed for the restart','ok open lines stay open after a restart',
    'ok unwired line is forgotten','ok a sold line is off while nothing can be billed','ok lines nobody pays for stay on','ok accounting returns once the save works','ok the customer has power again and pays for it, 31100'){
    if($trips -notcontains "[lab] $test"){throw "Missing $test"}
}
foreach($test in 'ok a wall separates two rooms','ok only the heat pump works in the cold','ok mending it seals the room','ok and separate again','ok heat mode never cools',
    'ok mode returns to automatic','ok the duct tool is loaded','ok strangers cannot cut ducts','ok cutting one vent leaves the other','ok links and ducts survive a restart','ok depth is measured from the ground around','ok pine_forest in Winter snows','ok desert in Winter rains','ok wasteland in Winter rains','ok burnt_forest in Winter rains','ok units start again by themselves','ok only people inside feel it','ok never worse than shelter alone','ok the stock shelter rule is replaced','ok comfort effect is loaded','ok a powered room at 70 is restful','ok nor one without power','ok nothing follows a player into another world','ok a neighbour''s vent in the room does not spoil it',
    "ok the game's own temperature call is connected",'ok removed equipment is forgotten','ok a vent outdoors says so','ok equipment and fuel survive a restart','ok wiring survives'){
    if($rooms -notcontains "[lab] $test"){throw "Missing $test"}
}
foreach($test in 'ok a blast breaks the duct for every vent behind it','ok one click repairs it','ok a smashed ceiling brings the duct down',
    'ok taking a block away gently leaves the duct alone','ok only long spans are at risk','ok only the long span falls','ok a fallen line is reported'){
    if($rooms -notcontains "[lab] $test"){throw "Missing $test"}
}
foreach($test in 'ok a first wire starts the company and the plant','ok machines chain through each other','ok Dukes come out of the pack','ok nothing flows before somebody signs up'){
    if($pages -notcontains "[lab] $test"){throw "Missing $test"}
}
foreach($test in '^\[lab\] ok joined rooms mix their air ','^\[lab\] ok a \d+ W supply cools the home','^\[lab\] ok the furnace covers a weak supply','^\[lab\] ok a storm catches the long line'){if(!($rooms -match $test)){throw "Missing $test"}}
if($looks -notcontains '[lab] ok a discarded machine leaves the shared materials alone' -or $looks -notcontains '[lab] ok the next machine placed keeps its look'){throw 'Discarded machines take shared materials with them'}
$rooms|Set-Content research\climate.txt
$trips|Set-Content research\breakers.txt
$plant|Set-Content research\plant.txt
$branches|Set-Content research\shared.txt
$main|Set-Content research\integration.txt
$dyn|Set-Content research\dynamic.txt
$sites|Set-Content research\survey.txt
$exterior|Where-Object { $_ -like '[[]lab]*' }|Set-Content research\reset-exterior.txt
Write-Output 'Verified definitions, integration, switches, charging, site surveys, reset, restart, shared supply, notices, pooled plants, breakers, climate, models, screens, the show plant and the manager app.'
