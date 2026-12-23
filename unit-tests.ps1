$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$dir=New-Item -ItemType Directory -Force "run\test-$([guid]::NewGuid().ToString('N'))"
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo "/out:$dir\Accounts.exe" tests\AccountsTest.cs src\UtilityBook.cs src\MeterStore.cs src\ServiceAgreement.cs src\PlantUnit.cs src\Statement.cs src\Restoration.cs src\Dispatch.cs src\PlanPreview.cs tests\DispatchCases.cs
if($LASTEXITCODE){throw 'Test compilation failed'}
& "$dir\Accounts.exe" "$dir\book.xml"
if($LASTEXITCODE){throw 'Tests failed'}
