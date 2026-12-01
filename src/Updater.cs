using System;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

// Option A updater: ask GitHub for the latest release, compare versions, hand the user a link.
// It never downloads or replaces anything by itself - that keeps it safe and AV friendly.
public static class Updater
{
    public const string ApiUrl = "https://api.github.com/repos/zoesion/game-crash-diag/releases/latest";
    public const string PageUrl = "https://github.com/zoesion/game-crash-diag/releases/latest";

    public sealed class Result
    {
        public bool Ok;
        public string Error = "";
        public string LatestTag = "";
        public string ReleaseName = "";
        public string HtmlUrl = PageUrl;
        public string PublishedAt = "";
        public bool IsNewer;
    }

    public static Result Check(string currentVersion)
    {
        var r = new Result();
        try
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            string json = Download(ApiUrl, "application/vnd.github+json");

            Match mTag = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"([^\"]+)\"");
            Match mName = Regex.Match(json, "\"name\"\\s*:\\s*\"([^\"]+)\"");
            Match mUrl = Regex.Match(json, "\"html_url\"\\s*:\\s*\"([^\"]+)\"");
            Match mDate = Regex.Match(json, "\"published_at\"\\s*:\\s*\"([^\"]+)\"");

            if (!mTag.Success)
            {
                // API 被限流（未登录每小时 60 次）时退回抓跳转地址，那里没有配额限制
                r = CheckByRedirect(currentVersion);
                return r;
            }
            r.LatestTag = mTag.Groups[1].Value.Trim();
            if (mName.Success) r.ReleaseName = Unescape(mName.Groups[1].Value);
            if (mUrl.Success) r.HtmlUrl = Unescape(mUrl.Groups[1].Value);
            if (mDate.Success) r.PublishedAt = mDate.Groups[1].Value;
            r.Ok = true;
            r.IsNewer = CompareVersions(r.LatestTag, currentVersion) > 0;
        }
        catch (WebException wex)
        {
            // 403/限流/网络错误都试一次跳转地址
            Result alt = CheckByRedirect(currentVersion);
            if (alt.Ok) return alt;
            r.Error = wex.Message;
        }
        catch (Exception ex)
        {
            r.Error = ex.Message;
        }
        return r;
    }

    private static string Download(string url, string accept)
    {
        using (var wc = new WebClient())
        {
            wc.Headers.Add("User-Agent", "GameCrashDiag");
            if (!string.IsNullOrEmpty(accept)) wc.Headers.Add("Accept", accept);
            wc.Encoding = Encoding.UTF8;
            return wc.DownloadString(url);
        }
    }

    /// <summary>
    /// 不调用 API：请求 /releases/latest，GitHub 会 302 到 /releases/tag/vX.Y，从最终的地址里取版本号。
    /// 这条路不受 API 配额限制，作为兜底足够可靠。
    /// </summary>
    private static Result CheckByRedirect(string currentVersion)
    {
        var r = new Result();
        try
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            var req = (HttpWebRequest)WebRequest.Create(PageUrl);
            req.UserAgent = "GameCrashDiag";
            req.AllowAutoRedirect = true;
            req.MaximumAutomaticRedirections = 5;
            req.Timeout = 15000;
            using (var resp = (HttpWebResponse)req.GetResponse())
            {
                string finalUrl = resp.ResponseUri != null ? resp.ResponseUri.ToString() : "";
                Match m = Regex.Match(finalUrl, "/releases/tag/([^/?#]+)");
                if (!m.Success)
                {
                    using (var sr = new System.IO.StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                    {
                        string html = sr.ReadToEnd();
                        m = Regex.Match(html, "/releases/tag/(v[0-9][0-9A-Za-z\\.\\-]*)");
                    }
                }
                if (!m.Success) { r.Error = "取不到最新版本号（跳转页里没有 tag）"; return r; }

                r.LatestTag = m.Groups[1].Value.Trim();
                r.HtmlUrl = "https://github.com/zoesion/game-crash-diag/releases/tag/" + r.LatestTag;
                r.ReleaseName = r.LatestTag;
                r.Ok = true;
                r.IsNewer = CompareVersions(r.LatestTag, currentVersion) > 0;
            }
        }
        catch (Exception ex)
        {
            r.Error = ex.Message;
        }
        return r;
    }

    /// <summary>Compares "v6.02" style tags; returns &gt;0 when a is newer than b.</summary>
    public static int CompareVersions(string a, string b)
    {
        int[] pa = Parse(a), pb = Parse(b);
        int n = Math.Max(pa.Length, pb.Length);
        for (int i = 0; i < n; i++)
        {
            int x = i < pa.Length ? pa[i] : 0;
            int y = i < pb.Length ? pb[i] : 0;
            if (x != y) return x.CompareTo(y);
        }
        return 0;
    }

    private static int[] Parse(string v)
    {
        if (string.IsNullOrEmpty(v)) return new int[0];
        string s = v.Trim().TrimStart('v', 'V');
        int cut = s.IndexOfAny(new[] { '-', '+', ' ' });
        if (cut > 0) s = s.Substring(0, cut);
        string[] parts = s.Split('.');
        var list = new int[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            int n;
            int.TryParse(parts[i], out n);
            list[i] = n;
        }
        return list;
    }

    private static string Unescape(string s)
    {
        return s.Replace("\\u0026", "&").Replace("\\/", "/").Replace("\\\"", "\"");
    }
}
