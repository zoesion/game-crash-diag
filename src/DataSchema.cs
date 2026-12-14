using System;
using System.Globalization;
using System.IO;
using System.Text;

// 数据格式版本：data\schema.txt 记录当前数据结构版本。
// 以后改 profile.csv / markers.csv / mitigation.ini 的字段时，把 Current +1，并在 Migrate 里补迁移逻辑。
public static class DataSchema
{
    public const int Current = 4;

    public static string Warning = "";

    public static string PathOf(string root) { return Path.Combine(root, "data", "schema.txt"); }

    public static int ReadVersion(string root)
    {
        try
        {
            string p = PathOf(root);
            if (!File.Exists(p)) return 0;
            foreach (string raw in File.ReadAllLines(p, Encoding.UTF8))
            {
                string line = raw.Trim();
                if (line.StartsWith("schema=", StringComparison.OrdinalIgnoreCase))
                {
                    int v;
                    if (int.TryParse(line.Substring(7).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) return v;
                }
            }
        }
        catch { }
        return 0;
    }

    /// <summary>启动时调用：缺文件就创建，旧版本就迁移，新版本则记警告。</summary>
    public static void Ensure(string root)
    {
        Warning = "";
        try
        {
            int v = ReadVersion(root);
            if (v > Current)
            {
                Warning = "data schema v" + v + " is newer than this build (v" + Current + ")";
                return;
            }
            if (v < Current)
            {
                Migrate(root, v, Current);
            }
            WriteFile(root, Current);
        }
        catch (Exception ex)
        {
            Warning = "schema check failed: " + ex.Message;
        }
    }

    private static void Migrate(string root, int from, int to)
    {
        // v2：profile.csv 的数字故障列与 mitigation.ini；v3：profile.csv 追加驱动/档位/功耗墙/频率峰值；
        // v4：profile.csv 追加温度 p95/p99 与超阈值秒数。
        // 旧数据无需改写 —— 读取端都有默认值，这里只记录一次。
        try
        {
            if (from > 0)
            {
                File.AppendAllText(Path.Combine(root, "data", "session.log"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  schema migrated " + from + " -> " + to + Environment.NewLine,
                    new UTF8Encoding(false));
            }
        }
        catch { }
    }

    private static void WriteFile(string root, int version)
    {
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "data"));
            var sb = new StringBuilder();
            sb.AppendLine("# 数据结构版本；程序升级时用它判断需不需要迁移");
            sb.AppendLine("schema=" + version);
            sb.AppendLine("updated=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            File.WriteAllText(PathOf(root), sb.ToString(), new UTF8Encoding(false));
        }
        catch { }
    }
}
