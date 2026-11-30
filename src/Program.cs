using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace KeyFlow
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            try { Native.SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool created;
            #if SHOTTEST
            const string mutexName = "KeyFlow_ShotTest";
#else
            const string mutexName = "KeyFlow_SingleInstance_v1";
#endif
            using (var mtx = new Mutex(true, mutexName, out created))
            {
                if (!created) { MessageBox.Show("KeyFlow 가 이미 켜져 있어요.", "KeyFlow"); return; }
                Application.Run(new MainForm());
            }
        }
    }

}
