using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

// 只查询 Windows 对窗口的挂起判断，不向设备或主窗口发送操作命令。
sealed class CatHealth {
 [DllImport("user32.dll")] static extern bool IsHungAppWindow(IntPtr hwnd);
 [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr hwnd,out int pid);
 readonly string file;
 public CatHealth(string path=null){file=path??Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"AppHealth.log");}
 long lastSample;
 readonly Usage host=new Usage(),helper=new Usage();
 sealed class Usage {
  long when,baseline;
  double previous;
  public void Reset(){when=0;}
  public string Sample(Process p,long now){
   long memory=p.PrivateMemorySize64;
   double cpu=p.TotalProcessorTime.TotalSeconds;
   if(when==0)baseline=memory;
   string load=when==0||now<=when?"基线":Math.Max(0,(cpu-previous)*Stopwatch.Frequency*100/(now-when)/Environment.ProcessorCount).ToString("0.0")+"%";
   previous=cpu;when=now;
   return String.Format("PID={0} CPU={1} 工作集={2:0.0}MiB 专用={3:0.0}MiB 较启动={4:+0.0;-0.0;0}MiB 线程={5} 句柄={6}",
    p.Id,load,p.WorkingSet64/1048576.0,memory/1048576.0,(memory-baseline)/1048576.0,p.Threads.Count,p.HandleCount);
  }
 }
 static string UiThread(Process p,IntPtr h){
  int pid;int tid=GetWindowThreadProcessId(h,out pid);
  if(pid!=p.Id)return "";
  foreach(ProcessThread t in p.Threads)if(t.Id==tid){
   var state=t.ThreadState;
   return " 主线程="+tid+" "+state+(state==ThreadState.Wait?"/"+t.WaitReason:"");
  }
  return "";
 }
 string lastMarker;long markAt;
 int lastPid;
 public bool Hung {get;private set;}
 long since;
 void Record(string message){
  try{
   if(File.Exists(file)&&new FileInfo(file).Length>512*1024){
    File.Copy(file,file+".1.log",true);
    File.WriteAllText(file,"");
   }
   File.AppendAllText(file,DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")+"  PID="+lastPid+"  "+message+Environment.NewLine,Encoding.UTF8);
  }catch(IOException){}catch(UnauthorizedAccessException){}
 }
 string Elapsed(){
  return "  观察时长="+((Stopwatch.GetTimestamp()-since)/(double)Stopwatch.Frequency).ToString("0.0")+"s";
 }
 public void Observe(Process p,string mode="",string marker=null){
  bool connected=lastPid!=p.Id;
  if(connected){End();lastPid=p.Id;}
  IntPtr hwnd=p.MainWindowHandle;
  bool stalled=hwnd==IntPtr.Zero?Hung:IsHungAppWindow(hwnd);
  long now=Stopwatch.GetTimestamp();
  bool changed=stalled!=Hung;
  if(!connected&&!changed&&marker==null&&now-lastSample<Stopwatch.Frequency*(stalled?10L:30L))return;
  lastSample=now;Hung=stalled;
  if(changed&&stalled)since=now;
  string label=connected?"已连接主程序":"";
  if(changed)label+=stalled?" 窗口无响应":" 窗口恢复"+Elapsed();
  if(marker!=null){lastMarker=marker;markAt=now;label+=" 标记="+marker;}
  if(changed&&lastMarker!=null&&now-markAt<=90L*Stopwatch.Frequency)label+=" 最近标记="+lastMarker+" 距今="+((now-markAt)/(double)Stopwatch.Frequency).ToString("0.0")+"s";
  if(label=="")label=stalled?"持续无响应":"定时采样";
  string line=label+"  "+mode;
  try{
   line+="  主程序["+host.Sample(p,now)+"]";
   using(var self=Process.GetCurrentProcess())line+="  助手["+helper.Sample(self,now)+"]";
   if(stalled&&hwnd!=IntPtr.Zero)line+=UiThread(p,hwnd);
  }catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}catch(NotSupportedException){}
  Record(line);
 }
 public void End(){
  if(lastPid!=0)Record(Hung?"无响应期间结束监测"+Elapsed():"结束监测");
  lastMarker=null;lastPid=0;Hung=false;lastSample=0;host.Reset();helper.Reset();
 }
}
