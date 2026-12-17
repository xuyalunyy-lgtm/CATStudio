using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Diagnostics;
using System.Windows.Forms;
using System.Windows.Automation;
using System.Threading;
using System.Text;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using System.Linq;
using Accessibility;

class Hint {
 public string Title,Body;
 public int Level;
 public Hint(string t,string b,int l=0){Title=t;Body=b;Level=l;}
}
class Tips:Form {
 [DllImport("user32.dll")]static extern IntPtr WindowFromPoint(Point p);
 [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")]static extern IntPtr GetAncestor(IntPtr h,uint v);
 [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out int id);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr h,StringBuilder s,int n);
 [DllImport("user32.dll")]static extern bool SetProcessDPIAware();
 [DllImport("user32.dll")]static extern IntPtr GetMenu(IntPtr h);
 [DllImport("user32.dll")]static extern int MenuItemFromPoint(IntPtr h,IntPtr m,Point p);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetMenuString(IntPtr m,uint i,StringBuilder s,int n,uint flags);
 [DllImport("user32.dll")]static extern bool GetMenuItemRect(IntPtr h,IntPtr m,uint i,out Rectangle r);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr SendMessageTimeout(IntPtr h,uint m,IntPtr w,IntPtr l,uint f,uint t,out IntPtr result);
 [DllImport("oleacc.dll")]static extern int AccessibleObjectFromPoint(Point p,[MarshalAs(UnmanagedType.Interface)]out IAccessible a,[MarshalAs(UnmanagedType.Struct)]out object child);
 static string dir=AppDomain.CurrentDomain.BaseDirectory;
 static string exe=Path.GetFullPath(Path.Combine(dir,@"..\Exec\CATStudio.bin"));
 static Dictionary<string,Hint> db=new Dictionary<string,Hint>(StringComparer.OrdinalIgnoreCase);
 static HashSet<string> commands=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
 static string Norm(string s){
  s=s.Split('\t')[0].Trim().Replace("&","").Replace("…","").Replace("...","");
  return Regex.Replace(s,@"\([A-Za-z]\)\s*$","").Trim().TrimEnd(':','：').Trim();
 }
 static void Read(){
  foreach(string line in File.ReadAllLines(Path.Combine(dir,"CAT-Hints.txt"),Encoding.UTF8)){
   if(line.Trim().Length==0)continue;
   string[] a=line.Split('|');if(a.Length!=3)throw new InvalidDataException(line);
   foreach(string k in a[0].Split(';'))db[Norm(k)]=new Hint(a[1],a[2].Replace(@"\n",Environment.NewLine));
  }
  foreach(string n in new[]{"Comm","App"}){
   string path=Path.Combine(Path.GetDirectoryName(exe),@"DB\Online0\Device0",n+"_DB.txt");
   if(File.Exists(path))foreach(string l in File.ReadLines(path)){
    if(!Regex.IsMatch(l,@"^\d+,\d+,1,\d+,"))continue;
    var a=l.Split(',');if(a.Length>6)commands.Add(a[6]);
   }
  }
 }
 static Hint Find(string s){
  if(String.IsNullOrWhiteSpace(s)||s.Length>230)return null;
  string key=Norm(s);
  Match axis=Regex.Match(key,@"^(.+?)\s*\(\s*([^()]*)\bvs\s+(UE\s+Time\s+Stamp|ARFCN)\s*\)$",RegexOptions.IgnoreCase);
  if(axis.Success){
   string name=axis.Groups[1].Value.Trim(),unit=axis.Groups[2].Value.Trim();
   var desc=Find(name);
   string info=axis.Groups[3].Value.ToUpperInvariant()=="ARFCN"?"横轴为频点编号":"横轴为设备时间";
   if(unit.Length>0)info+="，纵轴单位为 "+unit;
   return new Hint(name+" · "+(desc==null?"图表参数":Regex.Replace(desc.Title,@"^[A-Za-z -]+\s*·\s*","")),info+"。"+(desc==null?"此指标的具体定义请核对固件说明。":desc.Body));
  }
  if(key.Contains("__"))key=key.Substring(key.LastIndexOf("__",StringComparison.Ordinal)+2);
  string k=key.ToLowerInvariant();
  if(k=="format_flash")return new Hint("格式化闪存","可能清除文件和配置，数据可能无法恢复。请勿试发。",2);
  if(Regex.IsMatch(k,@"^(ee_delete_logfile|remove_file|rmdir|delmrdfile|deletefile|eraseflash)$"))return new Hint("删除设备数据","可能移除设备文件或故障日志。先导出备份，确认目标后再决定。",2);
  if(k.StartsWith("ee_test_"))return new Hint("故障测试命令","此项会主动触发测试，可能产生异常、死机或重启。查看故障日志时无需发送此命令。",2);
  if(Regex.IsMatch(k,@"^(sw_reset|modemreset|resettarget|reboot|poweroff|resetboard|at\+cfun=[01](,1)?)$"))return new Hint("复位或中断通信","可能断开网络、终止通话或重启设备。先保存日志，勿在业务运行中试发。",2);
  if(k=="resetdiagbuffers"||k=="getcpstatandreset")return new Hint("清空缓冲或统计","已有诊断缓存或统计值可能丢失。先保存当前记录。",2);
  if(Regex.IsMatch(k,@"^(fwrite(ex)?|renamefile|fchangemode|copyfiletomrd|createdefaultnvm|audio_slic_write_register|setcalibrationdate|ltecalextentionconfigfile_createnvmfile)$"))return new Hint("写入设备或修改配置","可能覆盖文件、寄存器或校准参数。请先备份，核对设备与参数。",2);
  if(Regex.IsMatch(k,@"^(silentreset(enable|disable)|eewdtmgrcfg|eesetconfiguration|setrtc|modemswitch|l1a.*cal.*|configcodec|configve|configmediave)$"))return new Hint("更改设备运行设置","可能改变复位、时钟或校准等行为。确认用途和恢复方法后再操作。",2);
  if(Regex.IsMatch(k,@"^(send|发送|send command|发送命令|发送脚本|send script|run selected|执行选中项|循环播放)$"))return new Hint("确认后再发送","先核对目标和命令。复位、删除、写入及故障测试可能中断业务或丢失数据。",1);
  if(Regex.IsMatch(key,@"^(LTE-(Ul|Dl)Throughput)\((M?K?bps)\)$",RegexOptions.IgnoreCase))key=key.Split('(')[0];
  if(key.StartsWith("显示结构体"))key="显示结构体";
  if(key.StartsWith("Graph-Online"))key="Graph-Online";
  Hint r;if(db.TryGetValue(key,out r)){
   if(Regex.IsMatch(key,@"^[a-zA-Z][a-zA-Z -]{1,30}$"))return new Hint(key+"  ·  "+r.Title,r.Body,r.Level);
   return r;
  }
  if(commands.Contains(key))return new Hint("固件调试命令","选中只查看名称。请先确认固件接口、目标设备和参数，不能仅凭名称判断是否安全。",1);
  return null;
 }
 static int Pid(IntPtr h){int id;GetWindowThreadProcessId(h,out id);return id;}
 static bool IsCat(int pid){
  try{using(Process p=Process.GetProcessById(pid))return p.ProcessName.Equals("CATStudio.bin",StringComparison.OrdinalIgnoreCase)&&String.Equals(p.MainModule.FileName,exe,StringComparison.OrdinalIgnoreCase);}
  catch{return false;}
 }
 readonly CatHealth health=new CatHealth();
 int checkedPid;DateTime nextAudit;int attempts;
 void Audit(Process p){
  if(checkedPid!=p.Id){checkedPid=p.Id;attempts=0;nextAudit=DateTime.UtcNow.AddSeconds(4);}
  if(attempts>=3||DateTime.UtcNow<nextAudit)return;
  attempts++;nextAudit=DateTime.UtcNow.AddSeconds(25);
  int pid=p.Id;
  System.Threading.Tasks.Task.Factory.StartNew(()=>StudioCheck.Startup(pid)).ContinueWith(t=>{
   if(t.IsFaulted||IsDisposed||tray==null||checkedPid!=pid||attempts>=4||t.Result=="")return;
   attempts=4;tray.ShowBalloonTip(9000,"CATStudio 启动自检",t.Result+" 右键托盘打开自检与解码库。",ToolTipIcon.Warning);
  },System.Threading.Tasks.TaskScheduler.FromCurrentSynchronizationContext());
 }
 Process tracked;
 bool Alive(string marker=null){
  // 保留已核对路径的进程对象。仅在启动或退出后重新枚举。
  if(tracked!=null){
   try{
    if(!tracked.HasExited){tracked.Refresh();ObserveHost(tracked,marker);return true;}
   }catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
   tracked.Dispose();tracked=null;active=0;
  }
  foreach(Process p in Process.GetProcessesByName("CATStudio.bin")){
   if(tracked==null&&IsCat(p.Id))tracked=p;else p.Dispose();
  }
  if(tracked==null)return false;
  ObserveHost(tracked,marker);return true;
 }
 void ObserveHost(Process p,string marker){
   try{
    bool open=desk!=null&&!desk.IsDisposed;
    Audit(p);health.Observe(p,open?desk.ActivityLabel:"助手未打开",marker);
    if(open)desk.SetHostHung(health.Hung);
   }catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
 }
 static string Class(IntPtr h){var s=new StringBuilder(128);GetClassName(h,s,128);return s.ToString();}

