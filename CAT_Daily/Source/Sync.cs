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
 bool autoRead;
 void PauseSync(){
  sync.Checked=false;sync.Text="继续同步";ticker.Stop();
  if(autoRead&&importer!=null){cancelImport=true;importer.CancelAsync();if(!readingText)loading=false;}
 }
 void TickViewer(){
  if(sync.Checked&&!loading&&importer==null&&Visible&&WindowState!=FormWindowState.Minimized&&!grid.ContextMenuStrip.Visible)
   ImportPage(true);
 }
 void SetupSync(){
  sync=Btn(main,"同步中","只同步 LogViewer 当前页，上翻暂停，点击恢复并跟到末尾",delegate{
   if(sync.Checked){PauseSync();return;}
   if(loading)return;
   poll.Stop();follow.Checked=false;sync.Checked=true;sync.Text="同步中";ticker.Start();Tail();TickViewer();
  });
  main.Items.Remove(sync);main.Items.Insert(1,sync);
  sync.Checked=!testing;
  ticker.Tick+=delegate{TickViewer();};
  VisibleChanged+=delegate{if(Visible&&sync.Checked){ticker.Start();TickViewer();}else {ticker.Stop();if(autoRead&&importer!=null)importer.CancelAsync();}};
  Resize+=delegate{if(WindowState==FormWindowState.Minimized&&autoRead&&importer!=null)importer.CancelAsync();};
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
