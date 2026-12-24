using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Diagnostics;
using System.Text;
using System.Threading;

// 局域网监控页面（v7）：手机/平板/另一台电脑用浏览器看温度。
//
// 用 TcpListener 手写一个极简 HTTP 服务，而不是 HttpListener：
// HttpListener 监听非 localhost 地址需要 URL ACL（要管理员），
// TcpListener 直接绑 0.0.0.0 就行，只会触发一次 Windows 防火墙提示。
//
// 只读、只返回两个东西：
//   GET /      → 一个深色页面，每 2 秒刷新
//   GET /api   → 一行 JSON（和 -Status 的字段一致）
public static class WebPanel
{
    private static string _root = "";
    private static bool _enabled;
    private static int _port = 9876;
    private static int _activePort = 9876;
    private static bool _fixedPort = true;
    private static DateTime _lastRequest = DateTime.MinValue;
    private static Thread _watchdog;   // 默认固定端口，地址可收藏
    private static TcpListener _listener;
    private static Thread _thread;
    private static volatile bool _running;

    private static string IniPath { get { return Path.Combine(_root, "data", "web.ini"); } }

    public static bool Enabled { get { return _enabled; } }
    public static int Port { get { return _port; } }
    public static bool Running { get { return _running; } }
    public static bool Fixed { get { return _fixedPort; } }

    public static void Init(string root)
    {
        _root = root;
        Load();
        _activePort = _port;
        if (_enabled) Start();
        StartWatchdog();     // 绑定失败也要有看门狗，端口释放后自动重试
    }

    public static void Load()
    {
        _enabled = true;      // 首次默认开启（用户主动要的）
        _port = 9876;
        try
        {
            if (File.Exists(IniPath))
            {
                foreach (string raw in File.ReadAllLines(IniPath, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim().ToLowerInvariant();
                    string v = line.Substring(eq + 1).Trim();
                    int n;
                    if (k == "enabled") _enabled = (v == "1");
                    else if (k == "port" && int.TryParse(v, out n)) _port = (n >= 1024 && n <= 65535) ? n : 9876;
                    else if (k == "fixed") _fixedPort = (v == "1");
                }
            }
        }
        catch { }
    }

    public static void Save(bool enabled, int port, bool fixedPort)
    {
        try
        {
            Directory.CreateDirectory(Path.Combine(_root, "data"));
            var sb = new StringBuilder();
            sb.AppendLine("# 局域网监控页面");
            sb.AppendLine("enabled=" + (enabled ? "1" : "0"));
            sb.AppendLine("port=" + port);
            sb.AppendLine("fixed=" + (fixedPort ? "1" : "0"));
            File.WriteAllText(IniPath, sb.ToString(), new UTF8Encoding(false));
            _enabled = enabled;
            _port = port;
            _fixedPort = fixedPort;
        }
        catch { }
    }

    public static void Save(bool enabled, int port)
    {
        Save(enabled, port, _fixedPort);
    }

    public static void Apply(bool enabled, int port, bool fixedPort)
    {
        bool wasRunning = _running;
        Stop();
        Save(enabled, port, fixedPort);
        if (enabled) Start();
        if (wasRunning && !enabled) Log("web panel: stopped");
    }

    public static void Apply(bool enabled, int port)
    {
        Apply(enabled, port, _fixedPort);
    }

    public static string Url()
    {
        try
        {
            foreach (IPAddress ip in Dns.GetHostAddresses(Dns.GetHostName()))
            {
                if (ip.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ip))
                    return "http://" + ip + ":" + _activePort + "/";
            }
        }
        catch { }
        return "http://127.0.0.1:" + _activePort + "/";
    }

