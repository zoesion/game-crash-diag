using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

// 无界面的自检：只测纯逻辑（CSV 解析、时间戳兼容），不依赖显卡/游戏。
// 用法：GameCrashDiag.exe -SelfTest   退出码 = 失败项数量
internal static class SelfTests
{
    private static int _fail;

    private static void Check(string name, bool ok, string detail = "")
    {
        Console.WriteLine((ok ? "PASS  " : "FAIL  ") + name + (ok || detail.Length == 0 ? "" : "  -> " + detail));
        if (!ok) _fail++;
    }

    public static int Run(string root)
    {
        string tmp = Path.Combine(Path.GetTempPath(), "gcd-selftest-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(tmp, "data"));
            TestSessionBook(tmp);
            TestSampleTicks(tmp);
        }
        catch (Exception ex)
        {
            _fail++;
            Console.WriteLine("FAIL  selftest crashed: " + ex.Message);
        }
        finally
        {
            try { Directory.Delete(tmp, true); } catch { }
        }
        Console.WriteLine("自检: " + (_fail == 0 ? "全部通过" : _fail + " 项失败"));
        return _fail;
    }

    private static void TestSessionBook(string root)
    {
        string path = SessionBook.PathOf(root);
        File.WriteAllText(path,
            "# time,game,cap,pl1,pl2,cpuAvg,cpuMax,gpuAvg,gpuMax,faults,crash,minutes,driver,profile,powerwall,clock" +
            Environment.NewLine +
            "2026-12-01 10:00,bf6,1700,50,70,70.0,80.0,60.0,62.0,0,0,30.0" + Environment.NewLine +
            "2026-12-02 11:00,bf6,1650,45,60,68.0,78.0,58.0,61.0,2,1,45.5,610.88,L0 / 1700MHz / PL50-70W,27,1927" +
            Environment.NewLine, new UTF8Encoding(false));

        var rows = SessionBook.Read(root);
        Check("SessionBook 读 2 行", rows.Count == 2, "count=" + rows.Count);
        if (rows.Count == 2)
        {
            Check("旧 12 列行可解析", rows[0].GpuCap == 1700 && rows[0].Minutes == 30.0,
                  rows[0].GpuCap + "/" + rows[0].Minutes);
            Check("新 16 列驱动与档位", rows[1].Driver == "610.88" && rows[1].Profile.Contains("1700MHz"),
                  rows[1].Driver + " | " + rows[1].Profile);
            Check("崩溃/功耗墙/频率峰值", rows[1].Crash && rows[1].PowerWallPct == 27 && rows[1].ClockMax == 1927,
                  rows[1].Crash + "/" + rows[1].PowerWallPct + "/" + rows[1].ClockMax);
        }

        SessionBook.Append(root, "bf6", new DateTime(2026, 12, 3, 12, 0, 0), 12.5,
                           1700, 50, 70, 66, 75, 57, 60, 0, false, "611.00", "L1 / 1650MHz / PL45-60W", 12.5, 1890);
        var after = SessionBook.Read(root);
        Check("Append 后变 3 行", after.Count == 3, "count=" + after.Count);
        if (after.Count == 3)
        {
            var r = after[2];
            Check("Append 字段完整", r.Game == "bf6" && r.GpuCap == 1700 && r.Driver == "611.00" &&
                  r.Profile.Contains("1650MHz") && r.ClockMax == 1890,
                  r.Game + "/" + r.GpuCap + "/" + r.Driver + "/" + r.Profile);
        }
    }

    private static void TestSampleTicks(string root)
    {
        string path = Path.Combine(root, "data", "nvml-sample.txt");
        string fields = "|34.5|21.0|1695|8001|42|7|1234|16384|P0|1|150.0|RTX 3080 Ti";

        File.WriteAllText(path, DateTime.UtcNow.Ticks + fields, new UTF8Encoding(false));
        double t, p, mu, mt, pl; int cs, cm, ug, um; string ps, name; ulong th;
        bool utcOk = NvmlServer.TryRead(path, 120, out t, out p, out cs, out cm, out ug, out um,
                                        out mu, out mt, out ps, out th, out pl, out name);
        Check("UTC 时间戳可读（Rust sidecar）", utcOk && cs == 1695 && name.Contains("3080"),
              utcOk + " clock=" + cs + " name=" + name);

        File.WriteAllText(path, DateTime.Now.Ticks + fields, new UTF8Encoding(false));
        bool localOk = NvmlServer.TryRead(path, 120, out t, out p, out cs, out cm, out ug, out um,
                                          out mu, out mt, out ps, out th, out pl, out name);
        Check("本地时间戳可读（旧 sidecar）", localOk && cs == 1695, localOk.ToString());

        File.WriteAllText(path, DateTime.UtcNow.AddMinutes(-10).Ticks + fields, new UTF8Encoding(false));
        bool staleRejected = !NvmlServer.TryRead(path, 30, out t, out p, out cs, out cm, out ug, out um,
                                                 out mu, out mt, out ps, out th, out pl, out name);
        Check("过期采样被拒绝", staleRejected, staleRejected.ToString());
    }
}
