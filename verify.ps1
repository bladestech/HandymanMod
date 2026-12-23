param([string[]]$Lines=(Get-Content "$PSScriptRoot\results.txt"))
$stage=0
$expected=@(3,2,3,1,0,3)
$fuel=100
$buffer=0
$ready=$false
foreach($line in $Lines){
    if($line -match 'stage=(\d+) mask=(\d+)'){
        $mask=[int]$Matches[2]
        if([int]$Matches[1] -ne $stage+1 -or $mask -ne $expected[$stage]){throw 'Unexpected chunk sequence'}
    }
    if($line -match 'attached=(\w+),(\w+) same=True,True fuel=(\d+) buffer=(\d+)'){
        if([bool]::Parse($Matches[1]) -ne [bool]($mask -band 1) -or [bool]::Parse($Matches[2]) -ne [bool]($mask -band 2)){throw 'Attachment mismatch'}
        if($fuel -ne [int]$Matches[3] -or $buffer -ne [int]$Matches[4]){throw 'State changed outside controlled updates'}
        $ready=$true
    }
    if($line -match 'after 2500 fuel=(\d+) buffer=(\d+) used=7 powered=True'){
        if(!$ready){throw 'Missing initial state'}
        # V3.5.0 generatorbank converts one fuel unit to 11,250 internal units.
        $spent=($fuel-[int]$Matches[1])*11250+$buffer-[int]$Matches[2]
        if($spent -ne 2500*7){throw "Unexpected draw $spent"}
        $fuel=[int]$Matches[1]
        $buffer=[int]$Matches[2]
        $ready=$false
        $stage++
    }
}
if($stage -ne 6 -or $Lines -notcontains '[probe] complete'){throw 'Incomplete trial'}
Write-Output 'All six phases passed. Each consumed 17,500 internal units.'
