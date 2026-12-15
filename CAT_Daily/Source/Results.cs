using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using System.Collections.Generic;

partial class LogDesk {
 // 筛选决定输出范围。折叠只改变显示，不丢失重复记录或时间戳。
 IEnumerable<Row> ResultRows(){
  foreach(Span group in spans)
   for(int i=group.first;i<=group.last;i++)yield return all[i];
 }
 bool ReadyForResults(){
  if(loading){Tell("等当前读取完成后再导出或复制。");return false;}
  if(filterDelay.Enabled)RefreshRows();
  if(spans.Count>0)return true;
  Tell("当前没有匹配的日志。");return false;
 }
 void CopyResults(){
  if(!ReadyForResults())return;
  try{
   string text=String.Join(Environment.NewLine,ResultRows().Select(r=>r.body));
   if(text.Length==0){Tell("日志正文为空。");return;}
   Clipboard.SetText(text);
   Tell("已复制 "+spans.Sum(g=>g.last-g.first+1)+" 条正文，包括折叠记录。");
  }catch(Exception ex){Tell("复制失败："+ex.Message);}
 }
 static string PlainField(string s){
  return (s??"").Replace("\t","    ").Replace("\r\n"," ").Replace('\n',' ').Replace('\r',' ');
 }
 static void WriteResults(TextWriter output,IEnumerable<Row> rows){
  output.WriteLine("序号\t设备时间\t日志正文\t电脑时间");
  foreach(var r in rows)output.WriteLine(String.Join("\t",PlainField(r.no),PlainField(r.ue),PlainField(r.body),PlainField(r.pc)));
 }
 void ExportResults(){
  if(!ReadyForResults())return;
  var rows=ResultRows().ToArray();
  using(var picker=new SaveFileDialog{Filter="UTF-8 文本|*.txt",DefaultExt="txt",FileName="CAT_"+DateTime.Now.ToString("yyyyMMdd_HHmmss")+".txt"}){
   bool resume=poll.Enabled;poll.Stop();
   try{
    if(picker.ShowDialog(this)!=DialogResult.OK)return;
    if(String.Equals(currentFile,picker.FileName,StringComparison.OrdinalIgnoreCase)){
     Tell("请另存为新文件，避免覆盖正在分析的日志。");return;
    }
    string tmp=Path.Combine(Path.GetDirectoryName(picker.FileName),Path.GetRandomFileName());
    bool created=false;
    try{
     using(var stream=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
      created=true;
     using(var writer=new StreamWriter(stream,new UTF8Encoding(true)))WriteResults(writer,rows);
     }
     if(File.Exists(picker.FileName))File.Replace(tmp,picker.FileName,null);
     else File.Move(tmp,picker.FileName);
    }finally{if(created&&File.Exists(tmp))File.Delete(tmp);}
    Tell("已导出 "+rows.Length+" 条记录到 "+picker.FileName);
   }catch(Exception ex){Tell("导出失败："+ex.Message);}
   finally{if(resume&&follow.Checked)poll.Start();}
  }
 }
}
