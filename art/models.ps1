# Builds and weathers the grid equipment into Handyman/Models.
# -Fresh paints only the factory-new finish of the models already built here.
# Needs Sculta 0.4.7 and Python 3 with numpy, scipy and Pillow.
param([switch]$Fresh,[int]$AtOnce=3,[string[]]$Only=@('HG30','HS6','HB6','HX9','HL1','HL2','HL3','HM07','HP9','HP2','HT8','HC5','HH7','HF4','HV2','TH1','TH3','HR6','HR4','HW1','GC1','LT1','DT1','LG1','LG2'),[string]$Sculta="$PSScriptRoot\..\run\sculta\sculta.exe")
$ErrorActionPreference='Stop'
$work=New-Item -ItemType Directory -Force "$PSScriptRoot\..\run\art"
$out=New-Item -ItemType Directory -Force "$PSScriptRoot\..\Handyman\Models"
$icons=New-Item -ItemType Directory -Force "$work\icons" # Drawn for an inventory icon only, never shipped.
python "$PSScriptRoot\dials.py" "$out" "$PSScriptRoot\..\Handyman\UIAtlases\UIAtlas"
if($LASTEXITCODE){throw "Dial faces failed"}
if($Fresh){$Only=@($Only|Where-Object {$_ -notin 'TH3','GC1','LT1','DT1','LG1','LG2'})}
$macros=@{}
foreach($line in Get-Content "$PSScriptRoot\materials.txt"){if($line -match '^(\w+) = (.+)$'){$macros[$Matches[1]]=$Matches[2]}}
$jobs=foreach($name in $(if($Fresh){@()}else{$Only})){
    $text=[IO.File]::ReadAllText("$PSScriptRoot\$name.sculta")
    foreach($key in $macros.Keys){$text=$text.Replace("| $key()","| "+$macros[$key])}
    [IO.File]::WriteAllText("$work\$name.sculta",$text)
    $p=Start-Process $Sculta -PassThru -WindowStyle Hidden -RedirectStandardOutput "$work\$name.txt" -RedirectStandardError "$work\$name.err" -ArgumentList "eval --scene --strict --out `"$work\$name.glb`" --render `"$work\$name.png`" --view iso --size 800 `"$work\$name.sculta`""
    $null=$p.Handle
    [pscustomobject]@{Name=$name;Process=$p}
}
$bad=0
foreach($j in $jobs){
    if(!$j.Process.WaitForExit(90000)){$j.Process.Kill();"$($j.Name) timed out";$bad++;continue}
    if($j.Process.ExitCode){"$($j.Name) failed: $((Get-Content "$work\$($j.Name).err","$work\$($j.Name).txt" -Raw) -join ' ' | ForEach-Object {$_.Substring(0,[Math]::Min(500,$_.Length))})";$bad++;continue}
    $r=& $Sculta inspect --json "$work\$($j.Name).glb" | ConvertFrom-Json
    $m=$r.invariants
    if(!$r.ok -or $m.nan_verts -or $m.degenerate_faces -or !$m.consistent_winding){"$($j.Name) has mesh defects";$bad++;continue}
    "$($j.Name) $($m.tris) triangles, min $($m.bbox_min -join ' '), max $($m.bbox_max -join ' ')"
}
if($bad){throw "$bad models failed"}
# Three at a time by default. A 2048 bake needs roughly 1.5 GB, a 4096 one 4 GB.
$queue=New-Object System.Collections.Queue
foreach($n in $Only){
    $kind=switch($n){'HL1'{'wall'}'HM07'{'wall'}'HP9'{'wall'}'HP2'{'wall'}'HV2'{'wall'}'TH1'{'wall'}'TH3'{'wall'}'HW1'{'wall'}'HL2'{'ceiling'}default{'floor'}}
    $queue.Enqueue(@($n,$(if($n -in 'HG30','HX9','HC5','HH7','LG1','LG2'){4096}elseif($n -match '^(HL[12]|HM|HV|HW|TH|GC|LT|DT)'){1024}else{2048}),$kind))
}
$running=@()
while($queue.Count -or $running.Count){
    while($queue.Count -and $running.Count -lt $AtOnce){
        $q=$queue.Dequeue()
        $p=Start-Process python -PassThru -WindowStyle Hidden -RedirectStandardOutput "$work\$($q[0]).bake" -RedirectStandardError "$work\$($q[0]).err" -ArgumentList "`"$PSScriptRoot\bake.py`" `"$work\$($q[0]).glb`" `"$(if($q[0] -in 'GC1','LT1','DT1','LG1','LG2'){$icons}else{$out})`" $($q[1]) $($q[2])$(if($Fresh){' new'})"
        $p.PriorityClass='BelowNormal'
        $null=$p.Handle
        $running+=[pscustomobject]@{Name=$q[0];Process=$p}
    }
    Start-Sleep -Milliseconds 300
    foreach($r in @($running|Where-Object {$_.Process.HasExited})){
        if($r.Process.ExitCode){throw "Bake failed for $($r.Name): $(Get-Content "$work\$($r.Name).err" -Raw)"}
        Get-Content "$work\$($r.Name).bake"|Select-Object -Last 1
        $running=@($running|Where-Object {$_ -ne $r})
    }
}
