param([Parameter(Mandatory=$true)][ValidateSet('baseline','v1.0','v1.1','v1.2','v1.3','v1.3.1','v1.4','v1.5','v1.6','v1.7','v1.7.1','v1.8','v1.8.1','v1.9','v2.0','v2.1','v2.2','v2.2.1','v2.3','v2.4','v2.5','v2.6','v2.7','v2.8','v2.9','v3.0','v3.1','v3.2','v3.3','v3.4','v3.7','v3.8')]$Version)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
if(!(Test-Path "$root\CAT_Daily") -or !(Test-Path "$root\Exec\CATStudio.exe")){throw '请从工程中的 CAT-History 运行'}
if(Get-Process CATStudio,CATStudio.bin,CAT-Tips,CAT-Hints,CAT-Context,日志助手 -ErrorAction SilentlyContinue){throw '请先正常退出 CATStudio 和日志助手'}
$backup=Join-Path $root ('CAT_Daily\Backups\Switch_'+(Get-Date -Format yyyyMMdd_HHmmss_fff))
New-Item -ItemType Directory -Path $backup | Out-Null
$stage=Join-Path $backup 'stage'
# 原厂程序不提交至 Git；每次切换先确认其内容与原始版本相同。
$vendorHash='B37FCD4218A60B823E137109743AAA624F01021B86384D288C92CD52ECE87076'
$hasCore=Test-Path -LiteralPath "$root\Exec\CATStudio.bin"
$vendor=if($hasCore){"$root\Exec\CATStudio.bin"}else{"$root\Exec\CATStudio.exe"}
if((Get-FileHash -LiteralPath $vendor).Hash -ne $vendorHash){throw '当前原厂文件不是已验证版本，已停止。'}
$single=$Version -in 'v1.8','v1.8.1','v1.9','v2.0','v2.1','v2.2','v2.2.1','v2.3','v2.4','v2.5','v2.6','v2.7','v2.8','v2.9','v3.0','v3.1','v3.2','v3.3','v3.4','v3.7','v3.8'

$files=@('CATStudio.exe','日志助手.exe','CAT_Daily/CAT-Tips.exe','CAT_Daily/CAT-Hints.exe','CAT_Daily/CAT-Context.exe','CAT_Daily/Build.ps1')
foreach($name in 'Launcher','DeskEntry','CAT-Hints','LogDesk','Review','Follow','Appearance','Import','AtFavorites','LogData','LogInput','SelfTest','Results','Health','Diagnostics','Timeline','Details','Rules','Sync','StudioCheck','Incidents'){
 $files+="CAT_Daily/Source/$name.cs"
 if($name -in 'Launcher','DeskEntry','CAT-Hints','LogDesk'){$files+="CAT_Daily/$name.cs"}
}
$paths=if($single){@('Exec/CATStudio.exe','CAT_Daily')}else{@('CATStudio.exe','日志助手.exe','CAT_Daily')}
& git.exe -c ("safe.directory="+$PSScriptRoot.Replace("\","/")) -C $PSScriptRoot archive --format=zip "--output=$backup\release.zip" $Version -- $paths
if($LASTEXITCODE){throw '无法导出指定版本'}
Expand-Archive -LiteralPath "$backup\release.zip" -DestinationPath $stage
foreach($file in ($paths+'CAT_Daily/CAT-Tips.exe')){
 if(!(Test-Path -LiteralPath "$stage\$file")){throw "缺少 $file"}
}
# 先复制并校验原厂文件，再切换入口。旧版回滚时复原原厂文件名。
if($single -or $hasCore){
 $files+=@('Exec/CATStudio.bin','Exec/CATStudio.exe')
 New-Item -ItemType Directory -Path "$stage\Exec" -Force | Out-Null
 $native=if($single){"$stage\Exec\CATStudio.bin"}else{"$stage\Exec\CATStudio.exe"}
 Copy-Item -LiteralPath $vendor -Destination $native
 if((Get-FileHash -LiteralPath $native).Hash -ne $vendorHash){throw '原厂副本校验失败'}
}
$changed=@()
try{
 foreach($file in $files){
  $dest=Join-Path $root $file
  $src=Join-Path $stage $file
  $original=Join-Path "$backup\previous" $file
  if(Test-Path -LiteralPath $dest){
   if((Test-Path -LiteralPath $src) -and (Get-FileHash -LiteralPath $dest).Hash -eq (Get-FileHash -LiteralPath $src).Hash){continue}
   New-Item -Force -ItemType Directory -Path (Split-Path $original) | Out-Null
   Move-Item -LiteralPath $dest -Destination $original
  }elseif(!(Test-Path -LiteralPath $src)){continue}
  $changed+=$file
  if(Test-Path -LiteralPath $src){
   New-Item -Force -ItemType Directory -Path (Split-Path $dest) | Out-Null
   Copy-Item -LiteralPath $src -Destination $dest
   if((Get-FileHash -LiteralPath $dest).Hash -ne (Get-FileHash -LiteralPath $src).Hash){throw "校验失败 $file"}
  }
 }
}catch{
 foreach($file in $changed){
  $dest=Join-Path $root $file
  $original=Join-Path "$backup\previous" $file
  if(Test-Path -LiteralPath $original){Copy-Item -LiteralPath $original -Destination $dest -Force}
  elseif(Test-Path -LiteralPath $dest){Move-Item -LiteralPath $dest -Destination (Join-Path $backup ([guid]::NewGuid().ToString()))}
 }
 throw
}
Write-Output "已切换到 $Version，备份在 $backup"
