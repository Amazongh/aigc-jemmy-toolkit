using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace JemmyWidget;

/// <summary>
/// Lightweight direct-CN EN -> ZH-CN translator with shared Mind Radar disk cache.
/// Zero proxy traffic, zero LLM token cost, non-blocking async.
/// </summary>
public sealed class TranslatorService
{
    private const string UserAgent =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0.0.0 Safari/537.36";

    private static readonly Regex CodeBlockRe = new(@"```[\s\S]*?```", RegexOptions.Compiled);
    private static readonly Regex InlineCodeRe = new(@"`[^`\n]+`", RegexOptions.Compiled);
    private static readonly Regex UrlRe = new(@"https?://\S+", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex WinPathRe = new(@"[A-Za-z]:\\[^\s""'`<>|]+", RegexOptions.Compiled);
    private static readonly Regex PosixPathRe = new(@"(?:/[\w.-]+){2,}", RegexOptions.Compiled);
    private static readonly Regex LatinWordRe = new(@"[A-Za-z]{2,}", RegexOptions.Compiled);
    private static readonly Regex CjkRe = new(@"[\u4e00-\u9fff]", RegexOptions.Compiled);
    private static readonly Regex BingIgRe = new(@"IG:""([^""]+)""", RegexOptions.Compiled);
    private static readonly Regex BingParamsRe = new(@"params_AbusePreventionHelper\s*=\s*\[(\d+),""([^""]+)"",(\d+)\]", RegexOptions.Compiled);
    private static readonly Regex BingIidRe = new(@"data-iid=""([^""]+)""", RegexOptions.Compiled);
    private static readonly Regex YoudaoUlRe = new(@"<ul id=""translateResult"">([\s\S]*?)</ul>", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex YoudaoLiRe = new(@"<li>([\s\S]*?)</li>", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex HtmlTagRe = new(@"<[^>]+>", RegexOptions.Compiled);

    private readonly ConcurrentDictionary<string, string> _cache = new();
    private readonly ConcurrentDictionary<string, Task<string?>> _inflight = new();
    private readonly SemaphoreSlim _bingLock = new(1, 1);
    private readonly HttpClient _http;

    private string _bingIg = "";
    private string _bingIid = "translator.5023";
    private string _bingKey = "";
    private string _bingToken = "";
    private string _bingCookies = "";
    private DateTime _bingExpiresUtc = DateTime.MinValue;
    private int _bingSeq = 1;
    private int _savePending;

    public event Action? TranslationReady;

    public TranslatorService()
    {
        var handler = new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
            UseCookies = false,
        };
        _http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(7) };
        _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", UserAgent);
        LoadCaches();
    }

    public static string HashText(string text)
    {
        var bytes = SHA1.HashData(Encoding.UTF8.GetBytes(text ?? ""));
        return Convert.ToHexString(bytes).ToLowerInvariant()[..16];
    }

    public static bool NeedsTranslation(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        var trimmed = text.Trim();
        if (trimmed.Length < 4) return false;

        var prose = CodeBlockRe.Replace(trimmed, " ");
        prose = InlineCodeRe.Replace(prose, " ");
        prose = UrlRe.Replace(prose, " ");
        prose = WinPathRe.Replace(prose, " ");
        prose = PosixPathRe.Replace(prose, " ");

        int latinChars = 0;
        foreach (Match m in LatinWordRe.Matches(prose)) latinChars += m.Length;
        if (latinChars < 8) return false;

        int cjkCount = CjkRe.Matches(prose).Count;
        if (cjkCount > 0 && (double)cjkCount / (cjkCount + latinChars / 4.0) >= 0.60)
            return false;

        return true;
    }

    /// <summary>
    /// Returns cached Chinese translation immediately if available; otherwise kicks off
    /// background translation and returns the original text for now.
    /// </summary>
    public string GetOrRequestZh(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        if (!NeedsTranslation(text)) return text;

        var key = HashText(text);
        if (_cache.TryGetValue(key, out var zh))
            return zh;

        _inflight.GetOrAdd(key, _ => TranslateAsync(key, text));
        return text;
    }

    private async Task<string?> TranslateAsync(string key, string text)
    {
        try
        {
            var clipped = text.Length > 420 ? text[..420] : text;
            string? result = null;
            try { result = await TranslateViaBingAsync(clipped); } catch { }
            if (string.IsNullOrWhiteSpace(result))
            {
                try { result = await TranslateViaYoudaoAsync(clipped); } catch { }
            }

            if (!string.IsNullOrWhiteSpace(result))
            {
                _cache[key] = result.Trim();
                ScheduleDiskSave();
                TranslationReady?.Invoke();
                return result.Trim();
            }
        }
        catch { }
        finally
        {
            _inflight.TryRemove(key, out _);
        }
        return null;
    }

    private async Task EnsureBingSessionAsync(bool forceRefresh)
    {
        if (!forceRefresh && !string.IsNullOrEmpty(_bingToken) && DateTime.UtcNow < _bingExpiresUtc)
            return;

        await _bingLock.WaitAsync();
        try
        {
            if (!forceRefresh && !string.IsNullOrEmpty(_bingToken) && DateTime.UtcNow < _bingExpiresUtc)
                return;

            using var req = new HttpRequestMessage(HttpMethod.Get, "https://cn.bing.com/translator");
            req.Headers.TryAddWithoutValidation("Accept-Language", "zh-CN,zh;q=0.9,en;q=0.8");
            using var res = await _http.SendAsync(req);
            if (!res.IsSuccessStatusCode) return;

            if (res.Headers.TryGetValues("Set-Cookie", out var cookieVals))
            {
                var parts = new List<string>();
                foreach (var c in cookieVals)
                {
                    var semi = c.IndexOf(';');
                    parts.Add(semi > 0 ? c[..semi] : c);
                }
                _bingCookies = string.Join("; ", parts);
            }

            var html = await res.Content.ReadAsStringAsync();
            var igM = BingIgRe.Match(html);
            var paramsM = BingParamsRe.Match(html);
            if (!igM.Success || !paramsM.Success) return;

            var iidM = BingIidRe.Match(html);
            _bingIg = igM.Groups[1].Value;
            _bingKey = paramsM.Groups[1].Value;
            _bingToken = paramsM.Groups[2].Value;
            _bingIid = iidM.Success ? iidM.Groups[1].Value : "translator.5023";
            long ttlMs = long.TryParse(paramsM.Groups[3].Value, out var t) ? Math.Min(t, 2400_000) : 1200_000;
            _bingExpiresUtc = DateTime.UtcNow.AddMilliseconds(Math.Max(60_000, ttlMs - 60_000));
            _bingSeq = 1;
        }
        finally
        {
            _bingLock.Release();
        }
    }

    private async Task<string?> TranslateViaBingAsync(string text, bool retry = true)
    {
        await EnsureBingSessionAsync(false);
        if (string.IsNullOrEmpty(_bingToken)) return null;

        int seq = Interlocked.Increment(ref _bingSeq);
        var url = $"https://cn.bing.com/ttranslatev3?isVertical=1&IG={Uri.EscapeDataString(_bingIg)}&IID={Uri.EscapeDataString(_bingIid)}.{seq}";
        var body = $"&fromLang=auto-detect&text={Uri.EscapeDataString(text)}&to=zh-Hans&token={Uri.EscapeDataString(_bingToken)}&key={Uri.EscapeDataString(_bingKey)}";

        using var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/x-www-form-urlencoded"),
        };
        req.Headers.TryAddWithoutValidation("Referer", "https://cn.bing.com/translator");
        req.Headers.TryAddWithoutValidation("Origin", "https://cn.bing.com");
        if (!string.IsNullOrEmpty(_bingCookies))
            req.Headers.TryAddWithoutValidation("Cookie", _bingCookies);

        using var res = await _http.SendAsync(req);
        if (!res.IsSuccessStatusCode)
        {
            if (retry)
            {
                await EnsureBingSessionAsync(true);
                return await TranslateViaBingAsync(text, false);
            }
            return null;
        }

        var raw = await res.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(raw);
        if (doc.RootElement.ValueKind == JsonValueKind.Array && doc.RootElement.GetArrayLength() > 0)
        {
            var first = doc.RootElement[0];
            if (first.TryGetProperty("translations", out var trs) && trs.GetArrayLength() > 0)
            {
                var translated = trs[0].GetProperty("text").GetString();
                if (!string.IsNullOrWhiteSpace(translated)) return translated;
            }
        }

        if (retry)
        {
            await EnsureBingSessionAsync(true);
            return await TranslateViaBingAsync(text, false);
        }
        return null;
    }

