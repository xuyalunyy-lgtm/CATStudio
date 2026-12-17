using System;
using System.IO;
using System.Text;
using System.Windows.Forms;
using System.Collections.Generic;

partial class LogDesk {
 string currentFile;
 long lastWrite,lastLength;
 ToolStripButton follow;
 readonly Timer poll=new Timer{Interval=1200};
 void SetupFollow(){
  follow=Btn(main,"跟随文件","每 1.2 秒检查当前文本文件，更新后滚到末尾",delegate{
   if(follow.Checked&&currentFile==null){
    follow.Checked=false;Tell("请先打开或拖入文本文件。");return;
   }
   if(follow.Checked)PauseSync();
   poll.Enabled=follow.Checked&&awake;
   if(follow.Checked)CheckFile();else Tell("已暂停跟随。");
  });
  follow.CheckOnClick=true;
  poll.Tick+=delegate{CheckFile();};
  Disposed+=delegate{poll.Dispose();};
 }
 void CheckFile(){
  if(diagnosing||loading||currentFile==null||!follow.Checked||!Recording&&(!Visible||WindowState==FormWindowState.Minimized))return;
  try{
   var info=new FileInfo(currentFile);
   if(!info.Exists){Tell("等待文件重新出现…");return;}
   if(info.Length!=lastLength||info.LastWriteTimeUtc.Ticks!=lastWrite)ReadFile(currentFile,true);
  }catch(Exception e){Tell(e.Message);}
 }
 // 允许写入程序继续追加或轮转。每次仅读取打开时的长度。
 sealed class Snapshot:FileStream {
  readonly long end;
  public Snapshot(string path):base(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete){
   end=Length;
   if(end>32000000){Dispose();throw new IOException("文件超过 32 MB，请选取需要分析的片段。");}
  }
  public override int Read(byte[] buffer,int offset,int count){
   if(Position>=end||count==0)return 0;
   int n=base.Read(buffer,offset,(int)Math.Min(count,end-Position));
   if(n==0)throw new IOException("文件发生变化，请重试。");
   return n;
  }
 }
 // 同时限制解码后的字符总量和单次缓冲，避免在内存中保留完整文件的多个副本。
 sealed class LogReader:TextReader {
  readonly StreamReader input;
  readonly char[] block=new char[8192];
  int start,end,total;
  public LogReader(Stream stream,Encoding encoding){input=new StreamReader(stream,encoding,true,16384,true);}
  protected override void Dispose(bool disposing){if(disposing)input.Dispose();base.Dispose(disposing);}
  bool Fill(){
   if(start<end)return true;
   start=0;end=input.Read(block,0,block.Length);
   total+=end;
   if(total>16000000)throw new IOException("单次最多处理 1600 万字符，请分段分析。");
   if(Array.IndexOf(block,'\0',0,end)>=0)throw new IOException("文件疑似二进制，无法直接显示。");
   return end!=0;
  }
  public override int Peek(){return Fill()?block[start]:-1;}
  public override int Read(){return Fill()?block[start++]:-1;}
  public override int Read(char[] buffer,int offset,int count){
   int n=0;
   while(n<count&&Fill()){
    int size=Math.Min(count-n,end-start);
    Array.Copy(block,start,buffer,offset+n,size);start+=size;n+=size;
   }
   return n;
  }
  public override string ReadLine(){return ReadLine(null);}
  // 严格逐字符核对，只有完全相同的行才复用原字符串。
  string Slice(int offset,int length,string old){
   if(old!=null&&old.Length==length){
    int i=0;while(i<length&&block[offset+i]==old[i])i++;
    if(i==length)return old;
   }
   return new string(block,offset,length);
  }
  public string ReadLine(string old){
   StringBuilder pending=null;
   while(Fill()){
    int pos=start;
    while(start<end&&block[start]!='\r'&&block[start]!='\n')start++;
    if(start<end){
     string line=pending==null?Slice(pos,start-pos,old):pending.Append(block,pos,start-pos).ToString();
     if(block[start++]=='\r'&&Peek()=='\n')start++;
     return line;
    }
    if(pending==null)pending=new StringBuilder();
    pending.Append(block,pos,start-pos);
   }
   return pending==null?null:pending.ToString();
  }
 }
 void ReadFile(string path,bool update=false){
  if(update&&loading)return;
  long stamp=0,size=0;
  var previous=update?all:null;
  LoadRows(delegate{
   var info=new FileInfo(path);stamp=info.LastWriteTimeUtc.Ticks;size=info.Length;
   return ReadText(path,previous);
  },Path.GetFileName(path),path,update,delegate{lastWrite=stamp;lastLength=size;});
 }
 void ApplyRows(List<Row> next,string name,string path,bool update,bool viewer=false){
  if(!viewer&&(page!=null||path!=null||name=="剪贴板")){PauseSync();page=null;history.Clear();across.Checked=false;}
  // 仅在原行对象全都相同时沿用旧命中，改写、轮转和截断均重新筛选。
  bool appended=update&&next.Count>=all.Count;
  if(appended){
   for(int i=0;i<all.Count;i++)if(!Object.ReferenceEquals(all[i],next[i])){appended=false;break;}
  }
  if(appended&&next.Count==all.Count&&path!=null&&currentFile==path)return;
  FeedCapture(next,path,viewer,!viewer&&(!update||path!=currentFile));
  int previousCount=all.Count;
  if(!appended){Array.Clear(tintRows,0,tintRows.Length);ResetMatches();}
  restoreView=null;changing=true;
  if(update){
   if(viewer&&!appended&&marks.Count>0){
    var saved=new System.Collections.Generic.HashSet<Row>();
    foreach(int i in marks)if(i<all.Count)saved.Add(all[i]);
    var oldMarks=new System.Collections.Generic.HashSet<int>(marks);
    marks.Clear();
    for(int i=0;i<next.Count;i++)
     if(saved.Contains(next[i])||oldMarks.Contains(i)&&i<all.Count&&SameRecord(all[i],next[i]))marks.Add(i);
   }else marks.RemoveWhere(i=>i>=next.Count||!SameRecord(next[i],all[i]));
  }else{
   poll.Stop();follow.Checked=false;marks.Clear();ResetFilters();
  }
  all=next;if(appended)ExtendMatches(previousCount);
  source=name;currentFile=path;RefreshRows();
  if(!update){if(!sync.Checked&&grid.Visible&&spans.Count>0)grid.FirstDisplayedScrollingRowIndex=0;grid.Focus();}
  else if(follow.Checked&&spans.Count>0&&grid.Visible)grid.FirstDisplayedScrollingRowIndex=spans.Count-1;
 }
 static void CheckFollow(LogDesk w){
  string path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".log");
  try{
   using(var writer=new StreamWriter(path,false,new UTF8Encoding(false))){
    writer.WriteLine("APP 第一行");writer.Flush();
    w.ApplyRows(ReadText(path),"test",path,false);w.FocusRow(0);w.ToggleMark();w.search.Text="APP";
    var original=w.all[0];writer.WriteLine("APP 第二行");writer.Flush();w.ApplyRows(ReadText(path,w.all),"test",path,true);
    if(w.all[0]!=original||w.spans.Count!=2||!w.marks.Contains(0)||w.search.Text!="APP")throw new Exception("follow");
   }
   File.WriteAllText(path,"APP 改写 ERROR\nAPP 第二行\n");
   w.ApplyRows(ReadText(path,w.all),"test",path,true);
   if(w.marks.Count!=0||w.all[0].level!=2||w.spans.Count!=2)throw new Exception("rewrite");
   File.WriteAllText(path,"LTE 改写 ERROR\nAPP 第二行\nAPP 第三行\n");
   w.ApplyRows(ReadText(path,w.all),"test",path,true);
   if(w.spans.Count!=2||w.spans[0].first!=1||w.spans[1].first!=2)throw new Exception("rewrite and append");
   File.WriteAllText(path,"reset");w.ApplyRows(ReadText(path,w.all),"test",path,true);
   if(w.marks.Count!=0||w.spans.Count!=0)throw new Exception("truncate");
  }finally{File.Delete(path);}
 }
}
