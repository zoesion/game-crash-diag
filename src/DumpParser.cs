using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

// 解析 Windows 用户态 minidump（.mdmp），取出：异常代码、异常地址、所属模块+偏移。
// 不做栈回溯（没有符号表做了也是错的），但"哪个模块崩的、崩在什么异常"已经足够定位。
public sealed class ModuleInfo
{
    public ulong Base;
    public uint Size;
    public string Name = "";
    public string Version = "";
}

public static class DumpParser
{
    public sealed class Result
    {
        public bool Ok;
        public string Error = "";
        public string ProcessName = "";
        public int ProcessId;
        public uint ExceptionCode;
        public string ExceptionName = "";
        public ulong ExceptionAddress;
        public string Module = "";
        public ulong ModuleOffset;
        public string ModulePath = "";
        public string ModuleVersion = "";
        public List<string> ModuleList = new List<string>();
        public DateTime DumpTime = DateTime.MinValue;
        public long SizeBytes;
        internal List<ModuleInfo> _modules;
    }

    private const uint ExceptionStream = 6;
    private const uint ModuleListStream = 4;
    private const uint MiscInfoStream = 24;

    // ExceptionInformation 里可能出现的地址参数（访问违例的读写地址在 [0]/[1]）
    public static Result Parse(string path)
    {
        var r = new Result();
        try
        {
            var fi = new FileInfo(path);
            if (!fi.Exists) { r.Error = "file not found"; return r; }
            r.SizeBytes = fi.Length;
            LastPath = path;
            r.DumpTime = fi.LastWriteTime;

            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var br = new BinaryReader(fs))
            {
                if (fs.Length < 32) { r.Error = "file too small"; return r; }
                uint sig = br.ReadUInt32();
                if (sig != 0x504D444D) { r.Error = "not a minidump (signature)"; return r; }
                br.ReadUInt32();                       // version
                uint streams = br.ReadUInt32();
                uint dirRva = br.ReadUInt32();
                br.ReadUInt32();                       // checksum
                uint ts = br.ReadUInt32();
                if (ts > 0)
                {
                    try { r.DumpTime = DateTimeOffset.FromUnixTimeSeconds(ts).LocalDateTime; } catch { }
                }
                br.ReadUInt64();                       // flags

                if (dirRva == 0 || dirRva >= fs.Length) { r.Error = "bad stream directory"; return r; }
                var dirs = new Dictionary<uint, KeyValuePair<uint, uint>>();   // type -> (rva, size)
                fs.Seek(dirRva, SeekOrigin.Begin);
                for (uint i = 0; i < streams; i++)
                {
                    if (fs.Position + 12 > fs.Length) break;
                    uint type = br.ReadUInt32();
                    uint size = br.ReadUInt32();
                    uint rva = br.ReadUInt32();
                    if (!dirs.ContainsKey(type)) dirs[type] = new KeyValuePair<uint, uint>(rva, size);
                }

                // 进程名（MiscInfo 里不一定有，先用模块 0 猜）
                if (dirs.ContainsKey(ModuleListStream))
                {
                    ReadModules(fs, br, dirs[ModuleListStream].Key, r);
                }

                if (dirs.ContainsKey(ExceptionStream))
                {
                    long save = fs.Position;
                    fs.Seek(dirs[ExceptionStream].Key, SeekOrigin.Begin);
                    br.ReadUInt32();                   // thread id
                    br.ReadUInt32();                   // alignment
                    r.ExceptionCode = br.ReadUInt32();
                    br.ReadUInt32();                   // flags
                    br.ReadUInt64();                   // nested record
                    r.ExceptionAddress = br.ReadUInt64();
                    uint nparams = br.ReadUInt32();
                    br.ReadUInt32();                   // alignment
                    var info = new ulong[15];
                    for (int i = 0; i < 15; i++) info[i] = br.ReadUInt64();
                    fs.Seek(save, SeekOrigin.Begin);

                    r.ExceptionName = ExceptionNameOf(r.ExceptionCode);
                    Locate(r.ExceptionAddress, r);
                    // 访问违例：参数 0/1 是读写标志与地址，若不在同一模块，补一句
                    if ((r.ExceptionCode == 0xC0000005) && nparams >= 2 && info[1] != 0)
                    {
                        Result tmp = new Result();
                        Locate(info[1], tmp);
                        if (tmp.Module.Length > 0 && tmp.Module != r.Module)
                            r.Error = "fault address in " + ModuleText(tmp);
                    }
                }
                else
                {
                    r.Error = "no exception stream";
                }
            }

            r.Ok = r.ExceptionCode != 0;
            if (r.ExceptionName.Length == 0) r.ExceptionName = "0x" + r.ExceptionCode.ToString("X8");
            return r;
        }
        catch (Exception ex)
        {
            r.Error = ex.Message;
            return r;
        }
    }

    private static string ModuleText(Result x)
    {
        return x.Module + "+0x" + x.ModuleOffset.ToString("X");
    }

    public static string Describe(Result r)
    {
        if (!r.Ok)
            return I18n.L("无法解析该转储：", "Could not parse the dump: ") + r.Error;

        var sb = new StringBuilder();
        sb.AppendLine(I18n.L("转储文件 : ", "Dump file : ") + Path.GetFileName(LastPath));
        sb.AppendLine(I18n.L("文件时间 : ", "File time : ") + r.DumpTime.ToString("yyyy-MM-dd HH:mm:ss"));
        sb.AppendLine(string.Format(I18n.L("文件大小 : {0:0.0} MB", "Size      : {0:0.0} MB"), r.SizeBytes / 1048576.0));
        sb.AppendLine();
        sb.AppendLine(I18n.L("进程     : ", "Process   : ") + (r.ProcessName.Length > 0 ? r.ProcessName : "?"));
        sb.AppendLine(string.Format(I18n.L("异常代码 : 0x{0:X8}  {1}", "Exception : 0x{0:X8}  {1}"), r.ExceptionCode, r.ExceptionName));
        sb.AppendLine(string.Format(I18n.L("异常地址 : 0x{0:X}", "Address   : 0x{0:X}"), r.ExceptionAddress));
        if (r.Module.Length > 0)
            sb.AppendLine(I18n.L("出错模块 : ", "Module    : ") + ModuleText(r));
        else
            sb.AppendLine(I18n.L("出错模块 : ", "Module    : ") + I18n.L("不在已加载模块范围内（可能是 JIT / 已卸载的代码）", "outside every loaded module (JIT or unloaded code)"));

        if (r.ModulePath.Length > 0)
            sb.AppendLine(I18n.L("模块路径 : ", "Module path: ") + r.ModulePath);
        if (r.ModuleVersion.Length > 0)
            sb.AppendLine(I18n.L("模块版本 : ", "Module ver.: ") + r.ModuleVersion);

        if (r.Error.Length > 0)
        {
            sb.AppendLine();
            sb.AppendLine(I18n.L("附注     : ", "Note      : ") + r.Error);
        }

        // 关联错误码表
        var hits = ErrorCodes.Find("0x" + r.ExceptionCode.ToString("X8"));
        if (hits.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine(I18n.L("错误码说明：", "Error code:"));
            var e = hits[0];
            sb.AppendLine("  " + e.Meaning);
            sb.AppendLine(I18n.L("  原因: ", "  Cause: ") + e.Cause);
            sb.AppendLine(I18n.L("  建议: ", "  Advice: ") + e.Advice);
        }

        if (r.ModuleList.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine(I18n.L("已加载模块（前 12 个，共 ", "Loaded modules (first 12 of ") + r.ModuleList.Count + "）：");
            int n = Math.Min(12, r.ModuleList.Count);
            for (int i = 0; i < n; i++) sb.AppendLine("  " + r.ModuleList[i]);
        }
        return sb.ToString();
    }

    public static string LastPath = "";

    private static string ExceptionNameOf(uint code)
    {
        switch (code)
        {
            case 0xC0000005: return "ACCESS_VIOLATION";
            case 0xC0000409: return "STACK_BUFFER_OVERRUN";
            case 0xC0000374: return "HEAP_CORRUPTION";
            case 0xC000001D: return "ILLEGAL_INSTRUCTION";
            case 0xC0000094: return "INTEGER_DIVIDE_BY_ZERO";
            case 0xC00000FD: return "STACK_OVERFLOW";
            case 0xC0000420: return "ASSERTION_FAILURE";
            case 0x80000003: return "BREAKPOINT";
            case 0xE06D7363: return "C++ exception";
            case 0xE0434352: return ".NET exception";
            case 0x887A0006: return "DXGI_ERROR_DEVICE_HUNG (thrown)";
            case 0x887A0005: return "DXGI_ERROR_DEVICE_REMOVED (thrown)";
        }
        return "";
    }

    private static void ReadModules(FileStream fs, BinaryReader br, uint rva, Result r)
    {
        if (rva == 0 || rva >= fs.Length) return;
        long save = fs.Position;
        fs.Seek(rva, SeekOrigin.Begin);
        uint count = br.ReadUInt32();
        var list = new List<ModuleInfo>();
        for (uint i = 0; i < count && i < 2000; i++)
        {
            long here = fs.Position;
            if (here + 108 > fs.Length) break;
            ulong baseAddr = br.ReadUInt64();
            uint size = br.ReadUInt32();
            br.ReadUInt32();                 // checksum
            br.ReadUInt32();                 // timestamp
            uint nameRva = br.ReadUInt32();
            // VersionInfo 在模块记录偏移 24，dwFileVersionMS/LS 在 32/36
            uint ms = 0, ls = 0;
            try { fs.Seek(here + 32, SeekOrigin.Begin); ms = br.ReadUInt32(); ls = br.ReadUInt32(); } catch { }
            fs.Seek(here + 108, SeekOrigin.Begin);
            string name = ReadString(fs, br, nameRva);
            string ver = ms == 0 && ls == 0 ? "" :
                string.Format("{0}.{1}.{2}.{3}", (ms >> 16) & 0xFFFF, ms & 0xFFFF, (ls >> 16) & 0xFFFF, ls & 0xFFFF);
            var info = new ModuleInfo { Base = baseAddr, Size = size, Name = name, Version = ver };
            list.Add(info);
            if (list.Count == 1) r.ProcessName = Path.GetFileNameWithoutExtension(name);
        }
        fs.Seek(save, SeekOrigin.Begin);
        r._modules = list;
        foreach (var m in list) r.ModuleList.Add(Path.GetFileName(m.Name));
    }

    private static string ReadString(FileStream fs, BinaryReader br, uint rva)
    {
        if (rva == 0 || rva >= fs.Length) return "";
        long save = fs.Position;
        fs.Seek(rva, SeekOrigin.Begin);
        uint len = br.ReadUInt32();
        if (len == 0 || len > 4096 || fs.Position + len > fs.Length) { fs.Seek(save, SeekOrigin.Begin); return ""; }
        byte[] buf = br.ReadBytes((int)len);
        fs.Seek(save, SeekOrigin.Begin);
        return Encoding.Unicode.GetString(buf).TrimEnd('\0');
    }

    private static void Locate(ulong addr, Result r)
    {
        if (r._modules == null) return;
        foreach (ModuleInfo m in r._modules)
        {
            if (m.Size == 0) continue;
            if (addr >= m.Base && addr < m.Base + m.Size)
            {
                r.Module = Path.GetFileName(m.Name);
                r.ModulePath = m.Name;
                r.ModuleVersion = m.Version;
                r.ModuleOffset = addr - m.Base;
                return;
            }
        }
    }
}
