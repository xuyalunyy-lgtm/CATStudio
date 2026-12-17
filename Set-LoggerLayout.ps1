# Logger.dll, dialog 103 (DLGTEMPLATEEX). Only the five button rectangles change.
[CmdletBinding()]
param([switch]$Restore)
if(!$Restore){throw 'Logger patch disabled: loading failed. Use -Restore to recover.'}
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$target=Join-Path $root 'Exec\Logger.dll'
$backup=Join-Path $root 'CAT_Daily\Backups\LoggerLayout\Logger.dll.original'
$original='C9D28928D2D72A9EF87EAAB9A2B39BB396B7A155F375CBA3582A743DB9778DFB'
$layout='E915580191AE00274AF73765EAAC1B1AF02C4EE53826BE2B20E98291D2083E1B'
$expected=if($Restore){$original}else{$layout}
$current=(Get-FileHash -LiteralPath $target).Hash
if($current -eq $expected){Write-Output '已经是指定布局，无需更改。';return}
if($current -notin @($original,$layout)){throw 'Logger.dll 版本不匹配，已停止。'}
foreach($p in (Get-Process -Name CATStudio,CATStudio.bin -ErrorAction SilentlyContinue)){
 if(!$p.Path -or (Split-Path $p.Path) -eq (Split-Path $target)){throw '请先正常退出 CATStudio。'}
}
if(!$Restore -and !(Test-Path -LiteralPath $backup)){
 [void][IO.Directory]::CreateDirectory((Split-Path $backup))
 [IO.File]::Copy($target,$backup,$false)
}
if((Get-FileHash -LiteralPath $backup).Hash -ne $original){throw '原版备份校验失败。'}
$bytes=[IO.File]::ReadAllBytes($backup)
if(!$Restore){
 $buttons=@(
  @(0x79054,10111,9,121,80,15),
  @(0x79158,10155,95,121,80,15),
  @(0x79180,10146,9,139,57,15),
  @(0x791b0,10145,71,139,57,15),
  @(0x791e0,10144,133,139,42,15)
 )
 foreach($b in $buttons){
  $offset=$b[0]
  if([BitConverter]::ToInt32($bytes,$offset+20) -ne $b[1]){throw '按钮编号校验失败'}
  for($i=0;$i -lt 4;$i++){
   [BitConverter]::GetBytes([int16]$b[$i+2]).CopyTo($bytes,($offset+12+2*$i))
  }
 }
}
$tmp=$target+'.'+[guid]::NewGuid().ToString('N')+'.tmp'
try{
 [IO.File]::WriteAllBytes($tmp,$bytes)
 if((Get-FileHash -LiteralPath $tmp).Hash -ne $expected){throw '布局校验失败。'}
 if((Get-FileHash -LiteralPath $target).Hash -ne $current){throw '安装期间文件已更改。'}
 [IO.File]::Replace($tmp,$target,[NullString]::Value)
 if((Get-FileHash -LiteralPath $target).Hash -ne $expected){throw '写入后校验失败。'}
 if($Restore){Write-Output '已恢复原版 Logger 布局。'}else{Write-Output '已加宽 Logger 按钮。'}
}finally{
 if(Test-Path -LiteralPath $tmp){Remove-Item -LiteralPath $tmp -Force}
}
