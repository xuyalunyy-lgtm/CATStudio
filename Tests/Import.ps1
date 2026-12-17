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
  var f=new Form{Text="ASR CATStudio 3.1.4.89 - LogViewer",StartPosition=FormStartPosition.Manual,Location=new Point(-19000,-19000),ShowInTaskbar=true,Size=new Size(900,600)};
  var l=new ListView{Dock=DockStyle.Fill,View=View.Details,VirtualMode=true,VirtualListSize=1000,FullRowSelect=true};
  foreach(string title in new[]{"Index","Data","Length","PC Time Stamp","UE Time Stamp"})l.Columns.Add(title,150);
  int offset=5001;
  bool shrunk=false;
  l.RetrieveVirtualItem+=(s,e)=>{
   if(!shrunk&&e.ItemIndex==120&&File.Exists(args[0]+".shrink")){
    shrunk=true;
    f.BeginInvoke(new Action(()=>{l.VirtualListSize=47;File.WriteAllText(args[0]+".changed","1");}));
   }
   e.Item=new ListViewItem(new[]{(e.ItemIndex+offset).ToString(),"APP 中文, test: "+(e.ItemIndex+(offset==5011?10:0))+" ERROR","36","12:00:00.011","12:00:00.010"});
  };
  // 与主表同时存在的辅助表和 MiniViewer，均带 Index 和 Data。
  var aux=new ListView{Dock=DockStyle.Bottom,Height=76,View=View.Details};
  foreach(string c in new[]{"Index","Data","Length"})aux.Columns.Add(c,110);
  aux.Items.Add(new ListViewItem(new[]{"1","辅助表","6"}));
  var mini=new ListView{Dock=DockStyle.Right,Width=190,View=View.Details};
  foreach(string c in new[]{"Index","UE Time Stamp","Data","Cell"})mini.Columns.Add(c,80);
  mini.Items.Add(new ListViewItem(new[]{"2","12:34:56","MiniViewer","0"}));
  f.Controls.Add(l);f.Controls.Add(aux);f.Controls.Add(mini);
  File.WriteAllText(args[0]+".pid",System.Diagnostics.Process.GetCurrentProcess().Id.ToString());
  bool stalled=false;
  var switcher=new Timer{Interval=80};
  switcher.Tick+=delegate{
   if(!stalled&&File.Exists(args[0]+".stall")){
    stalled=true;System.Threading.Thread.Sleep(8500);
    File.WriteAllText(args[0]+".awake","1");
   }
   if(File.Exists(args[0]+".append")&&l.VirtualListSize==1000){l.VirtualListSize=1001;File.WriteAllText(args[0]+".grown","1");}
   if(offset==5001&&File.Exists(args[0]+".roll")&&!File.Exists(args[0]+".rolled")){offset=5011;l.Invalidate();File.WriteAllText(args[0]+".rolled","1");}
   if(offset==5011&&File.Exists(args[0]+".reset")){offset=5001;l.Invalidate();File.WriteAllText(args[0]+".resetok","1");}
   if(offset==5001&&File.Exists(args[0]+".flip")){
    offset=9001;l.Invalidate();File.WriteAllText(args[0]+".flipped","1");
   }
   if(File.Exists(args[0]+".mini")){
    switcher.Stop();f.Text="ASR CATStudio 3.1.4.89 - MiniViewer";l.Hide();aux.Hide();File.WriteAllText(args[0]+".ready","1");
   }
  };switcher.Start();
  f.Shown+=delegate{f.BeginInvoke(new Action(()=>{f.Show();}));File.WriteAllText(args[0],l.Handle.ToString());};
  var t=new Timer{Interval=55000};t.Tick+=delegate{f.Close();};t.Start();Application.Run(f);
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
 public static void ButtonTest(string flag){
  testing=false; // 独立临时目录，验证真实启动时的自动同步。
  using(var w=new LogDesk()){
   w.ShowInTaskbar=false;w.StartPosition=FormStartPosition.Manual;w.Location=new System.Drawing.Point(-20000,-20000);
   Exception failure=null;
   w.Shown+=delegate{w.BeginInvoke(new Action(delegate{
   try{
   var sw=Stopwatch.StartNew();
   while(w.loading&&sw.ElapsedMilliseconds<17000){Application.DoEvents();System.Threading.Thread.Sleep(10);}
   Console.WriteLine("1000 rows ms="+sw.ElapsedMilliseconds+" "+w.status.Text+" "+w.importButton.Text);
   if(w.all.Count!=1000||w.all[999].body!="APP 中文, test: 999 ERROR"||w.all[0].ue!="12:00:00.010"||w.all[0].pc!="12:00:00.011"||w.all[0].no!="5001")throw new Exception("data");
   if(!w.sync.Checked||w.grid.FirstDisplayedScrollingRowIndex<900)throw new Exception("auto follow");
   for(int i=0;i<15;i++)w.ViewerPace(true);
   if(w.ticker.Interval!=6000)throw new Exception("idle pacing");
   w.Hide();Application.DoEvents();
   if(w.ticker.Enabled||w.poll.Enabled||w.awake)throw new Exception("hidden timers");
   w.Show();Application.DoEvents();
   if(!w.ticker.Enabled||w.ticker.Interval!=2000||!w.awake)throw new Exception("visible timers");
   w.SetHostHung(true);
   if(w.ticker.Enabled||w.loading||w.importer!=null&&!w.importer.CancellationPending)throw new Exception("cancel pending");
   while(w.importer!=null&&sw.ElapsedMilliseconds<21000){Application.DoEvents();System.Threading.Thread.Sleep(10);}
   w.SetHostHung(false);
   while(w.loading&&sw.ElapsedMilliseconds<23000){Application.DoEvents();System.Threading.Thread.Sleep(10);}
   if(w.loading||w.all.Count!=1000)throw new Exception("resume");
   Console.WriteLine("idle, hide, restore and cancellation OK");
   var monitor=new CatHealth(flag+".log");
   using(var host=Process.GetProcessById(int.Parse(System.IO.File.ReadAllText(flag+".pid")))){
    monitor.Observe(host,w.ActivityLabel,"准备停止抓包");
    var snapshot=w.all;
    w.ticker.Stop();
    System.IO.File.WriteAllText(flag+".stall","1");
    bool observed=false;var wait=Stopwatch.StartNew();
    while(wait.ElapsedMilliseconds<14000){
     Application.DoEvents();System.Threading.Thread.Sleep(150);
     host.Refresh();monitor.Observe(host,w.ActivityLabel);
     w.SetHostHung(monitor.Hung);
     if(monitor.Hung){
      observed=true;w.TickViewer();w.ImportPage();
      if(w.importer!=null||w.ticker.Enabled||w.all!=snapshot)throw new Exception("blocked import");
     }
     if(System.IO.File.Exists(flag+".awake")&&!monitor.Hung)break;
    }
    monitor.End();
    var trace=System.IO.File.ReadAllText(flag+".log");
    Console.WriteLine(trace);
    if(!observed||!trace.Contains("窗口恢复")||!trace.Contains("助手[")||trace.Contains("APP 中文")||!w.ticker.Enabled||!w.sync.Checked)throw new Exception("hang recovery");
    while(w.loading&&wait.ElapsedMilliseconds<18000){Application.DoEvents();System.Threading.Thread.Sleep(10);}
    if(w.loading||w.all!=snapshot)throw new Exception("snapshot after recovery");
   }
   sw.Restart();
   w.grid.FirstDisplayedScrollingRowIndex=2;
   w.SetHostHung(true);w.SetHostHung(false);
   if(w.ticker.Enabled||w.importer!=null)throw new Exception("manual pause lost");
   if(w.sync.Checked)throw new Exception("scroll pause");
   Console.WriteLine("auto startup, tail and scroll pause OK");
   w.fold.Checked=true;w.search.Text="test: 999 ";w.RefreshRows();
   if(w.ResultRows().Count()!=1||w.ResultRows().First().no!="6000")throw new Exception("filter");
   w.ResetFilters();w.RefreshRows();
   w.importButton.PerformClick();w.importButton.PerformClick();
   while(w.loading&&sw.ElapsedMilliseconds<20000){Application.DoEvents();System.Threading.Thread.Sleep(10);}
   Console.WriteLine(w.status.Text+" "+w.loading+" "+sw.ElapsedMilliseconds);
   if(w.all.Count!=1000||w.loading||!w.status.Text.Contains("已取消导入"))throw new Exception("cancel");
   var first=w.all[0];
   System.IO.File.WriteAllText(flag+".append","1");
   sw.Restart();while(!System.IO.File.Exists(flag+".grown")&&sw.ElapsedMilliseconds<2000)System.Threading.Thread.Sleep(20);
   w.sync.PerformClick();
   while(w.loading&&sw.ElapsedMilliseconds<5000){Application.DoEvents();System.Threading.Thread.Sleep(10);}
   Console.WriteLine("append ms="+sw.ElapsedMilliseconds+" rows="+w.all.Count+" sync="+w.sync.Checked+" "+w.status.Text+" ref="+(w.all[0]==first)+" grown="+System.IO.File.Exists(flag+".grown"));if(w.all.Count!=1001||w.all[0]!=first||w.all[1000].no!="6001")throw new Exception("incremental");
   w.PauseSync();Console.WriteLine("incremental OK");
   w.across.PerformClick();
   var expected=w.all[10];
   System.IO.File.WriteAllText(flag+".roll","1");
   sw.Restart();while(!System.IO.File.Exists(flag+".rolled")&&sw.ElapsedMilliseconds<2000)System.Threading.Thread.Sleep(20);
   sw.Restart();w.sync.PerformClick();
   while(w.loading&&sw.ElapsedMilliseconds<12000){Application.DoEvents();System.Threading.Thread.Sleep(10);}
   if(w.all.Count!=1011||w.all[0].no!="5001"||w.all[1010].no!="6011")throw new Exception("rolling overlap");
   w.PauseSync();w.across.PerformClick();
   Console.WriteLine("rolling 10/1001 ms="+sw.ElapsedMilliseconds+" reused="+(w.all[0]==expected));
   if(w.all[0]!=expected||w.all.Count!=1001||w.all[0].no!="5011"||w.all[1000].no!="6011"||w.all[1000].body!="APP 中文, test: 1010 ERROR")throw new Exception("rolling data");
   System.IO.File.WriteAllText(flag+".reset","1");
   sw.Restart();while(!System.IO.File.Exists(flag+".resetok")&&sw.ElapsedMilliseconds<2000)System.Threading.Thread.Sleep(20);
   System.IO.File.WriteAllText(flag+".shrink","1");
   w.importButton.PerformClick();sw.Restart();
   while(w.loading&&sw.ElapsedMilliseconds<8000){Application.DoEvents();System.Threading.Thread.Sleep(10);}
   if(w.loading||!System.IO.File.Exists(flag+".changed")||w.all.Count!=47||w.all[46].no!="5047")throw new Exception("page shrink: "+w.status.Text);
   Console.WriteLine("page shrink 1001 to 47 OK");
   w.across.PerformClick();System.IO.File.WriteAllText(flag+".flip","1");
   sw.Restart();while(!System.IO.File.Exists(flag+".flipped")&&sw.ElapsedMilliseconds<2000)System.Threading.Thread.Sleep(20);
   w.importButton.PerformClick();
   while(w.loading&&sw.ElapsedMilliseconds<5500){Application.DoEvents();System.Threading.Thread.Sleep(10);}
   w.search.Text="test: 23 ";w.RefreshRows();
   if(w.spans.Count!=2||w.all.Count!=94||w.all[47].no!="9001")throw new Exception("multi-page search");
   w.ResetFilters();w.RefreshRows();
   Console.WriteLine("two pages, two matches OK");
   string local=flag+".txt";
   System.IO.File.WriteAllText(local,"APP manual");
   w.sync.PerformClick();
   if(w.importer==null)throw new Exception("no pending sync");
   w.ReadFile(local);
   sw.Restart();
   while((w.loading||w.importer!=null||w.readingText)&&sw.ElapsedMilliseconds<5000){Application.DoEvents();System.Threading.Thread.Sleep(10);}
   if(w.across.Checked||w.history.Count!=0||w.sync.Checked||w.loading||w.importer!=null||w.all.Count!=1||w.all[0].body!="APP manual")throw new Exception("manual input race");
   Console.WriteLine("manual file wins pending sync OK");
   w.follow.PerformClick();w.Hide();Application.DoEvents();
   if(w.poll.Enabled||w.ticker.Enabled)throw new Exception("hidden file timer");
   System.IO.File.AppendAllText(local,"\nAPP resumed");
   w.Show();sw.Restart();
   while(w.loading&&sw.ElapsedMilliseconds<5000){Application.DoEvents();System.Threading.Thread.Sleep(10);}
   if(w.all.Count!=2||!w.poll.Enabled||w.ticker.Enabled)throw new Exception("file resume");
   var store=flag+".incidents";
   w.recorder=new IncidentWriter(store,new[]{"panic"},()=>"mock");
   w.FeedCapture(w.all,w.currentFile,false,true);
   w.search.Text="unrelated";w.RefreshRows();w.Hide();Application.DoEvents();
   if(!w.poll.Enabled||!w.awake)throw new Exception("armed background follow");
   System.IO.File.AppendAllText(local,"\nAPP panic hidden\nAPP after");
   sw.Restart();
   while((w.all.Count!=4||w.loading)&&sw.ElapsedMilliseconds<5000){Application.DoEvents();System.Threading.Thread.Sleep(10);}
   w.recorder.Stop();
   if(!w.recorder.Join()||System.IO.Directory.GetDirectories(store).Length!=1)throw new Exception("capture follow "+w.recorder.state);
   var dir=System.IO.Directory.GetDirectories(store)[0];
   var body=System.IO.File.ReadAllText(System.IO.Path.Combine(dir,"现场.txt"));
   if(!body.Contains("APP resumed")||!body.Contains("APP panic hidden")||!body.Contains("APP after")||!body.Contains("首次触发"))throw new Exception("capture lines");
   w.UpdateCapture();
   if(w.poll.Enabled||w.awake)throw new Exception("capture stop");
   w.Show();w.ResetFilters();w.RefreshRows();
   Console.WriteLine("background capture, filter isolation and stop flush OK");
   w.follow.PerformClick();Console.WriteLine("file follow suspend/resume OK");
   System.IO.File.WriteAllText(flag+".mini","1");
   sw.Restart();while(!System.IO.File.Exists(flag+".ready")&&sw.ElapsedMilliseconds<2000)System.Threading.Thread.Sleep(20);
   var before=w.all;w.importButton.PerformClick();
   while(w.loading&&sw.ElapsedMilliseconds<5000){Application.DoEvents();System.Threading.Thread.Sleep(10);}
   Console.WriteLine(w.status.Text);
   if(w.loading||before!=w.all||!w.status.Text.Contains("请切到 LogViewer"))throw new Exception("MiniViewer should be ignored");
   }catch(Exception ex){failure=ex;}finally{w.Close();}
   }));};
   Application.Run(w);if(failure!=null)throw failure;
  }
 }
}
class TestImport{
 [STAThread]static void Main(string[] args){try{LogDesk.ButtonTest(args[0]);}catch(Exception ex){Console.WriteLine(ex);Environment.ExitCode=1;}}
}
'@ | Set-Content -Encoding UTF8 -LiteralPath "$qa/Check.cs"
$extra=(Get-ChildItem "$PSScriptRoot/../CAT_Daily/Source/*.cs" -Exclude Launcher.cs,DeskEntry.cs | Select-Object -ExpandProperty FullName)
try{ & "$net\csc.exe" /nologo /codepage:65001 "/lib:$net\WPF" /r:UIAutomationClient.dll,UIAutomationTypes.dll,WindowsBase.dll,Accessibility.dll,Microsoft.VisualBasic.dll "/out:$qa\CAT_Daily\Check.exe" "$qa\Check.cs" /main:TestImport $extra
if($LASTEXITCODE){throw "测试程序编译失败"}
& "$qa\CAT_Daily\Check.exe" "$qa\hwnd"
if($LASTEXITCODE){throw "测试失败"}
}finally{if(!$p.HasExited -and $p.Path -eq "$qa\Exec\CATStudio.bin"){Stop-Process -InputObject $p}}
