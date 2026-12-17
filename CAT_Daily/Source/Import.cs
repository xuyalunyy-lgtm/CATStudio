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
 static void TraceImport(string result,long ms,int count){
  if(testing)return;
  try{
   string path=Path.Combine(home,"ViewerHealth.log");
   if(File.Exists(path)&&new FileInfo(path).Length>262144)File.WriteAllText(path,"");
   File.AppendAllText(path,DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")+"  LogViewer "+result+"  "+ms+"ms  rows="+count+Environment.NewLine);
  }catch(IOException){}catch(UnauthorizedAccessException){}
 }
 void ImportPage(bool automatic=false){
  if(hostHung){Tell("CATStudio 暂时无响应，已保留原日志。");return;}
  if(importer!=null){PauseSync();cancelImport=true;Tell("正在取消…");importer.CancelAsync();return;}
  if(loading){Tell("请等待当前读取结束。");return;}
  autoRead=automatic;
  var prior=automatic?page:null;
  cancelImport=false;loading=true;importButton.Text="取消导入";if(!automatic)Tell("正在查找 LogViewer 当前页…");
  var worker=importer=new BackgroundWorker{WorkerReportsProgress=true,WorkerSupportsCancellation=true};
  var clock=Stopwatch.StartNew();
  bool expired=false;
  var timeout=new Timer{Interval=30000};
  timeout.Tick+=delegate{
   timeout.Stop();
   if(importer==worker&&!IsDisposed){
    if(worker.CancellationPending&&(hostHung||automatic&&!sync.Checked))return;
    expired=true;cancelImport=true;worker.CancelAsync();if(!readingText)loading=false;
    Tell("LogViewer 读取超时，保留原日志。等待本次读取结束后可重试。");
    TraceImport("timeout",clock.ElapsedMilliseconds,0);
   }
  };
  timeout.Start();
  worker.DoWork+=(s,e)=>{try{e.Result=ViewerPage.Read(worker,prior);if(worker.CancellationPending)e.Cancel=true;}catch(OperationCanceledException){e.Cancel=true;}};
  worker.ProgressChanged+=(s,e)=>{
   if(!automatic&&!IsDisposed&&worker==importer&&!worker.CancellationPending)Tell("正在导入 LogViewer   "+e.UserState);
  };
  worker.RunWorkerCompleted+=(s,e)=>{
   bool cancel=cancelImport||e.Cancelled||e.Error is OperationCanceledException;
   timeout.Dispose();importer=null;worker.Dispose();if(IsDisposed)return;
   if(!expired&&!readingText)loading=false;importButton.Text="导入 LogViewer";
   autoRead=false;
   if(hostHung)return;
   if(automatic&&(cancel||!Recording&&(!Visible||WindowState==FormWindowState.Minimized)||!sync.Checked))return;
   if(cancel){if(expired)return;TraceImport("cancel",clock.ElapsedMilliseconds,0);Tell("已取消导入，保留原日志。");return;}
   if(e.Error!=null){
    if(!automatic||ticker.Tag==null)TraceImport(e.Error is InvalidDataException?"状态 "+e.Error.Message:e.Error.GetType().Name,clock.ElapsedMilliseconds,0);
    if(automatic){ticker.Interval=e.Error is InvalidDataException&&e.Error.Message=="当前页没有日志。"?2000:6000;ticker.Tag=true;}
    Tell(e.Error is InvalidDataException?e.Error.Message:"读取失败，请保持日志页打开，并确认助手与 CATStudio 权限一致。"+e.Error.Message);
    return;
   }
   var next=(Page)e.Result;
   ViewerPace(automatic&&next==page&&ticker.Tag==null);
   if(next==page){if(ticker.Tag!=null){ticker.Tag=null;Tell("LogViewer 已恢复同步，当前页 "+all.Count+" 条。");}return;}
   ticker.Tag=null;
   bool keep=page!=null||automatic&&all.Count==0;
   TraceImport("ok",clock.ElapsedMilliseconds,next.rows.Count);
   AcceptPage(next,keep);
   if(sync.Checked)Tail();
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
   if(col<0)return "";
   try{return grid.GetItem(row,col).Current.Name??"";}
   catch(ArgumentOutOfRangeException){throw new PageChanged();}
  }
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr h,StringBuilder text,int size);
  [DllImport("user32.dll")]static extern IntPtr GetAncestor(IntPtr h,uint flag);
  [DllImport("user32.dll")]static extern bool IsHungAppWindow(IntPtr h);
  [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr h,out Bounds rect);
  [StructLayout(LayoutKind.Sequential)]struct Bounds {public int left,top,right,bottom;}
  const string IndexNames="index|序号|索引|编号";
  const string BodyNames="data|正文|日志正文|消息内容|数据|信息内容|message|content|日志内容";
  static string Caption(IntPtr h){
   var s=new StringBuilder(512);GetWindowText(h,s,s.Capacity);
   return s.ToString().Replace(" ","");
  }
  // 优先用所属子窗口辨认查看器。无标题的 MFC 容器才回退到主窗口的活动页标题。
  static int LogOwner(IntPtr list,IntPtr root){
   if(root==IntPtr.Zero||!IsWindowVisible(list))return 0;
   for(IntPtr p=list;p!=IntPtr.Zero;p=GetAncestor(p,1)){
    string title=Caption(p);
    if(title.IndexOf("MiniViewer",StringComparison.OrdinalIgnoreCase)>=0)return 0;
    if(title.IndexOf("LogViewer",StringComparison.OrdinalIgnoreCase)>=0||title.Contains("日志查看器"))return p==root?1:2;
    if(p==root)break;
   }
   return 0;
  }
  static bool StillLogViewer(IntPtr list,IntPtr root){
   return GetAncestor(list,2)==root&&!IsHungAppWindow(root)&&LogOwner(list,root)>0;
  }
  static IntPtr FindList(out string[] headers,out IntPtr owner){
   string target=Path.GetFullPath(Path.Combine(home,@"..\Exec\CATStudio.bin"));
   bool running=false;
   IntPtr match=IntPtr.Zero;headers=null;owner=IntPtr.Zero;
   int best=-1;long bestArea=-1;
   foreach(var p in Process.GetProcessesByName("CATStudio.bin"))using(p){
    IntPtr root;
    try{
     if(!String.Equals(p.MainModule.FileName,target,StringComparison.OrdinalIgnoreCase))continue;
     running=true;root=p.MainWindowHandle;
    }catch(Win32Exception){continue;}catch(InvalidOperationException){continue;}
    if(root==IntPtr.Zero)continue;
    if(IsHungAppWindow(root))throw new InvalidDataException("CATStudio 暂时无响应，请等窗口恢复后重试。");
    var candidates=new List<IntPtr>();
    EnumChildWindows(root,delegate(IntPtr h,IntPtr arg){
     if(IsWindowVisible(h)){
      var cls=new StringBuilder(128);GetClassName(h,cls,cls.Capacity);
      if(cls.ToString().IndexOf("SysListView32",StringComparison.OrdinalIgnoreCase)>=0)candidates.Add(h);
     }
     return true;
    },IntPtr.Zero);
    foreach(IntPtr h in candidates){
     int origin=LogOwner(h,root);
     Bounds rect;
     if(origin==0||!GetWindowRect(h,out rect)||rect.right<=rect.left||rect.bottom<=rect.top)continue;
     string[] names;
     try{names=Headers(h);}catch(COMException){continue;}
     if(names==null||Column(names,IndexNames)<0||Column(names,BodyNames)<0)continue;
     bool length=Column(names,"length|len|长度|数据长度|消息长度")>=0;
     // MiniViewer 也有 Index/Data，不能仅凭这两列导入。
     if(!length&&origin==1&&Column(names,"cell|signalname|sfn|framenumber|phonestatus")>=0)continue;
     int rank=(length?4:0)+origin;
     long area=(long)(rect.right-rect.left)*(rect.bottom-rect.top);
     // 同一页的辅助列表与主表可能列名相同，使用更大的列表；等大时保留 Z 序靠前者。
     if(rank<best||rank==best&&area<=bestArea)continue;
     best=rank;bestArea=area;match=h;headers=names;owner=root;
    }
   }
   if(!running)throw new InvalidDataException("未找到本目录的 CATStudio，请先打开 LogViewer。");
   if(match==IntPtr.Zero)throw new InvalidDataException("请切到 LogViewer，显示 Index 和 Data 列后按 Ctrl+I。原日志已保留。");
   return match;
  }
  static bool Same(Row a,Row b){return a.no==b.no&&a.body==b.body&&a.ue==b.ue&&a.pc==b.pc;}
  sealed class PageChanged:Exception {}
  public static Page Read(BackgroundWorker worker,Page previous){
   // 日志滚页时列表可能在读取两个单元格之间缩短。丢弃不完整快照，最多重试一次。
   for(int attempt=0;attempt<2;attempt++){
    if(worker.CancellationPending)throw new OperationCanceledException();
    try{return ReadSnapshot(worker,attempt==0?previous:null);}
    catch(PageChanged){}
    catch(ElementNotAvailableException){}
    catch(ArgumentOutOfRangeException){}
    if(attempt==0){
     for(int i=0;i<6;i++){
      if(worker.CancellationPending)throw new OperationCanceledException();
      System.Threading.Thread.Sleep(40);
     }
    }
   }
   throw new InvalidDataException("LogViewer 正在换页，已保留原日志。请在页面稳定后重试。");
  }
  static Page ReadSnapshot(BackgroundWorker worker,Page previous){
   string[] headings;IntPtr root;IntPtr list=FindList(out headings,out root);
   object pattern;
   if(!AutomationElement.FromHandle(list).TryGetCurrentPattern(GridPattern.Pattern,out pattern))
    throw new InvalidDataException("当前列表不支持逐行读取，请用「打开文本」导入导出的日志。");
   var grid=(GridPattern)pattern;
   int n=grid.Current.RowCount;
   if(n<1)throw new InvalidDataException("当前页没有日志。");
   if(n>150000)throw new InvalidDataException("当前列表超过 15 万条，请先缩小范围。");
   int idx=Column(headings,IndexNames),body=Column(headings,BodyNames);
   int ue=Column(headings,"uetimestamp|uetime|设备时间|终端时间|时间"),pc=Column(headings,"pctimestamp|pctime|电脑时间|计算机时间");
   Func<int,Row> read=i=>new Row{no=Cell(grid,i,idx),body=Cell(grid,i,body),ue=Cell(grid,i,ue),pc=Cell(grid,i,pc)};
   Row first=read(0),last=read(n-1);
   List<Row> result=null;long chars=0;
   DateTime checkedAt=DateTime.UtcNow;
   if(previous!=null&&previous.list==list&&previous.headings.SequenceEqual(headings)&&
      previous.rows.Count<=n&&(checkedAt-previous.checkedAt).TotalSeconds<60){
    var old=previous.rows;
    // 滚动窗口保留上一页的连续尾部。仅用于一分钟内的自动同步，手动导入始终全读。
    if(old.Count==n&&n>=64&&!Same(first,old[0])&&first.no.Length>0){
     int skip=old.FindIndex(x=>Same(first,x)),keep=n-skip;
     if(skip>0&&keep>=32&&old.FindLastIndex(x=>Same(first,x))==skip){
      bool stable=true;
      for(int k=1;k<=8&&stable;k++){
       if(worker.CancellationPending)throw new OperationCanceledException();
       int j=(keep-1)*k/8;
       stable=Same(read(j),old[skip+j]);
      }
      if(stable){
       result=new List<Row>(n);
       for(int j=skip;j<n;j++){
        Row r=old[j];result.Add(r);chars+=r.body.Length+r.no.Length+r.ue.Length+r.pc.Length;
       }
       checkedAt=previous.checkedAt;
      }
     }
    }
    if(Same(first,old[0])&&Same(read(old.Count/2),old[old.Count/2])&&Same(read(old.Count-1),old[old.Count-1])){
     if(old.Count==n){
      if(!StillLogViewer(list,root)||grid.Current.RowCount<n||!Same(last,old[n-1]))throw new PageChanged();
      return previous;
     }
     result=new List<Row>(n);result.AddRange(old);chars=previous.chars;checkedAt=previous.checkedAt;
    }
   }
   if(result==null)result=new List<Row>(n);
   for(int i=result.Count;i<n;i++){
    if(worker.CancellationPending)throw new OperationCanceledException();
    if(i%50==0){
     if(!StillLogViewer(list,root))throw new InvalidDataException("日志窗口已切换，请重新导入。");
     if(grid.Current.RowCount<n)throw new PageChanged();
     if(previous==null)worker.ReportProgress(i*100/n,i+" / "+n);
    }
    var r=read(i);
    chars+=r.body.Length+r.no.Length+r.ue.Length+r.pc.Length;
    if(chars>16000000)throw new InvalidDataException("本页超过 1600 万字符，请先缩小范围。");
    if(previous!=null&&i<previous.rows.Count&&Same(previous.rows[i],r))r=previous.rows[i];
    else if(i>0&&result[i-1].body==r.body){
     Row lastRow=result[i-1];r.body=lastRow.body;r.kind=lastRow.kind;r.level=lastRow.level;
    }else Classify(r);
    result.Add(r);
   }
   if(!StillLogViewer(list,root)||grid.Current.RowCount<n||!Same(first,read(0))||!Same(last,read(n-1))||!Same(first,result[0])||!Same(last,result[n-1])||!Same(result[n/2],read(n/2))
     ||!headings.SequenceEqual(Headers(list)??new string[0]))throw new PageChanged();
   if(result.All(r=>String.IsNullOrWhiteSpace(r.body)))throw new InvalidDataException("正文列为空，原日志已保留。");
   if(previous!=null&&previous.list==list&&previous.rows.Count==n&&previous.headings.SequenceEqual(headings)){
    int i=0;
    while(i<n&&Same(result[i],previous.rows[i]))i++;
    if(i==n){previous.checkedAt=checkedAt;return previous;}
   }
   return new Page{list=list,rows=result,chars=chars,headings=headings,checkedAt=checkedAt};
  }
 }
}
