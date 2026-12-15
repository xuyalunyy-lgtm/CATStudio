using System;
using System.IO;
using System.Diagnostics;
using System.Windows.Forms;
class DeskEntry {
 [STAThread] static void Main(){
  string dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"CAT_Daily");
  try {using(Process p=Process.Start(new ProcessStartInfo(Path.Combine(dir,"CAT-Tips.exe"),"--tools"){WorkingDirectory=dir,UseShellExecute=false})){}}
  catch(Exception ex){MessageBox.Show(ex.Message,"日志助手启动失败");}
 }
}