    private async Task<string?> TranslateViaYoudaoAsync(string text)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, "https://m.youdao.com/translate")
        {
            Content = new StringContent($"inputtext={Uri.EscapeDataString(text)}&type=EN2ZH_CN", Encoding.UTF8, "application/x-www-form-urlencoded"),
        };
        using var res = await _http.SendAsync(req);
        if (!res.IsSuccessStatusCode) return null;

        var html = await res.Content.ReadAsStringAsync();
        var ul = YoudaoUlRe.Match(html);
        if (!ul.Success) return null;

        var lines = new List<string>();
        foreach (Match m in YoudaoLiRe.Matches(ul.Groups[1].Value))
        {
            var clean = WebUtility.HtmlDecode(HtmlTagRe.Replace(m.Groups[1].Value, "").Trim());
            if (!string.IsNullOrWhiteSpace(clean)) lines.Add(clean);
        }
        return lines.Count > 0 ? string.Join("\n", lines) : null;
    }

    private void LoadCaches()
    {
        var userHome = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var sharedMindRadar = Path.Combine(userHome, ".gemini", "antigravity", "sidecar_data", "mind-radar", "monitor", "data", "translations-zh-v1.json");
        LoadSingleCacheFile(sharedMindRadar);
        LoadSingleCacheFile(AppPaths.TranslationCacheFile);
    }

    private void LoadSingleCacheFile(string path)
    {
        try
        {
            if (!File.Exists(path)) return;
            using var doc = JsonDocument.Parse(File.ReadAllText(path, Encoding.UTF8));
            if (!doc.RootElement.TryGetProperty("entries", out var entries) || entries.ValueKind != JsonValueKind.Array)
                return;
            foreach (var item in entries.EnumerateArray())
            {
                if (item.TryGetProperty("k", out var k) && item.TryGetProperty("v", out var v))
                {
                    var ks = k.GetString();
                    var vs = v.GetString();
                    if (!string.IsNullOrEmpty(ks) && !string.IsNullOrEmpty(vs))
                        _cache[ks] = vs;
                }
            }
        }
        catch { }
    }

    private void ScheduleDiskSave()
    {
        if (Interlocked.Exchange(ref _savePending, 1) == 1) return;
        _ = Task.Run(async () =>
        {
            await Task.Delay(1800);
            Interlocked.Exchange(ref _savePending, 0);
            try
            {
                Directory.CreateDirectory(AppPaths.ConfigDir);
                var list = new List<object>();
                int count = 0;
                foreach (var kv in _cache)
                {
                    if (++count > 1200) break;
                    list.Add(new { k = kv.Key, v = kv.Value });
                }
                var payload = JsonSerializer.Serialize(new { version = 1, entries = list });
                var tmp = AppPaths.TranslationCacheFile + ".tmp";
                File.WriteAllText(tmp, payload, Encoding.UTF8);
                File.Move(tmp, AppPaths.TranslationCacheFile, overwrite: true);
            }
            catch { }
        });
    }
}
