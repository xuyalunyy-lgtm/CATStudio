using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

// 手动打开、剪贴板和文件跟随共用的异步加载流程。
partial class LogDesk {
 // 手动输入可抢占后台轮询。已取消的读取仍由原工作线程收尾。
 bool readingText;
 bool CanOpenText(){
  if(readingText||loading&&!autoRead){Tell("正在读取，请稍后重试。");return false;}
  return true;
 }
 void PasteLog(){if(!CanOpenText())return;try{string t=Clipboard.GetText();if(String.IsNullOrWhiteSpace(t)){Tell("剪贴板没有文本，请先复制日志。");return;}LoadRows(()=>Parse(t,false),"剪贴板");}catch(Exception e){Tell(e.Message);}}
 void OpenLog(){if(!CanOpenText())return;using(var f=new OpenFileDialog{Filter="日志文本|*.csv;*.tsv;*.log;*.txt"})if(f.ShowDialog(this)==DialogResult.OK)ReadFile(f.FileName);}
 static List<Row> ReadText(string path,List<Row> previous=null){
  string ext=Path.GetExtension(path).ToLowerInvariant();
  if(!new[]{".csv",".tsv",".txt",".log"}.Contains(ext))throw new Exception("仅支持日志文本。请用 CATStudio 打开二进制抓包，再复制已解码的行。");
  using(var stream=new Snapshot(path)){
   try{
    using(var reader=new LogReader(stream,new System.Text.UTF8Encoding(false,true)))
     return ParseReader(reader,ext==".csv",previous);
   }catch(System.Text.DecoderFallbackException){
    stream.Position=0;
    using(var reader=new LogReader(stream,System.Text.Encoding.GetEncoding(936)))
     return ParseReader(reader,ext==".csv",previous);
   }
  }
 }

 void LoadRows(Func<List<Row>> run,string name,string path=null,bool update=false,Action success=null){
  if(!update){
   if(!CanOpenText())return;
   PauseSync();
  }else if(loading)return;
  bool following=update&&follow.Checked;
  readingText=loading=true;if(!update)Tell("正在读取 "+name+" …");
  var worker=new System.ComponentModel.BackgroundWorker();worker.DoWork+=(s,e)=>e.Result=run();
  worker.RunWorkerCompleted+=(s,e)=>{
   worker.Dispose();if(IsDisposed)return;readingText=loading=false;
   if(following&&(!follow.Checked||!awake))return;
   if(e.Error!=null){Tell(e.Error.Message);return;}
   if(success!=null)success();ApplyRows((List<Row>)e.Result,name,path,update);
  };worker.RunWorkerAsync();
 }
}
