using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using System.Threading;
using System.Reflection;
[assembly:AssemblyTitle("CATStudio 中文提示启动器")]
[assembly:AssemblyProduct("CATStudio 中文提示")]
class Launcher {
 static bool Running(string path){
  foreach(Process p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(path))){
   using(p)try{
    if(String.Equals(p.MainModule.FileName,path,StringComparison.OrdinalIgnoreCase))return true;
   }catch{}
  }
  return false;
 }
 static void Launch(string path,string ready=""){
  if(Running(path))return;
  if(!File.Exists(path))throw new FileNotFoundException("找不到 "+path);
  using(Process p=Process.Start(new ProcessStartInfo(path){Arguments=ready,UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(path)})){
   if(p==null)throw new Exception("无法启动 "+path);
   if(ready.Length>0)using(var e=EventWaitHandle.OpenExisting(ready)){
    if(!e.WaitOne(7000)||p.HasExited)throw new Exception("等待中文提示就绪超时或程序已退出。");
   }
  }
 }
 [STAThread] static int Main(){
  string root=AppDomain.CurrentDomain.BaseDirectory;
  bool first;
  using(var gate=new Mutex(true,@"Local\CATStudio_ChineseLauncher_31489",out first)){
   if(!first)return 0;
   try{
    string original=Path.Combine(root,@"Exec\CATStudio.exe");
    for(int i=0;i<18;i++){
     if(!Running(Path.Combine(root,@"CAT_Daily\CAT-Context.exe"))&&!Running(Path.Combine(root,@"CAT_Daily\CAT-Hints.exe")))break;
     if(Running(original)){
      MessageBox.Show("当前窗口仍在使用旧版提示。请在抓取结束后正常退出 CATStudio，再打开本入口即可更新。","CATStudio 中文提示");
      return 0;
     }
     Thread.Sleep(180);
    }
    Launch(original);
   }catch(Exception e){MessageBox.Show(e.Message,"CATStudio 启动失败");return 1;}
   try{
    string token="CATReady_"+Guid.NewGuid().ToString("N");
    using(var ev=new EventWaitHandle(false,EventResetMode.ManualReset,token))Launch(Path.Combine(root,@"CAT_Daily\CAT-Tips.exe"),token);
   }catch(Exception e){MessageBox.Show("中文提示不可用，可继续使用原程序。\n"+e.Message,"CATStudio");return 2;}
   GC.KeepAlive(gate);
  }
  return 0;
 }
}
