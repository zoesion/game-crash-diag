using System;
using System.Diagnostics;
using System.IO;
using System.Security;
using System.Text;
using Microsoft.Win32;

// 开机自启 / 保活任务的自检与自愈。
// 目标是：即使用户被"启动应用"开关关掉、或任务被删，也能自己发现并（尽量）修回来。
public static class StartupGuard
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string TaskName = "GameCrashDiag-Watchdog";

    /// <summary>启动时调用：注册表启动项缺失就补上（不需要管理员权限）。</summary>
    public static string Ensure(string exe)
    {
        try
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, true))
            {
                if (k == null) return "run key missing";
                object v = k.GetValue("GameCrashDiag");
                string want = "\"" + exe + "\" -Tray";
                if (v == null || !string.Equals(v as string, want, StringComparison.OrdinalIgnoreCase))
                {
                    k.SetValue("GameCrashDiag", want, RegistryValueKind.String);
                    return "run key written";
                }
            }
        }
        catch (Exception ex) { return "run key: " + ex.Message; }
        return "";
    }

    /// <summary>给"关于"窗口用的一段状态文字。</summary>
    public static string StatusText(string exe)
    {
        try
        {
            bool run = false;
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, false))
            {
                if (k != null) run = k.GetValue("GameCrashDiag") != null;
            }
            bool disabled = IsDisabled();
            bool task = TaskExists(out taskLogon);
            string runText = !run ? I18n.L("未设置", "not set")
                            : disabled ? I18n.L("已被系统禁用", "disabled by Windows")
                            : I18n.L("已启用", "enabled");
            string taskText = !task ? I18n.L("不存在", "missing")
                             : taskLogon ? I18n.L("正常（登录即启动）", "ok (starts at logon)")
                             : I18n.L("缺少登录触发器", "no logon trigger");
            return I18n.L("注册表自启: ", "Run key: ") + runText +
                   I18n.L(" · 看护任务: ", " · watchdog: ") + taskText;
        }
        catch (Exception ex) { return ex.Message; }
    }

    private static bool taskLogon;

    private static bool IsDisabled()
    {
        try
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(ApprovedKey, false))
            {
                if (k == null) return false;
                byte[] b = k.GetValue("GameCrashDiag") as byte[];
                return b != null && b.Length > 0 && (b[0] == 3 || b[0] == 9);
            }
        }
        catch { return false; }
    }

    private static bool TaskExists(out bool logonTrigger)
    {
        logonTrigger = false;
        try
        {
            var psi = new ProcessStartInfo("schtasks.exe", "/Query /TN \"" + TaskName + "\" /XML")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using (Process p = Process.Start(psi))
            {
                string xml = p.StandardOutput.ReadToEnd();
                p.WaitForExit(4000);
                if (p.ExitCode != 0) return false;
                logonTrigger = xml.IndexOf("<LogonTrigger>", StringComparison.OrdinalIgnoreCase) >= 0;
                return true;
            }
        }
        catch { return false; }
    }
}
