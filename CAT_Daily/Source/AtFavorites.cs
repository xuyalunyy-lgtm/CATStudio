using System;
using System.IO;
using System.Drawing;
using System.Text;
using System.Windows.Forms;
using System.Linq;
using System.Text.RegularExpressions;

// 本地 AT 收藏，只复制命令。
partial class LogDesk {
 static string[,] at={
 {"AT","检查串口响应","通常返回 OK"},
 {"ATI","设备型号与版本","查看厂商和型号"},
 {"AT+CGMR","固件版本","对照当前测试版本"},
 {"AT+CPIN?","SIM 卡状态","READY 表示无需输入 PIN"},
 {"AT+CEREG?","LTE 注册状态","第二个字段 1 为本地注册，5 为漫游注册"},
 {"AT+CGATT?","分组网络附着状态","1 表示已附着"},
 {"AT+COPS?","当前运营商","查看选网模式及运营商"},
 {"AT+CSQ","信号强度","第一个字段 99 表示未知"},
 {"AT+CESQ","扩展信号质量","返回编码值，不能直接当作 dBm"},
 {"AT+CGDCONT?","数据连接配置","查看上下文编号和接入点 APN"},
 {"AT+CGPADDR","查询 IP 地址","核对上下文是否分配地址"}};
 string favorites=Path.Combine(home,"AT","Favorites.tsv");
 void Populate(ToolStripDropDownButton fav){
  while(fav.DropDownItems.Count>0)fav.DropDownItems[0].Dispose();
  fav.DropDownItems.Add(new ToolStripMenuItem("单击复制命令，不自动发送"){Enabled=false});
  fav.DropDownItems.Add("＋ 添加查询命令…",null,delegate{
   using(var f=new Form{Text="收藏 AT 查询",Font=Font,StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(435,196),FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false}){
    var cmd=new TextBox{Left=15,Top=32,Width=402,MaxLength=100};var note=new TextBox{Left=15,Top=94,Width=402,MaxLength=60};
    var save=new Button{Text="保存",Left=330,Top=149,Width=86,Height=32};
    f.Controls.AddRange(new Control[]{new Label{Left=15,Top=8,Width=400,Text="单条 AT 查询命令，例如 AT+CREG?（请勿填写密码）"},cmd,new Label{Left=15,Top=68,Width=400,Text="中文备注，例如 查询网络注册状态"},note,save});
    save.Click+=delegate{
     string c=cmd.Text.Trim(),n=note.Text.Trim();
     if(!Regex.IsMatch(c,@"(?i)^AT[+^#][a-z0-9_]+\?$")||n==""||n.Contains("\t")){MessageBox.Show(f,"请输入以 ? 结尾的单条查询命令及备注。");return;}
     try{
      Directory.CreateDirectory(Path.GetDirectoryName(favorites));
      if(File.Exists(favorites)&&File.ReadAllLines(favorites).Any(l=>l.StartsWith(c+"\t",StringComparison.OrdinalIgnoreCase))||Enumerable.Range(0,at.GetLength(0)).Any(i=>String.Equals(c,at[i,0],StringComparison.OrdinalIgnoreCase))){MessageBox.Show(f,"该命令已收藏。");return;}
      File.AppendAllText(favorites,c+"\t"+n+Environment.NewLine,Encoding.UTF8);f.Close();Tell("已添加收藏。");
     }catch(Exception ex){MessageBox.Show(f,ex.Message);}
    };f.AcceptButton=save;f.ShowDialog(this);
   }
  });
  try{
   if(File.Exists(favorites))foreach(string line in File.ReadAllLines(favorites)){
    string[] fields=line.Split('\t');if(fields.Length!=2||!Regex.IsMatch(fields[0],@"(?i)^AT[+^#][a-z0-9_]+\?$"))continue;
    string c=fields[0];var custom=new ToolStripMenuItem(c+"    "+fields[1]);custom.Click+=delegate{Copy(c);};
    var ctx=new ContextMenuStrip();ctx.Items.Add("移除此收藏",null,delegate{try{File.WriteAllLines(favorites,File.ReadAllLines(favorites).Where(l=>!l.StartsWith(c+"\t",StringComparison.OrdinalIgnoreCase)),Encoding.UTF8);Tell("已移除 "+c);}catch(Exception ex){Tell(ex.Message);}});
    custom.MouseDown+=(s,e)=>{if(e.Button==MouseButtons.Right)ctx.Show(Cursor.Position);};
    custom.ToolTipText="单击复制，右键移除";fav.DropDownItems.Add(custom);
   }
  }catch(Exception e){Tell(e.Message);}
  fav.DropDownItems.Add(new ToolStripSeparator());
  for(int i=0;i<at.GetLength(0);i++){
   string cmd=at[i,0];var item=new ToolStripMenuItem(cmd+"    "+at[i,1]){ToolTipText=at[i,2]};
   item.Click+=delegate{Copy(cmd);};fav.DropDownItems.Add(item);
  }
 }
}