 [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr h,out Rectangle r);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr h,StringBuilder s,int n);
 static string[] rows={"2/3G","LTE","NR","AMPRValue","FiValue","GiValue","LTE-PHY-PS-Score-GSM","LTE-PHY-PS-Score-LTE","LTE-PHY-PS-Score-WB","LTE-PHY-PS-Spectrum-LTE-B000","LTE-PHY-PS-Spectrum-LTE-C000","LTE-PHY-SubStatus","LTE-PHY-SystemStatus","LTE-UPlane-dlDataTotalLen","LTE-UPlane-dlPaddingTotalLen","LTE-UPlane-dlPduTotalLen","LTE-UPlane-ulGrantTotalLen","LTE-UPlane-ulPaddingTotalLen","LTE-UPlane-ulSduTotalLen","LTE-UlGrantNum","LTE-UlThroughput(Kbps)","LTE-UlThroughput(Mbps)","LTE-UlThroughput(bps)","LTE-agcGainPriTmp","LTE-agcGainSecTmp","LTE-currFi","LTE-currGi","LTE-rsrpA0dBm","LTE-rsrpA1dBm","MBSFN_BLER","MPRValue","MSI_CorrectRecv","MSI_Punctured","MSI_RecvNum","MSI_SchdNum","MSI_WronglyRecv","MTCH_CorrectRecv","MTCH_Punctured","MTCH_RecvNum","MTCH_SchdNum","MTCH_WronglyRecv","MbsfnThroughput","Mode","NR-PHY-PS-Score-NR","PHR","RecvDataLen"};
 static string[] primary={"Add Serie","Remove Serie","Show Balloon","Composite Serie Mode","Time Grid View"};
 static Hint Graph(Point p,IntPtr w,out Rectangle box){
  box=Rectangle.Empty;IntPtr root=GetAncestor(w,2);
  Rectangle rc;if(!GetWindowRect(root,out rc))return null;
  var b=Rectangle.FromLTRB(rc.X,rc.Y,rc.Width,rc.Height);
  if(root==GetForegroundWindow())return null;
  if(!b.Contains(p)||b.Width<190||b.Width>800||b.Height<350)return null;
  var title=new StringBuilder(256);GetWindowText(GetForegroundWindow(),title,256);
  if(title.ToString().IndexOf("Graph-",StringComparison.OrdinalIgnoreCase)<0)return null;
  double scale=b.Width/223.0;int y=p.Y-b.Top;
  if(Math.Abs(b.Height-405*scale)<6*scale){
   int i=(int)Math.Floor((y/scale-76)/22);
   if(i<0||i>=primary.Length){
    int[] centers={12,42,64,204,226,248,276,304,326,356,390};
    string[] keys={"帮助","添加数据系列","选择系列颜色","播放","暂停","停止","导出为 CSV","停靠图例","水平图例","移除图表","打印"};
    for(int n=0;n<centers.Length;n++)if(Math.Abs(y/scale-centers[n])<10){box=b;return Find(keys[n]);}
    return null;
   }
   box=b;return Find(primary[i]);
  }
  scale=b.Width/359.0;
  if(Math.Abs(b.Height-1033*scale)<7*scale){
   int i=(int)Math.Floor((y/scale-2)/22);
   if(i<0||i>=rows.Length)return null;
   box=b;string key=rows[i];var tip=Find(key);
   if(key.StartsWith("LTE-UlThroughput("))return Find(key+" ("+key.Split('(')[1].TrimEnd(')')+" vs UE Time Stamp)");
   if(tip!=null)return new Hint(key+" · "+Regex.Replace(tip.Title,@"^[A-Za-z -]+\s*·\s*",""),tip.Body);
  }
  return null;
 }
 static Hint Hit(Point p,IntPtr w,out Rectangle box,out bool menu){
  box=Rectangle.Empty;string cls=Class(w);
  menu=cls=="#32768"||cls.IndexOf("PopupMenu",StringComparison.OrdinalIgnoreCase)>=0;
  if(cls=="Edit"||cls.StartsWith("RichEdit",StringComparison.OrdinalIgnoreCase))return null;
  if(cls=="#32768"){
   IntPtr m;SendMessageTimeout(w,0x1e1,IntPtr.Zero,IntPtr.Zero,2,60,out m);
   if(m!=IntPtr.Zero){
    int i=MenuItemFromPoint(IntPtr.Zero,m,p);
    if(i>=0){var buf=new StringBuilder(256);GetMenuString(m,(uint)i,buf,256,1024);
     var r=Find(buf.ToString());if(r!=null){Rectangle b;if(GetMenuItemRect(IntPtr.Zero,m,(uint)i,out b))box=Rectangle.FromLTRB(b.X,b.Y,b.Width,b.Height);return r;}}
   }
  }
  try{
   IAccessible a;object child;
   if(AccessibleObjectFromPoint(p,out a,out child)==0&&a!=null){
    int role=Convert.ToInt32(a.get_accRole(child));if(role==12)menu=true;
    if(role!=42&&role!=28&&role!=29){
     var r=Find(a.get_accName(child));
     if(r!=null){try{int x,y,l,h;a.accLocation(out x,out y,out l,out h,child);box=new Rectangle(x,y,l,h);}catch{}return r;}
    }
   }
  }catch{}
  try{
   var el=AutomationElement.FromPoint(new System.Windows.Point(p.X,p.Y));
   if(el==null||el.Current.ProcessId!=Pid(w))return null;
   var t=el.Current.ControlType;
   if(t==ControlType.Edit||t==ControlType.DataItem||t==ControlType.Document)return null;
   if(t==ControlType.MenuItem)menu=true;
   var r=Find(el.Current.Name);
   if(r!=null){
    var b=el.Current.BoundingRectangle;
    if(!b.IsEmpty)box=new Rectangle((int)b.X,(int)b.Y,(int)b.Width,(int)b.Height);
    return r;
   }
  }catch{}
  return null;
 }
 protected override bool ShowWithoutActivation{get{return true;}}
 protected override CreateParams CreateParams{get{var c=base.CreateParams;c.ExStyle|=0x080800A0;return c;}}
 LogDesk desk;
 // 使用独立的消息窗口，提示卡片隐藏和重建时不影响快捷键。
 sealed class WakeWindow:NativeWindow,IDisposable {
  readonly Action wake;
  public int Id {get;private set;}
  public WakeWindow(Action action){
   wake=action;
   CreateHandle(new CreateParams{Parent=new IntPtr(-3),Caption="CATStudio.LogDesk.Wake"});
  }
  public int Bind(){
   if(Id==402)return 0;
   if(RegisterHotKey(Handle,402,0x4006,0x4c)){
    if(Id==403)UnregisterHotKey(Handle,403);
    Id=402;return 0;
   }
   int error=Marshal.GetLastWin32Error();
   if(Id==0&&RegisterHotKey(Handle,403,0x4003,0x4c))Id=403;
   return error;
  }
  public void Release(){if(Id!=0)UnregisterHotKey(Handle,Id);Id=0;}
  public void Dispose(){Release();DestroyHandle();}
  protected override void WndProc(ref Message m){
   if(m.Msg==0x312&&Id!=0&&m.WParam.ToInt32()==Id){wake();return;}
   base.WndProc(ref m);
  }
 }
 WakeWindow wakeWindow;
 ToolStripMenuItem openItem;
 bool enabledKey=true;
 string lastKey;

 [DllImport("user32.dll",SetLastError=true)]static extern bool RegisterHotKey(IntPtr h,int id,uint modifiers,uint vk);
 [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr h,int id);
 void Tools(){
  Hide();done=false;
  if(desk==null||desk.IsDisposed)desk=new LogDesk();
  desk.SetHostHung(health.Hung);
  if(!desk.Visible)desk.Show();
  if(desk.WindowState==FormWindowState.Minimized)desk.WindowState=FormWindowState.Normal;
  if(!Screen.AllScreens.Any(s=>s.WorkingArea.IntersectsWith(desk.Bounds))){
   var area=Screen.FromPoint(Cursor.Position).WorkingArea;
   desk.Location=new Point(area.Left+20,area.Top+20);
  }
  desk.BringToFront();desk.Activate();Status("LogDesk opened");
 }
 DateTime retry=DateTime.MinValue;
 void Shortcuts(){
  if(!enabledKey||wakeWindow.Id==402||DateTime.UtcNow<retry)return;
  retry=DateTime.UtcNow.AddSeconds(3);
  int error=wakeWindow.Bind();
  string key=wakeWindow.Id==402?"Ctrl+Shift+L":wakeWindow.Id==403?"Ctrl+Alt+L":"";
  if(lastKey==key)return;
  lastKey=key;openItem.Text="日志助手    "+key;
  tray.Text=key==""?"快捷键不可用，双击打开日志助手":"CATStudio  ·  "+key+" 打开日志助手";
  Status(key+" registered; primary result="+error);
  if(error!=0)tray.ShowBalloonTip(4000,"CATStudio 日志助手",
   "Ctrl+Shift+L 暂不可用，"+(key==""?"双击托盘图标打开助手。":"请按 "+key+" 打开助手。"),ToolTipIcon.Info);
 }
 protected override void WndProc(ref Message m){if(m.Msg==0x84){m.Result=new IntPtr(-1);return;}base.WndProc(ref m);}
 Hint hint;Font strong;float scale;int pad;NotifyIcon tray;System.Windows.Forms.Timer clock;
 Point last;DateTime since=DateTime.UtcNow,started=DateTime.UtcNow,check=DateTime.MinValue;bool done,paused,busy,seen;
 Rectangle lastBox;string lastTitle="";int ignored;bool verified;int active;IntPtr prev;
 public Tips(bool demo){
  FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;DoubleBuffered=true;Opacity=0.99;AutoScaleMode=AutoScaleMode.None;
  using(Graphics g=CreateGraphics())scale=g.DpiX/96f;
  pad=(int)(13*scale);Font=new Font("Microsoft YaHei UI",10);strong=new Font(Font.FontFamily,11,FontStyle.Bold);
  if(demo)return;
  tray=new NotifyIcon();tray.Icon=SystemIcons.Information;tray.Text="CATStudio  ·  双击打开日志助手";var cm=new ContextMenuStrip();
  tray.DoubleClick+=delegate{Tools();};openItem=new ToolStripMenuItem("日志助手",null,delegate{Tools();});cm.Items.Add(openItem);
  wakeWindow=new WakeWindow(Tools);
  var shortcut=new ToolStripMenuItem("启用全局快捷键"){CheckOnClick=true,Checked=true};
  shortcut.CheckedChanged+=delegate{
   enabledKey=shortcut.Checked;lastKey=null;retry=DateTime.MinValue;
   if(enabledKey)Shortcuts();
   else{wakeWindow.Release();openItem.Text="日志助手";tray.Text="CATStudio  ·  双击打开日志助手";Status("shortcut disabled");}
  };
  cm.Items.Add("自检与解码库",null,delegate{StudioCheck.Open();});
  cm.Items.Add(shortcut);cm.Items.Add("打开日志目录",null,delegate{LogDesk.Folder();});cm.Items.Add(new ToolStripSeparator());
  var toggle=new ToolStripMenuItem("暂停提示");toggle.CheckOnClick=true;toggle.CheckedChanged+=delegate{paused=toggle.Checked;Hide();done=false;};
  var diag=new ToolStripMenuItem("卡顿诊断");
  foreach(string caption in new[]{"准备停止抓包","准备断开设备","准备退出"}){
   string mark=caption;
   diag.DropDownItems.Add("标记 · "+mark,null,delegate{Alive(mark);});
  }
  diag.DropDownItems.Add("查看记录",null,delegate{
   try{Process.Start(new ProcessStartInfo(Path.Combine(dir,"AppHealth.log")){UseShellExecute=true});}
   catch(Exception ex){MessageBox.Show(ex.Message,"卡顿诊断");}
  });
  cm.Items.Add(diag);
  cm.Items.Add(toggle);cm.Items.Add("退出提示（保留 CATStudio）",null,delegate{Application.ExitThread();});
  tray.ContextMenuStrip=cm;tray.Visible=true;Shortcuts();
  clock=new System.Windows.Forms.Timer{Interval=65};clock.Tick+=Tick;clock.Start();
 }
 protected override void Dispose(bool disposing){if(disposing){health.End();if(tracked!=null)tracked.Dispose();if(wakeWindow!=null)wakeWindow.Dispose();if(desk!=null)desk.Dispose();if(clock!=null)clock.Dispose();if(tray!=null){tray.Visible=false;tray.Dispose();}if(strong!=null)strong.Dispose();}base.Dispose(disposing);}
 const TextFormatFlags flags=TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding;
 string Title{get{return (hint.Level==2?"危险  ｜  ":hint.Level==1?"注意  ｜  ":"")+hint.Title;}}
 string label="";
 int th,lh;
 static Rectangle Fit(Rectangle wa, Rectangle b,Point p,int width,int height,bool main,int gap){
  int left=wa.Left+gap,right=wa.Right-gap,top=wa.Top+gap,bottom=wa.Bottom-gap;
  Func<int,int> X=x=>Math.Max(left,Math.Min(x,right-width));
  Func<int,int> Y=y=>Math.Max(top,Math.Min(y,bottom-height));
  if(b.Contains(p)){
   int before=b.Left-gap-width,after=b.Right+gap;
   bool opensRight=right-b.Right>=b.Width*1.61 || right-b.Right>=b.Left-left;
   bool preferLeft=main?opensRight:!opensRight;
   int safe=preferLeft?before:after,other=preferLeft?after:before;
   int y=Y(main?b.Top+gap:p.Y-height/2);
   if(safe>=left&&safe+width<=right)return new Rectangle(safe,y,width,height);
   int x=X(opensRight?b.Right-width:b.Left);
   if(b.Top-gap-height>=top)return new Rectangle(x,b.Top-gap-height,width,height);
   if(b.Bottom+gap+height<=bottom)return new Rectangle(x,b.Bottom+gap,width,height);
   if(main){
    int beyond=opensRight?after+(int)(b.Width*1.65):before-(int)(b.Width*1.65);
    if(beyond>=left&&beyond+width<=right)return new Rectangle(beyond,y,width,height);
   }
   if(other>=left&&other+width<=right)return new Rectangle(other,y,width,height);
  }
  int py=p.Y+gap*3;
  if(py+height>bottom)py=p.Y-height-gap*2;
  return new Rectangle(X(p.X+gap*2),Y(py),width,height);
 }
 void Place(Hint r,Point p,Rectangle box,bool menu){
  label="";
  var m=Regex.Match(r.Title,@"^([a-zA-Z0-9_ /().-]+?)\s*·\s*(.+)$");
  if(m.Success){label=m.Groups[1].Value.Trim();r=new Hint(m.Groups[2].Value,r.Body,r.Level);}
  hint=r;var wa=Screen.FromPoint(p).WorkingArea;
  int gap=(int)(8*scale);
  bool main=menu&&box.Height>0&&Math.Abs(box.Width*405.0/223-box.Height)<12*scale;
  int width=Math.Min((int)(328*scale),wa.Width-gap*2);
  if(main&&box.Width>0&&box.Width<width&&box.Width>=208*scale&&box.Left-wa.Left<width+gap*2&&wa.Right-box.Right>box.Width*1.61)width=box.Width;
  Size limit=new Size(width-2*pad,1000);
  th=TextRenderer.MeasureText(Title,strong,limit,flags).Height;
  lh=label==""?0:TextRenderer.MeasureText(label,Font,limit,flags).Height+3;
  int height=TextRenderer.MeasureText(r.Body,Font,limit,flags).Height+2*pad+th+lh+8;
  Bounds=Fit(wa,menu?box:Rectangle.Empty,p,width,height,main,gap);Invalidate();
 }
 protected override void OnPaint(PaintEventArgs e){
  if(hint==null)return;
  Color c=hint.Level==2?Color.FromArgb(177,25,38):hint.Level==1?Color.FromArgb(139,76,0):Color.FromArgb(0,96,98);
  e.Graphics.Clear(hint.Level==2?Color.MistyRose:hint.Level==1?Color.Cornsilk:Color.FromArgb(239,251,250));
  using(var pen=new Pen(c))e.Graphics.DrawRectangle(pen,0,0,Width-1,Height-1);
  using(var brush=new SolidBrush(c))e.Graphics.FillRectangle(brush,0,0,5,Height);
  TextRenderer.DrawText(e.Graphics,Title,strong,new Rectangle(pad,pad,Width-pad*2,th+3),c,flags);
  if(lh>0)TextRenderer.DrawText(e.Graphics,label,Font,new Rectangle(pad,pad+th+3,Width-pad*2,lh),Color.FromArgb(66,84,98),flags);
  TextRenderer.DrawText(e.Graphics,hint.Body,Font,new Rectangle(pad,pad+th+lh+8,Width-pad*2,Height-pad-th-lh-8),Color.FromArgb(24,43,57),flags);
 }

 void Tick(object sender,EventArgs e){
  Shortcuts();DateTime now=DateTime.UtcNow;
  if((now-check).TotalSeconds>2){check=now;ignored=0;if(Alive())seen=true;else if(seen||(now-started).TotalSeconds>25){Application.ExitThread();return;}}
  if(health.Hung){if(Visible)Hide();done=false;if(clock.Interval!=350)clock.Interval=350;return;}
  Point p=Cursor.Position;IntPtr w=WindowFromPoint(p);int id=Pid(w);
  if(paused||id!=Pid(GetForegroundWindow())||id==0||Control.MouseButtons!=MouseButtons.None){
   if(clock.Interval!=350)clock.Interval=350;
   if(Visible)Hide();done=false;since=now;return;
  }
  if(id!=active){
   if(id==ignored||!IsCat(id)){ignored=id;if(clock.Interval!=350)clock.Interval=350;if(Visible)Hide();done=false;return;}
   active=id;
  }
  int delay=done&&prev==w&&p==last?200:65;
  if(clock.Interval!=delay)clock.Interval=delay;
  Rectangle fastBox;var fast=Graph(p,w,out fastBox);
  if(fast!=null){
   if(prev==w&&lastBox==fastBox&&lastTitle==fast.Title&&Visible)return;
   if(prev!=w||lastBox!=fastBox||lastTitle!=fast.Title){
    bool following=Visible&&prev==w&&lastBox==fastBox;
    prev=w;lastBox=fastBox;lastTitle=fast.Title;last=p;done=false;
    since=now.AddMilliseconds(following?-140:0);if(!following){Hide();return;}
   }
   if((now-since).TotalMilliseconds<140)return;
   done=true;Place(fast,p,fastBox,true);Show();
   if(!verified){verified=true;Status("menu shown "+fast.Title);}return;
  }
  if(lastTitle!=""||prev!=w||Math.Abs(last.X-p.X)>5||Math.Abs(last.Y-p.Y)>5){
   lastTitle="";prev=w;last=p;since=now;done=false;Hide();return;
  }
  if(done||(now-since).TotalMilliseconds<240)return;
  if(busy)return;done=true;busy=true;
  System.Threading.ThreadPool.QueueUserWorkItem(delegate{
   Rectangle box=Rectangle.Empty;bool menu=false;Hint r=null;
   try{r=Hit(p,w,out box,out menu);}catch{}
   try{BeginInvoke((Action)delegate{
    busy=false;
    if(r==null||paused||Math.Abs(last.X-p.X)>4||Math.Abs(last.Y-p.Y)>4||!done||w!=WindowFromPoint(Cursor.Position)||Pid(GetForegroundWindow())!=id)return;
    Place(r,p,box,menu);Show();
    if(menu&&!verified){verified=true;Status("menu shown "+r.Title);}
   });}catch{}
  });
 }
 static void Status(string value){try{File.WriteAllText(Path.Combine(dir,"Context.status"),DateTime.Now.ToString("s")+" "+value);}catch{}}
 [STAThread]static int Main(string[] args){
  SetProcessDPIAware();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
  try{

   Read();
   if(args.Length>0&&args[0]=="--check"){
    StudioCheck.Verify();LogDesk.Check();
    if(!Find("LTE-UlThroughput(Kbps)  (Kbps vs UE Time Stamp)").Title.Contains("上行速率")||!Find("LTE-rsrpA0dBm  ( vs UE Time Stamp)").Title.Contains("天线")||!Find("LTE-PHY-PS-Score-LTE ( vs ARFCN)").Body.Contains("频点编号"))throw new Exception("axis");
    foreach(var wa in new[]{new Rectangle(0,0,1920,1040),new Rectangle(-1366,0,1366,728),new Rectangle(0,0,1024,768)}){
     foreach(int x in new[]{wa.Left+5,wa.Left+wa.Width/2,wa.Right-225})foreach(int y in new[]{wa.Top+10,wa.Top+230,wa.Bottom-410}){
      var b=new Rectangle(x,y,223,405);var p=new Point(x+85,y+87);
      var card=Fit(wa,b,p,223,145,true,8);
      if(!wa.Contains(card)||card.IntersectsWith(b)||card.Contains(p))throw new Exception("bounds "+card);
     }
    }
    foreach(string name in rows)if(Find(name)==null)throw new Exception(name);
    foreach(string s in new[]{"Add Serie","Remove Serie","Show Balloon","Composite Serie Mode","Time Grid View","播放(P)...","LTE-UlThroughput(Kbps)","LTE-SC-SINR","EE_HANDLER__EE__EE_Test_Assert","载入全部过滤器（CSV）"})if(Find(s)==null)throw new Exception(s);
    foreach(string s in new[]{"EE_Delete_LogFile","Format_Flash","EE_Test_Assert","EE_Test_data_abort","ModemReset","SW_reset","AUDIO_SLIC_Write_Register"})if(Find(s).Level!=2)throw new Exception(s);
    if(Find("not_a_command")!=null||Find("EE_LOG_ASSERT")!=null)throw new Exception("false positive");
    using(var a=new Tips(true)){
     foreach(var entry in new[]{"Add Serie","LTE-UlThroughput(Kbps)  (Kbps vs UE Time Stamp)","Format_Flash"}){
      a.Place(Find(entry),new Point(100,320),new Rectangle(24,235,223,405),entry=="Add Serie");
      using(Bitmap m=new Bitmap(a.Width,a.Height)){a.DrawToBitmap(m,a.ClientRectangle);m.Save(Path.Combine(Path.GetTempPath(),"CATtip_"+entry+".png"));}
     }
    }
    File.WriteAllText(Path.Combine(Path.GetTempPath(),"CATtip_check.txt"),"OK "+db.Count+" labels, "+commands.Count+" device commands");return 0;
   }
   bool created;
   using(var mutex=new Mutex(true,@"Local\CatStudioHint_v31489_"+dir.ToUpperInvariant().GetHashCode().ToString("X8"),out created)){
    if(!created){if(args.Length==1&&args[0].StartsWith("CATReady_"))using(var ev=EventWaitHandle.OpenExisting(args[0]))ev.Set();return 0;}
    Status("starting");using(var a=new Tips(false)){if(args.Length==1&&args[0].StartsWith("CATReady_"))using(var ev=EventWaitHandle.OpenExisting(args[0]))ev.Set();Application.Run();Status("stopped");}
    GC.KeepAlive(mutex);
   }return 0;
  }catch(Exception ex){
   Status("error "+ex.GetType().Name);if(args.Length==0)MessageBox.Show("中文提示未启动。"+ex.Message,"CATStudio");
   else File.WriteAllText(Path.Combine(Path.GetTempPath(),"CATtip_check.txt"),ex.ToString());return 1;
  }
 }
}


