param([string]$Sculta="$PSScriptRoot\..\run\sculta\sculta.exe")
$ErrorActionPreference='Stop'
$source="$PSScriptRoot\HM07.sculta"
$model="$PSScriptRoot\HM07.glb"
& $Sculta eval --scene --strict --out $model $source | Out-Null
if($LASTEXITCODE){throw 'Sculta export failed'}
$report=& $Sculta inspect --json $model | ConvertFrom-Json
if($LASTEXITCODE -or !$report.ok){throw 'Sculta inspection failed'}
$mesh=$report.invariants
if($mesh.boundary_edges -or $mesh.non_manifold_edges -or $mesh.non_manifold_verts -or $mesh.degenerate_faces -or $mesh.nan_verts -or !$mesh.consistent_winding){throw 'Invalid meter mesh'}
function Assert-Position($actual,$expected){
    if($actual.Count -ne 3){throw 'Missing position'}
    foreach($axis in 0..2){
        if([Math]::Abs($actual[$axis]-$expected[$axis]) -gt 0.0001){throw "Unexpected position $actual"}
    }
}
Assert-Position $mesh.bbox_min @(-0.160,-0.179,-0.275)
Assert-Position $mesh.bbox_max @(0.160,0,0.224)
foreach($name in 'Inlet','Outlet','Pointer','Pilot','Back'){
    $part=@($report.parts|Where-Object name -CEQ $name)
    if($part.Count -ne 1){throw "Expected one $name"}
    $bounds=$part[0].invariants
    if($name -in 'Inlet','Outlet'){
        $x=if($name -eq 'Inlet'){-0.082}else{0.082}
        Assert-Position @((($bounds.bbox_min[0]+$bounds.bbox_max[0])/2),(($bounds.bbox_min[1]+$bounds.bbox_max[1])/2),$bounds.bbox_min[2]) @($x,-0.072,-0.275)
    }
}
& $Sculta render --scene --camera "$PSScriptRoot\camera.json" --out "$PSScriptRoot\HM07.png" $source | Out-Null
if($LASTEXITCODE){throw 'Sculta preview failed'}
"Verified $($report.parts.Count) parts, $($mesh.tris) triangles, mounting bounds and terminals."
