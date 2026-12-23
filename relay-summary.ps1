$ErrorActionPreference='Stop'
$logs=Get-ChildItem "$PSScriptRoot\run\relay\*.log" | Sort-Object Name
$rows=foreach($file in $logs){
    foreach($line in (Select-String '^\[relay\] t=' $file).Line){
        if($line -notmatch 'fuel='){continue}
        $data=[ordered]@{boot=$file.BaseName;phase=$line.Split(' ')[2]}
        foreach($pair in [regex]::Matches($line,'(\w+)=(\w+)')){$data[$pair.Groups[1].Value]=$pair.Groups[2].Value}
        [pscustomobject]$data
    }
}
$rows | Export-Csv "$PSScriptRoot\relay-results.csv" -NoTypeInformation
$rows | Group-Object boot,phase,players,src,dst,mid,links,watts,light | Select-Object Count,Name
