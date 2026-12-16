using System;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Drawing;

partial class LogDesk {

 readonly ToolStripTextBox exclude=new ToolStripTextBox{AutoSize=false,Width=110};
 readonly HashSet<int> marks=new HashSet<int>();
 ToolStripButton onlyMarks;
 void SetupReview(Timer delay){
  filter.Items.Add(new ToolStripLabel(" 屏蔽 "));
  filter.Items.Add(exclude);
  filter.Items.Add(new ToolStripSeparator());
  exclude.TextChanged+=delegate{delay.Stop();delay.Start();};
  Btn(main,"书签","Ctrl+B  切换当前记录的书签，折叠组标记首行",ToggleMark);
  onlyMarks=Btn(filter,"只看书签","与分类、搜索和屏蔽条件叠加",RefreshRows);
  onlyMarks.CheckOnClick=true;
  Btn(main,"上下文","回到原始列表并定位所选行",ContextRows);
 }
 int Current(){
  return grid.SelectedRows.Count==0||grid.CurrentCell==null?-1:spans[grid.CurrentCell.RowIndex].first;
 }
 void ToggleMark(){
  int i=Current();if(i<0){Tell("请先选择日志。");return;}
  if(!marks.Add(i))marks.Remove(i);
  RefreshRows();FocusRow(spans.FindIndex(g=>g.first==i));
 }
 void ResetFilters(){
  keyOnly.Checked=false;business.Checked=false;category=0;search.Clear();exclude.Clear();onlyMarks.Checked=false;
 }
 void ContextRows(){
  int i=Current();if(i<0){Tell("请先选择日志。");return;}
  if(sync.Checked)PauseSync();
  int group=category,top=grid.FirstDisplayedScrollingRowIndex;
  string query=search.Text,skip=exclude.Text;
  bool keys=keyOnly.Checked,marked=onlyMarks.Checked,quiet=business.Checked,merged=fold.Checked;
  if(keys||group!=0||query!=""||skip!=""||marked||quiet||merged)restoreView=delegate{
   keyOnly.Checked=keys;category=group;search.Text=query;exclude.Text=skip;onlyMarks.Checked=marked;business.Checked=quiet;fold.Checked=merged;
   RefreshRows();FocusRow(spans.FindIndex(g=>g.first<=i&&i<=g.last));
   if(grid.Visible&&top>=0&&top<spans.Count)grid.FirstDisplayedScrollingRowIndex=top;
  };
  ResetFilters();fold.Checked=false;RefreshRows();FocusRow(spans.FindIndex(g=>g.first==i));
  if(grid.Visible&&Current()>=0)grid.FirstDisplayedScrollingRowIndex=Math.Max(0,grid.CurrentCell.RowIndex-5);
  if(restoreView!=null)Tell("上下文    ·    Alt+← 返回筛选结果");
 }
}
