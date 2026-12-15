using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

// 只查询 Windows 对窗口的挂起判断，不向设备或主窗口发送操作命令。
sealed class CatHealth {
 [DllImport("user32.dll")] static extern bool IsHungAppWindow(IntPtr hwnd);
 readonly string file=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"AppHealth.log");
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
 public void Observe(Process p){
  if(lastPid!=p.Id){
   End();lastPid=p.Id;Record("已连接主程序");
  }
  IntPtr hwnd=p.MainWindowHandle;
  if(hwnd==IntPtr.Zero)return;
  bool stalled=IsHungAppWindow(hwnd);
  if(stalled==Hung)return;
  Hung=stalled;
  if(stalled)since=Stopwatch.GetTimestamp();
  string metrics="";
  try{
   metrics=String.Format("  工作集={0}MB  线程={1}  句柄={2}  累计CPU={3:0.0}s",p.WorkingSet64/1048576,p.Threads.Count,p.HandleCount,p.TotalProcessorTime.TotalSeconds);
  }catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
  Record((stalled?"窗口无响应":"窗口恢复"+Elapsed())+metrics);
 }
 public void End(){
  if(lastPid!=0)Record(Hung?"无响应期间结束监测"+Elapsed():"结束监测");
  lastPid=0;Hung=false;
 }
}
