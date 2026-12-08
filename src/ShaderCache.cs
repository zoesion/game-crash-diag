using System;
using System.Collections.Generic;
using System.IO;

// 着色器缓存：换画质后旧的 PSO/编译结果失效，游戏会重新编译一大批着色器，
// 这个过程中驱动最容易卡住（表现为 nvlddmkm id 153 → 游戏 DEVICE_HUNG）。
// 这里只做两件事：统计大小、清空内容。不碰用户文件。
public static class ShaderCache
{
    private sealed class Entry
    {
        public string Name;
        public string Path;
        public long Bytes;
        public int Files;
    }

    private static List<Entry> Collect()
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var list = new List<Entry>();
        Add(list, I18n.L("NVIDIA DX 着色器缓存", "NVIDIA DX shader cache"), Path.Combine(local, "NVIDIA", "DXCache"));
        Add(list, I18n.L("NVIDIA OpenGL 缓存", "NVIDIA OpenGL cache"), Path.Combine(local, "NVIDIA", "GLCache"));
        Add(list, I18n.L("DirectX 着色器缓存", "DirectX shader cache"), Path.Combine(local, "D3DSCache"));
        Add(list, I18n.L("战地 6 缓存", "Battlefield 6 cache"), Path.Combine(local, "Battlefield 6", "cache"));
        return list;
    }

    private static void Add(List<Entry> list, string name, string path)
    {
        try
        {
            var e = new Entry { Name = name, Path = path };
            if (!Directory.Exists(path)) { list.Add(e); return; }
            foreach (string f in Directory.GetFiles(path, "*", SearchOption.AllDirectories))
            {
                try { e.Bytes += new FileInfo(f).Length; e.Files++; } catch { }
            }
            list.Add(e);
        }
        catch { }
    }

    /// <summary>返回一段可读的现状说明。</summary>
    public static string Describe()
    {
        var sb = new System.Text.StringBuilder();
        long total = 0;
        foreach (Entry e in Collect())
        {
            total += e.Bytes;
            sb.AppendLine("· " + e.Name + " : " +
                (e.Files == 0 ? I18n.L("不存在", "not present")
                              : string.Format(I18n.L("{0} 个文件 / {1:0.0} MB", "{0} files / {1:0.0} MB"), e.Files, e.Bytes / 1048576.0)));
        }
        sb.AppendLine();
        sb.AppendLine(string.Format(I18n.L("合计 {0:0.0} MB。清空后第一次进游戏会重新编译着色器，前几分钟可能更卡，属正常。",
            "{0:0.0} MB total. The first launch after clearing recompiles shaders, so expect stutter for a few minutes."),
            total / 1048576.0));
        return sb.ToString();
    }

    /// <summary>清空缓存内容（保留目录本身），返回释放的字节数。</summary>
    public static long Clear(out int failed)
    {
        long freed = 0;
        failed = 0;
        foreach (Entry e in Collect())
        {
            if (!Directory.Exists(e.Path)) continue;
            try
            {
                foreach (string f in Directory.GetFiles(e.Path, "*", SearchOption.AllDirectories))
                {
                    try { long len = new FileInfo(f).Length; File.Delete(f); freed += len; }
                    catch { failed++; }
                }
                foreach (string d in Directory.GetDirectories(e.Path, "*", SearchOption.AllDirectories))
                {
                    try { Directory.Delete(d, false); } catch { }
                }
            }
            catch { failed++; }
        }
        return freed;
    }
}
