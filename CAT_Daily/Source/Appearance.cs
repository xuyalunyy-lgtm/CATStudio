using System;
using System.IO;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

partial class LogDesk {
 bool dark;
 int points=10;
 Font bodyFont;
 ToolStripMenuItem theme;
 static bool testing;
 static string settings {get{return Path.Combine(home,"LogDesk.settings");}}
 static Color Night=Color.FromArgb(29,36,45),PanelColor=Color.FromArgb(40,50,62);
 void SetupAppearance(){
  var view=new ToolStripDropDownButton("视图"){Alignment=ToolStripItemAlignment.Right,Padding=new Padding(5,4,4,4)};
  main.Items.Add(view);
  theme=new ToolStripMenuItem("深色模式",null,delegate{dark=!dark;PaintTheme();});
  view.DropDownItems.Add(theme);
  view.DropDownItems.Add("放大字体    A+",null,delegate{ResizeText(points+1);});
  view.DropDownItems.Add("缩小字体    A−",null,delegate{ResizeText(points-1);});
  view.DropDownItems.Add("重置布局",null,delegate{
   WindowState=FormWindowState.Normal;Size=new Size(1120,650);CenterToScreen();
   grid.Columns[0].Width=90;grid.Columns[1].Width=155;grid.Columns[3].Width=208;ResizeText(10);
  });
  if(!testing)try{if(File.Exists(settings))ReadLayout(File.ReadAllText(settings));}catch(IOException){}catch(UnauthorizedAccessException){}
  PaintTheme();ResizeText(points);
  FormClosed+=delegate{SaveLayout();};
  VisibleChanged+=delegate{if(!Visible&&IsHandleCreated)SaveLayout();};
  Disposed+=delegate{if(bodyFont!=null)bodyFont.Dispose();};
 }
 string LayoutText(){
  Rectangle r=WindowState==FormWindowState.Normal?Bounds:RestoreBounds;
  return String.Join(",",new int[]{dark?1:0,points,r.Left,r.Top,r.Width,r.Height,grid.Columns[0].Width,grid.Columns[1].Width,grid.Columns[3].Width,fold.Checked?1:0,WindowState==FormWindowState.Maximized?1:0});
 }
 void SaveLayout(){
  if(testing||IsDisposed||grid.Columns.Count<4)return;
  try{File.WriteAllText(settings,LayoutText());}catch(IOException){}catch(UnauthorizedAccessException){}
 }
 void ReadLayout(string text){
  var f=text.Split(',');int[] a=new int[11];if(f.Length!=a.Length)return;
  for(int i=0;i<f.Length;i++)if(!int.TryParse(f[i],out a[i]))return;
  dark=a[0]==1;points=Math.Max(8,Math.Min(20,a[1]));fold.Checked=a[9]==1;
  if(a[4]>=800&&a[5]>=420&&a[4]<32000&&a[5]<32000){
   var r=new Rectangle(a[2],a[3],a[4],a[5]);
   if(Screen.AllScreens.Any(s=>s.WorkingArea.Contains(r))){StartPosition=FormStartPosition.Manual;Bounds=r;}
  }
  if(a[6]+(long)a[7]+a[8]<Width-170){
   for(int i=0;i<3;i++)if(a[6+i]>=45&&a[6+i]<Width)grid.Columns[i==2?3:i].Width=a[6+i];
  }
  if(a[10]==1)WindowState=FormWindowState.Maximized;
 }
 void ResizeText(int size){
  points=Math.Max(8,Math.Min(20,size));
  Font old=bodyFont;bodyFont=new Font(Font.FontFamily,points);
  grid.DefaultCellStyle.Font=bodyFont;
  int height=Math.Max(28,bodyFont.Height+10);
  if(grid.RowTemplate.Height!=height){
   int i=Current();grid.RowTemplate.Height=height;RefreshRows();FocusRow(spans.FindIndex(g=>g.first==i));
  }
  if(old!=null)old.Dispose();
 }
 // 自绘选中和悬停底色，避免 Windows 浅色选中背景覆盖深色工具栏。
 sealed class BarRenderer:ToolStripSystemRenderer {
  readonly bool night;
  public BarRenderer(bool dark){night=dark;}
  protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e){
   using(var pen=new Pen(night?Color.FromArgb(61,77,89):Color.FromArgb(221,231,234)))
    e.Graphics.DrawLine(pen,0,e.ToolStrip.Height-1,e.ToolStrip.Width,e.ToolStrip.Height-1);
  }
  protected override void OnRenderButtonBackground(ToolStripItemRenderEventArgs e){
   var b=(ToolStripButton)e.Item;
   Color tone=b.Checked||b.ForeColor==Color.White?Color.FromArgb(0,108,112):b.Selected?(night?Color.FromArgb(55,78,92):Color.FromArgb(222,239,240)):e.ToolStrip.BackColor;
   if(b.Pressed)tone=night?Color.FromArgb(39,90,100):Color.FromArgb(116,176,180);
   using(var brush=new SolidBrush(tone))e.Graphics.FillRectangle(brush,0,0,b.Width,b.Height);
  }
  protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e){
   var b=e.Item as ToolStripButton;
   if(b!=null&&b.Checked)e.TextColor=Color.White;
   else if(e.Item is ToolStripDropDownButton&&e.Item.Selected)e.TextColor=Color.Black;
   base.OnRenderItemText(e);
  }
  protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e){
   e.ArrowColor=night&&!e.Item.Selected?Color.WhiteSmoke:Color.Black;base.OnRenderArrow(e);
  }
 }
 void PaintTheme(){
  theme.Checked=dark;
  Color fg=dark?Color.WhiteSmoke:Color.FromArgb(31,49,60),bg=dark?PanelColor:Color.White;
  foreach(var strip in new[]{main,filter}){
   strip.Renderer=new BarRenderer(dark);strip.BackColor=bg;strip.ForeColor=fg;
   foreach(ToolStripItem item in strip.Items){
    item.ForeColor=fg;
    var text=item as ToolStripTextBox;if(text!=null)text.BackColor=dark?Night:Color.White;
   }
  }
  importButton.BackColor=Color.FromArgb(0,108,112);importButton.ForeColor=Color.White;
  eventsGrid.BackgroundColor=eventsGrid.DefaultCellStyle.BackColor=dark?Night:Color.White;
  eventsGrid.ColumnHeadersDefaultCellStyle.BackColor=dark?PanelColor:Color.FromArgb(230,242,242);
  eventsGrid.ColumnHeadersDefaultCellStyle.ForeColor=fg;
  eventsGrid.GridColor=dark?PanelColor:Color.FromArgb(221,231,234);
  detail.ForeColor=fg;detail.BackColor=dark?PanelColor:Color.FromArgb(243,248,249);
  grid.BackgroundColor=empty.BackColor=dark?Night:Color.White;
  status.BackColor=grid.ColumnHeadersDefaultCellStyle.BackColor=dark?PanelColor:Color.FromArgb(230,242,242);
  status.ForeColor=empty.ForeColor=grid.ColumnHeadersDefaultCellStyle.ForeColor=fg;
  grid.GridColor=dark?PanelColor:Color.FromArgb(231,237,240);
  UpdateGroups();grid.Invalidate();
 }
 void UpdateGroups(){
  for(int i=0;i<groups.Count;i++){
   groups[i].Checked=i==category;
   groups[i].ForeColor=i==category?Color.White:dark?Color.WhiteSmoke:Color.Black;
   groups[i].BackColor=Color.Transparent;
  }
 }
 static void CheckAppearance(LogDesk w){
  w.dark=true;w.PaintTheme();w.ResizeText(14);w.grid.Columns[0].Width=111;
  string saved=w.LayoutText();w.dark=false;w.points=8;w.grid.Columns[0].Width=90;w.ReadLayout(saved);
  if(!w.dark||w.points!=14||w.grid.Columns[0].Width!=111)throw new Exception("layout");
  w.dark=false;w.PaintTheme();w.ResizeText(10);
 }
}

