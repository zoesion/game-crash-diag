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
    // Atom 源按时间倒序列出所有 release，不受 API 配额限制，/releases/latest 还会被 CDN 缓存住
    public const string AtomUrl = "https://github.com/zoesion/game-crash-diag/releases.atom";

    public sealed class Result
    {
        public bool Ok;
        public string Error = "";
        public string LatestTag = "";
        public string ReleaseName = "";
        public string HtmlUrl = PageUrl;
        public string PublishedAt = "";
        public string AssetUrl = "";   // 安装包下载地址（browser_download_url）
        public string AssetName = "";
        public long AssetSize;
        public string Digest = "";     // 形如 sha256:xxxx（GitHub 新版 API 提供）
        public string Notes = "";      // release 正文，用于"这次改了什么"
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
                // API 被限流（未登录每小时 60 次）时改用 Atom 源（没有配额限制）
                Result viaAtom = CheckByAtom(currentVersion);
                if (viaAtom.Ok) return viaAtom;
                Result viaRedirect = CheckByRedirect(currentVersion);
                if (viaRedirect.Ok) return viaRedirect;
                r = viaAtom;
                return r;
            }
            r.LatestTag = mTag.Groups[1].Value.Trim();
            if (mName.Success) r.ReleaseName = Unescape(mName.Groups[1].Value);
            if (mUrl.Success) r.HtmlUrl = Unescape(mUrl.Groups[1].Value);
            if (mDate.Success) r.PublishedAt = mDate.Groups[1].Value;

            Match mBody = Regex.Match(json, "\"body\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            if (mBody.Success)
            {
                r.Notes = Unescape(mBody.Groups[1].Value)
                    .Replace("\\n", "\n").Replace("\\r", "").Replace("\\t", "  ");
            }

            // 第一个安装包附件
            Match mAsset = Regex.Match(json, "\"assets\"\\s*:\\s*\\[\\s*\\{.*?\"browser_download_url\"\\s*:\\s*\"([^\"]+)\"");
            if (mAsset.Success) r.AssetUrl = Unescape(mAsset.Groups[1].Value);
            Match mAssetName = Regex.Match(json, "\"assets\"\\s*:\\s*\\[\\s*\\{.*?\"name\"\\s*:\\s*\"([^\"]+)\"");
            if (mAssetName.Success) r.AssetName = Unescape(mAssetName.Groups[1].Value);
            Match mAssetSize = Regex.Match(json, "\"assets\"\\s*:\\s*\\[\\s*\\{.*?\"size\"\\s*:\\s*(\\d+)");
            if (mAssetSize.Success) long.TryParse(mAssetSize.Groups[1].Value, out r.AssetSize);
            r.Ok = true;
            r.IsNewer = CompareVersions(r.LatestTag, currentVersion) > 0;
        }
        catch (WebException wex)
        {
            // 403/限流/网络错误：先 Atom，再跳转地址
            Result alt1 = CheckByAtom(currentVersion);
            if (alt1.Ok) return alt1;
            Result alt2 = CheckByRedirect(currentVersion);
            if (alt2.Ok) return alt2;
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

    /// <summary>从 releases.atom 取第一条（最新）的 tag；这条路径没有 API 配额限制。</summary>
    private static Result CheckByAtom(string currentVersion)
    {
        var r = new Result();
        try
        {
            string atom = Download(AtomUrl, "application/atom+xml");
            Match m = Regex.Match(atom, "/releases/tag/([^\"<]+)");
            if (!m.Success) { r.Error = I18n.L("Atom 源里没有 tag", "no tag in the Atom feed"); return r; }
            r.LatestTag = m.Groups[1].Value.Trim();
            r.ReleaseName = r.LatestTag;
            r.HtmlUrl = "https://github.com/zoesion/game-crash-diag/releases/tag/" + r.LatestTag;
            r.Ok = true;
            r.IsNewer = CompareVersions(r.LatestTag, currentVersion) > 0;
        }
        catch (Exception ex) { r.Error = ex.Message; }
        return r;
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
                if (!m.Success) { r.Error = I18n.L("取不到最新版本号（跳转页里没有 tag）", "could not read the latest version (no tag on the redirect page)"); return r; }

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
