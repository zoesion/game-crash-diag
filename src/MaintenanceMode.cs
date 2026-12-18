using System;
using System.IO;
using System.Text;

// 维护模式：暂停监控 + 释放 PawnIO（给飞智空间站/显卡驱动等替换驱动文件的操作让路）。
public static class MaintenanceMode
{
    public static string PathOf(string root) { return Path.Combine(root, "data", "maintenance.flag"); }
    public static bool IsActive(string root)
    {
        try { return File.Exists(PathOf(root)); } catch { return false; }
    }
    public static void Enter(string root)
    {
        try
        {
            string p = PathOf(root);
            Directory.CreateDirectory(Path.GetDirectoryName(p));
            File.WriteAllText(p, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), new UTF8Encoding(false));
        }
        catch { }
    }
    public static void Exit(string root)
    {
        try { string p = PathOf(root); if (File.Exists(p)) File.Delete(p); } catch { }
    }
}
