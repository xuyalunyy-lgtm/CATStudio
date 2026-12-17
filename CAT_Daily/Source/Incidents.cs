using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Windows.Forms;
using System.Drawing;

partial class LogDesk {
 // The worker receives immutable row snapshots before filtering. It never calls the device.
 sealed class IncidentWriter {
  sealed class Batch {
   public string source;
   public List<Row> rows;
   public bool reset;
   public long arrival;
  }
  sealed class Item {
   public Row row;
   public decimal time;
   public string match;
   public int size;
  }
  readonly BlockingCollection<Batch> inbox=new BlockingCollection<Batch>(4);
  readonly Queue<Item> before=new Queue<Item>();
  readonly List<Item> incident=new List<Item>();
  readonly string[] words;
  readonly string folder;
  readonly Func<string> device;
  readonly Stopwatch timer=Stopwatch.StartNew();
  readonly System.Threading.Thread thread;
  public volatile string state="准备中";
  public volatile bool stopped;
  public volatile bool overflow;
  List<Row> prior;
  string source="",basis="",snapshot="";
  long lastArrival;
  int preSize,size,count,firstHit;
  decimal clock,day,trigger,until;
  bool trimmed,shortBefore;
  const int MaxChars=2000000,MaxRows=20000;
  const long MaxDisk=512L*1024*1024;
  long used;
  public IncidentWriter(string path,string[] keys,Func<string> status){
   folder=path;words=keys;device=status;
   thread=new System.Threading.Thread(Loop){Name="CATStudio incident archive",IsBackground=false};
   thread.Start();
  }
  public void Post(string name,List<Row> rows,bool reset=false){
   if(stopped||inbox.IsAddingCompleted)return;
   if(!inbox.TryAdd(new Batch{source=name,rows=rows,reset=reset,arrival=timer.ElapsedMilliseconds})){
    overflow=true;Stop();
   }
  }
  public void Stop(){if(!inbox.IsAddingCompleted)inbox.CompleteAdding();}
  public bool Join(){return thread.Join(8000);}
  void Loop(){
   try{
    Directory.CreateDirectory(folder);
    foreach(var d in Directory.EnumerateDirectories(folder,"CAT_*")){
     if((File.GetAttributes(d)&FileAttributes.ReparsePoint)!=0)continue;
     foreach(var f in Directory.EnumerateFiles(d))used+=new FileInfo(f).Length;
    }
    if(used>=MaxDisk)throw new IOException("现场目录已达 512 MiB，请先转存。");
    state="监听中";
    while(!inbox.IsCompleted){
     Batch b;
     if(inbox.TryTake(out b,500)){ProcessBatch(b);lastArrival=b.arrival;}
     else if(incident.Count>0&&timer.ElapsedMilliseconds-lastArrival>=15000)Save("15 秒未收到新行，后文可能不足");
    }
    Save(overflow?"处理队列已满":"停止监听，后文可能不足");
    state=overflow?"处理队列满，已停止，请检查数据速率":"已停止，保存 "+count+" 份";
   }catch(Exception e){state="已停止："+e.Message;}
   finally{stopped=true;}
  }
  void Reset(string reason){
   Save(reason);before.Clear();preSize=0;basis="";day=clock=0;trimmed=false;
  }
  // Prefer PC time, then UE time. Without either, the whole batch has one observation time.
  decimal Stamp(Row r,long arrival){
   decimal? pc=Clock(r.pc??""),ue=Clock(r.ue??"");
   string field=pc!=null?r.pc:ue!=null?r.ue:"";
   string next=pc!=null?"电脑时间":ue!=null?"设备时间":"助手接收时间";
   if(field.Contains(" "))next+="（含日期）";
   if(basis!=""&&basis!=next)Reset("时间格式切换");
   decimal t=pc??ue??arrival;
   if(basis!=""&&t+day<clock){
    if(!field.Contains(" ")&&field.Count(c=>c==':')==2&&clock-day>=82800000&&clock-day<86400000&&t<3600000)day+=86400000;
    else Reset("时间倒退，分段保存");
   }
   basis=next;clock=t+day;return clock;
  }
  static int Overlap(List<Row> old,List<Row> rows,bool viewer){
   if(old==null||old.Count==0||rows.Count==0)return 0;
   int start=0;
   if(!SameRecord(old[0],rows[0])){
    if(!viewer)return -1;
    start=old.FindIndex(x=>SameRecord(x,rows[0]));
    if(start<0)return -1;
   }
   int n=old.Count-start;
   if(n>rows.Count)return -1;
   for(int i=0;i<n;i++)if(old[start+i]!=rows[i]&&!SameRecord(old[start+i],rows[i]))return -1;
   return n;
  }
  void ProcessBatch(Batch b){
   bool viewer=b.source.StartsWith("LogViewer ");
   int first=b.reset||source!=b.source?-1:Overlap(prior,b.rows,viewer);
   long from,to;
   bool advanced=viewer&&!b.reset&&source==b.source&&first<0&&prior!=null&&prior.Count>0&&b.rows.Count>0&&
    Int64.TryParse(prior.Last().no,out from)&&Int64.TryParse(b.rows[0].no,out to)&&to>from;
   if(first<0)Reset("数据源切换、翻页或内容改写");
   source=b.source;prior=b.rows;
   // An explicit switch/enable seeds history only. Never archive clipboard or old file contents on open.
   bool seed=b.reset||first<0&&!advanced;if(advanced)first=0;
   int begin=seed?Math.Max(0,b.rows.Count-MaxRows):first;
   if(seed&&begin>0)trimmed=true;
   for(int i=begin;i<b.rows.Count;i++){
    var row=b.rows[i];decimal now=Stamp(row,b.arrival);
    if(incident.Count>0&&now>until)Save("时间窗口结束");
    while(before.Count>0&&before.Peek().time<now-30000)preSize-=before.Dequeue().size;
    string match=seed?null:words.FirstOrDefault(w=>row.body.IndexOf(w,StringComparison.OrdinalIgnoreCase)>=0);
    int len=row.body.Length+row.no.Length+row.pc.Length+row.ue.Length+16;
    if(len>MaxChars){Save("遇到超大行");throw new IOException("单行超过 200 万字符，已停止，未截断原日志。");}
    var item=new Item{row=row,time=now,match=match,size=len};
    if(incident.Count>0&&(size+len>MaxChars||incident.Count>=MaxRows))Save("达到单份上限，后文截断");
    while(before.Count>0&&(preSize+len>MaxChars||before.Count>=MaxRows)){preSize-=before.Dequeue().size;trimmed=true;}
    if(match!=null){
     if(incident.Count==0){
      incident.AddRange(before);firstHit=before.Count;size=preSize;trigger=now;shortBefore=trimmed||before.Count==0||now-before.Peek().time<30000;
      snapshot=viewer?device():"文件跟随，未关联实时设备";
     }
     until=Math.Min(trigger+60000,now+10000);
     state="已触发 "+match+"，采集中";
    }
    if(incident.Count>0){incident.Add(item);size+=len;}
    before.Enqueue(item);preSize+=len;
    if(incident.Count>0&&now>=until)Save("时间窗口结束");
   }
  }
  static string Clean(string s){return (s??"").Replace("\\","\\\\").Replace("\r","\\r").Replace("\n","\\n").Replace("\t","\\t");}
  void Save(string reason){
   if(incident.Count==0)return;
   var report=new StringBuilder();var log=new StringBuilder();
   int at=firstHit;
   var hits=incident.Skip(at).Where(x=>x.match!=null).ToList();
   report.AppendLine("CATStudio  |  异常现场").AppendLine("来源  "+source).AppendLine("时间基准  "+basis);
   report.AppendLine("首次触发  序号 "+hits[0].row.no+"  "+hits[0].match+"  PC "+hits[0].row.pc+"  UE "+hits[0].row.ue);
   report.AppendLine("现场共 "+incident.Count+" 行，命中 "+hits.Count+" 行。每行按第一个命中词统计。");
   foreach(var g in hits.GroupBy(x=>x.match))report.AppendLine(g.Key+"  "+g.Count()+" 次");
   report.AppendLine("首条至触发 "+((trigger-incident[0].time)/1000).ToString("0.###")+" 秒，触发至尾条 "+((incident.Last().time-trigger)/1000).ToString("0.###")+" 秒。");
   if(shortBefore)report.AppendLine("前文可能不足 30 秒或已达到缓存上限。");
   report.AppendLine("结束原因  "+reason).AppendLine(snapshot);
   log.AppendLine("标记\t序号\t电脑时间\t设备时间\t正文");
   for(int i=0;i<incident.Count;i++){
    Item x=incident[i];var r=x.row;
    log.Append(i==at?"首次触发":i>at&&x.match!=null?"命中":"").Append('\t').Append(Clean(r.no)).Append('\t').Append(Clean(r.pc)).Append('\t').Append(Clean(r.ue)).Append('\t').AppendLine(Clean(r.body));
   }
   string text=log.ToString(),summary=report.ToString();
   long bytes=Encoding.UTF8.GetByteCount(text)+Encoding.UTF8.GetByteCount(summary)+6;
   if(used+bytes>MaxDisk)throw new IOException("保存将超过 512 MiB，请先转存再开启。");
   string target=Path.Combine(folder,"CAT_"+DateTime.Now.ToString("yyyyMMdd_HHmmss_fff")+"_"+Guid.NewGuid().ToString("N").Substring(0,8));
   string temp=target+".writing";Directory.CreateDirectory(temp);
   File.WriteAllText(Path.Combine(temp,"现场.txt"),text,Encoding.UTF8);
   File.WriteAllText(Path.Combine(temp,"摘要.txt"),summary,Encoding.UTF8);
   Directory.Move(temp,target);used+=bytes;count++;incident.Clear();size=0;
   state="监听中，已保存 "+count+" 份";
  }
 }
 IncidentWriter recorder;
 bool Recording{get{return recorder!=null&&!recorder.stopped;}}
 string archivePath=Path.Combine(home,"Incidents");
 string keyFile=Path.Combine(home,"IncidentKeywords.txt");
 const string defaultTerms="assert\r\npanic\r\nwatchdog\r\nmalloc failed\r\nMQTT disconnected\r\naudio error";
 ToolStripDropDownButton captureMenu;
 ToolStripMenuItem arm;
 readonly Timer indicator=new Timer{Interval=750};
 void FeedCapture(List<Row> rows,string file,bool viewer,bool reset){
  if(!Recording)return;
  if(viewer&&page!=null)recorder.Post("LogViewer "+page.list.ToString(),page.rows,reset);
  else if(file!=null)recorder.Post("文件 "+Path.GetFileName(file),rows,reset);
  else recorder.Post("未连接",new List<Row>(),true);
 }
 static string[] Terms(string raw){
  var keys=raw.Split(new[]{'\n','\r'},StringSplitOptions.RemoveEmptyEntries).Select(x=>x.Trim()).Where(x=>x.Length>0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
  if(keys.Length==0||keys.Length>32||keys.Any(x=>x.Length>80))throw new Exception("请填 1 至 32 个关键词，每行最多 80 字符。");
  return keys;
 }
 string GetTerms(){return File.Exists(keyFile)?File.ReadAllText(keyFile):defaultTerms;}
 void ChangeCapture(){
  if(Recording){
   recorder.Stop();arm.Enabled=false;captureMenu.Text="现场 · 保存中";return;
  }
  if(page==null&&currentFile==null){Tell("请先在助手中成功同步 LogViewer，或打开要跟随的文本文件。");return;}
  if(loading||importer!=null){Tell("请等待本次读取完成后再开启。");return;}
  try{
   string[] keys=Terms(GetTerms());
   bool viewer=page!=null;
   if(MessageBox.Show(this,"监听"+(viewer?" LogViewer":"文件 "+Path.GetFileName(currentFile))+" 后续新增的行，即使助手最小化也会继续同步。\r\n\r\n命中时把未筛选日志和诊断摘要存入本机 CAT_Daily\\Incidents。只保存助手读到的内容，暂停同步会暂停采集。\r\n\r\n触发词："+String.Join("、",keys),"开启异常现场保存",MessageBoxButtons.OKCancel)!=DialogResult.OK)return;
   if(viewer!=(page!=null)||(!viewer&&currentFile==null))return;
   recorder=new IncidentWriter(archivePath,keys,StudioCheck.IncidentStatus);
   FeedCapture(all,currentFile,viewer,true);
   if(viewer&&!sync.Checked)sync.PerformClick();
   if(!viewer&&!follow.Checked)follow.PerformClick();
   indicator.Start();UpdateCapture();
  }catch(Exception e){MessageBox.Show(this,e.Message,"现场设置");}
 }
 void UpdateCapture(){
  if(recorder==null)return;
  if(recorder.stopped){
   indicator.Stop();captureMenu.Text="现场";arm.Enabled=true;arm.Text="开启异常监听";
   captureMenu.ToolTipText=recorder.state;Tell(recorder.state);
   if(!recorder.state.StartsWith("已停止，保存")){captureMenu.Text="现场 · 异常";captureMenu.ForeColor=Color.Firebrick;}
   recorder=null;UpdateActivity();return;
  }
  bool paused=!(sync.Checked||follow.Checked)||hostHung&&sync.Checked;
  arm.Text="停止并保存";captureMenu.ForeColor=paused?Color.DarkOrange:Color.Teal;
  if(arm.Enabled)captureMenu.Text=paused?"现场 · 暂停":recorder.state.StartsWith("已触发")?"现场 · 采集":"现场 · 开";
  captureMenu.ToolTipText=recorder.state;
 }
 void EditCapture(){
  try{
   if(Recording){Tell("请先停止监听再修改触发词。");return;}
   using(var box=new Form{Text="异常现场 · 触发词",Font=Font,Size=new Size(490,400),StartPosition=FormStartPosition.CenterParent}){
    var edit=new TextBox{Multiline=true,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Fill,Text=GetTerms()};
    var top=new Label{Dock=DockStyle.Top,Height=54,Text="每行一个词，忽略大小写，按正文包含匹配。\r\n默认截取前 30 秒、后 10 秒，重叠触发合并。"};
    var panel=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=46};
    var save=new Button{Text="保存",AutoSize=true};
    var reset=new Button{Text="恢复默认词",AutoSize=true};
    reset.Click+=delegate{edit.Text=defaultTerms;};
    save.Click+=delegate{try{File.WriteAllLines(keyFile,Terms(edit.Text),Encoding.UTF8);box.Close();}catch(Exception e){MessageBox.Show(box,e.Message);}};
    panel.Controls.AddRange(new Control[]{save,reset});box.Padding=new Padding(10);box.Controls.Add(edit);box.Controls.Add(top);box.Controls.Add(panel);box.ShowDialog(this);
   }
  }catch(Exception e){Tell(e.Message);}
 }
 void SetupCapture(){
  captureMenu=new ToolStripDropDownButton("现场"){ToolTipText="异常触发前 30 秒、后 10 秒的本机日志"};
  arm=new ToolStripMenuItem("开启异常监听",null,delegate{ChangeCapture();});
  captureMenu.DropDownItems.Add(arm);
  captureMenu.DropDownItems.Add("设置触发词",null,delegate{EditCapture();});
  captureMenu.DropDownItems.Add("打开现场目录",null,delegate{
   try{Directory.CreateDirectory(archivePath);Process.Start(new ProcessStartInfo(archivePath){UseShellExecute=true});}catch(Exception e){Tell(e.Message);}
  });
  captureMenu.DropDownItems.Add("查看监听状态",null,delegate{MessageBox.Show(this,recorder==null?captureMenu.ToolTipText:recorder.state,"现场");});
  main.Items.Add(captureMenu);indicator.Tick+=delegate{UpdateCapture();};
  Disposed+=delegate{indicator.Dispose();if(recorder!=null)recorder.Stop();};
 }
 static void CheckIncidents(){
  var path=Path.Combine(Path.GetTempPath(),"CAT_Incident_"+Guid.NewGuid().ToString("N"));
  Func<int,string,string,Row> row=(n,t,b)=>new Row{no=n.ToString(),pc=t,ue="",body=b};
  try{
   var rec=new IncidentWriter(path,Terms("PANIC\npanic\nwatchdog"),()=>"测试设备");
   string source="LogViewer 1";
   var old=new List<Row>{row(1,"23:59:28","too old"),row(2,"23:59:29","begin"),row(3,"23:59:44","panic baseline")};
   var a=new List<Row>(old){row(4,"23:59:59","panic A"),row(5,"00:00:02","WATCHDOG B")};
   rec.Post(source,old,true);rec.Post(source,a);rec.Post(source,a);
   rec.Post(source,new List<Row>{a[4],row(6,"00:00:12","last"),row(7,"00:00:13","outside")});
   rec.Stop();
   if(!rec.Join()||Directory.GetDirectories(path).Length!=1)throw new Exception("incident output "+rec.state);
   string d=Directory.GetDirectories(path)[0],log=File.ReadAllText(Path.Combine(d,"现场.txt")),report=File.ReadAllText(Path.Combine(d,"摘要.txt"));
   if(log.Contains("too old")||log.Contains("outside")||!log.Contains("begin")||!log.Contains("last")||!log.Contains("首次触发\t4")||!report.Contains("命中 2 行")||!report.Contains("测试设备"))throw new Exception("incident range");
   rec=new IncidentWriter(path,new[]{"panic"},()=>"unexpected");
   var file=new List<Row>{row(1,"","ok")};
   rec.Post("文件 1",file,true);
   rec.Post("文件 1",new List<Row>(file){row(2,"","panic file")});
   rec.Post("文件 2",new List<Row>{row(1,"","separate")},true);rec.Stop();
   if(!rec.Join()||Directory.GetDirectories(path).Length!=2)throw new Exception("incident boundary "+rec.state);
   d=Directory.GetDirectories(path).First(x=>x!=d);
   if(File.ReadAllText(Path.Combine(d,"现场.txt")).Contains("separate")||!File.ReadAllText(Path.Combine(d,"摘要.txt")).Contains("助手接收时间"))throw new Exception("incident isolation");
  }finally{if(Directory.Exists(path))Directory.Delete(path,true);}
 }
}
