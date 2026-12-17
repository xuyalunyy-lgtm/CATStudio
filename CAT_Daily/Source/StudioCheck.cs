using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Diagnostics;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Drawing;
using System.Windows.Forms;
using System.Threading.Tasks;

sealed class StudioCheck:Form {
 static readonly string home=AppDomain.CurrentDomain.BaseDirectory;
 static readonly string root=Path.GetFullPath(Path.Combine(home,@"..\Exec"));
 static readonly string request=Path.Combine(home,"DailyPath.request");
 static readonly string dbroot=Path.Combine(root,@"DB\Online0");
 public const string Good="C9D28928D2D72A9EF87EAAB9A2B39BB396B7A155F375CBA3582A743DB9778DFB";
 static string Hash(string file){
  using(var s=File.OpenRead(file))using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(s)).Replace("-","");
 }
 static string Daily(){
  return Regex.Match(File.ReadAllText(Path.Combine(root,@"Config\CATStudio_Daily_Online.xml")),@"<LogPath>([^<]*)</LogPath>").Groups[1].Value;
 }
 static string LocalLogs(){return Path.Combine(root,"Bin Logs");}
 static string Session(int pid){
  if(pid<=0)return "";
  var file=Directory.GetDirectories(Path.Combine(root,"DebugLog"),"DATA* PID"+pid).OrderByDescending(x=>x).FirstOrDefault();
  if(file==null)return "";
  using(var s=new FileStream(Path.Combine(file,"CATStudio.html"),FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
   byte[] b=new byte[524288];
   int n=s.Read(b,0,b.Length);
   var enc=n>1&&b[0]==255&&b[1]==254?Encoding.Unicode:n>1&&b[1]==0?Encoding.Unicode:Encoding.UTF8;
   var result=enc.GetString(b,0,n);
   if(s.Length>n){
    s.Position=Math.Max(n,s.Length-b.Length);if(enc==Encoding.Unicode&&s.Position%2!=0)s.Position--;
    int k=s.Read(b,0,b.Length);result+="\n"+enc.GetString(b,0,k);
   }
   return result;
  }
 }
 public static int Host(){
  foreach(var p in Process.GetProcessesByName("CATStudio.bin"))using(p)try{
   if(String.Equals(p.MainModule.FileName,Path.Combine(root,"CATStudio.bin"),StringComparison.OrdinalIgnoreCase))return p.Id;
  }catch{}
  return 0;
 }
 static string Modules(){
  var report=new StringBuilder();
  string[] names={"Logger.dll","CATStudio.bin","LogViewer.dll","UpdateDatabase.dll"};
  string[] hashes={Good,"B37FCD4218A60B823E137109743AAA624F01021B86384D288C92CD52ECE87076","3C278BE910C571EF5E039A0BBF1C3B4A7359B96E7AB777AAD0F6636C62EB566D","E8F76C39EE536EBD76F3CCDD488C613B7D8132B33E689441A968FDD9C134DAEA"};
  for(int i=0;i<names.Length;i++){
   try{string h=Hash(Path.Combine(root,names[i]));
    if(h!=hashes[i])report.AppendLine(names[i]+(h=="E915580191AE00274AF73765EAAC1B1AF02C4EE53826BE2B20E98291D2083E1B"?" 检出会影响面板的按钮补丁，请退出后还原。":" 版本与基线不同，请核对。"));
   }catch{report.AppendLine(names[i]+" 缺失或不能读取。");}
  }
  return report.ToString();
 }
 public static string Startup(int pid){
  string issues=Modules();
  try{string s=Session(pid);if(LoadFailed(s))issues+="Logger 面板载入失败。";}catch{}
  return issues;
 }
 static bool LoadFailed(string s){
  return Regex.IsMatch(s,@"OpenModule [^\r\n]{0,80}Logger\.dll",RegexOptions.IgnoreCase)&&!s.Contains("Finished Init Module Logger");
 }
 public static uint VersionOf(string path){
  if(!path.EndsWith(".txt",StringComparison.OrdinalIgnoreCase))return 0;
  using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite)){
   var b=new byte[16384];int n=stream.Read(b,0,b.Length);
   var s=(n>1&&b[0]==255&&b[1]==254?Encoding.Unicode:Encoding.UTF8).GetString(b,0,n).TrimStart('\uFEFF');
   uint v;
   var m=Regex.Match(s,@"(?m)^DbVersion[ \t]*\r?\n([0-9]{1,10}),[0-9]+\r?\n<end>\r?$");
   return m.Success&&UInt32.TryParse(m.Groups[1].Value,out v)?v:0;
  }
 }
 static string Hex(uint v){return v==0?"未知":"0x"+v.ToString("X8");}
 static uint Parse(string s){
  uint v;
  return UInt32.TryParse(Regex.Replace(s.Trim(),@"^0[xX]",""),System.Globalization.NumberStyles.AllowHexSpecifier,null,out v)?v:0;
 }
 static uint[] Device(string s,int device){
  var m=Regex.Matches(s,@"iDevice"+device+@",\s*UECP:(0x\w+),\s*ACATCP:(0x\w+),\s*UEAP:(0x\w+),\s*ACATAP:(0x\w+)");
  var a=new uint[4];if(m.Count>0)for(int i=0;i<4;i++)a[i]=Parse(m[m.Count-1].Groups[i+1].Value);return a;
 }
 static string Summary(string session,int device){
  var b=new StringBuilder();
  string warn=Modules();
  b.AppendLine(warn==""?"四个核心文件与本机正常版本一致":warn);
  b.AppendLine(LoadFailed(session)?"Logger 加载失败":session.Contains("Finished Init Module Logger")?"Logger 已初始化":"当前会话暂未确认 Logger 初始化");
  try{
   string p=System.Net.WebUtility.HtmlDecode(Daily());
   b.AppendLine("Daily Online 保存目录　"+p);
   if(!String.Equals(p,LocalLogs(),StringComparison.OrdinalIgnoreCase))b.AppendLine("与安装目录不同，确认后可切换至 "+LocalLogs());
   if(File.Exists(request))b.AppendLine("已预约在下次启动时切换目录。");
  }catch{b.AppendLine("未读到 Daily 工作区");}
  try{
   var events=File.ReadAllLines(Path.Combine(home,"AppHealth.log")).Where(x=>x.Contains("窗口恢复")||x.Contains("无响应期间结束")).ToList();
   b.AppendLine("\r\n最近的卡顿记录（本机 AppHealth.log）");
   foreach(string line in events.Skip(Math.Max(0,events.Count-6)))b.AppendLine(line.Split(new[]{"主程序["},StringSplitOptions.None)[0].Trim());
   string[] rows=File.ReadAllLines(Path.Combine(home,"ViewerHealth.log"));
   b.AppendLine("\r\n最近的导入记录");foreach(string row in rows.Skip(Math.Max(0,rows.Length-6)))b.AppendLine(row);
  }catch{b.AppendLine("暂无更多监测记录。");}
  return b.ToString();
 }
 sealed class Entry {
  public string file,kind;
  public uint version;
 }
 class Result {
  public List<Entry> files=new List<Entry>();
  public string info;
  public uint[] ids;
  public int skipped;
  public bool limited;
 }
 static Result Collect(int device,string folder){
  var r=new Result();string session="";
  try{session=Session(Host());}catch(IOException){}catch(UnauthorizedAccessException){}
  r.info=Summary(session,device);r.ids=Device(session,device);
  var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  Action<string> add=file=>{
   if(!seen.Add(file))return;
   try{
    string name=Path.GetFileName(file).ToLowerInvariant();
    string kind=Regex.IsMatch(name,@"(^|[_\-.])(app|ap)([_\-.]|$)")?"AP":Regex.IsMatch(name,@"(^|[_\-.])(comm|cp|modem|lwg)([_\-.]|$)")?"CP":"待核实";
    uint version=VersionOf(file);
    if(version>0||name.EndsWith(".mdb")||name.Contains("mdb"))r.files.Add(new Entry{file=file,kind=kind,version=version});
   }catch{r.skipped++;}
  };
  string dir=Path.Combine(dbroot,"Device"+device);
  foreach(string f in new[]{"Comm_DB.txt","App_DB.txt"})if(File.Exists(Path.Combine(dir,f)))add(Path.Combine(dir,f));
  if(folder!=null){
   var pending=new Stack<string>();pending.Push(folder);int count=0;
   while(pending.Count>0&&!r.limited){
    string d=pending.Pop();
    try{
     foreach(string f in Directory.EnumerateFileSystemEntries(d)){
      if(++count>20000||r.files.Count>=1000){r.limited=true;break;}
      try{
       var attr=File.GetAttributes(f);
       if((attr&FileAttributes.ReparsePoint)!=0)continue;
       if((attr&FileAttributes.Directory)!=0)pending.Push(f);
       else if(Regex.IsMatch(f,@"\.(mdb|txt)$",RegexOptions.IgnoreCase))add(f);
      }catch{r.skipped++;}
     }
    }catch{r.skipped++;}
   }
  }
  return r;
 }
 static StudioCheck window;
 public static void Open(){
  if(window==null||window.IsDisposed)window=new StudioCheck();
  window.Show();window.WindowState=FormWindowState.Normal;window.Activate();
 }
 readonly TextBox details=new TextBox{ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Fill};
 readonly TextBox cp=new TextBox{Width=110},ap=new TextBox{Width=110};
 readonly ComboBox unit=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Width=95};
 readonly ListView table=new ListView{View=View.Details,FullRowSelect=true,HideSelection=false,Dock=DockStyle.Fill,MultiSelect=false,ShowItemToolTips=true};
 readonly Label note=new Label{Dock=DockStyle.Bottom,Height=54,Padding=new Padding(8,4,0,0)};
 readonly FlowLayoutPanel bar=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,Padding=new Padding(4)};
 Result data;
 string folder;
 Button pathButton;
 Button AddButton(string label,Action action){
  var b=new Button{Text=label,AutoSize=true,Height=31};
  b.Click+=delegate{try{action();}catch(Exception e){MessageBox.Show(this,e.Message,"自检与解码库");}};
  bar.Controls.Add(b);return b;
 }
 static Label LabelFor(string name){return new Label{Text=name,AutoSize=true,Margin=new Padding(8,8,2,2)};}
 StudioCheck(){
  Font=new Font("Microsoft YaHei UI",9.5f);Text="CATStudio   ·   自检与解码库   v3.7";StartPosition=FormStartPosition.CenterScreen;
  MinimumSize=new Size(780,490);Size=new Size(1040,640);
  var tabs=new TabControl{Dock=DockStyle.Fill};
  var db=new TabPage("解码库匹配");var check=new TabPage("启动自检与卡顿记录");
  tabs.TabPages.Add(db);tabs.TabPages.Add(check);
  var inputs=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,Padding=new Padding(5)};
  inputs.Controls.AddRange(new Control[]{LabelFor("CP UE"),cp,LabelFor("AP UE"),ap,LabelFor("可手填十六进制值，刷新会重读当前会话")});
  db.Controls.Add(table);db.Controls.Add(inputs);db.Controls.Add(note);check.Controls.Add(details);
  Controls.Add(tabs);Controls.Add(bar);
  for(int i=0;i<5;i++)unit.Items.Add("Device "+i);
  unit.SelectedIndex=0;bar.Controls.Add(unit);
  unit.SelectedIndexChanged+=delegate{Reload();};
  AddButton("刷新",Reload);
  AddButton("扫描固件目录",delegate{
   using(var d=new FolderBrowserDialog{Description="选择已解压的固件包或 DBG 文件夹",ShowNewFolderButton=false})
    if(d.ShowDialog(this)==DialogResult.OK){folder=d.SelectedPath;tabs.SelectedIndex=0;Reload();}
  });
  AddButton("复制路径",delegate{if(table.SelectedItems.Count>0){Clipboard.SetText((string)table.SelectedItems[0].Tag);note.Text="已复制。请在 Logger → Update 选择相应的库文件，核对结果后再更新。";}});
  AddButton("打开所在目录",delegate{if(table.SelectedItems.Count>0)Process.Start("explorer.exe","/select,\""+(string)table.SelectedItems[0].Tag+"\"");});
  pathButton=AddButton("切换日志目录",delegate{
   tabs.SelectedIndex=1;
   if(File.Exists(request))File.Delete(request);
   else{
    var old=Daily();if(String.Equals(System.Net.WebUtility.HtmlDecode(old),LocalLogs(),StringComparison.OrdinalIgnoreCase)){MessageBox.Show(this,"已经在使用本机日志目录。");return;}
    if(old.Length==0)throw new IOException("未找到 Daily 保存路径。");
    if(MessageBox.Show(this,"仅在下次启动前修改 Daily Online，保留配置备份，不移动已有日志。\r\n\r\n原目录　"+old+"\r\n新目录　"+LocalLogs(),"确认更换保存目录",MessageBoxButtons.OKCancel)!=DialogResult.OK)return;
    File.WriteAllText(request,old);
   }
   Reload();
  });
  table.Columns.Add("比对结果",142);table.Columns.Add("类型推测",84);table.Columns.Add("库版本",115);table.Columns.Add("文件",200);table.Columns.Add("位置",680);
  cp.TextChanged+=delegate{Render();};ap.TextChanged+=delegate{Render();};
  Shown+=delegate{Reload();};
 }
 void Reload(){
  int device=unit.SelectedIndex;bar.Enabled=false;table.Items.Clear();note.Text="正在读取本机信息…";data=null;
  Task.Factory.StartNew(()=>Collect(device,folder)).ContinueWith(t=>{
   if(IsDisposed)return;bar.Enabled=true;
   if(t.IsFaulted){note.Text=t.Exception.GetBaseException().Message;return;}
   var r=t.Result;details.Text=r.info;
   cp.Text=r.ids[0]==0?"":Hex(r.ids[0]);ap.Text=r.ids[2]==0?"":Hex(r.ids[2]);
   pathButton.Text=File.Exists(request)?"取消目录切换":"切换日志目录";
   data=r;Render();
  },TaskScheduler.FromCurrentSynchronizationContext());
 }
 static string MatchCode(uint v,string kind,uint c,uint a){
  if(v==0)return "需人工核验";
  if(kind!="AP"&&v==c)return "CP 版本相同";
  if(kind!="CP"&&v==a)return "AP 版本相同";
  if(kind=="CP"?c==0:kind=="AP"?a==0:c==0||a==0)return "待确认";
  return "版本不同";
 }
 void Render(){
  if(data==null)return;
  uint c=Parse(cp.Text),a=Parse(ap.Text);
  table.BeginUpdate();table.Items.Clear();
  foreach(var e in data.files.OrderByDescending(x=>MatchCode(x.version,x.kind,c,a).EndsWith("相同"))){
   string result=MatchCode(e.version,e.kind,c,a);
   var row=new ListViewItem(new[]{result,e.kind,Hex(e.version),Path.GetFileName(e.file),Path.GetDirectoryName(e.file)}){Tag=e.file,ToolTipText=e.file};
   if(result.EndsWith("相同"))row.ForeColor=Color.DarkGreen;
   if(result=="版本不同")row.ForeColor=Color.Firebrick;
   table.Items.Add(row);
  }
  table.EndUpdate();
  note.Text="最近一次 Logger 记录　CP ACAT "+Hex(data.ids[1])+"　AP ACAT "+Hex(data.ids[3])+"　共 "+data.files.Count+" 个候选　跳过 "+data.skipped+(data.limited?"　已达上限，请缩小目录":"")+
    "\r\n只比对 DbVersion 与 UE 值，空值、0 或格式错误视为未知。文件名仅提示类型，请在原厂 Update 中复核。";
 }
 public static string IncidentStatus(){
  try{
   int pid=Host();string s=Session(pid);
   var info=new StringBuilder("助手触发时的本机记录，非实时设备查询。主程序 PID "+pid);
   info.AppendLine(s.Contains("Finished Init Module Logger")?"，Logger 已初始化":"，Logger 状态未知");
   for(int i=0;i<5;i++){
    var ids=Device(s,i);
    if(ids.Any(x=>x!=0))info.AppendLine("Device "+i+"  CP UE "+Hex(ids[0])+" / ACAT "+Hex(ids[1])+"  AP UE "+Hex(ids[2])+" / ACAT "+Hex(ids[3]));
   }
   return info.ToString();
  }catch{return "未能读取主程序状态。";}
 }
 public static void Verify(){
  var ids=Device("iDevice0, UECP:0x00001554, ACATCP:0x00000000, UEAP:0x153bf94f, ACATAP:0x00000001",0);
  if(ids[0]!=5460||ids[2]!=356251983||MatchCode(5460,"CP",0,0)!="待确认"||MatchCode(5460,"AP",5460,12)!="版本不同"||MatchCode(5460,"CP",5460,0)!="CP 版本相同"||MatchCode(0,"CP",0,0)!="需人工核验")throw new Exception("版本匹配");
  if(!LoadFailed("CMainFrame::OpenModule (L1466) :载入 Logger.dll 失败。错误码：0")||LoadFailed("Finished Init Module Logger"))throw new Exception("Logger 诊断");
  using(var w=new StudioCheck()){w.data=new Result{ids=ids};w.Render();}
 }
}