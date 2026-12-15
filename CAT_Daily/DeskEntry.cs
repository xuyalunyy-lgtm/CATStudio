using System;
using System.Windows.Forms;
using System.Runtime.InteropServices;
class DeskEntry{
 [DllImport("user32.dll")]static extern bool SetProcessDPIAware();
 [STAThread]static void Main(){SetProcessDPIAware();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);Application.Run(new LogDesk(true));}
}
