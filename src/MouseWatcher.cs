using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace PromptEnhancer
{
    /// <summary>
    /// Watches the mouse system-wide on its own thread. It notes when a click gesture looked like a text
    /// selection (drag, double-click or shift-click over text) and reports right-clicks.
    /// It never blocks or changes a click, and it does not watch the keyboard.
    /// </summary>
    internal sealed class MouseWatcher
    {
        public event Action<Native.POINT> RightDown;
        /// <summary>Position, whether a selection gesture came before it, whether the pointer is over text.</summary>
        public event Action<Native.POINT, bool, bool> RightUp;
        public event Action ChipClicked;
        public event Action DismissChip;

        private readonly uint ownPid = (uint)Process.GetCurrentProcess().Id;
        private readonly object chipLock = new object();
        private bool chipVisible;
        private Native.RECT chipRect;

        private Native.HookProc proc; // field keeps the delegate alive for the native side
        private IntPtr hook;

        private Native.POINT leftDown, rightDown;
        private uint leftDownTime;
        private bool leftOnText, leftDouble, leftOnChip;
        private bool selectionLikely;
        private IntPtr selectionWindow;

        public void Start()
        {
            var t = new Thread(Run);
            t.IsBackground = true;
            t.Name = "MouseWatcher";
            t.Priority = ThreadPriority.AboveNormal;
            t.Start();
        }

        public void SetChip(bool visible, Native.RECT rect)
        {
            lock (chipLock) { chipVisible = visible; chipRect = rect; }
        }

        private void Run()
        {
            proc = OnMouse;
            hook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, proc, Native.GetModuleHandle(null), 0);
            if (hook == IntPtr.Zero) { Log.Write("Mouse hook failed: " + Marshal.GetLastWin32Error()); return; }
            Native.MSG msg;
            while (Native.GetMessage(out msg, IntPtr.Zero, 0, 0) > 0) Native.DispatchMessage(ref msg);
            Native.UnhookWindowsHookEx(hook);
        }

        private IntPtr OnMouse(int code, IntPtr wParam, IntPtr lParam)
        {
            int msg = wParam.ToInt32();
            if (code >= 0 && msg != 0x200)
            {
                try { Handle(msg, (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.MSLLHOOKSTRUCT))); }
                catch (Exception ex) { Log.Write("Mouse: " + ex.Message); }
            }
            return Native.CallNextHookEx(hook, code, wParam, lParam);
        }

        private void Handle(int msg, Native.MSLLHOOKSTRUCT m)
        {
            switch (msg)
            {
                case Native.WM_LBUTTONDOWN:
                    bool visible, inside;
                    lock (chipLock) { visible = chipVisible; inside = visible && Contains(chipRect, m.pt); }
                    leftOnChip = inside;
                    if (inside) { Raise(ChipClicked); return; }
                    if (visible) Raise(DismissChip);
                    leftDouble = m.time - leftDownTime <= Native.GetDoubleClickTime() && Near(m.pt, leftDown, 4);
                    leftDown = m.pt;
                    leftDownTime = m.time;
                    leftOnText = Native.IsIBeamCursor();
                    break;

                case Native.WM_LBUTTONUP:
                    if (leftOnChip) { leftOnChip = false; return; }
                    bool gesture = leftDouble || !Near(m.pt, leftDown, 4) || Native.KeyDown(Native.VK_SHIFT);
                    selectionLikely = gesture && (leftOnText || Native.IsIBeamCursor());
                    selectionWindow = selectionLikely ? Native.RootAt(leftDown) : IntPtr.Zero;
                    break;

                case Native.WM_RBUTTONDOWN:
                    Raise(DismissChip);
                    rightDown = m.pt;
                    if (!IsOwn(m.pt) && RightDown != null) RightDown(m.pt);
                    break;

                case Native.WM_RBUTTONUP:
                    if (!Near(m.pt, rightDown, 10) || IsOwn(m.pt)) return;
                    bool likely = selectionLikely && Native.RootAt(m.pt) == selectionWindow;
                    if (RightUp != null) RightUp(m.pt, likely, Native.IsIBeamCursor());
                    break;

                case Native.WM_MBUTTONDOWN:
                case Native.WM_MOUSEWHEEL:
                    lock (chipLock) { visible = chipVisible; }
                    if (visible) Raise(DismissChip);
                    break;
            }
        }

        private bool IsOwn(Native.POINT pt) { return Native.ProcessOf(Native.WindowFromPoint(pt)) == ownPid; }
        private static void Raise(Action a) { if (a != null) a(); }
        private static bool Contains(Native.RECT r, Native.POINT p) { return p.X >= r.Left && p.X < r.Right && p.Y >= r.Top && p.Y < r.Bottom; }
        private static bool Near(Native.POINT a, Native.POINT b, int d) { return Math.Abs(a.X - b.X) <= d && Math.Abs(a.Y - b.Y) <= d; }
    }
}
