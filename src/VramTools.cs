using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

// 显存排查：找出谁占了显存，并尽量"一键释放"。
// 说明：Windows/NVIDIA 没有"强制释放别的进程显存"的接口，
// 能安全做的只有：① 让 ComfyUI 卸载模型（官方 /free）② 关掉壁纸类程序 ③ 提示用户手动关。
public static class VramTools
{
    public sealed class Consumer
    {
        public int Pid;
        public string Name = "";
        public long Mb;
    }

    /// <summary>按进程汇总显存占用（来自 GPU Process Memory 性能计数器）。</summary>
    public static List<Consumer> Top(int count)
    {
        var list = new List<Consumer>();
        try
        {
            var cat = new PerformanceCounterCategory("GPU Process Memory");
            var sums = new Dictionary<int, long>();
            foreach (string inst in cat.GetInstanceNames())
            {
                Match m = Regex.Match(inst, @"pid_(\d+)");
                if (!m.Success) continue;
                int pid;
                if (!int.TryParse(m.Groups[1].Value, out pid)) continue;
                try
                {
                    using (var pc = new PerformanceCounter("GPU Process Memory", "Local Usage", inst, true))
                    {
                        float v = pc.NextValue();
                        long bytes = (long)v;
                        if (bytes <= 0) continue;
                        long have;
                        sums.TryGetValue(pid, out have);
                        sums[pid] = have + bytes;
                    }
                }
                catch { }
            }
            foreach (var kv in sums)
            {
                if (kv.Key == Process.GetCurrentProcess().Id) continue;
                string name = "pid " + kv.Key;
                try { name = Process.GetProcessById(kv.Key).ProcessName; } catch { }
                list.Add(new Consumer { Pid = kv.Key, Name = name, Mb = kv.Value / (1024 * 1024) });
            }
            list.Sort(delegate (Consumer a, Consumer b) { return b.Mb.CompareTo(a.Mb); });
        }
        catch { }
        if (list.Count > count) list.RemoveRange(count, list.Count - count);
        return list;
    }

    /// <summary>让本机 ComfyUI 卸载模型并释放显存（不杀进程、不丢工作流）。</summary>
    public static bool TryFreeComfyUi(out string message)
    {
        message = "";
        try
        {
            var req = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:8188/free");
            req.Method = "POST";
            req.ContentType = "application/json";
            req.Timeout = 3000;
            byte[] body = Encoding.UTF8.GetBytes("{\"unload_models\":true,\"free_memory\":true}");
            req.ContentLength = body.Length;
            using (Stream s = req.GetRequestStream()) s.Write(body, 0, body.Length);
            using (var resp = (HttpWebResponse)req.GetResponse())
            {
                message = "ComfyUI " + (int)resp.StatusCode;
                return (int)resp.StatusCode >= 200 && (int)resp.StatusCode < 300;
            }
        }
        catch (Exception ex)
        {
            message = ex.Message;
            return false;
        }
    }

    /// <summary>关掉已知的壁纸/装饰类 GPU 程序，返回实际关掉的进程名。</summary>
    public static List<string> StopWallpaperApps()
    {
        var closed = new List<string>();
        string[] names = { "wallpaper64", "wallpaper32", "Rainmeter", "TranslucentTB" };
        foreach (string n in names)
        {
            try
            {
                foreach (Process p in Process.GetProcessesByName(n))
                {
                    try { p.Kill(); p.WaitForExit(1500); closed.Add(n); } catch { }
                }
            }
            catch { }
        }
        return closed;
    }
}
