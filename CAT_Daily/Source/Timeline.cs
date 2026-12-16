using System;
using System.Drawing;
using System.Collections.Generic;
using System.Windows.Forms;

partial class LogDesk {
 readonly DataGridView eventsGrid=new DataGridView();
 readonly List<int> events=new List<int>();
 ToolStripButton timeline,keyOnly;
 static string IssueKind(Row r){
  if(Has(r.body,"TLS")||Has(r.body,"SSL")||Has(r.body,"握手"))return "TLS";
  if((r.kind&8)!=0)return "音频";
  if((r.kind&16)!=0)return "AT";
  if((r.kind&4)!=0)return "网络";
  if((r.kind&2)!=0)return "内核";
  if((r.kind&1)!=0)return "应用";
  return "其他";
 }
 bool IsKey(int i){return all[i].level!=0||marks.Contains(i)||RowTint(i)>=0;}
 Action restoreView;
 void SetupTimeline(){
  keyOnly=Btn(filter,"关键","Ctrl+K  仅保留异常、警告、书签和高亮行，按 Ctrl+Shift+A 复制筛选结果",RefreshRows);
  keyOnly.CheckOnClick=true;
  filter.Items.Remove(keyOnly);filter.Items.Insert(7,keyOnly);
  timeline=Btn(main,"时间线","Ctrl+T  展开当前筛选范围内的错误和警告，点击定位",delegate{
   timeline.Checked=!timeline.Checked;
   eventsGrid.Visible=timeline.Checked;UpdateTimeline();
  });
  main.Items.Remove(timeline);main.Items.Insert(2,timeline);
  var t=eventsGrid;
  t.Visible=false;t.Dock=DockStyle.Right;t.Width=296;
  t.ReadOnly=true;t.VirtualMode=true;t.MultiSelect=false;t.RowHeadersVisible=false;
  t.AllowUserToAddRows=false;t.AllowUserToDeleteRows=false;t.AllowUserToResizeRows=false;
  t.BorderStyle=BorderStyle.None;t.CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal;
  t.EnableHeadersVisualStyles=false;t.ColumnHeadersHeight=32;t.RowTemplate.Height=52;
  t.Columns.Add("issue","异常时间线");
  t.Columns[0].AutoSizeMode=DataGridViewAutoSizeColumnMode.Fill;
  t.Columns[0].SortMode=DataGridViewColumnSortMode.NotSortable;
  t.DefaultCellStyle.WrapMode=DataGridViewTriState.True;
  t.DefaultCellStyle.Padding=new Padding(6,1,3,1);
  t.DefaultCellStyle.SelectionBackColor=Color.FromArgb(20,100,116);
  t.CellValueNeeded+=(s,e)=>{
   if(e.RowIndex<0||e.RowIndex>=events.Count)return;
   var g=spans[events[e.RowIndex]];var row=all[g.first];
   var time=String.IsNullOrWhiteSpace(row.ue)?row.pc:row.ue;
   string title=IssueKind(row)+" · "+(row.level==2?"错误":"警告")+"   #"+row.no+"   "+time;
   if(g.last!=g.first)title+="  ×"+(g.last-g.first+1);
   string body=row.body.Length>120?row.body.Substring(0,120):row.body;
   e.Value=title+Environment.NewLine+body;
  };
  t.CellFormatting+=(s,e)=>{
   if(e.RowIndex<0||e.RowIndex>=events.Count)return;
   bool error=all[spans[events[e.RowIndex]].first].level==2;
   e.CellStyle.ForeColor=dark?(error?Color.LightPink:Color.Wheat):(error?Color.DarkRed:Color.SaddleBrown);
  };
  t.MouseWheel+=(s,e)=>{if(e.Delta>0&&sync.Checked)PauseSync();};
  t.CellClick+=(s,e)=>LocateIssue(e.RowIndex);
  t.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Enter&&t.CurrentCell!=null){LocateIssue(t.CurrentCell.RowIndex);e.SuppressKeyPress=true;}};
 }
 void LocateIssue(int i){
  if(i<0||i>=events.Count)return;
  if(follow.Checked){follow.Checked=false;poll.Stop();}
  FocusRow(events[i]);
  Tell("已定位序号 "+all[spans[events[i]].first].no+"    ·    点击「上下文」展开原始记录，Alt+← 返回");
 }
 void UpdateTimeline(){
  if(!timeline.Checked&&events.Count==0)return;
  events.Clear();
  if(timeline.Checked)for(int i=0;i<spans.Count;i++)if(all[spans[i].first].level>0)events.Add(i);
  if(eventsGrid.RowCount!=events.Count)eventsGrid.RowCount=events.Count;
  eventsGrid.Columns[0].HeaderText=events.Count==0?"当前筛选无异常":"异常时间线   ·   "+events.Count+" 项";
  eventsGrid.ClearSelection();eventsGrid.Invalidate();
  if(sync.Checked&&events.Count>0&&eventsGrid.Visible)eventsGrid.FirstDisplayedScrollingRowIndex=events.Count-1;
 }
 void ReturnView(){
  if(restoreView==null){Tell("暂无可返回的筛选结果。");return;}
  var restore=restoreView;restoreView=null;restore();
 }
}
