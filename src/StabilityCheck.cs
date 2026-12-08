using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using Microsoft.Win32;

// 稳定性检查：把"游戏内驱动重置"相关的可调项读出来，并给出一段可复制的修复命令。
// 只读，不改注册表——改系统设置必须由用户自己以管理员身份执行。
public static class StabilityCheck
{
    private sealed class Item
    {
        public string Name;
        public string Value;
        public string Note;
        public bool Warn;
    }

    public static string BuildReport(out string commands)
    {
        var items = new List<Item>();

        string drv = DriverVersion();
        items.Add(new Item
        {
            Name = I18n.L("显卡驱动", "GPU driver"),
            Value = drv.Length > 0 ? drv : I18n.L("未知", "unknown"),
            Note = drv.StartsWith("621") || drv.StartsWith("32.0.16.2114")
                ? I18n.L("621.x 在本机已伴随多次 id 153 重置，建议换 WHQL 旧分支", "621.x has produced several id-153 resets here - switch to an older WHQL branch")
                : I18n.L("建议用 WHQL 版本，且不要装 GeForce Experience", "Prefer a WHQL build, skip GeForce Experience"),
            Warn = drv.StartsWith("621") || drv.StartsWith("32.0.16.2114")
        });

        int hags = ReadDword(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", -1);
        items.Add(new Item
        {
            Name = I18n.L("硬件加速 GPU 计划", "Hardware-accelerated GPU scheduling"),
            Value = hags == 2 ? I18n.L("开启", "on") : (hags == 1 ? I18n.L("关闭", "off") : I18n.L("未设置", "not set")),
            Note = I18n.L("开启时部分驱动的 TDR 行为更激进，可试着关掉", "Can make TDR handling more aggressive on some drivers - test with it off"),
            Warn = hags == 2
        });

        int mpo = ReadDword(@"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode", -1);
        items.Add(new Item
        {
            Name = "MPO",
            Value = mpo == 5 ? I18n.L("已关闭", "disabled") : (mpo < 0 ? I18n.L("未设置", "not set") : mpo.ToString()),
            Note = I18n.L("MPO 是空闲重置和黑屏的常见原因，建议保持关闭", "A common cause of idle resets and black screens - keep it disabled"),
            Warn = mpo != 5
        });

        int tdr = ReadDword(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "TdrDelay", -1);
        items.Add(new Item
        {
            Name = "TdrDelay",
            Value = tdr < 0 ? I18n.L("默认（2 秒）", "default (2 s)") : tdr + " s",
            Note = I18n.L("放宽到 10 秒可把部分挂起变成卡顿而不是崩溃", "Raising it to 10 s turns some hangs into a stall instead of a crash"),
            Warn = tdr < 10
        });

        var overlays = new List<string>();
        foreach (string name in new[] { "RTSS", "MSIAfterburner", "Discord", "NVIDIA Share", "obs64", "Overwolf", "Medal", "RadeonSoftware" })
        {
            try { if (Process.GetProcessesByName(name).Length > 0) overlays.Add(name); } catch { }
        }
        items.Add(new Item
        {
            Name = I18n.L("覆盖层程序", "Overlay programs"),
            Value = overlays.Count == 0 ? I18n.L("未发现", "none") : string.Join(", ", overlays.ToArray()),
            Note = I18n.L("覆盖层与 DXGI 抢钩子，是游戏内重置的常见诱因", "Overlays hook DXGI and are a common trigger of in-game resets"),
            Warn = overlays.Count > 0
        });

        string mtime = "";
        try
        {
            string prof = GameSettings.BattlefieldProfilePath();
            if (!string.IsNullOrEmpty(prof) && File.Exists(prof))
                mtime = File.GetLastWriteTime(prof).ToString("yyyy-MM-dd HH:mm");
        }
        catch { }
        items.Add(new Item
        {
            Name = I18n.L("战地 6 配置最近修改", "Battlefield config last modified"),
            Value = mtime.Length > 0 ? mtime : I18n.L("未找到", "not found"),
            Note = I18n.L("改画质后请重启游戏，别在对局中改", "Restart the game after changing graphics settings"),
            Warn = false
        });

        var sb = new StringBuilder();
        int warns = 0;
        foreach (Item it in items)
        {
            if (it.Warn) warns++;
            sb.AppendLine((it.Warn ? "⚠ " : "· ") + it.Name + " : " + it.Value);
            sb.AppendLine("    " + it.Note);
        }
        sb.AppendLine();
        sb.AppendLine(string.Format(I18n.L("共 {0} 项需要处理。", "{0} item(s) to address."), warns));

        commands =
            "reg add \"HKLM\\SYSTEM\\CurrentControlSet\\Control\\GraphicsDrivers\" /v TdrDelay /t REG_DWORD /d 10 /f" + Environment.NewLine +
            "reg add \"HKLM\\SYSTEM\\CurrentControlSet\\Control\\GraphicsDrivers\" /v TdrDdiDelay /t REG_DWORD /d 20 /f" + Environment.NewLine +
            "reg add \"HKLM\\SOFTWARE\\Microsoft\\Windows\\Dwm\" /v OverlayTestMode /t REG_DWORD /d 5 /f" + Environment.NewLine +
            "reg add \"HKLM\\SYSTEM\\CurrentControlSet\\Control\\GraphicsDrivers\" /v HwSchMode /t REG_DWORD /d 1 /f" + Environment.NewLine +
            "shutdown /r /t 15";

        return sb.ToString();
    }

    private static int ReadDword(string subKey, string name, int fallback)
    {
        try
        {
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(subKey))
            {
                if (k == null) return fallback;
                object v = k.GetValue(name);
                if (v == null) return fallback;
                return Convert.ToInt32(v, CultureInfo.InvariantCulture);
            }
        }
        catch { return fallback; }
    }

    private static string DriverVersion()
    {
        try
        {
            string exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "nvidia-smi.exe");
            if (!File.Exists(exe)) return "";
            var psi = new ProcessStartInfo(exe, "--query-gpu=driver_version --format=csv,noheader")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                CreateNoWindow = true
            };
            using (Process p = Process.Start(psi))
            {
                string s = p.StandardOutput.ReadToEnd().Trim();
                p.WaitForExit(3000);
                return s;
            }
        }
        catch { return ""; }
    }
}
