using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using System.Threading;
using System.Reflection;
[assembly:AssemblyTitle("CATStudio 启动器")]
[assembly:AssemblyProduct("CATStudio")]
class Launcher {
 static bool Running(string path){
  foreach(Process p in Process.GetProcessesByName(Path.GetFileName(path))){
   using(p)try{
    if(String.Equals(p.MainModule.FileName,path,StringComparison.OrdinalIgnoreCase))return true;
   }catch{}
  }
  return false;
 }
 static void Launch(string path,string ready=""){
  // 托盘服务自行检查是否已有实例。
  if(ready.Length==0&&Running(path))return;
  if(!File.Exists(path))throw new FileNotFoundException("找不到 "+path);
  using(Process p=Process.Start(new ProcessStartInfo(path){Arguments=ready,UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(path)})){
   if(p==null)throw new Exception("无法启动 "+path);
   if(ready.Length>0)using(var e=EventWaitHandle.OpenExisting(ready)){
    if(!e.WaitOne(7000))throw new Exception("等待中文提示就绪超时或程序已退出。");
   }
  }
 }
// 下次启动前才更新 Daily 的目录，避免退出时被运行中的程序覆盖。
 public static void ApplyLogPath(string dir){
  string config=Path.Combine(dir,@"Config\CATStudio_Daily_Online.xml");
  string request=Path.Combine(dir,@"..\CAT_Daily\DailyPath.request");
  if(!File.Exists(request)||Running(Path.Combine(dir,"CATStudio.bin")))return;
  var utf8=new System.Text.UTF8Encoding(false,true);
  byte[] raw=File.ReadAllBytes(config);
  string source=utf8.GetString(raw);
  var m=System.Text.RegularExpressions.Regex.Matches(source,@"<LogPath>([^<]*)</LogPath>");
  if(m.Count!=1||m[0].Groups[1].Value!=File.ReadAllText(request))throw new IOException("日志路径已改变，请在自检页取消后重新选择。");
  string path=Path.GetFullPath(Path.Combine(dir,"Bin Logs"));
  Directory.CreateDirectory(path);
  using(var probe=new FileStream(Path.Combine(path,Guid.NewGuid().ToString("N")+".tmp"),FileMode.CreateNew,FileAccess.Write,FileShare.None,1,FileOptions.DeleteOnClose)){}
  string dest=System.Security.SecurityElement.Escape(path);
  var g=m[0].Groups[1];
  string next=source.Substring(0,g.Index)+dest+source.Substring(g.Index+g.Length);
  string backup=Path.GetFullPath(Path.Combine(dir,@"..\CAT_Daily\Backups\DailyPath_"+DateTime.Now.ToString("yyyyMMdd_HHmmss_fff")));
  Directory.CreateDirectory(backup);
  string tmp=config+"."+Guid.NewGuid().ToString("N")+".tmp";
  try{
   File.WriteAllBytes(tmp,utf8.GetBytes(next));
   if(Running(Path.Combine(dir,"CATStudio.bin"))||utf8.GetString(File.ReadAllBytes(config))!=source)throw new IOException("配置正在使用或已改变。");
   File.Replace(tmp,config,Path.Combine(backup,Path.GetFileName(config)));
   File.Delete(request);
  }finally{if(File.Exists(tmp))File.Delete(tmp);}
 }
 [STAThread] static int Main(){
  string dir=AppDomain.CurrentDomain.BaseDirectory;
  string original=Path.Combine(dir,"CATStudio.bin");
  string service=Path.GetFullPath(Path.Combine(dir,@"..\CAT_Daily\CAT-Tips.exe"));
  bool first;
  using(var gate=new Mutex(true,@"Local\CATStudio_ChineseLauncher_31489",out first)){
   if(!first)return 0;
   try{
    try{ApplyLogPath(dir);}catch(Exception ex){MessageBox.Show("无法切换日志目录，将继续启动。"+ex.Message,"CATStudio");}
    Launch(original);
   }catch(Exception e){MessageBox.Show(e.Message,"CATStudio 启动失败");return 1;}
   try{
    string token="CATReady_"+Guid.NewGuid().ToString("N");
    using(var ev=new EventWaitHandle(false,EventResetMode.ManualReset,token))Launch(service,token);
   }catch(Exception e){MessageBox.Show("中文提示不可用，可继续使用原程序。\n"+e.Message,"CATStudio");return 2;}
   GC.KeepAlive(gate);
  }
  return 0;
 }
}

