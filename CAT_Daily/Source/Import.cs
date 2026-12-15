using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Forms;
using System.Collections.Generic;
using System.ComponentModel;
using System.Text;
using Accessibility;

partial class LogDesk {
 BackgroundWorker importer;
 bool cancelImport;
 ToolStripButton importButton;
 void ImportPage(){
  if(importer!=null){cancelImport=true;Tell("正在取消…");importer.CancelAsync();return;}
  if(loading){Tell("请等待当前读取结束。");return;}
  cancelImport=false;loading=true;importButton.Text="取消导入";Tell("正在查找 CATStudio 当前页…");
  var worker=importer=new BackgroundWorker{WorkerReportsProgress=true,WorkerSupportsCancellation=true};
  worker.DoWork+=(s,e)=>{try{e.Result=ViewerPage.Read(worker);if(worker.CancellationPending)e.Cancel=true;}catch(OperationCanceledException){e.Cancel=true;}};
  worker.ProgressChanged+=(s,e)=>{
   if(!IsDisposed&&worker==importer&&!worker.CancellationPending)Tell("正在导入当前页   "+e.UserState);
  };
  worker.RunWorkerCompleted+=(s,e)=>{
   bool cancel=cancelImport||e.Cancelled||e.Error is OperationCanceledException;
   importer=null;worker.Dispose();if(IsDisposed)return;
   loading=false;importButton.Text="导入当前页";
   if(cancel){Tell("已取消导入，保留原日志。");return;}
   if(e.Error!=null){
    Tell(e.Error is InvalidDataException?e.Error.Message:"读取失败，请保持日志页打开，并确认助手与 CATStudio 权限一致。"+e.Error.Message);
    return;
   }
   ApplyRows((List<Row>)e.Result,"CATStudio 当前页",null,false);
  };
  worker.RunWorkerAsync();
 }

 // 只读取本安装目录下可见的日志列表，不模拟按键、不改变选择和剪贴板。
 static class ViewerPage {
  delegate bool Visit(IntPtr h,IntPtr param);
  [DllImport("user32.dll")]static extern bool EnumChildWindows(IntPtr root,Visit visit,IntPtr param);
  [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr h,StringBuilder name,int size);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindowEx(IntPtr h,IntPtr after,string cls,string text);
  [DllImport("oleacc.dll")]static extern int AccessibleObjectFromWindow(IntPtr h,uint id,ref Guid iid,[MarshalAs(UnmanagedType.Interface)]out IAccessible acc);
  static string[] Headers(IntPtr list){
   IntPtr h=FindWindowEx(list,IntPtr.Zero,"SysHeader32",null);
   if(h==IntPtr.Zero)return null;
   Guid iid=typeof(IAccessible).GUID;IAccessible a;
   if(AccessibleObjectFromWindow(h,0xfffffffc,ref iid,out a)!=0||a==null)return null;
   try{
    int count=a.accChildCount;if(count<2||count>200)return null;
    var labels=new string[count];
    for(int i=0;i<count;i++)labels[i]=a.get_accName(i+1)??"";
    return labels;
   }finally{Marshal.ReleaseComObject(a);}
  }
  static string Cell(GridPattern grid,int row,int col){
   return col<0?"":grid.GetItem(row,col).Current.Name??"";
  }
  static IntPtr FindList(out string[] headers){
   string target=Path.GetFullPath(Path.Combine(home,@"..\Exec\CATStudio.bin"));
   var candidates=new List<IntPtr>();bool running=false;
   foreach(var p in Process.GetProcessesByName("CATStudio.bin"))using(p){
    IntPtr root;
    try{
     if(!String.Equals(p.MainModule.FileName,target,StringComparison.OrdinalIgnoreCase))continue;
     running=true;root=p.MainWindowHandle;
    }catch(Win32Exception){continue;}catch(InvalidOperationException){continue;}
    if(root==IntPtr.Zero)continue;
    EnumChildWindows(root,delegate(IntPtr h,IntPtr arg){
     if(IsWindowVisible(h)){
      var cls=new StringBuilder(128);GetClassName(h,cls,cls.Capacity);
      if(cls.ToString().IndexOf("SysListView32",StringComparison.OrdinalIgnoreCase)>=0)candidates.Add(h);
     }
     return true;
    },IntPtr.Zero);
   }
   if(!running)throw new InvalidDataException("未找到本目录的 CATStudio。请打开 LogViewer 或 MiniViewer。");
   IntPtr match=IntPtr.Zero;headers=null;
   foreach(IntPtr h in candidates){
    string[] names;
    try{names=Headers(h);}catch(COMException){continue;}
    if(names==null||Column(names,"index|序号|索引|编号")<0||Column(names,"data|正文|日志正文|消息内容|数据|信息内容|message|content|日志内容")<0)continue;
    if(match!=IntPtr.Zero)throw new InvalidDataException("找到多个日志列表，请将需要导入的查看器在 CATStudio 内最大化。");
    match=h;headers=names;
   }
   if(match==IntPtr.Zero)throw new InvalidDataException("请切到 LogViewer 或 MiniViewer，显示 Index 和 Data 列后重试。");
   return match;
  }
  public static List<Row> Read(BackgroundWorker worker){
   string[] headings;IntPtr list=FindList(out headings);
   object pattern;
   if(!AutomationElement.FromHandle(list).TryGetCurrentPattern(GridPattern.Pattern,out pattern))
    throw new InvalidDataException("当前列表不支持逐行读取，请用「打开文本」导入导出的日志。");
   var grid=(GridPattern)pattern;
   int n=grid.Current.RowCount;
   if(n<1)throw new InvalidDataException("当前页没有日志。");
   if(n>150000)throw new InvalidDataException("当前列表超过 15 万条，请先缩小范围。");
   int idx=Column(headings,"index|序号|索引|编号"),body=Column(headings,"data|正文|日志正文|消息内容|数据|信息内容|message|content|日志内容");
   int ue=Column(headings,"uetimestamp|uetime|设备时间|终端时间|时间"),pc=Column(headings,"pctimestamp|pctime|电脑时间|计算机时间");
   string first=Cell(grid,0,idx),last=Cell(grid,n-1,idx);
   var result=new List<Row>(n);long chars=0;
   for(int i=0;i<n;i++){
    if(worker.CancellationPending)throw new OperationCanceledException();
    if(i%50==0){
     if(!IsWindowVisible(list))throw new InvalidDataException("日志窗口已切换，请重新导入。");
     worker.ReportProgress(i*100/n,i+" / "+n);
    }
    var r=new Row{no=Cell(grid,i,idx),body=Cell(grid,i,body),ue=Cell(grid,i,ue),pc=Cell(grid,i,pc)};
    chars+=r.body.Length+r.no.Length+r.ue.Length+r.pc.Length;
    if(chars>16000000)throw new InvalidDataException("本页超过 1600 万字符，请先缩小范围。");
    Classify(r);result.Add(r);
   }
   if(!IsWindowVisible(list)||grid.Current.RowCount<n||first!=Cell(grid,0,idx)||last!=Cell(grid,n-1,idx)
     ||!headings.SequenceEqual(Headers(list)??new string[0]))throw new InvalidDataException("日志页已变化，请停留在同一页再导入。");
   if(result.All(r=>String.IsNullOrWhiteSpace(r.body)))throw new InvalidDataException("正文列为空，原日志已保留。");
   return result;
  }
 }
}
