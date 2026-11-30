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
    class Gutter : Control
    {
        public RichTextBox Ed;
        public int PlayLine = -1, ErrLine = -1;
        public Color Fg, Hi, Err;
        public Gutter() { DoubleBuffered = true; SetStyle(ControlStyles.ResizeRedraw, true); }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            if (Ed == null || !Ed.IsHandleCreated) return;
            int lh = Ed.Font.Height;
            int count = Ed.GetLineFromCharIndex(Ed.TextLength) + 1;
            if (count >= 2)
            {
                int y0 = Ed.GetPositionFromCharIndex(Ed.GetFirstCharIndexFromLine(0)).Y;
                int c1 = Ed.GetFirstCharIndexFromLine(1);
                if (c1 < Ed.TextLength) { int y1 = Ed.GetPositionFromCharIndex(c1).Y; if (y1 > y0) lh = y1 - y0; }
            }
            int first = Ed.GetLineFromCharIndex(Ed.GetCharIndexFromPosition(new Point(2, 2)));
            int offset = Ed.Top - Top;
            for (int l = first; l < count; l++)
            {
                int ci = Ed.GetFirstCharIndexFromLine(l);
                if (ci < 0) break;
                int y;
                if (ci >= Ed.TextLength && ci > 0) y = Ed.GetPositionFromCharIndex(ci - 1).Y + lh;
                else y = Ed.GetPositionFromCharIndex(ci).Y;
                y += offset;
                if (y > Height) break;
                Color c = l == ErrLine ? Err : (l == PlayLine ? Hi : Fg);
                string s = (l == PlayLine ? "▶ " : "") + (l + 1);
                TextRenderer.DrawText(e.Graphics, s, Font, new Rectangle(0, y, Width - 8, lh), c,
                    TextFormatFlags.Right | TextFormatFlags.NoPadding | TextFormatFlags.Top);
            }
        }
    }

    /// 화면 일부를 드래그해서 잘라내는 창
}
