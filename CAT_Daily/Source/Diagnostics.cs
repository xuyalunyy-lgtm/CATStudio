using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

partial class LogDesk {
 bool diagnosing;
 sealed class Finding {
  public string title,hint;
  public int first,last,errors,warnings;
  public int Count {get{return errors+warnings;}}
 }
 sealed class Report {
  public int scanned,errors,warnings;
  public List<Finding> groups=new List<Finding>();
  public string Caption {get{return String.Format("检查 {0:N0} 条    错误 {1:N0}    警告 {2:N0}    共 {3} 类",scanned,errors,warnings,groups.Count);}}
  public string Summary(){
   var b=new StringBuilder("CATStudio  ·  关键词诊断（当前筛选）").AppendLine().AppendLine(Caption);
   foreach(var item in groups)b.AppendLine(item.title+"    错误 "+item.errors+"    警告 "+item.warnings);
   return b.ToString();
  }
 }
 // 只忽略单独出现的无错误状态，避免遮住同一行中的其他失败。
 static readonly Regex successOnly=R(@"^\s*(?:(?:app|audio|tls|network)\s+)?(?:no errors?|(?:error|err)(?:[ _]count)?\s*[:=]\s*0|0 errors?|无错误|无异常)\s*[.!。]?\s*$");
 static string Diagnose(Row row,out string hint){
  string text=row.body;
  if(Has(text,"panic")||Has(text,"assert")||Has(text,"watchdog")||Has(text,"看门狗")){
   hint="查看首次异常前的任务名、断言位置和复位原因，确认是否伴随重新启动。";return "系统 · 断言或复位";
  }
  if(Has(text,"out of memory")||Has(text,"malloc")||Has(text,"内存不足")){
   hint="核对分配请求大小、剩余堆和最大连续空闲块，比较多次出现时的变化。";return "系统 · 内存分配";
  }
  if(Has(text,"TLS")||Has(text,"SSL")||Has(text,"证书")){
   if(Has(text,"cert")||Has(text,"证书")){
    hint="核对设备时间、证书有效期、主机名以及完整证书链。";return "TLS · 证书";
   }
   hint="查看握手阶段和告警码，核对设备时间及服务端支持的协议版本。";return "TLS · 连接";
  }
  if(Has(text,"DNS")||Has(text,"域名")){
   hint="核对域名、DNS 服务器和数据连接状态，比较解析请求与应答时间。";return "网络 · 域名解析";
  }
  if((row.kind&8)!=0||Has(text,"underrun")||Has(text,"overrun")){
   if(Has(text,"underrun")||Has(text,"overrun")||Has(text,"xrun")){
    hint="对照缓冲区水位、帧周期及读写间隔，检查生产和消费速度是否匹配。";return "音频 · 缓冲区";
   }
   hint="核对采样率、声道、帧长和编解码器初始化顺序。";return "音频 · 通路";
  }
  if((row.kind&16)!=0||Has(text,"+CME")||Has(text,"+CMS")){
   hint="将错误码与前一条 AT 请求配对，核对返回时间和设备状态。";return "AT · 指令响应";
  }
  if(Has(text,"CEREG")||Has(text,"attach")||Has(text,"PDP")||Has(text,"APN")){
   hint="检查驻网状态、拒绝原因码和数据上下文激活顺序。";return "网络 · 注册或激活";
  }
  if((row.kind&4)!=0){
   hint="核对连接前后的收发时间、返回码和重连记录。";return "网络 · 通信";
  }
  if(Has(text,"timeout")||Has(text,"timed out")||Has(text,"超时")){
   hint="定位对应的请求和响应，使用时间差比较实际等待时间。";return "其他 · 超时";
  }
  hint="查看前后文及返回码，确认首条异常与后续重复记录的关系。";
  return IssueKind(row)+" · 其他";
 }
 static Report Analyze(List<Row> rows,List<Span> ranges,Func<bool> cancelled){
  var result=new Report();
  var map=new Dictionary<string,Finding>();
  foreach(var g in ranges){
   if(cancelled())throw new OperationCanceledException();
   int count=g.last-g.first+1;result.scanned+=count;
   Row r=rows[g.first];
   if(r.level==0||successOnly.IsMatch(r.body))continue;
   string hint;string title=Diagnose(r,out hint);
   Finding item;
   if(!map.TryGetValue(title,out item)){
    item=new Finding{title=title,hint=hint,first=g.first};
    map.Add(title,item);
   }
   item.last=g.last;
   if(r.level==2){item.errors+=count;result.errors+=count;}
   else{item.warnings+=count;result.warnings+=count;}
  }
  result.groups=map.Values.OrderByDescending(f=>f.errors).ThenByDescending(f=>f.Count).ThenBy(f=>f.first).ToList();
  return result;
 }
 void LocateFinding(int index){
  if(follow.Checked){follow.Checked=false;poll.Stop();}
  if(sync.Checked)PauseSync();
  int pos=spans.FindIndex(g=>g.first<=index&&index<=g.last);
  if(pos<0){Tell("筛选范围已变化，请重新诊断。");return;}
  if(spans[pos].last!=spans[pos].first){
   fold.Checked=false;RefreshRows();pos=spans.FindIndex(g=>g.first==index);
  }
  FocusRow(pos);Tell("已定位序号 "+all[index].no+"    ·    点击「上下文」查看前后记录");
 }
 void OpenReport(){
  if(diagnosing)return;
  if(filterDelay.Enabled)RefreshRows();
  if(spans.Count==0){Tell("请先导入日志或调整筛选范围。");return;}
  if(readingText||loading&&!autoRead){Tell("请等本次手动读取完成后再诊断。");return;}
  diagnosing=true;
  if(autoRead&&importer!=null)importer.CancelAsync();
  var rows=all;var ranges=spans;
  int target=-1;
  try{
   using(var dlg=new Form{Text="日志诊断  ·  当前筛选",Font=Font,StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(780,445),MinimumSize=new Size(700,410),MinimizeBox=false,ShowInTaskbar=false,KeyPreview=true}){
    if(testing){dlg.StartPosition=FormStartPosition.Manual;dlg.Location=new Point(-20000,-20000);}
    Color bg=dark?Night:Color.White,fg=dark?Color.WhiteSmoke:Color.FromArgb(31,49,60);
    dlg.BackColor=bg;dlg.ForeColor=fg;
    var header=new Label{Dock=DockStyle.Top,Height=50,Padding=new Padding(14,0,0,0),TextAlign=ContentAlignment.MiddleLeft,Text="正在本地分析…",BackColor=dark?PanelColor:Color.FromArgb(230,242,242)};
    var view=new ListView{Dock=DockStyle.Fill,View=View.Details,FullRowSelect=true,MultiSelect=false,HideSelection=false,HeaderStyle=ColumnHeaderStyle.Nonclickable,BorderStyle=BorderStyle.None,BackColor=bg,ForeColor=fg};
    foreach(string name in new[]{"异常类别","错误","警告","首次序号","末次序号"})view.Columns.Add(name,120);
    view.Columns[0].Width=248;
    var tip=new Label{Dock=DockStyle.Bottom,Height=80,Padding=new Padding(14,10,14,0),BackColor=header.BackColor,Text="按关键词归类，仅供排查。双击类别可定位首次记录。"};
    var bar=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=54,Padding=new Padding(8,6,0,0)};
    var first=new Button{Text="定位首次",Enabled=false};
    var last=new Button{Text="定位末次",Enabled=false};
    var copy=new Button{Text="复制摘要",Enabled=false};
    var close=new Button{Text="关闭",DialogResult=DialogResult.Cancel};
    foreach(var b in new[]{first,last,copy,close}){
     b.Size=new Size(112,34);b.FlatStyle=FlatStyle.Flat;b.BackColor=dark?PanelColor:Color.White;b.FlatAppearance.BorderColor=Color.Teal;bar.Controls.Add(b);
    }
    dlg.CancelButton=close;dlg.Controls.Add(view);dlg.Controls.Add(tip);dlg.Controls.Add(bar);dlg.Controls.Add(header);
    Func<Finding> selected=()=>view.SelectedItems.Count==0?null:(Finding)view.SelectedItems[0].Tag;
    view.SelectedIndexChanged+=delegate{
     var item=selected();first.Enabled=last.Enabled=item!=null;
     if(item!=null)tip.Text="排查建议    "+item.hint+Environment.NewLine+"按当前显示顺序定位，分类仅供参考。";
    };
    first.Click+=delegate{if(selected()!=null){target=selected().first;dlg.Close();}};
    last.Click+=delegate{if(selected()!=null){target=selected().last;dlg.Close();}};
    view.DoubleClick+=delegate{first.PerformClick();};
    var worker=new BackgroundWorker{WorkerSupportsCancellation=true};
    worker.DoWork+=(s,e)=>{try{e.Result=Analyze(rows,ranges,()=>worker.CancellationPending);}catch(OperationCanceledException){e.Cancel=true;}};
    worker.RunWorkerCompleted+=(s,e)=>{
     worker.Dispose();if(dlg.IsDisposed||!dlg.Visible||e.Cancelled)return;
     if(e.Error!=null){header.Text="诊断未完成，请缩小筛选范围后再试。";return;}
     var report=(Report)e.Result;header.Text=report.Caption;
     foreach(var f in report.groups){
      var item=new ListViewItem(new[]{f.title,f.errors.ToString(),f.warnings.ToString(),rows[f.first].no,rows[f.last].no}){Tag=f};
      item.ForeColor=f.errors>0?(dark?Color.LightPink:Color.DarkRed):(dark?Color.Wheat:Color.SaddleBrown);
      view.Items.Add(item);
     }
     if(view.Items.Count>0){view.Items[0].Selected=true;view.Items[0].Focused=true;view.Focus();}
     else tip.Text="当前范围没有命中异常关键词。可关闭此窗口后扩大筛选范围。";
     copy.Enabled=true;
     copy.Click+=delegate{try{Clipboard.SetText(report.Summary());header.Text="已复制分类和数量，未包含日志正文。";}catch{header.Text="剪贴板忙，请重试。";}};
    };
    dlg.Shown+=delegate{worker.RunWorkerAsync();};
    dlg.FormClosed+=delegate{if(worker.IsBusy)worker.CancelAsync();};
    dlg.ShowDialog(this);
   }
  }finally{diagnosing=false;}
  if(target>=0&&!IsDisposed&&rows==all&&ranges==spans)LocateFinding(target);
 }
}
