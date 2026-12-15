using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

// 手动打开、剪贴板和文件跟随共用的异步加载流程。
partial class LogDesk {
 void PasteLog(){if(loading)return;try{string t=Clipboard.GetText();if(String.IsNullOrWhiteSpace(t)){Tell("剪贴板没有文本，请先复制日志。");return;}LoadRows(()=>Parse(t,false),"剪贴板");}catch(Exception e){Tell(e.Message);}}
 void OpenLog(){if(loading)return;using(var f=new OpenFileDialog{Filter="日志文本|*.csv;*.tsv;*.log;*.txt"})if(f.ShowDialog(this)==DialogResult.OK)ReadFile(f.FileName);}
 static List<Row> ReadText(string path,List<Row> previous=null){
  string ext=Path.GetExtension(path).ToLowerInvariant();
  if(!new[]{".csv",".tsv",".txt",".log"}.Contains(ext))throw new Exception("仅支持日志文本。请用 CATStudio 打开二进制抓包，再复制已解码的行。");
  if(new FileInfo(path).Length>32000000)throw new Exception("文件超过 32 MB，请选取需要分析的片段。");
  string t=Snapshot(path);
  if(t.Contains('\0'))throw new Exception("文件疑似二进制，无法直接显示。");
  return Parse(t,ext==".csv",previous);
 }

 void LoadRows(Func<List<Row>> run,string name,string path=null,bool update=false,Action success=null){
  if(loading)return;loading=true;if(!update)Tell("正在读取 "+name+" …");
  var worker=new System.ComponentModel.BackgroundWorker();worker.DoWork+=(s,e)=>e.Result=run();
  worker.RunWorkerCompleted+=(s,e)=>{
   worker.Dispose();if(IsDisposed)return;loading=false;
   if(e.Error!=null){Tell(e.Error.Message);return;}
   if(success!=null)success();ApplyRows((List<Row>)e.Result,name,path,update);
  };worker.RunWorkerAsync();
 }
}
