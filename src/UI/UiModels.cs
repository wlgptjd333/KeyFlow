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
    class RecItem
    {
        public bool Mouse; public string Kind; public int Vk; public string Btn; public int X, Y; public int Hold; public int Delay;
        public int Clicks;   // 스크롤: 양수 = 위, 음수 = 아래
    }

    class TargetItem
    {
        public string Proc; public string Title; public bool Missing;
        public override string ToString()
        {
            if (string.IsNullOrEmpty(Proc)) return "일반 · 지금 켜진 창 (가장 확실)";
            if (Missing) return "백그라운드 · " + (string.IsNullOrEmpty(Title) ? Proc : Title) + " (꺼져 있음)";
            return "백그라운드 · " + Title + "  [" + Proc + "]";
        }
    }

}
