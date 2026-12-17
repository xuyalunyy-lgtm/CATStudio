using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Drawing;

// 仅由 --check 调用，使用临时数据，不写用户设置。
partial class LogDesk {
 static void CheckStreaming(){
  string root=Path.Combine(Path.GetTempPath(),"CATStream_"+Guid.NewGuid());
  string log=root+".log",csv=root+".csv";
  try{
   string longLine=new string('x',8191);
   File.WriteAllText(log,longLine+"\r\n中文\n末行",new System.Text.UTF8Encoding(false));
   var rows=ReadText(log);
   if(rows.Count!=3||rows[0].body!=longLine||rows[1].body!="中文"||rows[2].no!="3")throw new Exception("CRLF");
   File.WriteAllText(log,"中文日志",System.Text.Encoding.GetEncoding(936));
   if(ReadText(log)[0].body!="中文日志")throw new Exception("GBK");
   File.WriteAllText(log,"二进制\0测试");
   try{ReadText(log);throw new Exception("NUL");}catch(IOException){}
   File.WriteAllText(csv,"Index,Data\r\n0007,\"APP, "+longLine+"\r\n中文\"\r\n0008,\"a\"\"b\"",System.Text.Encoding.Unicode);
   rows=ReadText(csv);
   if(rows.Count!=2||rows[0].no!="0007"||!rows[0].body.EndsWith("中文")||rows[1].body!="a\"b")throw new Exception("CSV");
  }finally{File.Delete(log);File.Delete(csv);}
 }
 static void CheckPages(){
  using(var w=new LogDesk()){
   Func<int,Page> make=i=>new Page{list=new IntPtr(1),rows=Parse("Index\tData\n"+i+"\tAPP item "+i,false),chars=20};
   w.TogglePages();
   w.AcceptPage(make(1),false);w.AcceptPage(make(2),true);w.AcceptPage(make(2),true);
   w.search.Text="item 1";w.RefreshRows();
   if(w.spans.Count!=1||w.all.Count!=2)throw new Exception("page search");
   w.AcceptPage(make(1),true);
   if(w.all.Count!=2||w.spans.Count!=1)throw new Exception("page revisit");
   for(int i=3;i<12;i++)w.AcceptPage(make(i),true);
   if(w.history.Count!=5||w.all.Count!=6)throw new Exception("page cap");
   w.marks.Add(5);w.TogglePages();
   if(w.all.Count!=1||!w.marks.Contains(0)||w.history.Count!=0)throw new Exception("clear history");
   w.TogglePages();w.AcceptPage(make(12),true);
   w.ApplyRows(Parse("test",false),"剪贴板",null,false);
   if(w.history.Count!=0||w.across.Checked||w.page!=null)throw new Exception("source isolation");
  }
 }
 static void CheckReport(){
  using(var w=new LogDesk()){
   w.all=Parse("TLS certificate failed demo_private\nTLS certificate failed demo_private\nDNS timeout\nAUDIO underrun\nkernel panic\n+CME ERROR: 10\nno errors\nerror=0\nAPP OK\n网络断开",false);
   w.fold.Checked=true;w.RefreshRows();
   var report=Analyze(w.all,w.spans,()=>false);
   var first=report.groups[0];
   if(report.scanned!=10||report.errors!=6||report.warnings!=1||report.groups.Count!=6||
      first.first!=0||first.last!=1||first.Count!=2||first.title!="TLS · 证书"||report.Summary().Contains("demo_private"))throw new Exception("report counts");
   w.search.Text="DNS";w.RefreshRows();
   report=Analyze(w.all,w.spans,()=>false);
   if(report.scanned!=1||report.groups[0].title!="网络 · 域名解析")throw new Exception("report filter");
   try{Analyze(w.all,w.spans,()=>true);throw new Exception("cancel report");}catch(OperationCanceledException){}
   w.ResetFilters();w.RefreshRows();
   w.ShowInTaskbar=false;w.StartPosition=FormStartPosition.Manual;w.Location=new Point(-20000,-20000);w.Show();
   using(var timer=new Timer{Interval=80}){
    int attempts=0;
    timer.Tick+=delegate{
     var dlg=Application.OpenForms.Cast<Form>().FirstOrDefault(f=>f.Text.StartsWith("日志诊断"));
     if(dlg==null)return;
     if(++attempts>60){timer.Stop();dlg.Close();return;}
     var table=dlg.Controls.OfType<ListView>().First();
     if(table.SelectedItems.Count==0)return;
     timer.Stop();
     using(var image=new Bitmap(dlg.Width,dlg.Height)){
      dlg.DrawToBitmap(image,new Rectangle(Point.Empty,dlg.Size));
      image.Save(Path.Combine(Path.GetTempPath(),"CATReportQA.png"));
     }
     dlg.Controls.OfType<FlowLayoutPanel>().First().Controls.OfType<Button>().First(b=>b.Text=="定位末次").PerformClick();
    };
    timer.Start();w.OpenReport();
   }
   if(w.Current()!=1||w.fold.Checked||w.diagnosing)throw new Exception("report navigation");
  }
 }
 public static void Check(){
  CheckIncidents();CheckStreaming();
  var data=Parse("Index\tUE Time Stamp\tData\tPC Time Stamp\n1\t111:45.214.019\tAPP ok\t26-12-14 23:59:59.950\n2\t111:45.314.020\tAPP ok\t26-12-15 00:00:00.050\n3\t111:45.514.020\tTLS handshake failed\t26-12-15 00:00:00.250\n4\t\tAUDIO WARN\t\n5\t\tAT+CSQ\t\n6\t\tkernel panic\t\n7\t\tAPP ok\t",false);
  if(data.Count!=7||Group(data,0,"",true).Count!=6||Group(data,1,"",true).Count!=2||Group(data,6,"",false).Count!=3)throw new Exception("group");
  for(int i=1;i<=5;i++)if(Group(data,i,"",false).Count==0)throw new Exception("category "+i);
  if(Delta(data[0].ue,data[1].ue)!=(100.001m).ToString()+" ms"||Delta(data[0].pc,data[1].pc)!="100 ms"||Delta("12:34:55","12:34:56")!="1000 ms")throw new Exception("time");
  if(Parse("序号,设备时间,日志正文,电脑时间\n1,10:00:00,\"你好,世界\",12:00:00",true)[0].body!="你好,世界")throw new Exception("csv");
  if(Parse("1  111:45.214.019  日志正文  26-12-14 18:31:41.574",false)[0].body!="日志正文")throw new Exception("space");
  var tab=Parse("Index\tData\tUE Time Stamp\n1\tOK\t12:12:12\n2\tERR\t12:12:13",false);
  var next=Parse("Index\tData\tUE Time Stamp\n1\tOK\t12:12:12\n2\tERR\t12:12:15",false,tab);
  if(tab[0]!=next[0]||tab[1]==next[1]||next[1].ue!="12:12:15"||next[1].level!=2)throw new Exception("tsv reuse");
  var repeated=Parse("OK\nOK\nOK\nWARN\nWARN",false);
  var parts=Group(repeated,0,"",true);
  if(parts.Count!=2||parts[0].last!=2||parts[1].last!=4)throw new Exception("fold range");
  testing=true;CheckPages();CheckReport();using(var w=new LogDesk()){CheckAppearance(w);CheckRules(w);
   CheckFollow(w);w.ResetFilters();w.all=data;w.source="测试数据";w.RefreshRows();w.Jump(1);if(w.grid.CurrentCell.RowIndex!=2)throw new Exception("jump");
   w.Jump(-1);if(w.grid.CurrentCell.RowIndex!=5)throw new Exception("wrap");
   w.fold.Checked=true;w.RefreshRows();w.FocusRow(0);w.Measure();if(!w.status.Text.Contains("100 ms"))throw new Exception("selection");
   w.search.Text="APP";w.RefreshRows();
   using(var buffer=new StringWriter()){
    WriteResults(buffer,w.ResultRows());
    var again=Parse(buffer.ToString(),false);
    if(again.Count!=3||again[1].no!="2"||again[2].no!="7"||again[1].ue!=data[1].ue)throw new Exception("filtered export");
   }
   w.search.Text="nomatch";w.RefreshRows();if(w.ReadyForResults())throw new Exception("empty filter");
   w.ResetFilters();w.RefreshRows();w.FocusRow(0);
   w.ToggleMark();w.onlyMarks.Checked=true;w.RefreshRows();if(w.spans.Count!=1)throw new Exception("mark");
   w.FocusRow(0);w.ContextRows();if(w.spans.Count!=7||w.Current()!=0)throw new Exception("context");
   w.exclude.Text="APP";w.RefreshRows();if(w.spans.Count!=4)throw new Exception("exclude");
   w.ResetFilters();w.RefreshRows();
   if(IssueKind(data[2])!="TLS"||IssueKind(data[3])!="音频"||IssueKind(data[5])!="内核")throw new Exception("category");
   var sample=new System.Collections.Generic.List<Span>{new Span(0),new Span(1),new Span(2),new Span(3)};
   string summary=w.IntervalText(sample);
   if(!summary.Contains("2/3")||!summary.Contains("平均 150")||!summary.Contains("最长 200"))throw new Exception(summary);
   w.rules=DecodeRules(new[]{"1\tAT+CSQ"});w.keyOnly.PerformClick();
   if(w.spans.Count!=5||w.spans[0].first!=0)throw new Exception("key rows");
   w.rules=DecodeRules(new string[0]);w.ResetFilters();w.RefreshRows();
   w.ShowInTaskbar=false;w.StartPosition=FormStartPosition.Manual;w.Location=new Point(-20000,-20000);w.Show();w.timeline.PerformClick();
   if(w.events.Count!=3)throw new Exception("timeline");
   w.search.Text="panic";w.RefreshRows();w.LocateIssue(0);
   if(w.events.Count!=1||w.Current()!=5)throw new Exception("filtered timeline");
   w.ContextRows();if(w.Current()!=5||w.spans.Count!=7)throw new Exception("issue context");
   w.ReturnView();if(w.search.Text!="panic"||w.Current()!=5||w.spans.Count!=1)throw new Exception("return");
   w.ResetFilters();w.RefreshRows();w.FocusRow(0);if(w.detail.Text!=w.all[0].body||!w.detail.Visible)throw new Exception("detail");
   w.details.PerformClick();if(w.detail.Visible)throw new Exception("collapse");w.details.PerformClick();w.PerformLayout();w.Refresh();using(var bmp=new Bitmap(w.Width,w.Height)){w.DrawToBitmap(bmp,new Rectangle(Point.Empty,w.Size));bmp.Save(Path.Combine(Path.GetTempPath(),"CATDeskQA.png"));
    w.dark=true;w.PaintTheme();w.Refresh();w.DrawToBitmap(bmp,new Rectangle(Point.Empty,w.Size));bmp.Save(Path.Combine(Path.GetTempPath(),"CATDeskDarkQA.png"));}
  }
 }
}
