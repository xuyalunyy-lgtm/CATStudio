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
  bool visible=Visible&&WindowState!=FormWindowState.Minimized;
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
  if(!hostHung&&sync.Checked&&!loading&&importer==null&&Visible&&WindowState!=FormWindowState.Minimized&&!grid.ContextMenuStrip.Visible)
   ImportPage(true);
 }
 void SetupSync(){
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
