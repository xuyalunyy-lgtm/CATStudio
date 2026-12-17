using System;
using System.Windows.Forms;
using System.Collections.Generic;
partial class LogDesk {
 sealed class Page {
  public IntPtr list;
  public string[] headings;
  public List<Row> rows;
  public long chars;
  public DateTime checkedAt;
 }
 Page page;
 readonly List<Page> history=new List<Page>();
 ToolStripButton across;
 static bool SameRecord(Row a,Row b){
  return a.no==b.no&&a.ue==b.ue&&a.pc==b.pc&&a.body==b.body;
 }
 // 只保留成功读取的整页快照。回看同一页时，使用该页最新一次成功的内容。
 void AcceptPage(Page next,bool keep){
  if(!across.Checked||page==null||page.list!=next.list)history.Clear();
  else if(!SameRecord(page.rows[0],next.rows[0])){
   history.RemoveAll(p=>SameRecord(p.rows[0],next.rows[0]));
   // 已核对的滚动窗口仅保存移出视图的行，避免将仍可见的记录计入两遍。
   int take=page.rows.IndexOf(next.rows[0]);
   if(take>0){
    var prefix=page.rows.GetRange(0,take);long size=0;
    foreach(var row in prefix)size+=row.no.Length+row.body.Length+row.pc.Length+row.ue.Length;
    history.Add(new Page{rows=prefix,chars=size});
   }else history.Add(page);
  }
  int count=0;long chars=0;
  foreach(Page prior in history){count+=prior.rows.Count;chars+=prior.chars;}
  while(history.Count>0&&(history.Count>5||count>5000||chars>1000000||count+next.rows.Count>150000||chars+next.chars>16000000)){
   count-=history[0].rows.Count;chars-=history[0].chars;history.RemoveAt(0);
  }
  page=next;
  var rows=next.rows;
  if(history.Count!=0){
   rows=new List<Row>(count+next.rows.Count);
   foreach(Page prior in history)rows.AddRange(prior.rows);
   rows.AddRange(next.rows);
  }
  string name=across.Checked?"LogViewer 跨页 · "+(history.Count+1)+" 页":"LogViewer 当前页";
  ApplyRows(rows,name,null,keep,true);
 }
 void TogglePages(){
  across.Checked=!across.Checked;
  if(!across.Checked)history.Clear();
  if(page!=null)AcceptPage(page,true);
  Tell(across.Checked?"已开启跨页，按访问顺序保留最多 5 个历史页，关闭即清空历史。":"已清空历史页，仅显示当前数据。");
 }
 ToolStripButton sync;
 readonly Timer ticker=new Timer{Interval=2000};
 bool autoRead,hostHung,awake;
 int unchanged;
 void ViewerPace(bool idle){
  unchanged=idle?Math.Min(15,unchanged+1):0;
  int ms=unchanged>=15?6000:unchanged>=5?4000:2000;
  if(ticker.Interval!=ms)ticker.Interval=ms;
 }
 void UpdateActivity(){
  bool visible=Recording||Visible&&WindowState!=FormWindowState.Minimized;
  if(visible==awake)return;
  awake=visible;
  if(!awake){
   ticker.Stop();poll.Stop();
   if(autoRead&&importer!=null){cancelImport=true;importer.CancelAsync();}
   return;
  }
  if(follow.Checked){poll.Start();CheckFile();}
  if(sync.Checked&&!hostHung){ViewerPace(false);ticker.Start();TickViewer();}
 }
 public string ActivityLabel{
  get{return (Visible&&WindowState!=FormWindowState.Minimized?"可见":"后台")+" 行数="+all.Count+" "+
   (readingText?"文本读取":importer!=null?"读取中":follow.Checked?"文件跟随":sync.Checked?"自动同步":"手动暂停");}
 }
 public void SetHostHung(bool value){
  if(hostHung==value)return;
  hostHung=value;
  if(value){
   ticker.Stop();
   if(importer!=null){cancelImport=true;importer.CancelAsync();if(!readingText)loading=false;}
   if(sync.Checked||importer!=null)Tell("CATStudio 暂时无响应，已暂停读取。仍可查看已有日志。");
   if(sync.Checked)sync.Text="等待恢复";
  }else if(sync.Checked){
   sync.Text="同步中";ViewerPace(false);ticker.Tag=true;
   if(awake){ticker.Start();TickViewer();}
  }
 }
 void PauseSync(){
  sync.Checked=false;sync.Text="继续同步";ticker.Stop();
  if(autoRead&&importer!=null){cancelImport=true;importer.CancelAsync();if(!readingText)loading=false;}
 }
 void TickViewer(){
  if(!diagnosing&&!hostHung&&sync.Checked&&!loading&&importer==null&&(Recording||Visible&&WindowState!=FormWindowState.Minimized)&&!grid.ContextMenuStrip.Visible)
   ImportPage(true);
 }
 void SetupSync(){
  across=Btn(filter,"跨页","保留当前窗口最近已读页，关闭时清空历史。最多另存 5 页、5000 行或 100 万字符",TogglePages);
  sync=Btn(main,"同步中","只同步 LogViewer 当前页，上翻暂停，点击恢复并跟到末尾",delegate{
   if(sync.Checked){PauseSync();return;}
   if(loading)return;
   poll.Stop();follow.Checked=false;sync.Checked=true;sync.Text=hostHung?"等待恢复":"同步中";if(awake&&!hostHung){ViewerPace(false);ticker.Start();Tail();TickViewer();}
  });
  main.Items.Remove(sync);main.Items.Insert(1,sync);
  sync.Checked=!testing;
  ticker.Tick+=delegate{TickViewer();};
  VisibleChanged+=delegate{UpdateActivity();};
  Resize+=delegate{UpdateActivity();};
  grid.MouseWheel+=(s,e)=>{if(sync.Checked&&e.Delta>0)PauseSync();};
  grid.MouseDown+=(s,e)=>{if(sync.Checked&&grid.HitTest(e.X,e.Y).RowIndex>=0)PauseSync();};
  grid.Scroll+=(s,e)=>{
   if(sync.Checked&&!changing&&e.ScrollOrientation==ScrollOrientation.VerticalScroll&&e.NewValue<e.OldValue)PauseSync();
  };
  Disposed+=delegate{ticker.Dispose();};
 }
 void Tail(){
  if(grid.Visible&&spans.Count>0)grid.FirstDisplayedScrollingRowIndex=spans.Count-1;
 }
}