    /// <summary>用 netstat 找出占用指定端口的 PID，并返回可读描述。</summary>
    private static string PortOwnerText(int port, out int pid)
    {
        pid = 0;
        try
        {
            var psi = new ProcessStartInfo("netstat", "-ano -p tcp");
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            using (Process p = Process.Start(psi))
            {
                string line;
                while ((line = p.StandardOutput.ReadLine()) != null)
                {
                    if (!line.Contains(":" + port + " ")) continue;
                    if (!line.Contains("LISTENING")) continue;
                    string[] parts = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length < 5) continue;
                    int id;
                    if (!int.TryParse(parts[parts.Length - 1], out id)) continue;
                    pid = id;
                    try
                    {
                        Process owner = Process.GetProcessById(id);
                        return "pid " + id + " (" + owner.ProcessName + ")";
                    }
                    catch { return "pid " + id + " (process not found - ghost socket)"; }
                }
            }
        }
        catch (Exception ex) { return "unknown (" + ex.Message + ")"; }
        return "free";
    }

    /// <summary>如果占用者是同名的旧实例，就直接结束它，好把固定端口抢回来。</summary>
    private static bool ReclaimOwnPort(int port)
    {
        int pid;
        string text = PortOwnerText(port, out pid);
        Log("web panel: port " + port + " owner: " + text);
        if (pid <= 0) return false;
        try
        {
            Process owner = Process.GetProcessById(pid);
            if (owner.Id == Process.GetCurrentProcess().Id) return false;
            if (!string.Equals(owner.ProcessName, Process.GetCurrentProcess().ProcessName,
                               StringComparison.OrdinalIgnoreCase)) return false;
            owner.Kill();
            owner.WaitForExit(2000);
            Log("web panel: killed stale instance pid " + pid + " to reclaim port " + port);
            return true;
        }
        catch { return false; }
    }

    public static void Start()
    {
        if (_running) return;
        StartWatchdog();
        if (_fixedPort)
        {
            // 固定端口：先看看占用者是谁；如果是同名旧实例就结束它
            try { ReclaimOwnPort(_port); } catch { }
            // 若占用者是自己（看门狗重启监听时旧 socket 还没释放完），等它释放，不要急着顺延
            for (int wait = 0; wait < 15; wait++)
            {
                int ownerPid;
                string ownerText = PortOwnerText(_port, out ownerPid);
                if (ownerPid == Process.GetCurrentProcess().Id)
                {
                    if (wait == 0) Log("web panel: port " + _port + " still held by this process, waiting for the old listener to release");
                    Thread.Sleep(200);
                    continue;
                }
                break;
            }
            try
            {
                _listener = new TcpListener(IPAddress.Any, _port);
                _listener.Start();
                _activePort = _port;
                _running = true;
                _thread = new Thread(Loop);
                _thread.IsBackground = true;
                _thread.Name = "web-panel";
                _thread.Start();
                Log("web panel: listening on " + Url() + " (fixed port)");
                StartWatchdog();
                return;
            }
            catch (Exception ex)
            {
                _listener = null;
                _running = false;
                int pid;
                string owner = PortOwnerText(_port, out pid);
                if (pid == Process.GetCurrentProcess().Id)
                {
                    // 自己的旧监听还没释放完：不要顺延到 9877，交给看门狗稍后重试
                    Log("web panel: fixed port " + _port + " still owned by this process (" + ex.Message + "), will retry");
                    return;
                }
                Log("web panel: fixed port " + _port + " unavailable (" + ex.Message + "), owner: " + owner + ", falling back to the next free port");
                // 不再直接放弃：继续走下面的顺延逻辑，保证网页至少能用
            }
        }
        // 端口被旧实例/幽灵连接占住时，自动往后找一个可用端口
        for (int i = 0; i < 6; i++)
        {
            int port = _port + i;
            if (port > 65535) break;
            try
            {
                _listener = new TcpListener(IPAddress.Any, port);
                _listener.Start();
                _activePort = port;
                _running = true;
                _thread = new Thread(Loop);
                _thread.IsBackground = true;
                _thread.Name = "web-panel";
                _thread.Start();
                Log("web panel: listening on " + Url());
                StartWatchdog();
                return;
            }
            catch (Exception ex)
            {
                _listener = null;
                Log("web panel: port " + port + " failed: " + ex.Message);
            }
        }
        _running = false;
        Log("web panel: no free port near " + _port);
    }

    public static void Stop()
    {
        _running = false;
        TcpListener l = _listener;
        _listener = null;
        try { if (l != null) l.Stop(); } catch { }
        Thread t = _thread;
        _thread = null;
        try { if (t != null && t != Thread.CurrentThread) t.Join(1500); } catch { }
    }

    private static void Loop()
    {
        while (_running)
        {
            try
            {
                using (TcpClient client = _listener.AcceptTcpClient())
                {
                    client.ReceiveTimeout = 3000;
                    using (NetworkStream stream = client.GetStream())
                    {
                        string request = ReadRequest(stream);
                        string path = "/";
                        if (request.StartsWith("GET "))
                        {
                            int sp = request.IndexOf(' ', 4);
                            if (sp > 4) path = request.Substring(4, sp - 4);
                        }
                        string query = "";
                        int q = path.IndexOf('?');
                        if (q > 0) { query = path.Substring(q + 1); path = path.Substring(0, q); }
                        int winMin = QueryInt(query, "w", 20);
                        if (winMin != 120) winMin = 20;

                        if (request.StartsWith("OPTIONS "))
                        {
                            WriteResponse(stream, "text/plain; charset=utf-8", "");
                            continue;
                        }
                        if (path == "/health")
                        {
                            WriteResponse(stream, "application/json; charset=utf-8", "{\"ok\":true}");
                            continue;
                        }
                        if (path != "/health") _lastRequest = DateTime.UtcNow;
                        if (path == "/api")
                            WriteResponse(stream, "application/json; charset=utf-8", ApiJson(winMin * 2));
                        else if (path == "/widget.js")
                            WriteResponse(stream, "application/javascript; charset=utf-8", WidgetJs());
                        else if (path == "/crash")
                            WriteResponse(stream, "text/html; charset=utf-8", CrashHtml(QueryValue(query, "f")));
                        else if (path == "/" || path == "/index.html")
                            WriteResponse(stream, "text/html; charset=utf-8", Html(winMin));
                        else
                            WriteResponse(stream, "text/plain; charset=utf-8", "not found");
                    }
                }
            }
            catch { Thread.Sleep(200); }
        }
    }

    /// <summary>看门狗：监听线程死了、或端口无响应时自动重启监听。</summary>
    private static void StartWatchdog()
    {
        if (_watchdog != null) return;
        _watchdog = new Thread(() =>
        {
            int healthFails = 0;
            while (true)
            {
                Thread.Sleep(10000);
                try
                {
                    if (!_enabled) continue;
                    if (!_running) { Log("web panel: watchdog retrying listen"); Start(); continue; }
                    if (_thread == null || !_thread.IsAlive)
                    {
                        Log("web panel: watchdog found dead listener, restarting");
                        _running = false;
                        Start();
                        continue;
                    }
                    // 顺延端口：固定端口空出来后自动回到 9876/8765，保证书签可用
                    if (_activePort != _port && (DateTime.UtcNow - _lastRequest).TotalSeconds > 20)
                    {
                        int opid;
                        string otext = PortOwnerText(_port, out opid);
                        if (opid <= 0)
                        {
                            Log("web panel: preferred port " + _port + " is free again, switching back");
                            Stop();
                            Thread.Sleep(300);
                            Start();
                            continue;
                        }
                    }
                    // 最近 20 秒有正常请求就不打扰
                    if ((DateTime.UtcNow - _lastRequest).TotalSeconds < 20) continue;
                    if (!ProbeHealth())
                    {
                        healthFails++;
                        Log("web panel: health check failed (" + healthFails + "/2)");
                        if (healthFails < 2) continue;   // 一次探活失败可能是 CPU 忙/单连接慢，不立刻拆监听
                        healthFails = 0;
                        Log("web panel: health check failed twice, restarting listener");
                        Stop();
                        Thread.Sleep(500);
                        Start();
                    }
                    else healthFails = 0;
                }
                catch { }
            }
        });
        _watchdog.IsBackground = true;
        _watchdog.Name = "web-watchdog";
        _watchdog.Start();
    }

    /// <summary>本机探活：连得上但 2 秒内没有 200 响应，就认为监听线程卡死。</summary>
    private static bool ProbeHealth()
    {
        try
        {
            using (var c = new TcpClient())
            {
                IAsyncResult ar = c.BeginConnect(IPAddress.Loopback, _activePort, null, null);
                if (!ar.AsyncWaitHandle.WaitOne(2000)) return false;
                c.EndConnect(ar);
                c.ReceiveTimeout = 2000;
                using (NetworkStream s = c.GetStream())
                {
                    byte[] req = Encoding.ASCII.GetBytes("GET /health HTTP/1.1\r\nHost: 127.0.0.1\r\nConnection: close\r\n\r\n");
                    s.Write(req, 0, req.Length);
                    var buf = new byte[256];
                    int n = s.Read(buf, 0, buf.Length);
                    if (n <= 0) return false;
                    return Encoding.ASCII.GetString(buf, 0, n).Contains("200");
                }
            }
        }
        catch { return false; }
    }

    private static string ReadRequest(NetworkStream stream)
    {
        var sb = new StringBuilder();
        var buf = new byte[2048];
        int total = 0;
        while (total < 4096)
        {
            int n = stream.Read(buf, 0, buf.Length);
            if (n <= 0) break;
            sb.Append(Encoding.ASCII.GetString(buf, 0, n));
            total += n;
            if (sb.ToString().IndexOf("\r\n\r\n") >= 0) break;
        }
        return sb.ToString();
    }

    private static void WriteResponse(NetworkStream stream, string contentType, string body)
    {
        byte[] payload = Encoding.UTF8.GetBytes(body ?? "");
        string header = "HTTP/1.1 200 OK\r\nContent-Type: " + contentType +
                        "\r\nContent-Length: " + payload.Length +
                        "\r\nAccess-Control-Allow-Origin: *" +
                        "\r\nAccess-Control-Allow-Methods: GET, OPTIONS" +
                        "\r\nAccess-Control-Allow-Headers: *" +
                        "\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n";
        byte[] head = Encoding.ASCII.GetBytes(header);
        stream.Write(head, 0, head.Length);
        stream.Write(payload, 0, payload.Length);
        stream.Flush();
    }

    private static string QueryValue(string query, string key)
    {
        if (string.IsNullOrEmpty(query)) return "";
        foreach (string part in query.Split('&'))
        {
            int eq = part.IndexOf('=');
            if (eq <= 0) continue;
            if (part.Substring(0, eq) == key) return Uri.UnescapeDataString(part.Substring(eq + 1));
        }
        return "";
    }

    private static int QueryInt(string query, string key, int fallback)
    {
        int v;
        return int.TryParse(QueryValue(query, key), out v) ? v : fallback;
    }

    /// <summary>把某一份报告渲染成只读网页（只看 reports 目录里的 txt，文件名做白名单校验）。</summary>
    private static string CrashHtml(string name)
    {
        try
        {
            if (string.IsNullOrEmpty(name)) return "<p>missing file</p>";
            string clean = Path.GetFileName(name);
            if (clean != name) return "<p>bad name</p>";
            if (!clean.StartsWith("crash-") && !clean.StartsWith("session-")) return "<p>bad name</p>";
            string full = Path.Combine(_root, "reports", clean);
            if (!File.Exists(full)) return "<p>not found</p>";
            var sb = new StringBuilder();
            sb.Append("<!doctype html><html><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">");
            sb.Append("<title>").Append(clean).Append("</title><style>body{background:#16161c;color:#dcdce6;font-family:Consolas,monospace;padding:14px}");
            sb.Append("pre{white-space:pre-wrap;word-break:break-all;font-size:12.5px;line-height:1.45}a{color:#56d6b2}</style></head><body>");
            sb.Append("<p><a href=\"/\">← 返回</a></p><pre>");
            sb.Append(EscapeHtml(File.ReadAllText(full, Encoding.UTF8)));
            sb.Append("</pre></body></html>");
            return sb.ToString();
        }
        catch (Exception ex) { return "<p>" + EscapeHtml(ex.Message) + "</p>"; }
    }

    private static string EscapeHtml(string s)
    {
        return (s ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
    }

    private static string ApiJson(int points)
    {
        try
        {
            string json = StatusLine.Build();
            try
            {
                string extra = WebInsights.Json(_root);
                string hist = WebHistory.HistoryJson(_root, points);
                string crashes = WebHistory.CrashesJson(_root);
                if (json.EndsWith("}"))
                    json = json.Substring(0, json.Length - 1) +
                           (string.IsNullOrEmpty(extra) ? "" : "," + extra) +
                           ",\"history\":" + hist + ",\"crashes\":" + crashes + "}";
            }
            catch { }
            return json;
        }
        catch (Exception ex) { return "{\"error\":\"" + ex.Message.Replace("\"", "'") + "\"}"; }
    }

    /// <summary>给外部网页用的嵌入式脚本：&lt;script src="http://ip:9876/widget.js"&gt;&lt;/script&gt;</summary>
    private static string WidgetJs()
    {
        string js = @"(function () {
  var script = document.currentScript;
  var target = (script && script.getAttribute('data-target')) || '#gcd-temps';
  var host = script ? new URL(script.src).origin : '';
  function render() {
    var el = document.querySelector(target);
    if (!el) return;
    fetch(host + '/api', { cache: 'no-store' }).then(function (r) { return r.json(); }).then(function (j) {
      var t = function (v, u) { return (v === undefined || v === null) ? '--' : v + u; };
      el.innerHTML =
        '<span class=""gcd-item""><b>' + t(j.cpu_temp_c, '°C') + '</b> CPU</span>' +
        '<span class=""gcd-item""><b>' + t(j.gpu_temp_c, '°C') + '</b> GPU</span>' +
        '<span class=""gcd-item""><b>' + t(j.gpu_power_w, 'W') + '</b> " + I18n.L("显卡功耗", "GPU power") + @"</span>' +
        '<span class=""gcd-item""><b>' + t(j.gpu_clock_mhz, 'MHz') + '</b> " + I18n.L("频率", "clock") + @"</span>' +
        (j.in_session ? '<span class=""gcd-item"">" + I18n.L("● 记录中 ", "● recording ") + @"' + (j.game || '') + ' ' + (j.session_minutes || 0) + '" + I18n.L(" 分钟", " min") + @"</span>' : '');
    }).catch(function () {
      var el2 = document.querySelector(target);
      if (el2) el2.textContent = 'GameCrashDiag " + I18n.L("未连接", "not connected") + @"';
    });
  }
  render();
  setInterval(render, 2000);
})();";
        return js;
    }

    private static string Html(int winMin)
    {
        string page = @"<!doctype html>
<html lang=""zh-CN""><head><meta charset=""utf-8"">
<meta name=""viewport"" content=""width=device-width,initial-scale=1"">
<title>GameCrashDiag</title>
<style>
:root{color-scheme:dark}
body{margin:0;background:#16161c;color:#e6e6ee;font-family:-apple-system,'Segoe UI','Microsoft YaHei UI',sans-serif;min-height:100vh}
*{box-sizing:border-box}
.wrap{width:100%;max-width:520px;margin:0 auto;padding:18px}
.h{display:flex;justify-content:space-between;align-items:baseline;margin-bottom:14px}
.t{font-size:20px;font-weight:700;letter-spacing:.5px}
.dot{width:9px;height:9px;border-radius:50%;background:#56d6b2;display:inline-block;margin-right:6px;box-shadow:0 0 8px #56d6b2}
.small{font-size:12px;color:#8b8b9c}
.row{display:flex;justify-content:space-between;align-items:center;gap:10px;flex-wrap:wrap;padding:14px 16px;background:#1e1e26;border-radius:12px;margin-bottom:10px}
.k{min-width:0}
.v,.v2{white-space:nowrap}
canvas{display:block;width:100%!important;max-width:100%}
.grid{display:block}
.col{min-width:0}
@media (min-width:760px){.wrap{max-width:1180px;padding:16px}.grid{display:grid;grid-template-columns:minmax(0,1fr) minmax(0,1.12fr);gap:12px;align-items:start}#hc{height:150px!important}}
@media (orientation:landscape) and (max-height:540px){.wrap{max-width:1000px;padding:10px 14px}.row{padding:10px 14px;margin-bottom:8px}#hc{height:120px!important}}
@media (max-width:520px){.row{flex-direction:column;align-items:flex-start;gap:4px}.v,.v2{white-space:normal;font-size:20px}.k{font-size:13px}}
.k{color:#9a9aad;font-size:14px}
.v{font-size:22px;font-weight:600}
.v2{font-size:15px;font-weight:500;color:#cfcfdc}
.bar{height:6px;background:#2a2a34;border-radius:3px;overflow:hidden;margin-top:10px}
.fill{height:100%;background:linear-gradient(90deg,#56d6b2,#7aa2ff);width:0%}
.err{color:#e85c5c}
.foot{margin-top:14px;display:flex;justify-content:space-between;font-size:12px;color:#7c7c8e}
</style></head><body><div class=""wrap"">
<div class=""h""><div class=""t""><span class=""dot""></span>GameCrashDiag</div><div class=""small"" id=""src"">" + I18n.L("读取中", "Loading") + @"</div></div>
<div class=""grid""><div class=""col"">
<div class=""row"" id=""sess"" style=""display:none""><div class=""k"" id=""sessk"">" + I18n.L("对局", "Session") + @"</div><div class=""v2"" id=""sessv"">--</div></div>
<div class=""row""><div class=""k"">GPU</div><div class=""v2"" id=""gn"">--</div></div>
<div class=""row""><div class=""k"">" + I18n.L("GPU 温度", "GPU temp") + @"</div><div class=""v"" id=""gt"">--</div></div>
<div class=""row""><div class=""k"">" + I18n.L("GPU 占用", "GPU load") + @"</div><div class=""v2"" id=""gu"">--</div></div>
<div class=""row""><div class=""k"">" + I18n.L("CPU 温度", "CPU temp") + @"<span id=""csrc"" style=""font-size:12px;color:#8b8b9c""></span></div><div class=""v"" id=""ct"">--</div></div>
<div class=""row""><div class=""k"">" + I18n.L("GPU 功耗", "GPU power") + @"</div><div class=""v2"" id=""gp"">--</div></div>
<div class=""row""><div class=""k"">" + I18n.L("CPU 功耗", "CPU power") + @"</div><div class=""v2"" id=""cp"">--</div></div>
<div class=""row""><div class=""k"">" + I18n.L("GPU 频率", "GPU clock") + @"</div><div class=""v2"" id=""gc"">--</div></div>
<div class=""row""><div class=""k"">" + I18n.L("显存占用", "VRAM used") + @"</div><div style=""flex:1;margin-left:18px""><div class=""v2"" id=""vr"">--</div><div class=""bar""><div class=""fill"" id=""vf""></div></div></div></div>
<div id=""gni"" style=""display:none;font-size:12px;color:#e8a03c;margin:-4px 0 8px""></div>
<div class=""row""><div class=""k"">" + I18n.L("显卡报错（30 分钟）", "GPU errors (30 min)") + @"</div><div class=""v2"" id=""ge"">--</div></div>
<div class=""row""><div class=""k"">" + I18n.L("整机功耗", "System power") + @"</div><div class=""v2"" id=""sp"">--</div></div>
<div class=""row""><div class=""k"">" + I18n.L("热阻（上一局）", "Thermal resistance (last session)") + @"</div><div class=""v2"" id=""tr"">--</div></div>
<div class=""row""><div class=""k"">" + I18n.L("CPU 推荐", "CPU recommendation") + @"</div><div class=""v2"" id=""rc"">--</div></div>
<div class=""row""><div class=""k"">" + I18n.L("最近崩溃（7 天）", "Recent crashes (7 days)") + @"</div><div class=""v2"" id=""cr"">--</div></div>
</div><div class=""col"">
<div class=""row"" style=""display:block""><div class=""k"" style=""margin-bottom:6px"">" + (winMin == 120 ? I18n.L("最近 2 分钟 · 每 0.5 秒刷新", "Last 2 min · refresh 0.5 s")
                                  : I18n.L("最近 20 秒 · 每 0.5 秒刷新", "Last 20 s · refresh 0.5 s")) + @"  <a href=""?w=20"" style=""color:" + (winMin == 20 ? "#56d6b2" : "#6a6a7c") + @""">20s</a> <a href=""?w=120"" style=""color:" + (winMin == 120 ? "#56d6b2" : "#6a6a7c") + @""">2min</a></div>
<div style=""font-size:13px;margin:0 0 6px""><span style=""color:#56d6b2"">● " + I18n.L("GPU", "GPU") + @" <b id=""lgv"">--</b></span>   <span style=""color:#9a82dc"">● " + I18n.L("CPU", "CPU") + @" <b id=""lcv"">--</b></span></div>
<canvas id=""hc"" height=""110"" style=""width:100%;height:110px""></canvas></div>
<div class=""row"" style=""display:block""><div class=""k"" style=""margin-bottom:4px"">" + I18n.L("最近 5 次崩溃", "Last 5 crashes") + @" <select id=""crGame"" style=""background:#22222b;color:#d8d8e2;border:1px solid #3a3a46;border-radius:4px;font-size:12px;padding:1px 4px;margin-left:6px""><option value="""">" + I18n.L("全部游戏", "all games") + @"</option></select></div><div id=""cl"" style=""font-size:13px;color:#c8c8d4"">--</div></div>
</div></div>
<div class=""foot""><span id=""upd"">--</span><span>" + I18n.L("只读页面 · 局域网", "Read-only · LAN") + @"</span></div>
</div>
<script>
function pick(o,ks){for(var i=0;i<ks.length;i++){if(o[ks[i]]!==undefined&&o[ks[i]]!==null)return o[ks[i]];}return null;}
async function tick(){
 try{
  const w=(location.search.indexOf('w=120')>=0)?120:20;
  const r=await fetch('/api?w='+w,{cache:'no-store'});
  const j=await r.json();
  const gt=pick(j,['gpu_temp_c','gpu_temp']), ct=pick(j,['cpu_temp_c','cpu_temp']);
  const ig=(j['gpu_mode']==='igpu');
  const gtBad=(gt==null)||(ig&&gt<=0);
  const gnEl=document.getElementById('gn');
  if(gnEl){ const gname=(j['gpu_name']||''); gnEl.textContent=(gname||'--')+(ig?' · iGPU':''); }
  document.getElementById('gt').textContent = gtBad?'--':gt+'°C';
  const gu=pick(j,['gpu_util_pct']); const guEl=document.getElementById('gu');
  if(guEl) guEl.textContent=gu==null?'--':gu+'%';
  const gni=document.getElementById('gni');
  if(gni){ const show=(ig&&gtBad); gni.style.display=show?'block':'none'; if(show) gni.textContent='" + I18n.L("核显模式：该驱动不提供 GPU 温度/功耗/频率；显存与占用仍可用。", "iGPU mode: this driver does not expose GPU temperature/power/clock; VRAM and load remain available.") + @"'; }
  document.getElementById('ct').textContent = ct==null?'--':ct+'°C';
  const csrc = document.getElementById('csrc');
  if (csrc) { const s = j['cpu_temp_source']||''; csrc.textContent = s==='DTS' ? '" + I18n.L("(DTS 准确)", "(DTS accurate)") + @"' : (s==='ACPI' ? '" + I18n.L("(ACPI 近似 · 误差大 · 仅供参考)", "(ACPI estimate · wide error · reference only)") + @"' : ''); csrc.style.color = (s==='ACPI') ? '#e8a03c' : '#8b8b9c'; }
  document.getElementById('lgv').textContent = gtBad?'--':gt+'°';
  document.getElementById('lcv').textContent = ct==null?'--':ct+'°';
  const gp=pick(j,['gpu_power_w']), gc=pick(j,['gpu_clock_mhz']);
  document.getElementById('gp').textContent = (gp==null||(ig&&gp===0))?'--':gp+' W';
  document.getElementById('gc').textContent = (gc==null||(ig&&gc===0))?'--':gc+' MHz';
  const used=pick(j,['vram_used_mb']), total=pick(j,['vram_total_mb'])||16384;
  if(used!=null){document.getElementById('vr').textContent=Math.round(used)+' / '+Math.round(total)+' MB';
   document.getElementById('vf').style.width=Math.min(100,used/total*100)+'%';}
  const ge=pick(j,['gpu_faults_30m']);
  const gel=document.getElementById('ge');
  gel.textContent = ge==null?'--':ge+'" + I18n.L(" 次", " resets") + @"';
  gel.className = 'v2' + (ge>0?' err':'');
  const sp=j['sys_power_w'];
  const tr=j['thermal_r_c_per_w'];
    const cpw=j['cpu_power_w'];
  document.getElementById('cp').textContent = (cpw==null||cpw==0)?'--':Math.round(cpw)+' W';
  const ssrc=j['sys_power_source']||'';
  const ssuf = ssrc==='measured' ? '" + I18n.L("实测", "measured") + @"' : (ssrc==='calibrated' ? '" + I18n.L("已校准", "calibrated") + @"' : '" + I18n.L("估算", "estimated") + @"');
  const chg=j['sys_power_charge_w']||0;
  document.getElementById('sp').textContent = (sp==null||sp==0)?'--':Math.round(sp)+' W · '+ssuf+(chg>1?(' · +" + I18n.L("充电", "charge") + @" '+Math.round(chg)+' W'):'');
  document.getElementById('tr').textContent = (tr==null||tr==0)?'--':tr+' °C/W';
  const rp1=j['reco_pl1'], rp2=j['reco_pl2'];
  const rc=document.getElementById('rc');
  rc.textContent = (rp1>0)? (rp1+'/'+rp2+' W · '+(j['reco_game']||'')) : '" + I18n.L("数据不足", "not enough data") + @"';
  const c7=j['crashes_7d']||0;
  document.getElementById('cr').textContent = c7>0 ? (c7+'" + I18n.L(" 次 · 最近 ", " · last ") + @"'+(j['last_crash']||'')) : '" + I18n.L("7 天内 0 次", "none in 7 days") + @"';
  const inSess = j['in_session']===true;
  const sess = document.getElementById('sess');
  if (inSess) {
    sess.style.display='';
    document.getElementById('sessk').textContent = j['recording'] ? '" + I18n.L("● 记录中", "● recording") + @"' : '" + I18n.L("对局", "Session") + @"';
    document.getElementById('sessv').textContent = (j['game']||'') + ' · ' + (j['session_minutes']||0) + '" + I18n.L(" 分钟", " min") + @"';
  } else { sess.style.display='none'; }
  if(j['history'] && j['history'].length){
    const L=j['history'][j['history'].length-1];
    if(gt!=null) L[1]=gt;
    if(ct!=null) L[2]=ct;
  }
  drawHistory(j['history']);
  renderCrashes(j['crashes']);
  document.getElementById('src').textContent = pick(j,['sample_source'])||'';
  document.getElementById('upd').textContent = new Date().toLocaleTimeString();
 }catch(e){document.getElementById('src').textContent='" + I18n.L("连接中断", "Disconnected") + @"';}
}
function drawHistory(h){
  const cv=document.getElementById('hc'); if(!cv) return;
  const dpr=window.devicePixelRatio||1;
  const w=cv.clientWidth||600, hh=110;
  cv.width=w*dpr; cv.height=hh*dpr;
  const ctx=cv.getContext('2d'); ctx.scale(dpr,dpr);
  ctx.clearRect(0,0,w,hh);
  if(!h||h.length<2) return;
  let min=200,max=0;
  for(const p of h){ min=Math.min(min,p[1],p[2]); max=Math.max(max,p[1],p[2]); }
  min=Math.floor(min)-2; max=Math.ceil(max)+2;
  const y=v=>hh-6-(v-min)/(max-min||1)*(hh-16);
  const x=i=>4+i*(w-8)/(h.length-1);
  for(const [idx,color] of [[1,'#56d6b2'],[2,'#9a82dc']]){
    ctx.beginPath();
    for(let i=0;i<h.length;i++){ const v=h[i][idx]; const px=x(i),py=y(v); if(i===0)ctx.moveTo(px,py); else ctx.lineTo(px,py); }
    ctx.strokeStyle=color; ctx.lineWidth=1.6; ctx.stroke();
  }
  for(const [idx,color] of [[1,'#56d6b2'],[2,'#9a82dc']]){
    const i=h.length-1; ctx.beginPath(); ctx.arc(x(i),y(h[i][idx]),3.2,0,Math.PI*2); ctx.fillStyle=color; ctx.fill();
  }

}
function renderCrashes(list){
  const el=document.getElementById('cl'); if(!el) return;
  const sel=document.getElementById('crGame');
  if(!list||!list.length){ el.textContent='" + I18n.L("7 天内没有崩溃", "no crashes in 7 days") + @"'; if(sel) sel.style.display='none'; return; }
  if(sel){
    sel.style.display='';
    const cur=sel.value;
    const games=[...new Set(list.map(c=>c.g||'').filter(Boolean))];
    sel.innerHTML='<option value="""">" + I18n.L("全部游戏", "all games") + @"</option>'+games.map(g=>'<option>'+g+'</option>').join('');
    sel.value=games.indexOf(cur)>=0?cur:'';
  }
  const g=sel?sel.value:'';
  const rows=list.filter(c=>!g||c.g===g);
  if(!rows.length){ el.textContent='" + I18n.L("该游戏没有崩溃记录", "no crashes for this game") + @"'; return; }
  el.innerHTML=rows.map(c=>'<div style=""padding:3px 0;border-bottom:1px solid #2a2a33""><span style=""color:#e85c5c"">✕</span> '+c.t+'  <b style=""color:#d8d8e2"">'+(c.g||'')+'</b>  <span style=""color:#e8a03c"">'+(c.c||'')+'</span> <span style=""color:#8b8b9c"">'+(c.m||'')+'</span>  <a style=""color:#9a9aad"" href=""/crash?f='+encodeURIComponent(c.f)+'"">'+c.f+'</a></div>').join('');
}
const crSel=document.getElementById('crGame');
if(crSel) crSel.addEventListener('change', ()=>{ tick(); });

const once = location.search.indexOf('shot=1') >= 0;
let hTimer = null;
function schedule(ms){ if(hTimer) clearInterval(hTimer); hTimer = setInterval(tick, ms); }
tick();
if(!once){
  schedule(document.hidden ? 5000 : 500);
  document.addEventListener('visibilitychange', function(){ schedule(document.hidden ? 5000 : 500); });
}
</script></body></html>";
        return page;
    }

    private static void Log(string msg)
    {
        try { Action<string> h = MainForm.LogHook; if (h != null) h(msg); } catch { }
    }
}
