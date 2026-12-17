using System;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.IO;
using System.Diagnostics;
using System.Text.RegularExpressions;

partial class LogDesk:Form {
 List<Row> all=new List<Row>();List<Span> spans=new List<Span>();
 bool highlight;
 DataGridView grid=new DataGridView();Label status=new Label(),empty=new Label();
 ToolStrip main=new ToolStrip(),filter=new ToolStrip();
 ToolStripTextBox search=new ToolStripTextBox();ToolStripButton fold;List<ToolStripButton> groups=new List<ToolStripButton>();
 int category;bool loading,changing;string source="";
 static string home=Directory.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"CAT_Daily"))?Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"CAT_Daily"):AppDomain.CurrentDomain.BaseDirectory;
 public static void Folder(){
  try{
   string root=Path.GetFullPath(Path.Combine(home,@"..\Exec"));
   string path=Path.Combine(root,"Bin Logs");
   string file=Path.Combine(root,@"Config\CATStudio_Daily_Online.xml");
   if(File.Exists(file)){
    var m=Regex.Match(File.ReadAllText(file),@"<LogPath>([^<]+)</LogPath>");
    if(m.Success){string s=System.Net.WebUtility.HtmlDecode(m.Groups[1].Value.Trim());if(Regex.IsMatch(s,@"^[A-Za-z]:\\")&&Directory.Exists(s))path=s;}
   }
   if(!Directory.Exists(path))throw new Exception("找不到日常配置的日志目录。");
   Process.Start(new ProcessStartInfo(path){UseShellExecute=true});
  }catch(Exception e){MessageBox.Show(e.Message,"打开日志目录");}
 }
 static ToolStripButton Btn(ToolStrip bar,string name,string tip,Action act){
  var b=new ToolStripButton(name){ToolTipText=tip,AutoToolTip=false,Padding=new Padding(3,4,3,4)};
  b.Click+=delegate{act();};bar.Items.Add(b);return b;
 }
 void Tell(string s){status.Text="  "+s;}
 void Copy(string s){try{if(s.Length>0){Clipboard.SetText(s);Tell("已复制到剪贴板，未发送到设备。");}}catch{Tell("剪贴板正在使用，请重试。");}}

 bool standalone;
 public LogDesk(bool separate=false){
  standalone=separate;
  Text="CATStudio  ·  日志助手  v3.8";Font=new Font("Microsoft YaHei UI",9.5f);Size=new Size(1120,650);
  StartPosition=FormStartPosition.CenterScreen;MinimumSize=new Size(800,420);KeyPreview=true;
  SetupToolbar();
  SetupGrid();
  SetupSync();SetupDetails();SetupTimeline();
  SetupWindow();
  RefreshRows();
 }

 void SetupToolbar(){
  foreach(var t in new[]{main,filter}){t.Font=Font;t.GripStyle=ToolStripGripStyle.Hidden;t.RenderMode=ToolStripRenderMode.System;t.Padding=new Padding(6,3,3,3);t.BackColor=Color.White;}
  importButton=Btn(main,"导入 LogViewer","Ctrl+I  仅读取 LogViewer 当前页全部记录，替换助手视图",()=>ImportPage());
  Disposed+=delegate{if(importer!=null)importer.CancelAsync();};
  var files=new ToolStripDropDownButton("文件");
  main.Items.Add(files);
  files.DropDownItems.Add("打开文本    Ctrl+O",null,delegate{OpenLog();});
  files.DropDownItems.Add("自检与解码库",null,delegate{StudioCheck.Open();});
  files.DropDownItems.Add("日志目录",null,delegate{Folder();});
  files.DropDownItems.Add("导出结果    Ctrl+S",null,delegate{ExportResults();});
  SetupCapture();
  Btn(main,"诊断","Ctrl+D  汇总当前筛选范围的错误和警告，定位首末记录",OpenReport);
  Btn(main,"粘贴","Ctrl+V  用复制的日志替换当前视图",PasteLog);
  SetupFollow();
  main.Items.Add(new ToolStripSeparator());
  Btn(main,"上一异常","Shift+F2",()=>Jump(-1));Btn(main,"下一异常","F2  循环跳转红色或橙色记录",()=>Jump(1));
  main.Items.Add(new ToolStripSeparator());
  var copy=new ToolStripDropDownButton("复制");
  copy.DropDownItems.Add("选中正文    Ctrl+Shift+C",null,delegate{CopyBody();});
  copy.DropDownItems.Add("全部结果    Ctrl+Shift+A",null,delegate{CopyResults();});
  main.Items.Add(copy);
  main.Items.Add(new ToolStripSeparator());
  var fav=new ToolStripDropDownButton("AT 收藏"){Padding=new Padding(5,4,4,4)};
  Populate(fav);fav.DropDownOpening+=delegate{Populate(fav);};
  main.Items.Add(fav);
  Btn(main,"时间差","选两行比较，选三行以上统计相邻间隔，折叠组可比较首尾",Measure);
  foreach(string title in new[]{"全部","APP","内核","网络","音频","AT","异常"}){
   int id=groups.Count;var b=Btn(filter,title,"按正文关键词筛选，不改变设备抓取",delegate{category=id;RefreshRows();});groups.Add(b);
  }
  filter.Items.Add(new ToolStripSeparator());
  fold=Btn(filter,"合并重复","只合并相邻且正文完全相同的记录",delegate{RefreshRows();});fold.CheckOnClick=true;
  filter.Items.Add(new ToolStripLabel("   查找 "));search.AutoSize=false;search.Width=130;filter.Items.Add(search);
  var delay=new Timer{Interval=130};delay.Tick+=delegate{delay.Stop();RefreshRows();};search.TextChanged+=delegate{delay.Stop();delay.Start();};filterDelay=delay;Disposed+=delegate{delay.Dispose();};
  SetupReview(delay);SetupRules();
  Btn(filter,"清空筛选","清空临时筛选，长期屏蔽请在规则中删除",delegate{ResetFilters();RefreshRows();});
 }

 void SetupGrid(){
  grid.Dock=DockStyle.Fill;grid.ReadOnly=true;grid.VirtualMode=true;grid.AllowUserToAddRows=false;grid.AllowUserToDeleteRows=false;
  grid.RowHeadersVisible=false;grid.SelectionMode=DataGridViewSelectionMode.FullRowSelect;grid.MultiSelect=true;grid.BackgroundColor=Color.White;
  grid.BorderStyle=BorderStyle.None;grid.CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal;grid.GridColor=Color.FromArgb(231,237,240);grid.AllowUserToResizeRows=false;grid.RowTemplate.Height=28;
  grid.EnableHeadersVisualStyles=false;grid.ColumnHeadersDefaultCellStyle.BackColor=Color.FromArgb(232,242,244);grid.ColumnHeadersHeight=32;
  grid.DefaultCellStyle.SelectionBackColor=Color.FromArgb(20,100,116);
  foreach(string title in new[]{"序号","设备时间","日志正文","电脑时间"}){
   int i=grid.Columns.Add("col"+grid.Columns.Count,title);var c=grid.Columns[i];c.SortMode=DataGridViewColumnSortMode.NotSortable;c.Width=new[]{90,155,420,208}[i];
  }
  grid.Columns[2].MinimumWidth=180;
  grid.Columns[2].AutoSizeMode=DataGridViewAutoSizeColumnMode.Fill;
  grid.CellValueNeeded+=(s,e)=>{if(e.RowIndex<0||e.RowIndex>=spans.Count)return;var g=spans[e.RowIndex];if(g.first>=all.Count)return;var r=all[g.first];
   e.Value=e.ColumnIndex==0?(marks.Count!=0&&marks.Contains(g.first)?"★ "+r.no:r.no):e.ColumnIndex==1?r.ue:e.ColumnIndex==3?r.pc:g.first==g.last?r.body:"×"+(g.last-g.first+1)+"   "+r.body;};
  grid.CellFormatting+=(s,e)=>{if(e.RowIndex<0||e.RowIndex>=spans.Count||spans[e.RowIndex].first>=all.Count)return;int level=all[spans[e.RowIndex].first].level;
   int tint=level==0?RowTint(spans[e.RowIndex].first):-1;
   if(tint>=0){e.CellStyle.BackColor=colors[tint];e.CellStyle.ForeColor=Color.Black;return;}
   if(dark){
    e.CellStyle.BackColor=level==2?Color.FromArgb(81,38,48):level==1?Color.FromArgb(73,54,28):highlight?Color.FromArgb(19,69,78):Night;
    e.CellStyle.ForeColor=level==2?Color.LightPink:level==1?Color.Wheat:Color.WhiteSmoke;return;
   }
   e.CellStyle.BackColor=level==2?Color.MistyRose:level==1?Color.Cornsilk:highlight?Color.LightCyan:Color.White;
   e.CellStyle.ForeColor=level==2?Color.DarkRed:level==1?Color.SaddleBrown:Color.FromArgb(31,49,60);};
  grid.SelectionChanged+=delegate{if(!changing&&grid.Rows.GetRowCount(DataGridViewElementStates.Selected)==2)Measure();};
  grid.CellDoubleClick+=(s,e)=>{if(e.RowIndex<0||e.RowIndex>=spans.Count)return;var g=spans[e.RowIndex];if(g.first!=g.last){fold.Checked=false;RefreshRows();FocusRow(spans.FindIndex(z=>z.first==g.first));}else Copy(all[g.first].body);};
  var menu=new ContextMenuStrip();menu.Items.Add("复制正文",null,delegate{CopyBody();});menu.Items.Add("计算时间差",null,delegate{Measure();});menu.Items.Add("下一条异常",null,delegate{Jump(1);});menu.Items.Add("切换书签   Ctrl+B",null,delegate{ToggleMark();});menu.Items.Add("查看上下文",null,delegate{ContextRows();});menu.Items.Add("返回筛选结果    Alt+←",null,delegate{ReturnView();});grid.ContextMenuStrip=menu;
  grid.CellMouseDown+=(s,e)=>{if(e.Button==MouseButtons.Right&&e.RowIndex>=0&&!grid.Rows[e.RowIndex].Selected)FocusRow(e.RowIndex);};
 }

 void SetupWindow(){
  empty.Dock=DockStyle.Fill;empty.TextAlign=ContentAlignment.MiddleCenter;empty.ForeColor=Color.FromArgb(25,97,110);empty.BackColor=Color.White;
  status.Dock=DockStyle.Bottom;status.Height=34;status.TextAlign=ContentAlignment.MiddleLeft;status.BackColor=Color.FromArgb(230,242,242);status.AutoEllipsis=true;
  Controls.Add(empty);Controls.Add(grid);Controls.Add(eventsGrid);Controls.Add(detail);Controls.Add(filter);Controls.Add(main);Controls.Add(status);SetupAppearance();
  AllowDrop=true;DragEnter+=(s,e)=>{if(e.Data.GetDataPresent(DataFormats.FileDrop))e.Effect=DragDropEffects.Copy;};
  DragDrop+=(s,e)=>{var f=e.Data.GetData(DataFormats.FileDrop) as string[];if(f!=null&&f.Length==1)ReadFile(f[0]);else Tell("一次请拖入一个文本文件。");};
  KeyDown+=(s,e)=>{
   if(e.KeyCode==Keys.Escape&&(search.Focused||exclude.Focused)){ResetFilters();RefreshRows();grid.Focus();}
   else if(e.Control&&e.KeyCode==Keys.K)keyOnly.PerformClick();
   else if(e.Control&&e.KeyCode==Keys.D)OpenReport();
   else if(e.Control&&e.KeyCode==Keys.T)timeline.PerformClick();
   else if(e.Alt&&e.KeyCode==Keys.Left)ReturnView();
   else if(e.Control&&e.KeyCode==Keys.I)ImportPage();
   else if(e.Control&&e.KeyCode==Keys.B)ToggleMark();
   else if(e.Control&&e.KeyCode==Keys.F){search.Focus();search.SelectAll();}
   else if(e.Control&&e.KeyCode==Keys.V&&!search.Focused&&!exclude.Focused)PasteLog();
   else if(e.Control&&e.Shift&&e.KeyCode==Keys.A)CopyResults();
   else if(e.Control&&e.KeyCode==Keys.S)ExportResults();
   else if(e.Control&&e.Shift&&e.KeyCode==Keys.C)CopyBody();
   else if(e.Control&&e.KeyCode==Keys.O)OpenLog();
   else if(e.KeyCode==Keys.F2)Jump(e.Shift?-1:1);
   else if(e.KeyCode==Keys.Escape){if(standalone)WindowState=FormWindowState.Minimized;else Hide();}else return;
   e.SuppressKeyPress=true;
  };
 }

 Timer filterDelay;
 void RefreshRows(){
  filterDelay.Stop();
  changing=true;
  UpdateGroups();
  string query=search.Text.Trim();
  highlight=query.Length!=0;
  var next=new List<Span>();string problem=null;
  try{next=FilterRows(query);}
  catch(ArgumentException){problem="查找语法有误，请检查 &、|、! 或 /正则/。";}
  catch(RegexMatchTimeoutException){problem="正则查找超时，请简化表达式。";}
  // 同样行数或小幅追加可复用虚拟表格，避免每次销毁整张表。
  if(grid.RowCount>next.Count||grid.RowCount>0&&grid.Rows.SharedRow(0).Height!=grid.RowTemplate.Height)grid.RowCount=0;
  spans=next;UpdateTimeline();
  if(grid.RowCount!=spans.Count)grid.RowCount=spans.Count;
  if(grid.RowCount>0)grid.Invalidate();
  grid.ClearSelection();
  empty.Visible=spans.Count==0;
  empty.Text=all.Count==0?"导入 LogViewer    Ctrl + I      ·      粘贴日志    Ctrl + V      ·      打开文件    Ctrl + O":"没有匹配的日志，请清空筛选或检查「规则」中的屏蔽词";
  changing=false;ShowDetail();if(sync.Checked&&page!=null)Tail();
  int errors=0,warnings=0,matched=0;
  foreach(var g in spans){
   int n=g.last-g.first+1;matched+=n;
   if(all[g.first].level==2)errors+=n;else if(all[g.first].level==1)warnings+=n;
  }
  if(problem!=null){empty.Text=problem;Tell(problem);return;}
  Tell(all.Count==0?"就绪    ·    可拖入 TXT、CSV、TSV 或 LOG":(follow.Checked?"跟随中 · ":"")+source+"     |     匹配 "+matched+" / "+all.Count+" 条"+(matched!=spans.Count?"   ·   折叠后 "+spans.Count+" 行":"")+"     |     错误 "+errors+"     警告 "+warnings+"     书签 "+marks.Count);
 }
 void FocusRow(int i){if(i<0||i>=spans.Count)return;if(sync.Checked)PauseSync();grid.ClearSelection();grid.CurrentCell=grid[2,i];grid.Rows[i].Selected=true;}
 void Jump(int dir){
  int count=spans.Count;if(count==0){Tell("当前没有可跳转的记录。");return;}
  int start=grid.SelectedRows.Count==0?(dir>0?-1:count):grid.CurrentCell.RowIndex;
  for(int i=1;i<=count;i++){
   int k=(start+i*dir+count)%count;var r=all[spans[k].first];if(r.level==0)continue;
   FocusRow(k);Tell("关键词命中   ·   序号 "+r.no+"    "+r.body);return;
  }
  Tell("当前筛选范围没有命中异常或警告关键词。");
 }
 List<Span> Selected(){return grid.SelectedRows.Cast<DataGridViewRow>().OrderBy(r=>r.Index).Select(r=>spans[r.Index]).ToList();}
 void CopyBody(){var set=Selected();if(set.Count==0){Tell("请先选择日志。");return;}Copy(String.Join(Environment.NewLine,set.Select(g=>all[g.first].body)));}
 static string GapSummary(List<Span> sel,List<Row> rows,Func<Row,string> field){
  int valid=0;decimal sum=0,min=decimal.MaxValue,max=0;
  string previous=field(rows[sel[0].first])??"";
  decimal? from=Clock(previous);
  for(int i=1;i<sel.Count;i++){
   string current=field(rows[sel[i].first])??"";
   decimal? to=Clock(current);
   if(from.HasValue&&to.HasValue&&to>=from&&current.Contains(" ")==previous.Contains(" ")&&current.Count(c=>c==':')==previous.Count(c=>c==':')){
    decimal diff=to.Value-from.Value;
    valid++;sum+=diff;min=Math.Min(min,diff);max=Math.Max(max,diff);
   }
   previous=current;from=to;
  }
  if(valid==0)return "无有效间隔";
  return String.Format("{0}/{1} 段  最短 {2:0.###}  平均 {3:0.###}  最长 {4:0.###} ms",valid,sel.Count-1,min,sum/valid,max);
 }
 string IntervalText(List<Span> sel){
  if(sel.Count>2)return "按所选行首条计算    设备 "+GapSummary(sel,all,r=>r.ue)+"    |    电脑 "+GapSummary(sel,all,r=>r.pc);
  if(sel.Count!=2&&(sel.Count!=1||sel[0].first==sel[0].last))return "按住 Ctrl 选中两行，或选择一个折叠组。";
  var a=all[sel[0].first];var b=all[sel.Count==2?sel[1].first:sel[0].last];
  string u=Delta(a.ue,b.ue),p=Delta(a.pc,b.pc);
  return "序号 "+a.no+" → "+b.no+"     设备 "+(u==""?"缺少有效时间":u)+"     电脑 "+(p==""?"缺少有效时间":p);
 }
 void Measure(){Tell(IntervalText(Selected()));}
}
