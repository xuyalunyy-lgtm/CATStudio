# Windows PowerShell, .NET Framework. Validate against detached copies and read-only local database samples.
param([string]$InstallRoot=(Split-Path (Split-Path $PSScriptRoot -Parent) -Parent))
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$ui=[Reflection.Assembly]::LoadFile("$root\CAT_Daily\CAT-Tips.exe").GetType("StudioCheck",$true)
$entry=[Reflection.Assembly]::LoadFile("$root\Exec\CATStudio.exe").GetType("Launcher",$true)
$flags=[Reflection.BindingFlags]'Static,Public,NonPublic'
function Invoke-StudioCheck([string]$method,[object[]]$values){
 $ui.GetMethod($method,$flags).Invoke($null,$values)
}
Invoke-StudioCheck Verify @()
# In this test process only, use the directory of the real installation for read-only inspection.
$ui.GetField("root",$flags).SetValue($null,"$InstallRoot\Exec")
$ui.GetField("dbroot",$flags).SetValue($null,"$InstallRoot\Exec\DB\Online0")
$ui.GetField("home",$flags).SetValue($null,"$InstallRoot\CAT_Daily")
$r=Invoke-StudioCheck Collect @(0,$null)
$r.info.Split([char]10) | Select-Object -First 4
"Logger ids: "+(($r.ids|ForEach-Object {$_.ToString('X8')}) -join ',')
if((Invoke-StudioCheck Modules @()) -ne ''){throw 'module verification failed'}
foreach($e in $r.files){
 "Loaded $($e.kind) "+$e.version.ToString("X8")
}
$test=Join-Path $env:TEMP ('CAT-path-'+[Guid]::NewGuid())
New-Item -ItemType Directory "$test\Exec\Config","$test\CAT_Daily","$test\DB" | Out-Null
try{
 $xml="$test\Exec\Config\CATStudio_Daily_Online.xml"
 $request="$test\CAT_Daily\DailyPath.request"
 $src='<config><Logger><LogPath>D:\old</LogPath></Logger><rest>中文</rest></config>'
 [IO.File]::WriteAllText($xml,$src)
 [IO.File]::WriteAllText($request,'D:\different')
 $blocked=$false
 try{$entry.GetMethod('ApplyLogPath').Invoke($null,@("$test\Exec"))}catch{$blocked=$true}
 if(!$blocked -or [IO.File]::ReadAllText($xml) -ne $src){throw 'conflict guard failed'}
 [IO.File]::WriteAllText($request,'D:\old')
 $entry.GetMethod('ApplyLogPath').Invoke($null,@("$test\Exec"))
 $copy=Get-ChildItem "$test\CAT_Daily\Backups" -Recurse -Filter *.xml
 if([IO.File]::ReadAllText($xml) -ne $src.Replace('D:\old',"$test\Exec\Bin Logs") -or [IO.File]::ReadAllText($copy.FullName) -ne $src -or (Test-Path $request)){throw 'daily path failed'}
 [IO.File]::WriteAllText("$test\DB\modem.mdb.txt","TxtDbHeader"+[Environment]::NewLine+"DbVersion"+[Environment]::NewLine+"5460,47"+[Environment]::NewLine+"<end>")
 [IO.File]::WriteAllText("$test\DB\App_DB.txt","DbVersion"+[Environment]::NewLine+"356251983,0"+[Environment]::NewLine+"<end>")
 [IO.File]::WriteAllText("$test\DB\test.mdb","unknown")
 $r=Invoke-StudioCheck Collect @(0,"$test\DB")
 $files=@($r.files|Where-Object {$_.file.StartsWith($test)})
 if($files.Count -ne 3 -or $files.version -notcontains 5460 -or $files.version -notcontains 356251983 -or $files.version -notcontains 0){throw 'scan failed'}
 'Folder scan, no UE, known CRC, unknown MDB, path conflict and rollback backup OK'
}finally{Remove-Item -LiteralPath $test -Recurse -Force}
