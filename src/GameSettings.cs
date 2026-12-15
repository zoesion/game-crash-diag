using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

// 读取游戏自己的画质配置（BF6 的 PROFSAVEbf6mp_profile 这类 key value 文件）。
// 目的：崩溃时能说清楚"当时是不是开了 DLSS / 帧生成 / 光追"，而不是只写"未检测到"。
public static class GameSettings
{
    /// <summary>按游戏名推断配置文件位置并读出一段可读摘要；读不到就返回空串。</summary>
    public static string Read(string gameName)
    {
        try
        {
            string lower = (gameName ?? "").ToLowerInvariant();
            if (lower.Contains("bf6") || lower.Contains("battlefield"))
                return ReadBattlefield();
        }
        catch { }
        return "";
    }

    /// <summary>返回该游戏画质配置文件的最后修改时间；读不到就返回 DateTime.MinValue。</summary>
    public static DateTime ModifiedAt(string gameName)
    {
        try
        {
            string lower = (gameName ?? "").ToLowerInvariant();
            if (!(lower.Contains("bf6") || lower.Contains("battlefield"))) return DateTime.MinValue;
            string p = BattlefieldProfilePath();
            return string.IsNullOrEmpty(p) ? DateTime.MinValue : File.GetLastWriteTime(p);
        }
        catch { return DateTime.MinValue; }
    }

    /// <summary>画质指纹：只对解析出的画质字段算 SHA-256（游戏存其它内容不算改画质）。</summary>
    public static string CanonicalKey(string res, string quality, string upscale, string framegen,
                                       string rt, string vsync, string scale)
    {
        return (res ?? "") + "|" + (quality ?? "") + "|" + (upscale ?? "") + "|" +
               (framegen ?? "") + "|" + (rt ?? "") + "|" + (vsync ?? "") + "|" + (scale ?? "");
    }

