using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using System.Threading;
using System.Reflection;
[assembly:AssemblyTitle("CATStudio 增强版启动器")]
[assembly:AssemblyProduct("CATStudio 增强版")]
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
  // 独立日志窗口和托盘服务共用 CAT-Tips.exe，由服务自身的互斥量判断重复启动。
  if(ready.Length==0&&Running(path))return;
  if(!File.Exists(path))throw new FileNotFoundException("找不到 "+path);
  using(Process p=Process.Start(new ProcessStartInfo(path){Arguments=ready,UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(path)})){
   if(p==null)throw new Exception("无法启动 "+path);
   if(ready.Length>0)using(var e=EventWaitHandle.OpenExisting(ready)){
    if(!e.WaitOne(7000))throw new Exception("等待中文提示就绪超时或程序已退出。");
   }
  }
 }
 [STAThread] static int Main(){
  string root=AppDomain.CurrentDomain.BaseDirectory;
  // 同一套启动逻辑供根目录和 Exec 入口共用，保留原厂程序的文件名及工作目录。
  if(String.Equals(new DirectoryInfo(root).Name,"Exec",StringComparison.OrdinalIgnoreCase)
     &&File.Exists(Path.Combine(root,@"..\CAT_Daily\CAT-Tips.exe")))
   root=Path.GetFullPath(Path.Combine(root,".."));
  if(!File.Exists(Path.Combine(root,@"CAT_Daily\CAT-Tips.exe"))){
   MessageBox.Show("未找到同一工程的 CAT_Daily\\CAT-Tips.exe，请检查增强版目录。","CATStudio 增强版");return 1;
  }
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

