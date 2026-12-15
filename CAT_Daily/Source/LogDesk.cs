using System;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.IO;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.VisualBasic.FileIO;

partial class LogDesk:Form {
 class Row {
  public string no,ue,body,pc;
  public int kind,level;
 }
 class Span {
  public int first,last;
  public Span(int i){first=last=i;}
 }
 static Regex R(string s){return new Regex(s,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant|RegexOptions.Compiled);}
 static Regex error=R(@"(?<![a-z])(?:fatal|assert(?:ion)?|panic|fail(?:ed|ure)?|err(?:or)?|exception|crash|timeout|timed? ?out|abort|deadlock|underrun|overrun|out of memory|denied|unreachable)(?![a-z])|失败|异常|错误|超时");
 static Regex warn=R(@"(?<![a-z])(?:warn(?:ing)?|watchdog|wdt|reset|invalid|disconnect(?:ed)?|reject(?:ed)?)(?![a-z])|警告|断开|复位");
 static Regex[] cats={R(@"(?<![a-z])(?:app|ap|printf|uart|ws|http|mqtt|application|user|main)(?![a-z])|业务|应用"),
 R(@"kernel|kmesg|rtos|semaphore|watchdog|wdt|malloc|stack|heap|memory|task|timer|mutex|interrupt|sched|panic|内核|内存"),
 R(@"socket|tcp|udp|mqtt|http|tls|ssl|dns|handshake|cereg|cgatt|cops|attach|registration|pdp|apn|lte|rsrp|rsrq|sinr|rrc|network|wifi|lwip|网络"),
 R(@"audio|pcm|codec|vocoder|speaker|microphone|mic gain|underrun|overrun|i2s|音频|喇叭"),
 R(@"(?<![a-z])at(?:[+^#]|cmd|i?\b)|cme error|cms error")};
 static Regex stamp=R(@"^(?:(?:\d{2,4}[-/]\d\d[-/]\d\d)\s+)?(?:\d+:\d\d:\d\d(?:[.,]\d{1,6})?|\d+:\d\d\.\d{3}(?:\.\d{3})?)$");
 static Regex prefix=R(@"^\s*(?:(\d+)\s+)?\[?((?:\d{2,4}[-/]\d\d[-/]\d\d\s+)?(?:\d+:\d\d:\d\d(?:[.,]\d{1,6})?|\d+:\d\d\.\d{3}(?:\.\d{3})?))\]?\s+(.+)$");
 static Regex suffix=R(@"\s+(\d{2,4}[-/]\d\d[-/]\d\d\s+\d\d:\d\d:\d\d(?:[.,]\d{1,6})?)\s*$");
 static int Column(string[] f, string aliases){
  for(int i=0;i<f.Length;i++)if(aliases.Split('|').Contains(Regex.Replace(f[i].ToLowerInvariant(),@"[\s_]+","")))return i;
  return -1;
 }
 static string Field(string[] f,int i){return i>=0&&i<f.Length?f[i].Trim():"";}
 static void Classify(Row r){
  r.level=error.IsMatch(r.body)?2:warn.IsMatch(r.body)?1:0;
  for(int j=0;j<cats.Length;j++)if(cats[j].IsMatch(r.body))r.kind|=1<<j;
 }
 static List<Row> Parse(string text,bool csv){
  if(text.Length>16000000)throw new Exception("单次最多处理 1600 万字符，请分段复制。");
  var list=new List<Row>();string line;int index=-1,ue=-1,data=-1,pc=-1;
  using(var sr=new StringReader(text.TrimStart('\uFEFF','\r','\n'))){
   line=sr.ReadLine()??"";
   if(line.StartsWith("sep=",StringComparison.OrdinalIgnoreCase))line=sr.ReadLine()??"";
   bool tabs=line.Contains("\t");
   csv=!tabs&&(csv||Regex.IsMatch(line,@"(?i)(^|,)\s*""?(data|消息内容|正文|日志正文)""?\s*(,|$)"));
   string sep=tabs?"\t":",";
   using(var parser=new TextFieldParser(new StringReader(line+"\n"+sr.ReadToEnd()))){
    parser.SetDelimiters(sep);parser.HasFieldsEnclosedInQuotes=csv;parser.TrimWhiteSpace=false;
    bool first=true;
    while(!parser.EndOfData){
     string[] f=csv||tabs?parser.ReadFields():new[]{parser.ReadLine()};
     if(f==null||f.Length==0||f[0]==null)continue;
     if(first&&f.Length>1){
      first=false;data=Column(f,"data|message|content|日志正文|正文|数据|日志内容|消息内容|信息内容");
      if(data>=0){index=Column(f,"index|序号|索引");ue=Column(f,"uetimestamp|uetime|设备时间|终端时间|时间|time");pc=Column(f,"pctimestamp|pctime|电脑时间|计算机时间");continue;}
     }
     first=false;
     if(list.Count>=150000)throw new Exception("一次最多载入 15 万行，请分段分析。");
     Row r=new Row{no=(list.Count+1).ToString(),pc="",ue="",body=String.Join(sep,f)};
     if(data>=0){
      if(data>=f.Length)throw new Exception("第 "+(list.Count+1)+" 条缺少正文列，请检查分隔符。");
      r.body=f[data];r.ue=Field(f,ue);r.pc=Field(f,pc);if(Field(f,index)!="")r.no=Field(f,index);
     }else if(f.Length>=3&&Regex.IsMatch(f[0].Trim(),@"^\d+$")&&(stamp.IsMatch(Field(f,1))||Field(f,1)=="")){
      r.no=Field(f,0);r.ue=Field(f,1);r.body=f[2];
      for(int j=3;j<f.Length;j++)if(stamp.IsMatch(Field(f,j))){r.pc=Field(f,j);break;}
     }else{
      var m=prefix.Match(r.body);
      if(m.Success){if(m.Groups[1].Success)r.no=m.Groups[1].Value;
       r.ue=m.Groups[2].Value;r.body=m.Groups[3].Value;
       var end=suffix.Match(r.body);if(end.Success){r.pc=end.Groups[1].Value;r.body=r.body.Substring(0,end.Index);}
      }
     }
     Classify(r);
     list.Add(r);
    }
   }
  }
  if(list.Count==0)throw new Exception("未找到可显示的日志。");return list;
 }
 static decimal? Clock(string s){
  s=s.Trim().Replace(',','.');
  if(!stamp.IsMatch(s))return null;
  if(s.Contains(" ")){
   DateTime time;
   if(DateTime.TryParseExact(s.Replace('/','-'),new[]{"yy-MM-dd HH:mm:ss.FFFFFF","yyyy-MM-dd HH:mm:ss.FFFFFF","yy-MM-dd HH:mm:ss","yyyy-MM-dd HH:mm:ss"},CultureInfo.InvariantCulture,DateTimeStyles.None,out time))return time.Ticks/10000m;
   return null;
  }
  string[] a=s.Split(':');decimal n;
  if(!decimal.TryParse(a[0],out n)||n>100000000)return null;
  if(a.Length==3){n=n*60+int.Parse(a[1]);if(int.Parse(a[1])>=60)return null;}
  var b=a.Last().Split('.');
  if(int.Parse(b[0])>=60)return null;
  return (n*60+int.Parse(b[0]))*1000+decimal.Parse("0."+String.Join("",b.Skip(1)),CultureInfo.InvariantCulture)*1000;
 }
 static string Delta(string a,string b){
  if(a.Contains(" ")!=b.Contains(" ")||a.Count(c=>c==':')!=b.Count(c=>c==':'))return "";
  decimal? x=Clock(a),y=Clock(b);if(x==null||y==null)return "";
  decimal ms=y.Value-x.Value;
  if(ms<0)return "时间倒退，请核对复位或跨日";
  return ms.ToString("0.###")+" ms";
 }
 static List<Span> Group(List<Row> all,int category,string search,bool fold,string skip="",HashSet<int> marked=null,bool only=false){
  var result=new List<Span>();Span prev=null;
  for(int i=0;i<all.Count;i++){
   Row r=all[i];
   if(skip.Length>0&&r.body.IndexOf(skip,StringComparison.OrdinalIgnoreCase)>=0)continue;
   if(only&&!marked.Contains(i))continue;
   if(category==6?r.level==0:category>0&&(r.kind&(1<<(category-1)))==0)continue;
   if(search!=""&&r.body.IndexOf(search,StringComparison.OrdinalIgnoreCase)<0)continue;
   if(fold&&(marked==null||(!marked.Contains(i)&&!marked.Contains(i-1)))&&prev!=null&&prev.last==i-1&&r.body==all[prev.last].body){prev.last=i;continue;}
   result.Add(prev=new Span(i));
  }
  return result;
 }

