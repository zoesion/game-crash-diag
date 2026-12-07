using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

// Finds the exact screen rectangle of OUR tray icon.
//
// The tray is a toolbar owned by explorer.exe, so the button rectangles live in
// another process. The classic approach is used here: allocate a small buffer in
// explorer, ask the toolbar for TBBUTTON records, read each button's dwData
// (a TRAYDATA struct) to get the owning window handle, and compare that handle
// with the windows owned by this process. When a match is found TB_GETITEMRECT
// gives the position inside the toolbar, which is then mapped to the screen.
//
// Everything is best effort: if any step fails the caller gets Rectangle.Empty and
// should simply not show the popup (better than popping over the whole taskbar).
public static class TrayIconLocator
{
    private const uint PROCESS_VM_OPERATION = 0x0008;
    private const uint PROCESS_VM_READ = 0x0010;
    private const uint PROCESS_VM_WRITE = 0x0020;
    private const uint MEM_COMMIT = 0x1000;
    private const uint MEM_RESERVE = 0x2000;
    private const uint MEM_RELEASE = 0x8000;
    private const uint PAGE_READWRITE = 0x04;

    private const int TB_BUTTONCOUNT = 0x0418;
    private const int TB_GETBUTTON = 0x0417;
    private const int TB_GETITEMRECT = 0x041D;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string cls, string win);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string win);

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

    [DllImport("user32.dll")]
    private static extern bool ClientToScreen(IntPtr hWnd, ref POINT pt);

    [DllImport("kernel32.dll")]
    private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll")]
    private static extern IntPtr VirtualAllocEx(IntPtr proc, IntPtr addr, IntPtr size, uint type, uint protect);

    [DllImport("kernel32.dll")]
    private static extern bool VirtualFreeEx(IntPtr proc, IntPtr addr, IntPtr size, uint type);

    [DllImport("kernel32.dll")]
    private static extern bool ReadProcessMemory(IntPtr proc, IntPtr addr, byte[] buffer, IntPtr size, out IntPtr read);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    private delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumProc cb, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder name, int max);

    /// <summary>Screen rectangle of our own tray icon, or Rectangle.Empty when it cannot be located.</summary>
    public static System.Drawing.Rectangle Find(IntPtr ownerWindow)
    {
        try
        {
            IntPtr bar = FindWindow("Shell_TrayWnd", null);
            if (bar == IntPtr.Zero) return System.Drawing.Rectangle.Empty;

            IntPtr tray = FindWindowEx(bar, IntPtr.Zero, "TrayNotifyWnd", null);
            if (tray == IntPtr.Zero) return System.Drawing.Rectangle.Empty;

            IntPtr toolbar = FindWindowEx(tray, IntPtr.Zero, "ToolbarWindow32", null);
            if (toolbar == IntPtr.Zero)
            {
                // 图标可能被折叠进"显示隐藏的图标"面板
                IntPtr overflow = FindWindow("NotifyIconOverflowWindow", null);
                if (overflow != IntPtr.Zero)
                    toolbar = FindWindowEx(overflow, IntPtr.Zero, "ToolbarWindow32", null);
            }
            if (toolbar == IntPtr.Zero) return System.Drawing.Rectangle.Empty;

            uint pid;
            GetWindowThreadProcessId(toolbar, out pid);
            if (pid == 0) return System.Drawing.Rectangle.Empty;

            IntPtr proc = OpenProcess(PROCESS_VM_OPERATION | PROCESS_VM_READ | PROCESS_VM_WRITE, false, pid);
            if (proc == IntPtr.Zero) return System.Drawing.Rectangle.Empty;

            IntPtr remote = VirtualAllocEx(proc, IntPtr.Zero, (IntPtr)128, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
            if (remote == IntPtr.Zero) { CloseHandle(proc); return System.Drawing.Rectangle.Empty; }

            try
            {
                HashSet<IntPtr> ours = OurHiddenWindows();
                int count = SendMessage(toolbar, TB_BUTTONCOUNT, IntPtr.Zero, IntPtr.Zero).ToInt32();
                int buttonSize = IntPtr.Size == 8 ? 32 : 20;
                int dataOffset = IntPtr.Size == 8 ? 16 : 12;   // dwData inside TBBUTTON

                for (int i = 0; i < count; i++)
                {
                    IntPtr ok = SendMessage(toolbar, TB_GETBUTTON, (IntPtr)i, remote);
                    if (ok == IntPtr.Zero) continue;

                    byte[] btn = new byte[buttonSize];
                    IntPtr read;
                    if (!ReadProcessMemory(proc, remote, btn, (IntPtr)buttonSize, out read)) continue;

                    long dwData = IntPtr.Size == 8
                        ? BitConverter.ToInt64(btn, dataOffset)
                        : BitConverter.ToInt32(btn, dataOffset);
                    if (dwData == 0) continue;

                    // TRAYDATA 的第一个字段是拥有该图标的窗口句柄
                    byte[] traydata = new byte[IntPtr.Size];
                    if (!ReadProcessMemory(proc, new IntPtr(dwData), traydata, (IntPtr)IntPtr.Size, out read)) continue;

                    IntPtr iconWindow = IntPtr.Size == 8
                        ? new IntPtr(BitConverter.ToInt64(traydata, 0))
                        : new IntPtr(BitConverter.ToInt32(traydata, 0));

                    if (!ours.Contains(iconWindow) && iconWindow != ownerWindow) continue;

                    if (SendMessage(toolbar, TB_GETITEMRECT, (IntPtr)i, remote) == IntPtr.Zero) continue;
                    byte[] rectBytes = new byte[16];
                    if (!ReadProcessMemory(proc, remote, rectBytes, (IntPtr)16, out read)) continue;
                    int left = BitConverter.ToInt32(rectBytes, 0);
                    int top = BitConverter.ToInt32(rectBytes, 4);
                    int right = BitConverter.ToInt32(rectBytes, 8);
                    int bottom = BitConverter.ToInt32(rectBytes, 12);

                    POINT origin = new POINT();
                    origin.X = left;
                    origin.Y = top;
                    if (!ClientToScreen(toolbar, ref origin)) continue;

                    return new System.Drawing.Rectangle(origin.X, origin.Y, right - left, bottom - top);
                }
            }
            finally
            {
                VirtualFreeEx(proc, remote, IntPtr.Zero, MEM_RELEASE);
                CloseHandle(proc);
            }
        }
        catch { }
        return System.Drawing.Rectangle.Empty;
    }

    /// <summary>Hidden windows owned by this process (NotifyIcon keeps one as its message window).</summary>
    private static HashSet<IntPtr> OurHiddenWindows()
    {
        var set = new HashSet<IntPtr>();
        try
        {
            uint me = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
            var sb = new StringBuilder(256);
            EnumWindows((h, l) =>
            {
                uint pid;
                GetWindowThreadProcessId(h, out pid);
                if (pid != me) return true;
                sb.Length = 0;
                GetClassName(h, sb, sb.Capacity);
                string cls = sb.ToString();
                if (cls.StartsWith("WindowsForms10", StringComparison.Ordinal) ||
                    cls.StartsWith("HwndWrapper", StringComparison.Ordinal))
                    set.Add(h);
                return true;
            }, IntPtr.Zero);
        }
        catch { }
        return set;
    }

    /// <summary>Taskbar rectangle, used to sanity check the icon position.</summary>
    public static System.Drawing.Rectangle Taskbar()
    {
        try
        {
            IntPtr bar = FindWindow("Shell_TrayWnd", null);
            if (bar == IntPtr.Zero) return System.Drawing.Rectangle.Empty;
            RECT r;
            if (GetWindowRect(bar, out r))
                return new System.Drawing.Rectangle(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
        }
        catch { }
        return System.Drawing.Rectangle.Empty;
    }
}