    public static string HashText(string s)
    {
        try
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes(s ?? ""));
                var hex = new StringBuilder();
                foreach (byte b in h) hex.Append(b.ToString("x2"));
                return hex.ToString();
            }
        }
        catch { return ""; }
    }

    private static string RtText(Dictionary<string, string> snap)
    {
        var parts = new List<string>();
        string v;
        if (snap.TryGetValue("RTOn", out v) && !string.IsNullOrEmpty(v)) parts.Add("on=" + v);
        if (snap.TryGetValue("RT", out v) && !string.IsNullOrEmpty(v)) parts.Add("AO=" + v);
        if (snap.TryGetValue("RTQ", out v) && !string.IsNullOrEmpty(v)) parts.Add("Q=" + v);
        return string.Join("/", parts.ToArray());
    }

    private static string NumText(string s)
    {
        double d;
        if (double.TryParse(s, System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out d))
            return d.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        return s ?? "";
    }

    public static string GraphicsHash(Dictionary<string, string> snap)
    {
        try
        {
            if (snap == null || snap.Count == 0) return "";
            string w, h;
            snap.TryGetValue("W", out w); snap.TryGetValue("H", out h);
            string res = (w ?? "") + "x" + (h ?? "");
            string q, up, fg, vs, sc;
            snap.TryGetValue("Q", out q); snap.TryGetValue("DLSS", out up);
            snap.TryGetValue("FG", out fg); snap.TryGetValue("VSync", out vs);
            snap.TryGetValue("Scale", out sc);
            return HashText(CanonicalKey(res, q, up, fg, RtText(snap), vs, NumText(sc)));
        }
        catch { return ""; }
    }

    /// <summary>画质配置文件的 SHA-256；BF6 优先用画质指纹，游戏自己重写非画质内容时不再误报。</summary>
    public static string ProfileHash(string gameName)
    {
        try
        {
            string lower = (gameName ?? "").ToLowerInvariant();
            if (!(lower.Contains("bf6") || lower.Contains("battlefield"))) return "";
            string p = BattlefieldProfilePath();
            if (string.IsNullOrEmpty(p) || !File.Exists(p)) return "";
            var snap = Snapshot(gameName);
            if (snap.Count > 0)
            {
                string gh = GraphicsHash(snap);
                if (!string.IsNullOrEmpty(gh)) return gh;
            }
            using (var sha = System.Security.Cryptography.SHA256.Create())
            using (var fs = File.OpenRead(p))
            {
                byte[] h = sha.ComputeHash(fs);
                var sb = new StringBuilder();
                foreach (byte b in h) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }
        catch { return ""; }
    }

    public static string BattlefieldProfilePath()
    {
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Battlefield 6");
        if (!Directory.Exists(root)) return "";
        string best = "";
        DateTime bestAt = DateTime.MinValue;
        try
        {
            foreach (string f in Directory.GetFiles(root, "PROFSAVEbf6mp_profile", SearchOption.AllDirectories))
            {
                DateTime t = File.GetLastWriteTime(f);
                if (t > bestAt) { bestAt = t; best = f; }
            }
        }
        catch { }
        return best;
    }

    /// <summary>结构化读取：返回键值（分辨率宽/高/刷新率/画质/光追/DLSS/帧生成…）。解析不了返回空字典。</summary>
    public static Dictionary<string, string> Snapshot(string gameName)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            string lower = (gameName ?? "").ToLowerInvariant();
            if (!(lower.Contains("bf6") || lower.Contains("battlefield"))) return map;
            string p = BattlefieldProfilePath();
            if (string.IsNullOrEmpty(p) || !File.Exists(p)) return map;

            var want = new Dictionary<string, string>(StringComparer.Ordinal);
            want["GstRender.ResolutionWidth"] = "W";
            want["GstRender.ResolutionHeight"] = "H";
            want["GstRender.ResolutionHertz"] = "HzWin";
            want["GstRender.FullscreenRefreshRate"] = "Hz";
            want["GstRender.FullscreenMode"] = "FSMode";
            want["GstRender.FullscreenEnabled"] = "FS";
            want["GstRender.OverallGraphicsQuality"] = "Q";
            want["GstRender.NvidiaUpscalingTechnique"] = "DLSS";
            want["GstRender.FrameGeneration"] = "FG";
            want["GstRender.NVIDIAFrameGenerationEnabled"] = "NFG";
            want["GstRender.RaytracingAmbientOcclusion"] = "RT";
            want["GstRender.RaytracingQuality"] = "RTQ";
            want["GstRender.RayTracingQuality"] = "RTQ";
            want["GstRender.RaytracingEnabled"] = "RTOn";
            want["GstRender.VSyncMode"] = "VSync";
            want["GstRender.ResolutionScale"] = "Scale";
            foreach (string raw in File.ReadLines(p))
            {
                string line = raw.Trim();
                int sp = line.IndexOf(' ');
                if (sp <= 0) continue;
                string key = line.Substring(0, sp);
                string label;
                if (want.TryGetValue(key, out label)) map[label] = line.Substring(sp + 1).Trim();
            }
            string hzf, hzw;
            if (map.TryGetValue("Hz", out hzf) && !string.IsNullOrEmpty(hzf))
            {
                // 全屏刷新率优先：240 而不是 ResolutionHertz 的 60
                if (map.ContainsKey("HzWin")) map.Remove("HzWin");
            }
            else if (map.TryGetValue("HzWin", out hzw))
            {
                map["Hz"] = hzw; map.Remove("HzWin");
            }
        }
        catch { }
        return map;
    }

    private static string ReadBattlefield()
    {
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Battlefield 6");
        if (!Directory.Exists(root)) return "";

        // 设置可能在 settings\steam 或 settings1\steam，取最近修改的那份
        string best = "";
        DateTime bestAt = DateTime.MinValue;
        try
        {
            foreach (string f in Directory.GetFiles(root, "PROFSAVEbf6mp_profile", SearchOption.AllDirectories))
            {
                DateTime t = File.GetLastWriteTime(f);
                if (t > bestAt) { bestAt = t; best = f; }
            }
        }
        catch { }
        if (string.IsNullOrEmpty(best)) return "";

        var want = new Dictionary<string, string>(StringComparer.Ordinal);
        want["GstRender.ResolutionWidth"] = "分辨率宽";
        want["GstRender.ResolutionHeight"] = "分辨率高";
        want["GstRender.ResolutionHertz"] = "刷新率";
        want["GstRender.FullscreenRefreshRate"] = "全屏刷新率";
        want["GstRender.OverallGraphicsQuality"] = "总体画质档";
        want["GstRender.NvidiaUpscalingTechnique"] = "NVIDIA 上采样";
        want["GstRender.NvidiaDLSSModel"] = "DLSS 模型";
        want["GstRender.FrameGeneration"] = "帧生成";
        want["GstRender.NVIDIAFrameGenerationEnabled"] = "NVIDIA 帧生成";
        want["GstRender.NVIDIADynamicFrameGenerationEnabled"] = "动态帧生成";
        want["GstRender.RaytracingAmbientOcclusion"] = "光追 AO";
        want["GstRender.VSyncMode"] = "垂直同步";
        want["GstRender.ResolutionScale"] = "渲染比例";

        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            foreach (string raw in File.ReadLines(best))
            {
                string line = raw.Trim();
                if (line.Length == 0) continue;
                int sp = line.IndexOf(' ');
                if (sp <= 0) continue;
                string key = line.Substring(0, sp);
                string val = line.Substring(sp + 1).Trim();
                string label;
                if (want.TryGetValue(key, out label)) found[label] = val;
            }
        }
        catch { }

        if (found.Count == 0) return "";

        var sb = new StringBuilder();
        sb.AppendLine(I18n.L("  配置文件 : ", "  Config file : ") + best);
        sb.AppendLine(I18n.L("  修改时间 : ", "  Modified    : ") + bestAt.ToString("yyyy-MM-dd HH:mm:ss"));
        string w, h, hz;
        if (found.TryGetValue("分辨率宽", out w) && found.TryGetValue("分辨率高", out h))
        {
            // 全屏刷新率才是实际值；ResolutionHertz 在无边框模式下可能仍是 60
            hz = found.ContainsKey("全屏刷新率") ? found["全屏刷新率"]
               : (found.ContainsKey("刷新率") ? found["刷新率"] : "");
            sb.AppendLine(I18n.L("  分辨率   : ", "  Resolution  : ") + w + " x " + h + (hz.Length > 0 ? " @" + TrimZeros(hz) + "Hz" : ""));
        }
        AppendIf(sb, found, "总体画质档", I18n.L("总体画质", "Overall quality"), null);
        AppendIf(sb, found, "渲染比例", I18n.L("渲染比例", "Render scale"), null);
        AppendIf(sb, found, "NVIDIA 上采样", I18n.L("NVIDIA 上采样", "NVIDIA upscaling"), DescribeUpscale);
        AppendIf(sb, found, "DLSS 模型", I18n.L("DLSS 模型", "DLSS model"), null);
        AppendIf(sb, found, "帧生成", I18n.L("帧生成", "Frame generation"), DescribeSwitch);
        AppendIf(sb, found, "NVIDIA 帧生成", I18n.L("NVIDIA 帧生成", "NVIDIA frame gen"), DescribeSwitch);
        AppendIf(sb, found, "动态帧生成", I18n.L("动态帧生成", "Dynamic frame gen"), DescribeSwitch);
        AppendIf(sb, found, "光追 AO", I18n.L("光追 AO", "RT AO"), DescribeSwitch);
        AppendIf(sb, found, "垂直同步", I18n.L("垂直同步", "VSync"), DescribeSwitch);
        return sb.ToString();
    }

    private static void AppendIf(StringBuilder sb, Dictionary<string, string> found, string key, string label,
                                 Func<string, string> describe)
    {
        string v;
        if (!found.TryGetValue(key, out v)) return;
        sb.AppendLine("  " + label + " : " + (describe != null ? describe(v) : TrimZeros(v)));
    }

    private static string TrimZeros(string v)
    {
        double d;
        if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d))
            return d.ToString("0.##", CultureInfo.InvariantCulture);
        return v;
    }

    private static string DescribeSwitch(string v)
    {
        string s = (v ?? "").Trim();
        if (s == "1") return I18n.L("开 (1)", "On (1)");
        if (s == "0") return I18n.L("关 (0)", "Off (0)");
        return s;
    }

    private static string DescribeUpscale(string v)
    {
        string s = (v ?? "").Trim();
        switch (s)
        {
            case "0": return I18n.L("关 / 原生 (0)", "Off / native (0)");
            case "1": return "DLSS (1)";
            case "2": return "AMD FSR (2)";
            case "3": return "Intel XeSS (3)";
            default: return s;
        }
    }
}
