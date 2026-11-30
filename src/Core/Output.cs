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
        void Scroll(int clicks, bool hasPos, int x, int y);
        void Type(string text);
        /// 지금 입력을 보내면 안 되는 상태인지 (예: 다른 창으로 전환함). 참이면 실행기가 기다림.
        bool Blocked();
        string BlockedReason { get; }
        IntPtr Window { get; }
        string Describe();
    }

    /// 일반: 실제 키보드/마우스처럼 (지금 켜진 창이 받음)
    /// PauseWhenAway 이면 처음 입력한 창(게임 등)의 프로세스가 활성일 때만 보내고,
    /// 사용자가 다른 창으로 가면 입력을 멈춤 → 다른 프로그램에 키가 새지 않음.
    class FgOut : IOut
    {
        readonly uint selfPid;
        readonly bool pauseWhenAway;
        uint gatePid;
        string gateTitle = "";
        string reason = "";

        // 테스트에서 실제 포커스를 바꾸지 않고 검사할 수 있도록 바꿔 끼울 수 있게 둠
        readonly Func<IntPtr> foreground;
        readonly Func<IntPtr, uint> processOf;
        readonly Func<IntPtr, string> titleOf;

        public FgOut(bool pauseWhenAway)
            : this(pauseWhenAway, (uint)System.Diagnostics.Process.GetCurrentProcess().Id,
                   Native.GetForegroundWindow, Native.ProcessOf, Native.WindowTitle) { }

        public FgOut(bool pauseWhenAway, uint selfPid, Func<IntPtr> foreground, Func<IntPtr, uint> processOf, Func<IntPtr, string> titleOf)
        {
            this.pauseWhenAway = pauseWhenAway;
            this.selfPid = selfPid;
            this.foreground = foreground; this.processOf = processOf; this.titleOf = titleOf;
        }

        public IntPtr Window { get { return IntPtr.Zero; } }
        public string BlockedReason { get { return reason; } }

        public bool Blocked()
        {
            IntPtr fg = foreground();
            if (fg == IntPtr.Zero) { reason = "활성 창이 없어요"; return true; }
            uint pid = processOf(fg);
            if (pid == selfPid) { reason = "KeyFlow 창에는 입력하지 않아요 — 매크로를 쓸 창을 클릭하세요"; return true; }
            if (!pauseWhenAway) return false;
            if (gatePid == 0) { gatePid = pid; gateTitle = titleOf(fg); return false; }
            if (pid != gatePid) { reason = "'" + gateTitle + "' 창으로 돌아가면 이어서 해요"; return true; }
            return false;
        }

        public void Key(int vk, bool up) { Native.SendKeyRaw(vk, up); }

        public void Scroll(int clicks, bool hasPos, int x, int y)
        {
            if (hasPos) Move(x, y);
            Native.SendWheel(clicks);
        }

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
        public string BlockedReason { get { return "'" + name + "' 창이 닫혔어요"; } }
        public bool Blocked() { return !Native.IsWindow(h); }

        public void Scroll(int clicks, bool hasPos, int x, int y)
        {
            var p = new Native.POINT();
            if (hasPos) { p.X = x; p.Y = y; } else Native.GetCursorPos(out p);
            int wp = unchecked((int)((uint)(ushort)(short)(clicks * 120) << 16));
            Native.PostMessage(h, 0x020A, (IntPtr)wp, (IntPtr)unchecked((int)(((uint)(ushort)p.Y << 16) | (ushort)p.X)));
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