 List<Row> all=new List<Row>();List<Span> spans=new List<Span>();
 DataGridView grid=new DataGridView();Label status=new Label(),empty=new Label();
 ToolStrip main=new ToolStrip(),filter=new ToolStrip();
 ToolStripTextBox search=new ToolStripTextBox();ToolStripButton fold;List<ToolStripButton> groups=new List<ToolStripButton>();
 int category;bool loading,changing;string source="";
 static string home=Directory.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"CAT_Daily"))?Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"CAT_Daily"):AppDomain.CurrentDomain.BaseDirectory;
 static string[,] at={
 {"AT","检查串口响应","通常返回 OK"},
 {"ATI","设备型号与版本","查看厂商和型号"},
 {"AT+CGMR","固件版本","对照当前测试版本"},
 {"AT+CPIN?","SIM 卡状态","READY 表示无需输入 PIN"},
 {"AT+CEREG?","LTE 注册状态","第二个字段 1 为本地注册，5 为漫游注册"},
 {"AT+CGATT?","分组网络附着状态","1 表示已附着"},
 {"AT+COPS?","当前运营商","查看选网模式及运营商"},
 {"AT+CSQ","信号强度","第一个字段 99 表示未知"},
 {"AT+CESQ","扩展信号质量","返回编码值，不能直接当作 dBm"},
 {"AT+CGDCONT?","数据连接配置","查看上下文编号和接入点 APN"},
 {"AT+CGPADDR","查询 IP 地址","核对上下文是否分配地址"}};
 public static void Folder(){
  try{
   string root=Path.GetFullPath(Path.Combine(home,@"..\Exec"));
   string path=Path.Combine(root,"Bin Logs");
   string file=Path.Combine(root,@"Config\CATStudio_Daily_Online.xml");
   if(File.Exists(file)){
    var m=Regex.Match(File.ReadAllText(file),@"<LogPath>([^<]+)</LogPath>");
    if(m.Success){string s=m.Groups[1].Value.Trim();if(Regex.IsMatch(s,@"^[A-Za-z]:\\")&&Directory.Exists(s))path=s;}
   }
   if(!Directory.Exists(path))throw new Exception("找不到日常配置的日志目录。");
   Process.Start(new ProcessStartInfo(path){UseShellExecute=true});
  }catch(Exception e){MessageBox.Show(e.Message,"打开日志目录");}
 }
 static ToolStripButton Btn(ToolStrip bar,string name,string tip,Action act){
  var b=new ToolStripButton(name){ToolTipText=tip,AutoToolTip=false,Padding=new Padding(4,4,4,4)};
  b.Click+=delegate{act();};bar.Items.Add(b);return b;
 }
 void Tell(string s){status.Text="  "+s;}
 void Copy(string s){try{if(s.Length>0){Clipboard.SetText(s);Tell("已复制到剪贴板，未发送到设备。");}}catch{Tell("剪贴板正在使用，请重试。");}}

 string favorites=Path.Combine(home,"AT","Favorites.tsv");
 void Populate(ToolStripDropDownButton fav){
  while(fav.DropDownItems.Count>0)fav.DropDownItems[0].Dispose();
  fav.DropDownItems.Add(new ToolStripMenuItem("单击复制命令，不自动发送"){Enabled=false});
  fav.DropDownItems.Add("＋ 添加查询命令…",null,delegate{
   using(var f=new Form{Text="收藏 AT 查询",Font=Font,StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(435,196),FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false}){
    var cmd=new TextBox{Left=15,Top=32,Width=402,MaxLength=100};var note=new TextBox{Left=15,Top=94,Width=402,MaxLength=60};
    var save=new Button{Text="保存",Left=330,Top=149,Width=86,Height=32};
    f.Controls.AddRange(new Control[]{new Label{Left=15,Top=8,Width=400,Text="单条 AT 查询命令，例如 AT+CREG?（请勿填写密码）"},cmd,new Label{Left=15,Top=68,Width=400,Text="中文备注，例如 查询网络注册状态"},note,save});
    save.Click+=delegate{
     string c=cmd.Text.Trim(),n=note.Text.Trim();
     if(!Regex.IsMatch(c,@"(?i)^AT[+^#][a-z0-9_]+\?$")||n==""||n.Contains("\t")){MessageBox.Show(f,"请输入以 ? 结尾的单条查询命令及备注。");return;}
     try{
      Directory.CreateDirectory(Path.GetDirectoryName(favorites));
      if(File.Exists(favorites)&&File.ReadAllLines(favorites).Any(l=>l.StartsWith(c+"\t",StringComparison.OrdinalIgnoreCase))||Enumerable.Range(0,at.GetLength(0)).Any(i=>String.Equals(c,at[i,0],StringComparison.OrdinalIgnoreCase))){MessageBox.Show(f,"该命令已收藏。");return;}
      File.AppendAllText(favorites,c+"\t"+n+Environment.NewLine,Encoding.UTF8);f.Close();Tell("已添加收藏。");
     }catch(Exception ex){MessageBox.Show(f,ex.Message);}
    };f.AcceptButton=save;f.ShowDialog(this);
   }
  });
  try{
   if(File.Exists(favorites))foreach(string line in File.ReadAllLines(favorites)){
    string[] fields=line.Split('\t');if(fields.Length!=2||!Regex.IsMatch(fields[0],@"(?i)^AT[+^#][a-z0-9_]+\?$"))continue;
    string c=fields[0];var custom=new ToolStripMenuItem(c+"    "+fields[1]);custom.Click+=delegate{Copy(c);};
    var ctx=new ContextMenuStrip();ctx.Items.Add("移除此收藏",null,delegate{try{File.WriteAllLines(favorites,File.ReadAllLines(favorites).Where(l=>!l.StartsWith(c+"\t",StringComparison.OrdinalIgnoreCase)),Encoding.UTF8);Tell("已移除 "+c);}catch(Exception ex){Tell(ex.Message);}});
    custom.MouseDown+=(s,e)=>{if(e.Button==MouseButtons.Right)ctx.Show(Cursor.Position);};
    custom.ToolTipText="单击复制，右键移除";fav.DropDownItems.Add(custom);
   }
  }catch(Exception e){Tell(e.Message);}
  fav.DropDownItems.Add(new ToolStripSeparator());
  for(int i=0;i<at.GetLength(0);i++){
   string cmd=at[i,0];var item=new ToolStripMenuItem(cmd+"    "+at[i,1]){ToolTipText=at[i,2]};
   item.Click+=delegate{Copy(cmd);};fav.DropDownItems.Add(item);
  }
 }
 bool standalone;
 public LogDesk(bool separate=false){
  standalone=separate;
  Text="CATStudio  ·  日志助手";Font=new Font("Microsoft YaHei UI",9.5f);Size=new Size(1120,650);
  StartPosition=FormStartPosition.CenterScreen;MinimumSize=new Size(800,420);KeyPreview=true;
  foreach(var t in new[]{main,filter,review}){t.Font=Font;t.GripStyle=ToolStripGripStyle.Hidden;t.RenderMode=ToolStripRenderMode.System;t.Padding=new Padding(6,3,3,3);t.BackColor=Color.White;}
  importButton=Btn(main,"导入当前页","Ctrl+I  读取 LogViewer 或 MiniViewer 当前页全部记录，替换助手视图",ImportPage);
  Disposed+=delegate{if(importer!=null)importer.CancelAsync();};
  Btn(main,"粘贴日志","Ctrl+V  用复制的日志替换当前视图",PasteLog);
  Btn(main,"打开文本","Ctrl+O  支持 TXT、CSV、TSV、LOG",OpenLog);
  Btn(main,"日志目录","打开日常开发配置的抓包文件夹",Folder);
  main.Items.Add(new ToolStripSeparator());
  Btn(main,"上一异常","Shift+F2",()=>Jump(-1));Btn(main,"下一异常","F2  循环跳转红色或橙色记录",()=>Jump(1));
  Btn(main,"复制正文","Ctrl+Shift+C  去除序号和时间，折叠行只复制一次",CopyBody);
  Btn(main,"算时间差","按住 Ctrl 选两行，或选一个折叠组",Measure);
  var fav=new ToolStripDropDownButton("AT 收藏"){Padding=new Padding(5,4,4,4)};
  Populate(fav);fav.DropDownOpening+=delegate{Populate(fav);};
  main.Items.Add(fav);
  foreach(string title in new[]{"全部","APP","内核","网络","音频","AT","异常"}){
   int id=groups.Count;var b=Btn(filter,title,"按正文关键词筛选，不改变设备抓取",delegate{category=id;RefreshRows();});groups.Add(b);
  }
  fold=Btn(filter,"合并重复","只合并相邻且正文完全相同的记录",delegate{RefreshRows();});fold.CheckOnClick=true;
  filter.Items.Add(new ToolStripLabel("   查找 "));search.AutoSize=false;search.Width=154;filter.Items.Add(search);
  var delay=new Timer{Interval=220};delay.Tick+=delegate{delay.Stop();RefreshRows();};search.TextChanged+=delegate{delay.Stop();delay.Start();};filterDelay=delay;Disposed+=delegate{delay.Dispose();};
  SetupReview(delay);SetupFollow();
  Btn(filter,"清除","恢复全部分类并清空查找词",delegate{ResetFilters();RefreshRows();});
  grid.Dock=DockStyle.Fill;grid.ReadOnly=true;grid.VirtualMode=true;grid.AllowUserToAddRows=false;grid.AllowUserToDeleteRows=false;
  grid.RowHeadersVisible=false;grid.SelectionMode=DataGridViewSelectionMode.FullRowSelect;grid.MultiSelect=true;grid.BackgroundColor=Color.White;
  grid.BorderStyle=BorderStyle.None;grid.CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal;grid.GridColor=Color.FromArgb(231,237,240);grid.RowTemplate.Height=28;
  grid.EnableHeadersVisualStyles=false;grid.ColumnHeadersDefaultCellStyle.BackColor=Color.FromArgb(232,242,244);grid.ColumnHeadersHeight=32;
  grid.DefaultCellStyle.SelectionBackColor=Color.FromArgb(20,100,116);
  foreach(string title in new[]{"序号","设备时间","日志正文","电脑时间"}){
   int i=grid.Columns.Add("col"+grid.Columns.Count,title);var c=grid.Columns[i];c.SortMode=DataGridViewColumnSortMode.NotSortable;c.Width=new[]{90,155,420,208}[i];
  }
  grid.Columns[2].AutoSizeMode=DataGridViewAutoSizeColumnMode.Fill;
  grid.CellValueNeeded+=(s,e)=>{if(e.RowIndex<0||e.RowIndex>=spans.Count)return;var g=spans[e.RowIndex];var r=all[g.first];
   e.Value=e.ColumnIndex==0?(marks.Contains(g.first)?"★ ":"")+r.no:e.ColumnIndex==1?r.ue:e.ColumnIndex==3?r.pc:(g.first==g.last?"":"×"+(g.last-g.first+1)+"   ")+r.body;};
  grid.CellFormatting+=(s,e)=>{if(e.RowIndex<0||e.RowIndex>=spans.Count)return;int level=all[spans[e.RowIndex].first].level;
   if(dark){
    e.CellStyle.BackColor=level==2?Color.FromArgb(81,38,48):level==1?Color.FromArgb(73,54,28):search.Text.Trim().Length>0?Color.FromArgb(19,69,78):Night;
    e.CellStyle.ForeColor=level==2?Color.LightPink:level==1?Color.Wheat:Color.WhiteSmoke;return;
   }
   e.CellStyle.BackColor=level==2?Color.MistyRose:level==1?Color.Cornsilk:search.Text.Trim().Length>0?Color.LightCyan:Color.White;
   e.CellStyle.ForeColor=level==2?Color.DarkRed:level==1?Color.SaddleBrown:Color.FromArgb(31,49,60);};
  grid.SelectionChanged+=delegate{if(!changing&&grid.SelectedRows.Count==2)Measure();};
  grid.CellDoubleClick+=(s,e)=>{if(e.RowIndex<0||e.RowIndex>=spans.Count)return;var g=spans[e.RowIndex];if(g.first!=g.last){fold.Checked=false;RefreshRows();FocusRow(spans.FindIndex(z=>z.first==g.first));}else Copy(all[g.first].body);};
  var menu=new ContextMenuStrip();menu.Items.Add("复制正文",null,delegate{CopyBody();});menu.Items.Add("计算时间差",null,delegate{Measure();});menu.Items.Add("下一条异常",null,delegate{Jump(1);});grid.ContextMenuStrip=menu;
  grid.CellMouseDown+=(s,e)=>{if(e.Button==MouseButtons.Right&&e.RowIndex>=0&&!grid.Rows[e.RowIndex].Selected)FocusRow(e.RowIndex);};
  empty.Dock=DockStyle.Fill;empty.TextAlign=ContentAlignment.MiddleCenter;empty.ForeColor=Color.FromArgb(25,97,110);empty.BackColor=Color.White;
  empty.Text="在 LogViewer 或 MiniViewer 选好页面，点击「导入当前页」或按 Ctrl + I\r\n\r\n也可以拖入 TXT、CSV、TSV 或 LOG 文件";
  status.Dock=DockStyle.Bottom;status.Height=34;status.TextAlign=ContentAlignment.MiddleLeft;status.BackColor=Color.FromArgb(230,242,242);status.AutoEllipsis=true;
  Controls.Add(empty);Controls.Add(grid);Controls.Add(review);Controls.Add(filter);Controls.Add(main);Controls.Add(status);SetupAppearance();
  AllowDrop=true;DragEnter+=(s,e)=>{if(e.Data.GetDataPresent(DataFormats.FileDrop))e.Effect=DragDropEffects.Copy;};
  DragDrop+=(s,e)=>{var f=e.Data.GetData(DataFormats.FileDrop) as string[];if(f!=null&&f.Length==1)ReadFile(f[0]);else Tell("一次请拖入一个文本文件。");};
  KeyDown+=(s,e)=>{
   if(e.Control&&e.KeyCode==Keys.I)ImportPage();
   else if(e.Control&&e.KeyCode==Keys.B)ToggleMark();
   else if(e.Control&&e.KeyCode==Keys.F)search.Focus();
   else if(e.Control&&e.KeyCode==Keys.V&&!search.Focused&&!exclude.Focused)PasteLog();
   else if(e.Control&&e.Shift&&e.KeyCode==Keys.C)CopyBody();
   else if(e.Control&&e.KeyCode==Keys.O)OpenLog();
   else if(e.KeyCode==Keys.F2)Jump(e.Shift?-1:1);
   else if(e.KeyCode==Keys.Escape){if(standalone)WindowState=FormWindowState.Minimized;else Hide();}else return;
   e.SuppressKeyPress=true;
  };
  RefreshRows();
 }

 Timer filterDelay;
 void RefreshRows(){
  filterDelay.Stop();
  changing=true;
  UpdateGroups();
  grid.RowCount=0;spans=Group(all,category,search.Text.Trim(),fold.Checked,exclude.Text.Trim(),marks,onlyMarks.Checked);grid.RowCount=spans.Count;grid.ClearSelection();
  empty.Visible=all.Count==0;
  changing=false;
  Tell(all.Count==0?"Ctrl + I 导入当前页   ·   Ctrl + V 粘贴   ·   AT 收藏只复制命令   ·   Esc "+(standalone?"最小化":"隐藏"):(follow.Checked?"跟随中 · ":"")+source+"    "+all.Count+" 条原始记录   /   显示 "+spans.Count+" 行    ·    红色异常，橙色提醒    ·    Ctrl 选两行算时间差    ·    双击复制或展开");
 }
 void FocusRow(int i){if(i<0||i>=spans.Count)return;grid.ClearSelection();grid.CurrentCell=grid[2,i];grid.Rows[i].Selected=true;}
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
 string IntervalText(List<Span> sel){
  if(sel.Count!=2&&(sel.Count!=1||sel[0].first==sel[0].last))return "按住 Ctrl 选中两行，或选择一个折叠组。";
  var a=all[sel[0].first];var b=all[sel.Count==2?sel[1].first:sel[0].last];
  string u=Delta(a.ue,b.ue),p=Delta(a.pc,b.pc);
  return "序号 "+a.no+" → "+b.no+"     设备 "+(u==""?"缺少有效时间":u)+"     电脑 "+(p==""?"缺少有效时间":p);
 }
 void Measure(){Tell(IntervalText(Selected()));}
 void PasteLog(){if(loading)return;try{string t=Clipboard.GetText();if(String.IsNullOrWhiteSpace(t)){Tell("剪贴板没有文本，请先复制日志。");return;}LoadRows(()=>Parse(t,false),"剪贴板");}catch(Exception e){Tell(e.Message);}}
 void OpenLog(){if(loading)return;using(var f=new OpenFileDialog{Filter="日志文本|*.csv;*.tsv;*.log;*.txt"})if(f.ShowDialog(this)==DialogResult.OK)ReadFile(f.FileName);}
 static List<Row> ReadText(string path){
  string ext=Path.GetExtension(path).ToLowerInvariant();
  if(!new[]{".csv",".tsv",".txt",".log"}.Contains(ext))throw new Exception("仅支持日志文本。请用 CATStudio 打开二进制抓包，再复制已解码的行。");
  if(new FileInfo(path).Length>32000000)throw new Exception("文件超过 32 MB，请选取需要分析的片段。");
  string t=Snapshot(path);
  if(t.Contains('\0'))throw new Exception("文件疑似二进制，无法直接显示。");
  return Parse(t,ext==".csv");
 }
 
 void LoadRows(Func<List<Row>> run,string name,string path=null,bool update=false,Action success=null){
  if(loading)return;loading=true;Tell("正在读取 "+name+" …");
  var worker=new System.ComponentModel.BackgroundWorker();worker.DoWork+=(s,e)=>e.Result=run();
  worker.RunWorkerCompleted+=(s,e)=>{
   worker.Dispose();if(IsDisposed)return;loading=false;
   if(e.Error!=null){Tell(e.Error.Message);return;}
   if(success!=null)success();ApplyRows((List<Row>)e.Result,name,path,update);
  };worker.RunWorkerAsync();
 }
 public static void Check(){
  var data=Parse("Index\tUE Time Stamp\tData\tPC Time Stamp\n1\t111:45.214.019\tAPP ok\t26-12-14 23:59:59.950\n2\t111:45.314.020\tAPP ok\t26-12-15 00:00:00.050\n3\t111:45.514.020\tTLS handshake failed\t26-12-15 00:00:00.250\n4\t\tAUDIO WARN\t\n5\t\tAT+CSQ\t\n6\t\tkernel panic\t\n7\t\tAPP ok\t",false);
  if(data.Count!=7||Group(data,0,"",true).Count!=6||Group(data,1,"",true).Count!=2||Group(data,6,"",false).Count!=3)throw new Exception("group");
  for(int i=1;i<=5;i++)if(Group(data,i,"",false).Count==0)throw new Exception("category "+i);
  if(Delta(data[0].ue,data[1].ue)!=(100.001m).ToString()+" ms"||Delta(data[0].pc,data[1].pc)!="100 ms"||Delta("12:34:55","12:34:56")!="1000 ms")throw new Exception("time");
  if(Parse("序号,设备时间,日志正文,电脑时间\n1,10:00:00,\"你好,世界\",12:00:00",true)[0].body!="你好,世界")throw new Exception("csv");
  if(Parse("1  111:45.214.019  日志正文  26-12-14 18:31:41.574",false)[0].body!="日志正文")throw new Exception("space");
  testing=true;using(var w=new LogDesk()){CheckAppearance(w);
   CheckFollow(w);w.ResetFilters();w.all=data;w.source="测试数据";w.RefreshRows();w.Jump(1);if(w.grid.CurrentCell.RowIndex!=2)throw new Exception("jump");
   w.Jump(-1);if(w.grid.CurrentCell.RowIndex!=5)throw new Exception("wrap");
   w.fold.Checked=true;w.RefreshRows();w.FocusRow(0);w.Measure();if(!w.status.Text.Contains("100 ms"))throw new Exception("selection");
   w.ToggleMark();w.onlyMarks.Checked=true;w.RefreshRows();if(w.spans.Count!=1)throw new Exception("mark");
   w.FocusRow(0);w.ContextRows();if(w.spans.Count!=7||w.Current()!=0)throw new Exception("context");
   w.exclude.Text="APP";w.RefreshRows();if(w.spans.Count!=4)throw new Exception("exclude");
   w.ResetFilters();w.RefreshRows();
   w.ShowInTaskbar=false;w.StartPosition=FormStartPosition.Manual;w.Location=new Point(-20000,-20000);w.Show();w.PerformLayout();w.Refresh();using(var bmp=new Bitmap(w.Width,w.Height)){w.DrawToBitmap(bmp,new Rectangle(Point.Empty,w.Size));bmp.Save(Path.Combine(Path.GetTempPath(),"CATDeskQA.png"));}
  }
 }
}

