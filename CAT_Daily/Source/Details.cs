using System;
using System.Drawing;
using System.Windows.Forms;
partial class LogDesk {
 readonly TextBox detail=new TextBox{Dock=DockStyle.Bottom,Height=108,Multiline=true,ReadOnly=true,HideSelection=false,BorderStyle=BorderStyle.None,ScrollBars=ScrollBars.Vertical};
 ToolStripButton details;
 void SetupDetails(){
  details=Btn(main,"详情","展开或收起正文，可选择文字后右键操作",delegate{ShowDetail();});
  details.CheckOnClick=true;details.Checked=true;
  var menu=new ContextMenuStrip();
  menu.Items.Add("复制选中文字    Ctrl+C",null,delegate{detail.Copy();});
  menu.Items.Add("查找选中文字",null,delegate{search.Text="="+detail.SelectedText.Trim();RefreshRows();});
  var high=new ToolStripMenuItem("高亮选中文字");
  for(int i=0;i<colors.Length;i++){
   int id=i;
   high.DropDownItems.Add(labels[id],null,delegate{EditRules(detail.SelectedText.Trim(),id);}).BackColor=colors[id];
  }
  menu.Items.Add(high);
  menu.Items.Add("屏蔽选中文字",null,delegate{EditRules(detail.SelectedText.Trim(),4);});
  menu.Items.Add(new ToolStripSeparator());
  menu.Items.Add("切换书签    Ctrl+B",null,delegate{ToggleMark();});
  menu.Items.Add("计算时间差",null,delegate{Measure();});
  menu.Opening+=delegate{
   string value=detail.SelectedText.Trim();
   menu.Items[0].Enabled=detail.SelectionLength>0;
   for(int i=1;i<=3;i++)menu.Items[i].Enabled=value.Length>0&&value.Length<=128&&value.IndexOfAny(new[]{'\r','\n'})<0;
  };
  detail.ContextMenuStrip=menu;
  detail.Enter+=delegate{if(sync.Checked)PauseSync();};
  grid.SelectionChanged+=delegate{if(!changing)ShowDetail();};
  Disposed+=delegate{menu.Dispose();};
 }
 void ShowDetail(){
  int i=Current();
  detail.Visible=details.Checked&&i>=0;
  string text=i>=0&&details.Checked?all[i].body:"";
  if(detail.Text!=text)detail.Text=text;
 }
}
