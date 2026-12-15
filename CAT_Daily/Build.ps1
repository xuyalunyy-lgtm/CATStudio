$ErrorActionPreference='Stop'
Push-Location $PSScriptRoot
try {
  $net="$env:WINDIR\Microsoft.NET\Framework\v4.0.30319"
  function Build-CatEntry([string]$output,[string[]]$files) {
    & "$net\csc.exe" /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 /win32icon:Launcher.ico "/out:$output" "/lib:$net\WPF" /r:UIAutomationClient.dll,UIAutomationTypes.dll,WindowsBase.dll,Accessibility.dll,Microsoft.VisualBasic.dll $files
    if($LASTEXITCODE){throw "编译失败 $output"}
  }
  Build-CatEntry 'CAT-Tips.exe' (Get-ChildItem Source\*.cs -Exclude Launcher.cs | Select-Object -ExpandProperty FullName)
  $entry='..\Exec\CATStudio.exe'
  if((Test-Path $entry) -and !(Test-Path '..\Exec\CATStudio.bin') -and (Get-Item $entry).Length -gt 65536){throw '请在 CAT-History 内编译，保留厂商原文件。'}
  Build-CatEntry $entry @('Source\Launcher.cs')
  $check=Start-Process -FilePath "$PSScriptRoot\CAT-Tips.exe" -ArgumentList '--check' -WindowStyle Hidden -Wait -PassThru
  if($check.ExitCode){throw (Get-Content "$env:TEMP\CATtip_check.txt" -Raw)}
  Get-Content "$env:TEMP\CATtip_check.txt"
} finally {Pop-Location}
