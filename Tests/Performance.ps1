# 同一台电脑上运行三次，比较中位数。managed 为加载前后托管堆差值，不包含原生窗口和进程本身。
param([ValidateSet(30000,100000)][int]$Rows=30000,[ValidateRange(0,5000)][int]$Cycles=0,[switch]$FixedRows)
$ErrorActionPreference='Stop'
$out=Join-Path $env:TEMP ("catbench_"+[Guid]::NewGuid())
New-Item -ItemType Directory $out | Out-Null
try{
@'
using System;
using System.Diagnostics;
using System.Text;
using System.IO;
using System.Windows.Forms;
using System.Drawing;
using System.Threading;
partial class LogDesk{
 static long TimeIt(Action action){
  var sw=Stopwatch.StartNew();action();return sw.ElapsedMilliseconds;
 }
 void ReadTest(string file,bool update){
  ReadFile(file,update);
  var sw=Stopwatch.StartNew();
  while(loading&&sw.ElapsedMilliseconds<45000){Application.DoEvents();Thread.Sleep(1);}
  if(loading)throw new Exception("timeout");
 }
 public static void MeasureLog(int size,int cycles,bool fixedRows){
  testing=true;
  var file=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".log");
  try{
   using(var writer=new StreamWriter(file,false,new UTF8Encoding(false))){
    for(int i=0;i<size;i++)writer.WriteLine((i%10==0?"APP TLS failed ":"APP LTE TIMER log message: 04 8A AF 09 00 00 00 00 01 ")+i);
   }
   Parse("APP test\n12:20:22 APP",false);
   using(var w=new LogDesk()){
    w.ShowInTaskbar=false;w.StartPosition=FormStartPosition.Manual;w.Location=new Point(-20000,-20000);Exception err=null;w.Shown+=delegate{w.BeginInvoke(new Action(delegate{try{
    long before=GC.GetTotalMemory(true);
    long read=TimeIt(()=>w.ReadTest(file,false));
    if(w.all.Count!=size)throw new Exception(w.status.Text);
    long bytes=GC.GetTotalMemory(true)-before;
    Console.WriteLine("open peak working set KiB="+Process.GetCurrentProcess().PeakWorkingSet64/1024);
    long filter=TimeIt(()=>{for(int j=0;j<4;j++){w.search.Text="failed";w.RefreshRows();if(w.spans.Count!=size/10)throw new Exception("filter");w.search.Clear();w.RefreshRows();}});
    long typing=TimeIt(()=>{foreach(string q in new[]{"T","TL","TLS","TLS f","TLS fa"}){w.search.Text=q;w.RefreshRows();}});
    if(w.spans.Count!=size/10)throw new Exception("typing");
    Console.WriteLine("type5="+typing+"ms");w.search.Clear();w.RefreshRows();
    long scroll=TimeIt(()=>{for(int j=0;j<50;j++){w.grid.FirstDisplayedScrollingRowIndex=j*250;w.grid.Update();}});
    w.rules=DecodeRules(System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(System.Linq.Enumerable.Range(0,24),i=>(i%4)+"\tmissing"+i)));
    int formatted=0;w.grid.CellFormatting+=delegate{formatted++;};
    long colored;
    using(var bmp=new Bitmap(w.grid.Width,w.grid.Height)){
     colored=TimeIt(()=>{for(int j=0;j<100;j++){w.grid.FirstDisplayedScrollingRowIndex=300+j;w.grid.DrawToBitmap(bmp,w.grid.ClientRectangle);}});
    }
    Console.WriteLine("colored100="+colored+"ms cells="+formatted);if(formatted<100)throw new Exception("paint");
    w.rules=DecodeRules(new string[0]);w.RefreshRows();
    long refresh=TimeIt(()=>{for(int j=0;j<5;j++)w.RefreshRows();});
    long diagnostics=TimeIt(()=>{var report=Analyze(w.all,w.spans,()=>false);
     if(report.scanned!=size||report.errors!=size/10||report.groups.Count!=1)throw new Exception("diagnostics");});
    Console.WriteLine("diagnostics="+diagnostics+"ms");
    long timeline=TimeIt(()=>{w.timeline.PerformClick();w.eventsGrid.Update();});
    if(w.events.Count!=size/10)throw new Exception("timeline count");
    w.LocateIssue(w.events.Count-1);
    if(w.Current()!=size-10)throw new Exception("timeline jump");
    Console.WriteLine("timeline "+w.events.Count+" issues "+timeline+"ms");
    w.timeline.PerformClick();
    File.AppendAllText(file,"APP 追加\n");
    long add=TimeIt(()=>w.ReadTest(file,true));
    if(w.all.Count!=size+1||w.all[size].body!="APP 追加")throw new Exception(w.status.Text);
    w.search.Text="failed";w.RefreshRows();
    int gc=GC.CollectionCount(0);
    long batch=TimeIt(()=>{for(int k=0;k<6;k++){File.AppendAllText(file,"APP failed "+k+"\n");w.ReadTest(file,true);}});
    if(w.spans.Count!=size/10+6)throw new Exception("filtered append");
    Console.WriteLine("filtered append6="+batch+"ms gen0="+(GC.CollectionCount(0)-gc));
    Console.WriteLine("n={0} open={1}ms filter8={2}ms scroll50={3}ms refresh5={4}ms append={5}ms managed={6}KiB",size,read,filter,scroll,refresh,add,bytes/1024);
    // 循环执行真实的文件追加、筛选、隐藏和恢复。仅测试进程在采样时主动回收。
    for(int cycle=1;cycle<=cycles;cycle++){
     if(!fixedRows)File.AppendAllText(file,"APP failed cycle "+cycle+"\n");
     w.ReadTest(file,true);
     if(w.spans.Count!=size/10+6+(fixedRows?0:cycle))throw new Exception("lost row at "+cycle);
     if(cycle%5==0){
      w.Hide();Application.DoEvents();if(w.poll.Enabled||w.ticker.Enabled)throw new Exception("hidden timer");
      w.Show();Application.DoEvents();
     }
     if(cycle==10||cycle%50==0||cycle==cycles){
      GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
      using(var proc=Process.GetCurrentProcess()){
       Console.WriteLine("cycle={0} heapKiB={1} privateKiB={2} handles={3}",cycle,GC.GetTotalMemory(false)/1024,proc.PrivateMemorySize64/1024,proc.HandleCount);
      }
     }
    }
    }catch(Exception e){err=e;}finally{w.Close();}}));};Application.Run(w);if(err!=null)throw err;
   }
  }finally{File.Delete(file);}
 }
}
class Perf{
 [STAThread]static int Main(string[] args){try{Application.EnableVisualStyles();LogDesk.MeasureLog(int.Parse(args[0]),int.Parse(args[1]),bool.Parse(args[2]));return 0;}catch(Exception e){Console.WriteLine(e);return 1;}}
}
'@ | Set-Content "$out/Bench.cs" -Encoding UTF8
$net="$env:WINDIR\Microsoft.NET\Framework\v4.0.30319"
$extra=(Get-ChildItem "$PSScriptRoot/../CAT_Daily/Source/*.cs" -Exclude Launcher.cs,DeskEntry.cs | Select-Object -ExpandProperty FullName)
& "$net\csc.exe" /nologo /optimize+ /codepage:65001 "/lib:$net\WPF" /r:UIAutomationClient.dll,UIAutomationTypes.dll,WindowsBase.dll,Accessibility.dll,Microsoft.VisualBasic.dll "/out:$out\Perf.exe" "$out\Bench.cs" /main:Perf $extra
if($LASTEXITCODE){throw 'compile'}
$runs=if($Cycles){1}else{3}
1..$runs | ForEach-Object { & "$out\Perf.exe" $Rows $Cycles $FixedRows.IsPresent; if($LASTEXITCODE){throw 'benchmark'} }
 }finally{
  foreach($item in 'Bench.cs','Perf.exe'){
   $path=Join-Path $out $item
   if(Test-Path -LiteralPath $path){Remove-Item -LiteralPath $path}
  }
  if(!(Get-ChildItem -LiteralPath $out -Force)){Remove-Item -LiteralPath $out}
 }
