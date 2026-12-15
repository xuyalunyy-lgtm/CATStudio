# 通过独立的 32 位虚拟列表验证读取、列映射、筛选、取消和数据保留。仅运行临时测试实例。
$ErrorActionPreference='Stop'
$qa=Join-Path $env:TEMP ('CATImport_'+[Guid]::NewGuid())
New-Item -ItemType Directory "$qa\Exec","$qa\CAT_Daily" | Out-Null
$net="$env:WINDIR\Microsoft.NET\Framework\v4.0.30319"
@'
using System;
using System.Windows.Forms;
using System.Drawing;
using System.IO;
class TestView {
 [STAThread]static void Main(string[] args){
  var f=new Form{Text="ASR CATStudio 3.1.4.89 - MiniViewer",StartPosition=FormStartPosition.Manual,Location=new Point(-19000,-19000),ShowInTaskbar=true,Size=new Size(900,600)};
  var l=new ListView{Dock=DockStyle.Fill,View=View.Details,VirtualMode=true,VirtualListSize=1000,FullRowSelect=true};
  foreach(string title in new[]{"Index","UE Time Stamp","Data","Cell","PC Time Stamp"})l.Columns.Add(title,150);
  l.RetrieveVirtualItem+=(s,e)=>e.Item=new ListViewItem(new[]{(e.ItemIndex+5001).ToString(),"12:00:00.010","APP 中文, test: "+e.ItemIndex+" ERROR","36","12:00:00.011"});
  f.Controls.Add(l);
  f.Shown+=delegate{f.BeginInvoke(new Action(()=>{f.Show();}));File.WriteAllText(args[0],l.Handle.ToString());};
  var t=new Timer{Interval=30000};t.Tick+=delegate{f.Close();};t.Start();Application.Run(f);
 }
}
'@ | Set-Content -Encoding UTF8 -LiteralPath "$qa/Mock.cs"

& "$net\csc.exe" /nologo /target:winexe /platform:x86 "/out:$qa\Exec\CATStudio.bin" "$qa\Mock.cs"
$si=[Diagnostics.ProcessStartInfo]::new("$qa\Exec\CATStudio.bin",('"'+$qa+'\hwnd"'))
$si.UseShellExecute=$false
$si.WindowStyle='Hidden'
$p=[Diagnostics.Process]::Start($si)
for($i=0;$i -lt 50 -and !(Test-Path "$qa\hwnd");$i++){Start-Sleep -Milliseconds 100}
@'
using System;
using System.Windows.Forms;
using System.Diagnostics;
using System.Linq;
partial class LogDesk{
 public static void ButtonTest(){
  testing=true;
  using(var w=new LogDesk()){
   w.ShowInTaskbar=false;w.StartPosition=FormStartPosition.Manual;w.Location=new System.Drawing.Point(-20000,-20000);
   Exception failure=null;
   w.Shown+=delegate{w.BeginInvoke(new Action(delegate{
   try{
   w.importButton.PerformClick();
   var sw=Stopwatch.StartNew();
   while(w.loading&&sw.ElapsedMilliseconds<17000){Application.DoEvents();System.Threading.Thread.Sleep(10);}
   Console.WriteLine(w.status.Text+" "+w.importButton.Text);
   if(w.all.Count!=1000||w.all[999].body!="APP 中文, test: 999 ERROR"||w.all[0].ue!="12:00:00.010"||w.all[0].pc!="12:00:00.011"||w.all[0].no!="5001")throw new Exception("data");
   w.fold.Checked=true;w.search.Text="test: 999 ";w.RefreshRows();
   if(w.ResultRows().Count()!=1||w.ResultRows().First().no!="6000")throw new Exception("filter");
   w.ResetFilters();w.RefreshRows();
   w.importButton.PerformClick();w.importButton.PerformClick();
   while(w.loading&&sw.ElapsedMilliseconds<20000){Application.DoEvents();System.Threading.Thread.Sleep(10);}
   Console.WriteLine(w.status.Text+" "+w.loading+" "+sw.ElapsedMilliseconds);
   if(w.all.Count!=1000||w.loading||!w.status.Text.Contains("已取消导入"))throw new Exception("cancel");
   }catch(Exception ex){failure=ex;}finally{w.Close();}
   }));};
   Application.Run(w);if(failure!=null)throw failure;
  }
 }
}
class TestImport{
 [STAThread]static void Main(){try{LogDesk.ButtonTest();}catch(Exception ex){Console.WriteLine(ex);Environment.ExitCode=1;}}
}
'@ | Set-Content -Encoding UTF8 -LiteralPath "$qa/Check.cs"
$extra=(Get-ChildItem "$PSScriptRoot/../CAT_Daily/Source/*.cs" -Exclude Launcher.cs,DeskEntry.cs | Select-Object -ExpandProperty FullName)
try{ & "$net\csc.exe" /nologo /codepage:65001 "/lib:$net\WPF" /r:UIAutomationClient.dll,UIAutomationTypes.dll,WindowsBase.dll,Accessibility.dll,Microsoft.VisualBasic.dll "/out:$qa\CAT_Daily\Check.exe" "$qa\Check.cs" /main:TestImport $extra
if($LASTEXITCODE){throw "测试程序编译失败"}
& "$qa\CAT_Daily\Check.exe" (Get-Content "$qa\hwnd")
if($LASTEXITCODE){throw "测试失败"}
}finally{if(!$p.HasExited -and $p.Path -eq "$qa\Exec\CATStudio.bin"){Stop-Process -InputObject $p}}
