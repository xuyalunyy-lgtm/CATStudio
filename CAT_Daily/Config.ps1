param([ValidateSet('Backup','Restore','Original','Verify')][string]$Action='Backup')
$ErrorActionPreference='Stop'
$root=Join-Path (Split-Path $PSScriptRoot -Parent) 'Exec'
$vault=Join-Path $PSScriptRoot 'Backups'
$names=@('WorkspaceList.ini','CATStudio_GenericTarget_Online.xml','CATStudio_GenericTarget_Offline.xml','CATStudio_Daily_Online.xml','Diag_Color.csv','GKI_Color.csv','diag_setting.csv','gki_setting.csv')
function New-CatSnapshot([string]$kind){
 $dir=Join-Path $vault ($kind+'_'+(Get-Date -Format 'yyyyMMdd_HHmmss_fff'))
 foreach($sub in @('Config','Filter Files')){
  $dst=New-Item -ItemType Directory -Path (Join-Path $dir $sub) -Force
  $files=Get-ChildItem -LiteralPath (Join-Path $root $sub) -File
  foreach($f in $files){
   if(($sub -eq 'Config' -and $names -contains $f.Name) -or ($sub -eq 'Filter Files' -and $f.Extension -eq '.csv')){
    Copy-Item -LiteralPath $f.FullName -Destination $dst.FullName
    if((Get-FileHash -LiteralPath $f.FullName).Hash -ne (Get-FileHash -LiteralPath (Join-Path $dst.FullName $f.Name)).Hash){throw 'Backup mismatch'}
   }
  }
 }
 $list=foreach($f in Get-ChildItem -LiteralPath $dir -File -Recurse){
  [pscustomobject]@{Sub=$f.Directory.Name;Name=$f.Name;Hash=(Get-FileHash -LiteralPath $f.FullName).Hash}
 }
 $list | Export-Csv -LiteralPath (Join-Path $dir 'manifest.csv') -Encoding UTF8 -NoTypeInformation
 Write-Host "Backup verified: $dir"
}
if($Action -ne 'Verify' -and (Get-Process CATStudio -ErrorAction SilentlyContinue)){throw 'Close CATStudio first.'}
if($Action -eq 'Backup'){New-CatSnapshot 'Saved';exit 0}
$set=Get-ChildItem -LiteralPath $vault -Directory -Filter 'Saved_*' | Sort-Object Name
$dir=if($Action -eq 'Original'){@($set)[0].FullName}else{@($set)[-1].FullName}
if(!$dir){throw 'No backup found'}
$items=Import-Csv -LiteralPath (Join-Path $dir 'manifest.csv')
if(!($items.Name -contains 'WorkspaceList.ini')){throw 'Missing workspace list'}
$plan=foreach($i in $items){
 if($i.Name -ne [IO.Path]::GetFileName($i.Name) -or $i.Name.Contains(':') -or !(($i.Sub -eq 'Config' -and $names -contains $i.Name) -or ($i.Sub -eq 'Filter Files' -and $i.Name -like '*.csv'))){throw 'Unexpected file'}
 $rel=Join-Path $i.Sub $i.Name
 $src=Join-Path $dir $rel
 if((Get-FileHash -LiteralPath $src).Hash -ne $i.Hash){throw "Damaged backup: $src"}
 [pscustomobject]@{Src=$src;Dst=(Join-Path $root $rel);Hash=$i.Hash}
}
Write-Host "Verified $($plan.Count) files in $dir"
if($Action -eq 'Verify'){exit 0}
if((Read-Host 'Restore these settings? Type YES to confirm') -cne 'YES'){exit 0}
New-CatSnapshot 'BeforeRestore'
foreach($i in $plan){
 Copy-Item -LiteralPath $i.Src -Destination $i.Dst -Force
 if((Get-FileHash -LiteralPath $i.Dst).Hash -ne $i.Hash){throw "Verify failed: $($i.Dst)"}
}
Write-Host 'Restored and verified.'

