param([Parameter(Mandatory=$true)][ValidateSet('baseline','v1.0','v1.1','v1.2','v1.3','v1.3.1','v1.4','v1.5','v1.6','v1.7','v1.7.1')]$Version)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
if(!(Test-Path "$root\CAT_Daily") -or !(Test-Path "$root\CATStudio.exe")){throw '请从工程中的 CAT-History 运行'}
if(Get-Process CATStudio,CAT-Tips,CAT-Hints,CAT-Context,日志助手 -ErrorAction SilentlyContinue){throw '请先正常退出 CATStudio 和日志助手'}
$backup=Join-Path $root ('CAT_Daily\Backups\Switch_'+(Get-Date -Format yyyyMMdd_HHmmss_fff))
New-Item -ItemType Directory -Path $backup | Out-Null
$stage=Join-Path $backup 'stage'
# 只切换增强组件。保留用户配置、收藏、日志和厂商程序。
$files=@('CATStudio.exe','日志助手.exe','CAT_Daily/CAT-Tips.exe','CAT_Daily/CAT-Hints.exe','CAT_Daily/CAT-Context.exe','CAT_Daily/Build.ps1')
foreach($name in 'Launcher','DeskEntry','CAT-Hints','LogDesk','Review','Follow','Appearance','Import','AtFavorites','LogData','LogInput','SelfTest','Results','Health'){
 $files+="CAT_Daily/Source/$name.cs"
 if($name -in 'Launcher','DeskEntry','CAT-Hints','LogDesk'){$files+="CAT_Daily/$name.cs"}
}
& git -C $PSScriptRoot archive --format=zip "--output=$backup\release.zip" $Version -- CATStudio.exe 日志助手.exe CAT_Daily
if($LASTEXITCODE){throw '无法导出指定版本'}
Expand-Archive -LiteralPath "$backup\release.zip" -DestinationPath $stage
foreach($file in 'CATStudio.exe','日志助手.exe','CAT_Daily/CAT-Tips.exe'){
 if(!(Test-Path -LiteralPath "$stage\$file" -PathType Leaf)){throw "缺少 $file"}
}
# 只有带监测模块的版本提供 Exec 的增强入口。原厂 Exec/CATStudio.exe 不在切换列表。
$entry='Exec/CATStudio 增强版.exe'
$files+=$entry
if(Test-Path -LiteralPath "$stage/CAT_Daily/Source/Health.cs"){
 New-Item -ItemType Directory -Path "$stage/Exec" -Force | Out-Null
 Copy-Item -LiteralPath "$stage/CATStudio.exe" -Destination "$stage/$entry"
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
