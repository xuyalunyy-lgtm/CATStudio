using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Windows.Forms;

partial class LogDesk {
 readonly string rulePath=Path.Combine(home,"LogDesk.rules");
 readonly string[] labels={"黄色","绿色","蓝色","紫色","屏蔽"};
 readonly Color[] colors={Color.Khaki,Color.PaleGreen,Color.LightSkyBlue,Color.Plum};
 string[][] rules={new string[0],new string[0],new string[0],new string[0],new string[0]};
 ToolStripButton business;
 static readonly Regex noise=R(@"^\s*(?:PLP\s+message|EMAC\s+IPC|IPC\s*SEND)");
 static bool Has(string body,string key){return body.IndexOf(key,StringComparison.OrdinalIgnoreCase)>=0;}
 // 只缓存最近访问的行，固定 256 个槽位，避免随日志大小分配。
 readonly int[] tintRows=new int[256];
 readonly int[] rowTints=new int[256];
 string[][] activePalette;
 bool hasColors;
 int RowTint(int i){
  if(activePalette!=rules){
   activePalette=rules;Array.Clear(tintRows,0,tintRows.Length);hasColors=false;
   for(int j=0;j<colors.Length;j++)if(rules[j].Length!=0)hasColors=true;
  }
  if(!hasColors)return -1;
  int slot=i%tintRows.Length;
  if(tintRows[slot]!=i+1){
   rowTints[slot]=Tint(all[i].body);tintRows[slot]=i+1;
  }
  return rowTints[slot];
 }
 int Tint(string body){
  for(int i=0;i<colors.Length;i++)foreach(string key in rules[i])if(Has(body,key))return i;
  return -1;
 }
 void SetupRules(){
  business=Btn(filter,"业务","隐藏 PLP message、EMAC IPC、IPC SEND，保留异常和警告",RefreshRows);
  business.CheckOnClick=true;
  Btn(main,"规则","管理高亮颜色和长期屏蔽词",()=>EditRules("",0));
  search.ToolTipText="与用 &，或用 |，排除用 !，正则用 /表达式/，纯文本以 = 开头";
  if(!testing)try{if(File.Exists(rulePath))rules=DecodeRules(File.ReadAllLines(rulePath));}
   catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
 }
 static string[][] DecodeRules(string[] lines){
  var result=new string[5][];
  for(int i=0;i<5;i++){
   result[i]=lines.Where(x=>x.StartsWith(i+"\t",StringComparison.Ordinal)).Select(x=>x.Substring(2).Trim())
    .Where(x=>x.Length>0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
   if(result[i].Length>32||result[i].Any(x=>x.Length>128))throw new ArgumentException("每组最多 32 个词，每个词最多 128 字。");
  }
  return result;
 }
 void EditRules(string word,int index){
  if(sync.Checked)PauseSync();
  using(var f=new Form{Text="高亮与屏蔽",Font=Font,StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(505,340),MinimizeBox=false,MaximizeBox=false,FormBorderStyle=FormBorderStyle.FixedDialog}){
   var tabs=new TabControl{Dock=DockStyle.Fill};
   var editors=new List<TextBox>();
   for(int i=0;i<labels.Length;i++){
    var tab=new TabPage(labels[i]);
    var box=new TextBox{Multiline=true,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Fill,Lines=rules[i]};
    if(index==i&&word!="")box.AppendText((box.TextLength==0?"":Environment.NewLine)+word);
    editors.Add(box);tab.Controls.Add(box);tabs.TabPages.Add(tab);
   }
   tabs.SelectedIndex=index;
   var ok=new Button{Text="保存",Dock=DockStyle.Bottom,Height=36};
   f.Controls.Add(tabs);f.Controls.Add(ok);
   f.Controls.Add(new Label{Text="每行一个关键词，删除即取消。屏蔽优先，异常保留原色。",Dock=DockStyle.Top,Height=32,TextAlign=ContentAlignment.MiddleLeft});
   ok.Click+=delegate{
    try{
     var lines=editors.SelectMany((b,i)=>b.Lines.Select(x=>i+"\t"+x)).ToArray();
     var next=DecodeRules(lines);
     if(!testing){
      string tmp=rulePath+".tmp";File.WriteAllLines(tmp,lines);
      if(File.Exists(rulePath))File.Replace(tmp,rulePath,null);else File.Move(tmp,rulePath);
     }
     rules=next;f.Close();RefreshRows();
    }catch(Exception e){MessageBox.Show(f,e.Message,"未保存");}
   };
   f.ShowDialog(this);
  }
 }
 static Func<string,bool> Query(string q){
  if(q.StartsWith("=")){string literal=q.Substring(1);return s=>Has(s,literal);}
  if(q.Length>1&&q.StartsWith("/")&&q.EndsWith("/")){
   var re=new Regex(q.Substring(1,q.Length-2),RegexOptions.IgnoreCase,TimeSpan.FromMilliseconds(30));
   var watch=Stopwatch.StartNew();
   return s=>{if(watch.ElapsedMilliseconds>350)throw new RegexMatchTimeoutException();return re.IsMatch(s);};
  }
  var parts=q.Split('|').Select(x=>x.Split('&').Select(t=>t.Trim()).ToArray()).ToArray();
  if(parts.Any(a=>a.Any(x=>x==""||x=="!")))throw new ArgumentException();
  var terms=parts.Select(group=>group.Select(term=>new {neg=term[0]=='!',key=term[0]=='!'?term.Substring(1):term}).ToArray()).ToArray();
  return s=>{
   foreach(var group in terms){
    bool ok=true;
    foreach(var term in group){
     if(Has(s,term.key)==term.neg){ok=false;break;}
    }
    if(ok)return true;
   }
   return false;
  };
 }
 // 每条记录只用一位，关键词加长时仅复查此前命中的记录。
 string lastLiteral="";
 System.Collections.BitArray hits;
 void ResetMatches(){hits=null;lastLiteral="";}
 void ExtendMatches(int previousCount){
  if(hits==null||hits.Length!=previousCount||!lastLiteral.Equals(search.Text.Trim().TrimStart('='),StringComparison.OrdinalIgnoreCase)){
   ResetMatches();return;
  }
  hits.Length=all.Count;
  for(int i=previousCount;i<all.Count;i++)hits[i]=Has(all[i].body,lastLiteral);
 }
 System.Collections.BitArray LiteralMatches(string key){
  if(hits!=null&&hits.Length==all.Count&&key.Equals(lastLiteral,StringComparison.OrdinalIgnoreCase))return hits;
  bool narrow=hits!=null&&hits.Length==all.Count&&key.StartsWith(lastLiteral,StringComparison.OrdinalIgnoreCase);
  if(hits==null||hits.Length!=all.Count)hits=new System.Collections.BitArray(all.Count);
  for(int i=0;i<all.Count;i++)if(!narrow||hits[i])hits[i]=Has(all[i].body,key);
  lastLiteral=key;
  return hits;
 }
 List<Span> FilterRows(string q){
  bool literal=q.Length>0&&(q[0]=='='||q[0]!='!'&&!q.Contains("|")&&!q.Contains("&")&&!(q.Length>1&&q[0]=='/'&&q.EndsWith("/")));
  var selected=literal?LiteralMatches(q[0]=='='?q.Substring(1):q):null;
  var match=q==""||literal?null:Query(q);
  bool quiet=business.Checked;
  Func<Row,bool> accept=null;
  if(quiet||rules[4].Length>0||match!=null)accept=r=>{
   if(quiet&&r.level==0&&noise.IsMatch(r.body))return false;
   foreach(string key in rules[4])if(Has(r.body,key))return false;
   return match==null||match(r.body);
  };
  return Group(all,category,"",fold.Checked,exclude.Text.Trim(),marks,onlyMarks.Checked,accept,selected,keyOnly.Checked?(Func<int,bool>)IsKey:null);
 }
 static void CheckRules(LogDesk w){
  if(!Query("app & !debug | mqtt")("APP ready")||Query("app & !debug | mqtt")("APP debug")||!Query("/a.p/")("APP")||!Query("=A&B")("a&b"))throw new Exception("query");
  w.rules=DecodeRules(new[]{"2\tapp","4\thide"});
  w.business.Checked=true;w.all=Parse("APP ready\nPLP message\nEMAC IPC ERROR\nIPCSEND2PLP\nAPP hide",false);
  w.RefreshRows();
  if(w.spans.Count!=2||w.Tint("APP")!=2||w.RowTint(0)!=2||w.RowTint(0)!=2||w.spans[1].first!=2)throw new Exception("rules");
  w.rules=DecodeRules(new[]{"1\tapp","4\thide"});
  if(w.RowTint(0)!=1)throw new Exception("palette change");
  w.search.Text="app";w.RefreshRows();if(w.spans.Count!=1)throw new Exception("cache");
  w.search.Text="app none";w.RefreshRows();if(w.spans.Count!=0)throw new Exception("narrow");
  w.search.Text="APP";w.RefreshRows();if(w.spans.Count!=1)throw new Exception("backspace");
  w.ApplyRows(Parse("none\nAPP changed\nnone\nnone\nnone",false),"test",null,true);
  if(w.RowTint(0)!=-1||w.RowTint(1)!=1||w.spans.Count!=1||w.spans[0].first!=1)throw new Exception("new content");
  w.search.Text="/[/";w.RefreshRows();if(w.spans.Count!=0||!w.status.Text.Contains("语法"))throw new Exception("invalid regex");
  w.rules=DecodeRules(new string[0]);w.ResetFilters();w.RefreshRows();
 }
}
