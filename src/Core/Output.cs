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
    // ───────────────────────── 입력 보내기 ─────────────────────────
    interface IOut
    {
        void Key(int vk, bool up);
        void Move(int x, int y);
        void Btn(string b, bool up, bool hasPos, int x, int y);
        void Type(string text);
        IntPtr Window { get; }
        string Describe();
    }

    /// 일반: 실제 키보드/마우스처럼 (지금 켜진 창이 받음)
    class FgOut : IOut
    {
        public IntPtr Window { get { return IntPtr.Zero; } }

        public void Key(int vk, bool up) { Native.SendKeyRaw(vk, up); }

        public void Move(int x, int y)
        {
            Native.SetCursorPos(x, y);
            Native.SendMouse(0x0001, 1, 0); Native.SendMouse(0x0001, -1, 0);   // 게임이 움직임을 알아채게 살짝 흔들기
            Native.SetCursorPos(x, y);
        }

        public void Btn(string b, bool up, bool hasPos, int x, int y)
        {
            if (hasPos) { if (!up) Move(x, y); else Native.SetCursorPos(x, y); }
            uint f;
            if (b == "right") f = up ? 0x0010u : 0x0008u;
            else if (b == "middle") f = up ? 0x0040u : 0x0020u;
            else f = up ? 0x0004u : 0x0002u;
            Native.SendMouse(f, 0, 0);
        }

        public void Type(string text)
        {
            foreach (char ch in text)
            {
                if (ch == '\n') { Native.SendKeyRaw(0x0D, false); Native.SendKeyRaw(0x0D, true); }
                else { Native.SendUnicode(ch, false); Native.SendUnicode(ch, true); }
                Thread.Sleep(8);
            }
        }

        public string Describe() { return "지금 켜진 창"; }
    }

    /// 백그라운드: 창에 직접 메시지로 보냄. 포커스와 마우스를 건드리지 않음.
    /// 메모장 같은 일반 프로그램은 받지만, 활성 창 입력만 받는 게임 등은 무시함.
    class BgOut : IOut
    {
        readonly IntPtr h; readonly string name;
        public BgOut(IntPtr hwnd, string procName) { h = hwnd; name = procName; }
        public IntPtr Window { get { return h; } }

        public void Activate()
        {
            Native.PostMessage(h, 0x0006, (IntPtr)1, IntPtr.Zero);
            Native.PostMessage(h, 0x0007, IntPtr.Zero, IntPtr.Zero);
        }

        public void Key(int vk, bool up)
        {
            int pvk = vk;
            if (vk == 0xA0 || vk == 0xA1) pvk = 0x10;
            if (vk == 0xA2 || vk == 0xA3) pvk = 0x11;
            if (vk == 0xA4 || vk == 0xA5) pvk = 0x12;
            uint scan = Native.MapVirtualKey((uint)vk, 0);
            uint lp = 1u | (scan << 16);
            if (KeyNames.IsExtended(vk)) lp |= 1u << 24;
            if (up) lp |= 0xC0000000u;
            uint msg = (pvk == 0x12) ? (up ? 0x105u : 0x104u) : (up ? 0x101u : 0x100u);
            Native.PostMessage(h, msg, (IntPtr)pvk, (IntPtr)unchecked((int)lp));
        }

        static IntPtr MakeLParam(int x, int y) { return (IntPtr)unchecked((int)(((uint)(ushort)y << 16) | (ushort)x)); }

        Native.POINT ToClient(bool hasPos, int x, int y)
        {
            var p = new Native.POINT();
            if (hasPos) { p.X = x; p.Y = y; } else Native.GetCursorPos(out p);
            Native.ScreenToClient(h, ref p);
            return p;
        }

        Native.POINT last;

        public void Move(int x, int y)
        {
            last = ToClient(true, x, y);
            Native.PostMessage(h, 0x0200, IntPtr.Zero, MakeLParam(last.X, last.Y));
        }

        public void Btn(string b, bool up, bool hasPos, int x, int y)
        {
            var p = (hasPos || !up) ? ToClient(hasPos, x, y) : last;
            last = p;
            uint msg; int mk;
            if (b == "right") { msg = up ? 0x0205u : 0x0204u; mk = 0x0002; }
            else if (b == "middle") { msg = up ? 0x0208u : 0x0207u; mk = 0x0010; }
            else { msg = up ? 0x0202u : 0x0201u; mk = 0x0001; }
            if (!up) Native.PostMessage(h, 0x0200, IntPtr.Zero, MakeLParam(p.X, p.Y));
            Native.PostMessage(h, msg, (IntPtr)(up ? 0 : mk), MakeLParam(p.X, p.Y));
        }

        public void Type(string text)
        {
            foreach (char ch in text) Native.PostMessage(h, 0x0102, (IntPtr)(ch == '\n' ? '\r' : ch), (IntPtr)1);
        }

        public string Describe() { return name + " (백그라운드)"; }
    }
}
