using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.VisualBasic.FileIO;

// 原始记录、时间解析、异常分类和筛选。这里不读写窗口状态。
partial class LogDesk {
 class Row {
  public string ue,body,pc;
  public int sequence;
  string explicitNo;
  public string no {
   get{return explicitNo??sequence.ToString();}
   set{explicitNo=value;sequence=0;}
  }
  public byte kind,level;
 }
 struct Span {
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
  r.level=(byte)(error.IsMatch(r.body)?2:warn.IsMatch(r.body)?1:0);
  for(int j=0;j<cats.Length;j++)if(cats[j].IsMatch(r.body))r.kind|=(byte)(1<<j);
 }
 // CSV 标题探测已读走第一行，先交还该行，再从原读取器继续。
 sealed class CsvReader:TextReader{
  readonly StringReader prefix;
  readonly TextReader rest;
  public CsvReader(string line,TextReader rest){prefix=new StringReader(line+"\n");this.rest=rest;}
  public override int Peek(){return prefix.Peek()<0?rest.Peek():prefix.Peek();}
  public override int Read(){return prefix.Peek()<0?rest.Read():prefix.Read();}
  public override int Read(char[] buffer,int index,int count){
   int n=prefix.Read(buffer,index,count);
   return n==count?n:n+rest.Read(buffer,index+n,count-n);
  }
 }
 // 普通日志逐行处理；CSV 仍用 TextFieldParser 处理转义与跨行字段。
 static IEnumerable<string[]> Fields(TextReader reader,string first,bool csv,bool tabs,List<Row> previous){
  if(!csv){
   if(tabs){
    for(string text=first;text!=null;text=reader.ReadLine())
     if(!String.IsNullOrWhiteSpace(text))yield return text.Split('\t');
    yield break;
   }
   var source=reader as LogReader;
   var field=new string[1];int index=0;
   string line=first;
   while(line!=null){
    field[0]=line;yield return field;
    index++;
    string old=previous!=null&&index<previous.Count?previous[index].body:null;
    line=source==null?reader.ReadLine():source.ReadLine(old);
   }
   yield break;
  }
  using(var parser=new TextFieldParser(new CsvReader(first,reader))){
   parser.SetDelimiters(",");parser.HasFieldsEnclosedInQuotes=true;parser.TrimWhiteSpace=false;
   while(!parser.EndOfData)yield return parser.ReadFields();
  }
 }
 static List<Row> Parse(string text,bool csv,List<Row> previous=null){
  if(text.Length>16000000)throw new Exception("单次最多处理 1600 万字符，请分段复制。");
  using(var sr=new StringReader(text))return ParseReader(sr,csv,previous);
 }
 static List<Row> ParseReader(TextReader sr,bool csv,List<Row> previous){
  var list=new List<Row>(previous==null?0:previous.Count+Math.Min(256,150000-previous.Count));string line;int index=-1,ue=-1,data=-1,pc=-1;
  {
   while(sr.Peek()=='\uFEFF'||sr.Peek()=='\r'||sr.Peek()=='\n')sr.Read();
   line=sr.ReadLine()??"";
   if(line.StartsWith("sep=",StringComparison.OrdinalIgnoreCase))line=sr.ReadLine()??"";
   if(line.Length==0&&sr.Peek()<0)throw new Exception("未找到可显示的日志。");
   bool tabs=line.Contains("\t");
   csv=!tabs&&(csv||Regex.IsMatch(line,@"(?i)(^|,)\s*""?(data|消息内容|正文|日志正文)""?\s*(,|$)"));
   string sep=tabs?"\t":",";
   bool first=true;
   foreach(string[] f in Fields(sr,line,csv,tabs,previous)){
     if(f==null||f.Length==0||f[0]==null)continue;
     if(first&&f.Length>1){
      first=false;data=Column(f,"data|message|content|日志正文|正文|数据|日志内容|消息内容|信息内容");
      if(data>=0){index=Column(f,"index|序号|索引");ue=Column(f,"uetimestamp|uetime|设备时间|终端时间|时间|time");pc=Column(f,"pctimestamp|pctime|电脑时间|计算机时间");continue;}
     }
     first=false;
     if(list.Count>=150000)throw new Exception("一次最多载入 15 万行，请分段分析。");
     Row old=previous!=null&&list.Count<previous.Count?previous[list.Count]:null;
     // 逐行核对原文，截断、轮转及原地改写都不会沿用错误的记录。
     if(!csv&&!tabs&&old!=null&&old.body==f[0]&&old.ue==""&&old.pc==""&&old.sequence==list.Count+1){
      list.Add(old);continue;
     }
     Row r=new Row{sequence=list.Count+1,pc="",ue="",body=f[0]};
     if(data>=0){
      if(data>=f.Length)throw new Exception("第 "+(list.Count+1)+" 条缺少正文列，请检查分隔符。");
      r.body=f[data];r.ue=Field(f,ue);r.pc=Field(f,pc);if(Field(f,index)!="")r.no=Field(f,index);
     }else if(f.Length>=3&&Regex.IsMatch(f[0].Trim(),@"^\d+$")&&(stamp.IsMatch(Field(f,1))||Field(f,1)=="")){
      r.no=Field(f,0);r.ue=Field(f,1);r.body=f[2];
      for(int j=3;j<f.Length;j++)if(stamp.IsMatch(Field(f,j))){r.pc=Field(f,j);break;}
     }else{
      if(f.Length>1)r.body=String.Join(sep,f);
      var m=prefix.Match(r.body);
      if(m.Success){if(m.Groups[1].Success)r.no=m.Groups[1].Value;
       r.ue=m.Groups[2].Value;r.body=m.Groups[3].Value;
       var end=suffix.Match(r.body);if(end.Success){r.pc=end.Groups[1].Value;r.body=r.body.Substring(0,end.Index);}
      }
     }
     Row same=old!=null&&old.body==r.body?old:list.Count>0?list[list.Count-1]:null;
     if(same!=null&&same.body==r.body){
      if((r.sequence!=0?same.sequence==r.sequence:same.no==r.no)&&same.ue==r.ue&&same.pc==r.pc){list.Add(same);continue;}
      r.body=same.body;r.kind=same.kind;r.level=same.level;
     }else Classify(r);
     list.Add(r);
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
 static List<Span> Group(List<Row> all,int category,string search,bool fold,string skip="",HashSet<int> marked=null,bool only=false,Func<Row,bool> accept=null,System.Collections.BitArray selected=null,Func<int,bool> key=null){
  bool filtered=key!=null||selected!=null||accept!=null||category!=0||search.Length!=0||skip.Length!=0||only||fold;
  var result=new List<Span>(filtered?Math.Min(all.Count,1024):all.Count);
  if(!filtered){
   for(int i=0;i<all.Count;i++)result.Add(new Span(i));
   return result;
  }
  for(int i=0;i<all.Count;i++){
   if(selected!=null&&!selected[i])continue;
   Row r=all[i];
   if(skip.Length>0&&r.body.IndexOf(skip,StringComparison.OrdinalIgnoreCase)>=0)continue;
   if(only&&!marked.Contains(i))continue;
   if(category==6?r.level==0:category>0&&(r.kind&(1<<(category-1)))==0)continue;
   if(accept!=null&&!accept(r))continue;
   if(search!=""&&r.body.IndexOf(search,StringComparison.OrdinalIgnoreCase)<0)continue;
   if(key!=null&&!key(i))continue;
   if(fold&&result.Count!=0&&(marked==null||(!marked.Contains(i)&&!marked.Contains(i-1)))){
    int k=result.Count-1;
    Span prev=result[k];
    if(prev.last==i-1&&r.body==all[prev.last].body){
     prev.last=i;result[k]=prev;continue;
    }
   }
   result.Add(new Span(i));
  }
  return result;
 }
}
