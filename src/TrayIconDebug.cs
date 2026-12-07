using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

// Diagnostic dump for the tray toolbar: shows what the enumeration sees so the
// icon lookup can be debugged without guessing.
public static class TrayIconDebug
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

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string cls, string win);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string win);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder name, int max);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int max);

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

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

    private delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumProc cb, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumChildWindows(IntPtr parent, EnumProc cb, IntPtr lParam);

    public static int Dump()
    {
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }

        IntPtr bar = FindWindow("Shell_TrayWnd", null);
        Console.WriteLine("Shell_TrayWnd = " + bar);

        IntPtr tray = bar == IntPtr.Zero ? IntPtr.Zero : FindWindowEx(bar, IntPtr.Zero, "TrayNotifyWnd", null);
        Console.WriteLine("TrayNotifyWnd = " + tray);

        if (tray != IntPtr.Zero)
        {
            Console.WriteLine("children of TrayNotifyWnd:");
            EnumChildWindows(tray, (h, l) =>
            {
                var cls = new StringBuilder(256);
                GetClassName(h, cls, cls.Capacity);
                Console.WriteLine("   " + h + "  class=" + cls + "  visible=" + IsWindowVisible(h));
                return true;
            }, IntPtr.Zero);
        }

        IntPtr overflow = FindWindow("NotifyIconOverflowWindow", null);
        Console.WriteLine("NotifyIconOverflowWindow = " + overflow);
        if (overflow != IntPtr.Zero)
        {
            EnumChildWindows(overflow, (h, l) =>
            {
                var cls = new StringBuilder(256);
                GetClassName(h, cls, cls.Capacity);
                Console.WriteLine("   overflow child " + h + "  class=" + cls);
                return true;
            }, IntPtr.Zero);
        }

        DumpToolbar(bar);
        DumpToolbar(tray);

        Console.WriteLine("our process windows:");
        uint me = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
        EnumWindows((h, l) =>
        {
            uint pid;
            GetWindowThreadProcessId(h, out pid);
            if (pid == me)
            {
                var cls = new StringBuilder(256);
                GetClassName(h, cls, cls.Capacity);
                var txt = new StringBuilder(128);
                GetWindowText(h, txt, txt.Capacity);
                Console.WriteLine("   " + h + "  class=" + cls + "  text='" + txt + "'  visible=" + IsWindowVisible(h));
            }
            return true;
        }, IntPtr.Zero);

        return 0;
    }

    private static void DumpToolbar(IntPtr parent)
    {
        if (parent == IntPtr.Zero) return;
        IntPtr toolbar = FindWindowEx(parent, IntPtr.Zero, "ToolbarWindow32", null);
        if (toolbar == IntPtr.Zero)
        {
            Console.WriteLine("  (no ToolbarWindow32 under " + parent + ")");
            return;
        }

        int count = SendMessage(toolbar, TB_BUTTONCOUNT, IntPtr.Zero, IntPtr.Zero).ToInt32();
        Console.WriteLine("toolbar " + toolbar + " buttons=" + count);

        uint pid;
        GetWindowThreadProcessId(toolbar, out pid);
        IntPtr proc = OpenProcess(PROCESS_VM_OPERATION | PROCESS_VM_READ | PROCESS_VM_WRITE, false, pid);
        if (proc == IntPtr.Zero) { Console.WriteLine("  OpenProcess failed"); return; }

        IntPtr remote = VirtualAllocEx(proc, IntPtr.Zero, (IntPtr)256, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
        if (remote == IntPtr.Zero) { Console.WriteLine("  VirtualAllocEx failed"); CloseHandle(proc); return; }

        try
        {
            int buttonSize = IntPtr.Size == 8 ? 32 : 20;
            int dataOffset = IntPtr.Size == 8 ? 16 : 12;
            for (int i = 0; i < count && i < 30; i++)
            {
                IntPtr ok = SendMessage(toolbar, TB_GETBUTTON, (IntPtr)i, remote);
                if (ok == IntPtr.Zero) { Console.WriteLine("  [" + i + "] TB_GETBUTTON failed"); continue; }
                byte[] btn = new byte[buttonSize];
                IntPtr read;
                if (!ReadProcessMemory(proc, remote, btn, (IntPtr)buttonSize, out read)) { Console.WriteLine("  [" + i + "] read button failed"); continue; }
                long dwData = IntPtr.Size == 8 ? BitConverter.ToInt64(btn, dataOffset) : BitConverter.ToInt32(btn, dataOffset);
                long iString = IntPtr.Size == 8 ? BitConverter.ToInt64(btn, 24) : BitConverter.ToInt32(btn, 16);
                long idCommand = BitConverter.ToInt32(btn, 4);

                string hwndText = "?";
                if (dwData != 0)
                {
                    byte[] td = new byte[64];
                    if (ReadProcessMemory(proc, new IntPtr(dwData), td, (IntPtr)64, out read))
                    {
                        long hwnd = IntPtr.Size == 8 ? BitConverter.ToInt64(td, 0) : BitConverter.ToInt32(td, 0);
                        long uID = BitConverter.ToInt32(td, IntPtr.Size);
                        hwndText = "hwnd=" + hwnd + " uID=" + uID;
                    }
                }
                Console.WriteLine("  [" + i + "] id=" + idCommand + " dwData=" + dwData + " iString=" + iString + "  " + hwndText);
            }
        }
        finally
        {
            VirtualFreeEx(proc, remote, IntPtr.Zero, MEM_RELEASE);
            CloseHandle(proc);
        }
    }
}
