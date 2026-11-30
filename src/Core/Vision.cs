using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace KeyFlow
{
    // ───────────────────────── 화면 인식 ─────────────────────────
    class Pix
    {
        public int W, H, OX, OY;
        public int[] D;
        public int Opaque;
        public int[] Samples;   // 빠른 비교용 픽셀 위치
        public bool HasLast;    // 마지막으로 찾은 위치 (화면 좌표, 왼쪽 위)
        public int LastX, LastY;
    }

    static class Vision
    {
        static readonly Dictionary<string, Pix> cache = new Dictionary<string, Pix>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, DateTime> cacheTime = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        public static Pix FromBitmap(Bitmap src, int ox, int oy)
        {
            if (src.PixelFormat == PixelFormat.Format32bppArgb) return Read(src, ox, oy);
            using (var bmp = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bmp)) g.DrawImage(src, 0, 0, src.Width, src.Height);
                return Read(bmp, ox, oy);
            }
        }

        static Pix Read(Bitmap bmp, int ox, int oy)
        {
            var p = new Pix { W = bmp.Width, H = bmp.Height, OX = ox, OY = oy, D = new int[bmp.Width * bmp.Height] };
            var bd = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                if (bd.Stride == bmp.Width * 4) Marshal.Copy(bd.Scan0, p.D, 0, p.D.Length);
                else for (int y = 0; y < bmp.Height; y++) Marshal.Copy(IntPtr.Add(bd.Scan0, y * bd.Stride), p.D, y * bmp.Width, bmp.Width);
            }
            finally { bmp.UnlockBits(bd); }
            return p;
        }

        public static Pix CaptureScreen(Rectangle r)
        {
            using (var bmp = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(r.Left, r.Top, 0, 0, r.Size, CopyPixelOperation.SourceCopy);
                return FromBitmap(bmp, r.Left, r.Top);
            }
        }

        /// 다른 창에 가려져 있어도 창 내용을 캡처 (최소화되면 안 됨)
        public static Pix CaptureWindow(IntPtr h)
        {
            if (h == IntPtr.Zero || Native.IsIconic(h)) return null;
            Native.RECT rc;
            if (!Native.GetWindowRect(h, out rc)) return null;
            int w = rc.R - rc.L, hh = rc.B - rc.T;
            if (w <= 0 || hh <= 0) return null;
            using (var bmp = new Bitmap(w, hh, PixelFormat.Format32bppArgb))
            {
                bool ok;
                using (var g = Graphics.FromImage(bmp))
                {
                    IntPtr hdc = g.GetHdc();
                    ok = Native.PrintWindow(h, hdc, 2);
                    g.ReleaseHdc(hdc);
                }
                if (!ok) return null;
                var p = FromBitmap(bmp, rc.L, rc.T);
                // 완전히 검은 화면이면 실패로 봄
                bool any = false;
                for (int i = 0; i < p.D.Length; i += 97) if ((p.D[i] & 0xFFFFFF) != 0) { any = true; break; }
                return any ? p : null;
            }
        }

        public static Pix Load(string path)
        {
            var t = File.GetLastWriteTimeUtc(path);
            Pix p; DateTime ct;
            lock (cache)
            {
                if (cache.TryGetValue(path, out p) && cacheTime.TryGetValue(path, out ct) && ct == t) return p;
            }
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var img = new Bitmap(fs))
                p = FromBitmap(img, 0, 0);
            Prepare(p);
            lock (cache) { cache[path] = p; cacheTime[path] = t; }
            return p;
        }

        static void Prepare(Pix t)
        {
            var opaque = new List<int>();
            for (int i = 0; i < t.D.Length; i++) if (((t.D[i] >> 24) & 0xFF) >= 128) opaque.Add(i);
            t.Opaque = opaque.Count;
            var s = new List<int>();
            if (opaque.Count > 0)
            {
                s.Add(opaque[0]);
                int step = Math.Max(1, opaque.Count / 16);
                for (int i = step / 2; i < opaque.Count; i += step) s.Add(opaque[i]);
            }
            t.Samples = s.ToArray();
        }

        public static bool Near(int a, int b, int tol)
        {
            int d = ((a >> 16) & 255) - ((b >> 16) & 255); if (d > tol || d < -tol) return false;
            d = ((a >> 8) & 255) - ((b >> 8) & 255); if (d > tol || d < -tol) return false;
            d = (a & 255) - (b & 255); return d <= tol && d >= -tol;
        }

        /// hay 안의 (x, y) 에 템플릿이 그대로 있는지 전체 비교
        static bool MatchAt(Pix hay, Pix tpl, int tol, int x, int y)
        {
            int tw = tpl.W, th = tpl.H, hw = hay.W;
            if (x < 0 || y < 0 || x + tw > hay.W || y + th > hay.H) return false;
            int[] T = tpl.D, Hd = hay.D;
            int maxMiss = tpl.Opaque / 25, miss = 0;
            for (int ty = 0; ty < th; ty++)
            {
                int hb = (y + ty) * hw + x, tb = ty * tw;
                for (int tx = 0; tx < tw; tx++)
                {
                    int t = T[tb + tx];
                    if (((t >> 24) & 0xFF) < 128) continue;
                    if (!Near(Hd[hb + tx], t, tol) && ++miss > maxMiss) return false;
                }
            }
            return true;
        }

        /// tol: 색 차이 허용(0~255). 픽셀 4% 까지는 달라도 찾은 걸로 봄.
        /// 마지막으로 찾은 위치를 먼저 확인해서, 화면이 안 바뀌었으면 거의 바로 끝남.
        public static bool Find(Pix hay, Pix tpl, int tol, out int cx, out int cy)
        {
            cx = cy = 0;
            int tw = tpl.W, th = tpl.H, hw = hay.W;
            if (tpl.Opaque == 0 || tw > hay.W || th > hay.H) return false;

            if (tpl.HasLast && MatchAt(hay, tpl, tol, tpl.LastX - hay.OX, tpl.LastY - hay.OY))
            {
                cx = tpl.LastX + tw / 2; cy = tpl.LastY + th / 2; return true;
            }

            int[] T = tpl.D, Hd = hay.D, S = tpl.Samples;
            int s0 = S[0], s0x = s0 % tw, s0y = s0 / tw, a0 = T[s0];
            for (int y = 0; y <= hay.H - th; y++)
            {
                int rowBase = (y + s0y) * hw + s0x;
                for (int x = 0; x <= hw - tw; x++)
                {
                    if (!Near(Hd[rowBase + x], a0, tol)) continue;
                    int miss = 0;
                    for (int k = 1; k < S.Length; k++)
                    {
                        int si = S[k];
                        if (!Near(Hd[(y + si / tw) * hw + x + si % tw], T[si], tol) && ++miss > 1) break;
                    }
                    if (miss > 1) continue;
                    if (MatchAt(hay, tpl, tol, x, y))
                    {
                        tpl.HasLast = true; tpl.LastX = hay.OX + x; tpl.LastY = hay.OY + y;
                        cx = tpl.LastX + tw / 2; cy = tpl.LastY + th / 2; return true;
                    }
                }
            }
            return false;
        }

        /// 화면 좌표 영역만 잘라냄 (겹치는 부분이 없으면 null)
        public static Pix Crop(Pix src, Rectangle screenRect)
        {
            var r = Rectangle.Intersect(new Rectangle(src.OX, src.OY, src.W, src.H), screenRect);
            if (r.Width <= 0 || r.Height <= 0) return null;
            var p = new Pix { W = r.Width, H = r.Height, OX = r.X, OY = r.Y, D = new int[r.Width * r.Height] };
            for (int y = 0; y < r.Height; y++)
                Array.Copy(src.D, (r.Y - src.OY + y) * src.W + (r.X - src.OX), p.D, y * r.Width, r.Width);
            return p;
        }
    }

}
