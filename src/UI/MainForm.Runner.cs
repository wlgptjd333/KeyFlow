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
    partial class MainForm
    {
        // ─────────────────────── 실행 ───────────────────────
        void HotkeyPlay()
        {
            if (recording) { Flash("녹화 중이에요. 먼저 " + store.HotRec + " 로 녹화를 끝내세요.", WarnText, 3000); return; }
            if (playing) StopPlay();
            else StartPlay(Native.GetForegroundWindow() == Handle);
        }

        void MacroHotkey(Macro m)
        {
            if (recording) return;
            if (playing)
            {
                if (playingMacro != m) pendingStart = m;   // 다른 매크로면: 지금 것 멈추고 이걸 시작
                StopPlay();
                return;
            }
            SelectMacro(m);
            StartPlay(Native.GetForegroundWindow() == Handle);
        }

        void StopPlay()
        {
            if (!playing) return;
            userStopped = true;
            stopEvt.Set();
        }

        void StartPlay(bool fromOurWindow)
        {
            if (playing || recording) return;
            SaveEditorToCur();
            CheckScript();
            string err; int el;
            var prog = ScriptParser.Parse(ed.Text, store.DefaultHold, out err, out el);
            if (prog == null || errMsg != null)
            {
                if (prog == null) { errMsg = err; errLine = el; gutter.ErrLine = el; gutter.Invalidate(); }
                GoToLine(errLine); System.Media.SystemSounds.Beep.Play();
                Flash("⚠ " + (errLine + 1) + "번째 줄: " + errMsg, RedText, 5000);
                return;
            }
            if (prog.Count == 0) { Flash("스크립트가 비어 있어요", WarnText, 3000); return; }

            IOut o; IntPtr fgTarget = IntPtr.Zero;
            string tname = string.IsNullOrEmpty(store.TargetTitle) ? store.Target : store.TargetTitle;
            if (store.Target != "")
            {
                IntPtr h = FindTargetWindow(store.Target, store.TargetTitle);
                if (h == IntPtr.Zero) { Flash("'" + tname + "' 창을 못 찾았어요. 켜져 있는지 확인하세요.", RedText, 5000); return; }
                var bg = new BgOut(h, tname); bg.Activate(); o = bg;
            }
            else
            {
                o = new FgOut();
                if (fromOurWindow && lastOtherFg != IntPtr.Zero && Native.IsWindow(lastOtherFg)) fgTarget = lastOtherFg;
            }

            playing = true; userStopped = false; finishedOk = false; stopEvt.Reset();
            playingMacro = Cur; playInfinite = Cur.Infinite || Cur.Count <= 0; playCount = Math.Max(1, Cur.Count);
            playRep = 1; playLine = -1; playDesc = o.Describe(); threadStatus = null;
            runImgDir = ImgDir; runImageTol = store.ImageTol;
            bool countdown = fromOurWindow && store.Target == "";
            bool inf = playInfinite; int cnt = playCount;
            playThread = new Thread(() => RunThread(prog, o, countdown, fgTarget, inf, cnt));
            playThread.IsBackground = true;
            playThread.Start();
            UpdateButtons(); Tick();
        }

        bool Sleep(int ms) { return stopEvt.WaitOne(Math.Max(0, ms)); }

        void RunThread(List<Cmd> prog, IOut o, bool countdown, IntPtr fgTarget, bool infinite, int count)
        {
            var heldK = new HashSet<int>(); var heldB = new HashSet<string>();
            Native.timeBeginPeriod(1);
            try
            {
                if (countdown)
                {
                    if (fgTarget != IntPtr.Zero)
                    {
                        threadStatus = "이전에 쓰던 창으로 전환해요…";
                        Native.ForceForeground(fgTarget);
                        if (Sleep(350)) return;
                    }
                    else
                    {
                        for (int i = 3; i > 0; i--)
                        {
                            threadStatus = i + "초 뒤 시작 — 매크로를 쓸 창(게임)을 클릭해 두세요";
                            if (Sleep(1000)) return;
                        }
                    }
                    threadStatus = null;
                }
                for (int r = 1; infinite || r <= count; r++)
                {
                    playRep = r;
                    var sw = Stopwatch.StartNew();
                    int res = Exec(prog, o, heldK, heldB);
                    if (res == R_STOP) return;
                    if (res == R_BREAK || res == R_END) break;
                    if (sw.ElapsedMilliseconds < 2 && Sleep(5)) return;
                }
                finishedOk = true;
            }
            catch (Exception ex) { threadStatus = null; errorFromThread = ex.Message; }
            finally
            {
                foreach (var k in heldK.ToList()) { try { o.Key(k, true); } catch { } }
                foreach (var b in heldB.ToList()) { try { o.Btn(b, true, false, 0, 0); } catch { } }
                Native.timeEndPeriod(1);
                threadStatus = null;
                playing = false; playLine = -1;
                try { BeginInvoke(new Action(OnPlayEnded)); } catch { }
            }
        }

        volatile string errorFromThread;

        int Exec(List<Cmd> cmds, IOut o, HashSet<int> heldK, HashSet<string> heldB)
        {
            foreach (var c in cmds)
            {
                if (stopEvt.WaitOne(0)) return R_STOP;
                playLine = c.Line;
                switch (c.Op)
                {
                    case "press":
                        foreach (var k in c.Keys) { o.Key(k, false); heldK.Add(k); }
                        if (Sleep(c.A)) return R_STOP;
                        for (int i = c.Keys.Length - 1; i >= 0; i--) { o.Key(c.Keys[i], true); heldK.Remove(c.Keys[i]); }
                        break;
                    case "down":
                        foreach (var k in c.Keys) { o.Key(k, false); heldK.Add(k); }
                        break;
                    case "up":
                        for (int i = c.Keys.Length - 1; i >= 0; i--) { o.Key(c.Keys[i], true); heldK.Remove(c.Keys[i]); }
                        break;
                    case "wait":
                        {
                            int ms = c.B > c.A ? rnd.Next(c.A, c.B + 1) : c.A;
                            if (Sleep(ms)) return R_STOP;
                            break;
                        }
                    case "click":
                        o.Btn(c.Btn, false, c.HasPos, c.A, c.B); heldB.Add(c.Btn);
                        if (Sleep(c.C)) return R_STOP;
                        o.Btn(c.Btn, true, c.HasPos, c.A, c.B); heldB.Remove(c.Btn);
                        break;
                    case "mdown": o.Btn(c.Btn, false, c.HasPos, c.A, c.B); heldB.Add(c.Btn); break;
                    case "mup": o.Btn(c.Btn, true, c.HasPos, c.A, c.B); heldB.Remove(c.Btn); break;
                    case "move": o.Move(c.A, c.B); break;
                    case "type": o.Type(c.Text); break;
                    case "break": return R_BREAK;
                    case "stop": return R_END;
                    case "loop":
                        {
                            if (c.Body.Count == 0) break;
                            for (int i = 0; c.Count == 0 || i < c.Count; i++)
                            {
                                var sw = Stopwatch.StartNew();
                                int r = Exec(c.Body, o, heldK, heldB);
                                if (r == R_BREAK) break;
                                if (r != R_OK) return r;
                                if (sw.ElapsedMilliseconds < 1 && Sleep(1)) return R_STOP;
                            }
                            break;
                        }
                    case "if":
                        {
                            bool ok = Check(c, o);
                            if (c.Not) ok = !ok;
                            var body = ok ? c.Body : c.Else;
                            if (body != null)
                            {
                                int r = Exec(body, o, heldK, heldB);
                                if (r != R_OK) return r;
                            }
                            break;
                        }
                    case "waitimg":
                    case "waitcolor":
                        {
                            var sw = Stopwatch.StartNew();
                            while (!Check(c, o))
                            {
                                if (c.Timeout > 0 && sw.ElapsedMilliseconds >= c.Timeout) break;
                                if (Sleep(120)) return R_STOP;
                            }
                            break;
                        }
                    case "clickimg":
                        {
                            int x, y;
                            if (FindImage(c.Name, o, out x, out y))
                            {
                                o.Btn(c.Btn, false, true, x, y); heldB.Add(c.Btn);
                                if (Sleep(40)) return R_STOP;
                                o.Btn(c.Btn, true, true, x, y); heldB.Remove(c.Btn);
                            }
                            break;
                        }
                }
            }
            return R_OK;
        }

        Pix CaptureFor(IOut o)
        {
            Pix p = null;
            if (o.Window != IntPtr.Zero) p = Vision.CaptureWindow(o.Window);
            if (p == null) p = Vision.CaptureScreen(SystemInformation.VirtualScreen);
            return p;
        }

        bool FindImage(string name, IOut o, out int x, out int y)
        {
            x = y = 0;
            var tpl = Vision.Load(Path.Combine(runImgDir, name));
            var hay = CaptureFor(o);
            return Vision.Find(hay, tpl, runImageTol, out x, out y);
        }

        bool Check(Cmd c, IOut o)
        {
            if (c.Cond == "image" || c.Op == "waitimg")
            {
                int x, y; return FindImage(c.Name, o, out x, out y);
            }
            // color
            int px;
            Pix p = o.Window != IntPtr.Zero ? Vision.CaptureWindow(o.Window) : null;
            if (p != null && c.A >= p.OX && c.B >= p.OY && c.A < p.OX + p.W && c.B < p.OY + p.H)
                px = p.D[(c.B - p.OY) * p.W + (c.A - p.OX)];
            else
                px = Vision.CaptureScreen(new Rectangle(c.A, c.B, 1, 1)).D[0];
            return Vision.Near(px, c.Rgb, c.Tol);
        }

        void OnPlayEnded()
        {
            UpdateButtons();
            gutter.PlayLine = -1; gutter.Invalidate();
            string ex = errorFromThread; errorFromThread = null;
            if (ex != null) Flash("⚠ 실행 중 오류: " + ex, RedText, 6000);
            else if (userStopped) Flash("■ 멈췄어요", Muted, 2500);
            else if (finishedOk) Flash("✓ 끝났어요", OkText, 3000);
            else Flash("멈췄어요", Muted, 2500);
            if (pendingStart != null)
            {
                var m = pendingStart; pendingStart = null;
                SelectMacro(m);
                StartPlay(false);
            }
        }
    }
}
