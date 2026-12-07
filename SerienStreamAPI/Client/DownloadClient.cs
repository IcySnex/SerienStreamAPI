using HtmlAgilityPack;
using Microsoft.Extensions.Logging;
using SerienStreamAPI.Internal;
using System.Text.RegularExpressions;
using System.Text;
using SerienStreamAPI.Exceptions;
using System.Diagnostics;
using SerienStreamAPI.Models;
using System.Text.Json;

namespace SerienStreamAPI.Client;

public partial class DownloadClient
{
    [GeneratedRegex(@"window\.location\.href\s*=\s*'([^']*)'")]
    private static partial Regex VoeVideoRedirectRegex();

    [GeneratedRegex(@"location\.replace\(\s*['""]([^'""]+)['""]\s*\)")]
    private static partial Regex LocationReplaceRegex();

    [GeneratedRegex(@"var a168c='([^']+)'")]
    private static partial Regex VoeB64Regex();

    [GeneratedRegex(@"'hls': '(?<hls>[^']+)'")]
    private static partial Regex VoeHlsUrlRegex();

    private static readonly string[] HosterHosts =
    [
        "voe.", "streamtape.", "vidoza.", "dood.", "vide0.", "voe.sx"
    ];

    [GeneratedRegex("document\\.getElementById\\('norobotlink'\\)\\.innerHTML = (.+);")]
    private static partial Regex StreamtapeNoRobotRegex();

    [GeneratedRegex("token=([^&']+)")]
    private static partial Regex StreamtapeTokenRegex();
    
    [GeneratedRegex(@"/pass_md5/([^/]+/[^']+)")]
    private static partial Regex DoodstreamPassMd5Regex();
    
    [GeneratedRegex(
        @"frame=\s*(\d+).*?" +
        @"fps=\s*([\d.]+).*?" +
        @"q=\s*(-?[\d.]+).*?" +
        @"size=\s*(\d+)\s*(?:kB|KiB|MB|MiB|GB|GiB).*?" +
        @"time=\s*([\d:.]+).*?" +
        @"bitrate=\s*([\d.]+)\s*(?:kbits|Mbits)/s.*?" +
        @"speed=\s*([\d.]+)x",
        RegexOptions.Singleline
    )]
    private static partial Regex FFmpegEncodingProgressRegex();


    private static readonly Random random = new();
    private static readonly string randomCharacters = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";

    private static string RandomString(
        int length = 10)
    {
        string result = "";
        for (int i = 0; i < length; i++)
        {
            int index = random.Next(randomCharacters.Length);
            result += randomCharacters[index];
        }

        return result;
    }


    readonly string ffmpegLocation;
    readonly ILogger<DownloadClient>? logger;

    readonly RequestHelper requestHelper;

    public DownloadClient(
        string ffmpegLocation,
        bool ignoreCertificateValidation = false,
        ILogger<DownloadClient>? logger = null)
    {
        this.ffmpegLocation = ffmpegLocation;
        this.logger = logger;

        this.requestHelper = new(ignoreCertificateValidation, logger);

        logger?.LogInformation("[DownloadClient-.ctor] DownloadClient has been initialized.");
    }


    async Task<HtmlNode> GetHtmlRootAsync(
        string url,
        CancellationToken cancellationToken = default,
        (string key, string value)[]? headers = null)
    {
        logger?.LogInformation("[SerienStreamClient-GetHtmlRootAsync] Getting HTML document: {url}...", url);
        string webContent = await requestHelper.GetAndValidateAsync(url, null, headers, cancellationToken);

        HtmlDocument document = new();
        document.LoadHtml(webContent);

        return document.DocumentNode;
    }

    private static (string key, string value)[] BrowserHeadersFor(string pageUrl)
    {
        if (!Uri.TryCreate(pageUrl, UriKind.Absolute, out Uri? uri))
            return [("Referer", "https://voe.sx/")];

        string origin = uri.GetLeftPart(UriPartial.Authority);
        return
        [
            ("Referer", pageUrl),
            ("Origin", origin),
            ("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8"),
            ("Accept-Language", "de-DE,de;q=0.9,en;q=0.8")
        ];
    }

    public static (string key, string value)[] StreamDownloadHeadersFor(
        string streamUrl,
        string? refererPage = null,
        string? cookieHeader = null,
        string? userAgent = null)
    {
        streamUrl = NormalizeStreamUrl(streamUrl);
        string referer = refererPage ?? "https://voe.sx/";
        // SerienStream/AniWorld as Referer is useless for VOE/CDN and often triggers blocks.
        if (IsSiteRefererUseless(referer))
            referer = GuessHosterReferer(streamUrl);

        if (refererPage is null && Uri.TryCreate(streamUrl, UriKind.Absolute, out _))
            referer = GuessHosterReferer(streamUrl);

        string origin = Uri.TryCreate(referer, UriKind.Absolute, out Uri? refUri)
            ? refUri.GetLeftPart(UriPartial.Authority)
            : "https://voe.sx";

        var list = new List<(string key, string value)>
        {
            ("Referer", referer),
            ("Origin", origin),
            ("User-Agent", string.IsNullOrWhiteSpace(userAgent) ? DefaultUserAgent : userAgent)
        };

        if (!string.IsNullOrWhiteSpace(cookieHeader))
            list.Add(("Cookie", cookieHeader.Trim()));

        return list.ToArray();
    }

    /// <summary>
    /// VOE often fires analytics beacons whose query contains the real HLS URL as <c>mu=</c>.
    /// WebView sniffing matches those because the query literally contains <c>.m3u8</c>.
    /// </summary>
    public static string NormalizeStreamUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out Uri? uri))
            return url;

        string path = uri.AbsolutePath;
        if (path.EndsWith(".m3u8", StringComparison.OrdinalIgnoreCase) ||
            path.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase) ||
            path.EndsWith(".m4s", StringComparison.OrdinalIgnoreCase) ||
            path.EndsWith(".ts", StringComparison.OrdinalIgnoreCase))
            return url;

        string? nested = TryExtractNestedMediaUrl(uri.Query);
        if (!string.IsNullOrWhiteSpace(nested))
            return nested;

        // Fallback: decode once and look for an absolute …master.m3u8… URL inside
        string decoded = Uri.UnescapeDataString(url);
        Match embedded = Regex.Match(
            decoded,
            @"https?://[^\s""'<>]+?\.m3u8[^\s""'<>]*",
            RegexOptions.IgnoreCase);
        if (embedded.Success && Uri.TryCreate(embedded.Value, UriKind.Absolute, out _))
            return embedded.Value;

        return url;
    }

    private static string? TryExtractNestedMediaUrl(string query)
    {
        if (string.IsNullOrWhiteSpace(query))
            return null;

        string q = query.TrimStart('?');
        foreach (string part in q.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = part.IndexOf('=');
            if (eq <= 0)
                continue;

            string key = part[..eq];
            if (!key.Equals("mu", StringComparison.OrdinalIgnoreCase) &&
                !key.Equals("url", StringComparison.OrdinalIgnoreCase) &&
                !key.Equals("src", StringComparison.OrdinalIgnoreCase))
                continue;

            string raw = Uri.UnescapeDataString(part[(eq + 1)..]);
            if (!Uri.TryCreate(raw, UriKind.Absolute, out Uri? nested))
                continue;

            string nestedPath = nested.AbsolutePath;
            if (nestedPath.Contains(".m3u8", StringComparison.OrdinalIgnoreCase) ||
                nestedPath.Contains(".mp4", StringComparison.OrdinalIgnoreCase))
                return raw;
        }

        return null;
    }

    public static bool IsDirectMediaUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out Uri? uri))
            return false;

        string path = uri.AbsolutePath;
        if (path.EndsWith(".m3u8", StringComparison.OrdinalIgnoreCase) ||
            path.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase) ||
            path.EndsWith(".m4s", StringComparison.OrdinalIgnoreCase))
            return true;

        return TryExtractNestedMediaUrl(uri.Query) is not null;
    }

    private static bool IsSiteRefererUseless(string referer)
    {
        if (!Uri.TryCreate(referer, UriKind.Absolute, out Uri? uri))
            return true;

        string host = uri.Host.ToLowerInvariant();
        return host.Contains("serienstream", StringComparison.Ordinal) ||
               host.Contains("aniworld", StringComparison.Ordinal) ||
               host.Contains("s.to", StringComparison.Ordinal);
    }

    private static string GuessHosterReferer(string streamUrl)
    {
        if (!Uri.TryCreate(streamUrl, UriKind.Absolute, out Uri? streamUri))
            return "https://voe.sx/";

        string host = streamUri.Host.ToLowerInvariant();
        if (host.Contains("voe", StringComparison.Ordinal) ||
            host.Contains("vide0", StringComparison.Ordinal) ||
            host.Contains("streamtape", StringComparison.Ordinal) ||
            host.Contains("dood", StringComparison.Ordinal) ||
            host.Contains("vidoza", StringComparison.Ordinal))
            return streamUri.GetLeftPart(UriPartial.Authority) + "/";

        // Typical VOE CDN host – referer must be the embed hoster, not the CDN.
        return "https://voe.sx/";
    }

    private const string DefaultUserAgent =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0.0.0 Safari/537.36";

    Process CreateEncoder(
        string streamUrl,
        string filePath,
        (string key, string value)[]? headers = null,
        DataReceivedEventHandler? onDataReceived = null)
    {
        logger?.LogInformation("[DownloadClient-CreateEncoder] Creating FFmpeg encoder...");

        var workingDirectory = Path.GetDirectoryName(filePath);
        if (string.IsNullOrWhiteSpace(workingDirectory) || !Directory.Exists(workingDirectory))
            workingDirectory = Path.GetTempPath();

        Process processor = new()
        {
            StartInfo = new(ffmpegLocation)
            {
                WorkingDirectory = workingDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                RedirectStandardInput = false,
            }
        };

        var args = processor.StartInfo.ArgumentList;
        // HLS/CDN: allow nested http(s); keep headers before -i (also for local m3u8 → http segments)
        args.Add("-protocol_whitelist");
        args.Add("file,http,https,tcp,tls,crypto,hls");

        // HTTP proto options (-headers, -reconnect*, …) are ONLY valid when -i is http(s).
        // Local file -i → "Option headers not found" / exit 8 (confirmed in debug logs).
        bool httpInput = streamUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                         || streamUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

        var headerMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["User-Agent"] = DefaultUserAgent
        };
        if (headers is { Length: > 0 })
        {
            foreach (var (key, value) in headers)
            {
                if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(value))
                    continue;
                headerMap[key] = value;
            }
        }

        string headersArg = string.Join("\r\n", headerMap.Select(h => $"{h.Key}: {h.Value}")) + "\r\n";

        if (httpInput)
        {
            args.Add("-reconnect");
            args.Add("1");
            args.Add("-reconnect_streamed");
            args.Add("1");
            args.Add("-reconnect_delay_max");
            args.Add("5");
            args.Add("-headers");
            args.Add(headersArg);
        }

        args.Add("-i");
        args.Add(streamUrl);
        // warning: HTTP-Status/Forbidden erscheinen sonst oft nicht in stderr
        args.Add("-loglevel");
        args.Add("warning");
        args.Add("-stats");
        args.Add("-y");
        args.Add("-c");
        args.Add("copy");
        args.Add(filePath);

        if (onDataReceived is not null)
            processor.ErrorDataReceived += onDataReceived;

        return processor;
    }


    /// <summary>
    /// Resolves a SerienStream/AniWorld <c>/r?t=...</c> play URL to the real hoster page URL.
    /// When SerienStream rate-limits the client, this throws <see cref="RedirectCaptchaRequiredException"/>.
    /// </summary>
    public async Task<string> ResolvePlayUrlAsync(
        string playUrl,
        CancellationToken cancellationToken = default)
    {
        if (IsExternalHosterUrl(playUrl))
            return playUrl;

        string webContent = await requestHelper.GetAndValidateAsync(playUrl, null, null, cancellationToken);

        if (webContent.Contains("frameBridge", StringComparison.Ordinal))
            throw new RedirectCaptchaRequiredException(playUrl);

        Match hrefMatch = VoeVideoRedirectRegex().Match(webContent);
        if (hrefMatch.Success)
        {
            string target = hrefMatch.Groups[1].Value;
            if (IsExternalHosterUrl(target))
                return target;
        }

        Match replaceMatch = LocationReplaceRegex().Match(webContent);
        if (replaceMatch.Success)
        {
            string target = replaceMatch.Groups[1].Value.Replace("\\/", "/", StringComparison.Ordinal);
            if (IsExternalHosterUrl(target))
                return target;
        }

        // Already a hoster HTML page (no redirect wrapper)
        if (webContent.Contains("application/json", StringComparison.OrdinalIgnoreCase) ||
            webContent.Contains("voe", StringComparison.OrdinalIgnoreCase))
            return playUrl;

        throw new UrlExtractionFailedException(playUrl, "Konnte Hoster-URL aus Redirect nicht auflösen.");
    }

    private static bool IsExternalHosterUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri))
            return false;

        string host = uri.Host.ToLowerInvariant();
        return HosterHosts.Any(h => host.Contains(h, StringComparison.Ordinal));
    }

    public async Task<string> GetVoeStreamUrlAsync(
        string videoUrl,
        CancellationToken cancellationToken = default)
    {
        // Resolve SerienStream redirect (/r?t=...) to the real VOE page when needed
        if (!IsExternalHosterUrl(videoUrl))
            videoUrl = await ResolvePlayUrlAsync(videoUrl, cancellationToken);

        var pageHeaders = BrowserHeadersFor(videoUrl);
        string webContent = await requestHelper.GetAndValidateAsync(videoUrl, null, pageHeaders, cancellationToken);

        // Secondary classic redirect (VOE mirror domains sometimes bounce once more)
        Match redirectMatch = VoeVideoRedirectRegex().Match(webContent);
        HtmlNode root;
        if (redirectMatch.Success && IsExternalHosterUrl(redirectMatch.Groups[1].Value))
        {
            videoUrl = redirectMatch.Groups[1].Value;
            root = await GetHtmlRootAsync(videoUrl, cancellationToken, BrowserHeadersFor(videoUrl));
            webContent = root.InnerHtml;
        }
        else
        {
            HtmlDocument document = new();
            document.LoadHtml(webContent);
            root = document.DocumentNode;
        }

        // Extract stream url from video
        logger?.LogInformation("[DownloadClient-GetVoeStreamUrlAsync] Extracting VOE stream url from video: {videoUrl}...", videoUrl);

        try
        {
            HtmlNode? scriptNode = root.SelectSingleNode("//script[@type='application/json']");
            if (scriptNode is not null)
            {
                string encoded = scriptNode.InnerText.Trim();

                // Prefer JSON-array form: ["payload"]
                try
                {
                    using JsonDocument arr = JsonDocument.Parse(encoded);
                    if (arr.RootElement.ValueKind == JsonValueKind.Array &&
                        arr.RootElement.GetArrayLength() > 0 &&
                        arr.RootElement[0].ValueKind == JsonValueKind.String)
                    {
                        encoded = arr.RootElement[0].GetString() ?? encoded;
                    }
                    else if (encoded.Length > 4)
                    {
                        encoded = encoded.Substring(2, encoded.Length - 4);
                    }
                }
                catch (JsonException)
                {
                    if (encoded.Length > 4)
                        encoded = encoded.Substring(2, encoded.Length - 4);
                }

                string decoded = encoded.ShiftLetters();
                decoded = decoded.ReplaceJunk().Replace("_", "");
                decoded = Encoding.UTF8.GetString(Convert.FromBase64String(decoded));
                decoded = decoded.ShiftBack(3);
                decoded = Encoding.UTF8.GetString(Convert.FromBase64String(decoded.ReverseString()));

                using JsonDocument sourceJson = JsonDocument.Parse(decoded);
                if (sourceJson.RootElement.TryGetProperty("source", out JsonElement sourceProp))
                {
                    string? source = sourceProp.GetString();
                    if (!string.IsNullOrWhiteSpace(source))
                        return source;
                }

                if (sourceJson.RootElement.TryGetProperty("direct_access_url", out JsonElement directProp))
                {
                    string? direct = directProp.GetString();
                    if (!string.IsNullOrWhiteSpace(direct))
                        return direct;
                }
            }
        }
        catch (Exception ex)
        {
            logger?.LogWarning(ex, "[DownloadClient-GetVoeStreamUrlAsync] Primary VOE decode failed, trying fallbacks.");
        }

        // Fallback
        logger?.LogInformation("[DownloadClient-GetVoeStreamUrlAsync] Extracting VOE stream url from video using fallback: {videoUrl}...", videoUrl);

        Match b64Match = VoeB64Regex().Match(webContent);
        if (b64Match.Success)
        {
            string reversed = Encoding.UTF8.GetString(Convert.FromBase64String(b64Match.Groups[1].Value)).ReverseString();
            string? fileUrl = JsonDocument.Parse(reversed).RootElement.GetProperty("source").GetString();

            if (fileUrl is not null)
                return fileUrl;
        }

        Match hlsMatch = VoeHlsUrlRegex().Match(webContent);
        if (hlsMatch.Success)
        {
            string decoded = Encoding.UTF8.GetString(Convert.FromBase64String(hlsMatch.Groups["hls"].Value));
            return decoded;
        }

        throw new UrlExtractionFailedException(videoUrl);
    }

    public async Task<string> GetStreamtapeStreamUrlAsync(
        string videoUrl,
        CancellationToken cancellationToken = default)
    {
        if (!IsExternalHosterUrl(videoUrl))
            videoUrl = await ResolvePlayUrlAsync(videoUrl, cancellationToken);

        // Extract video url from redirect
        if (!videoUrl.Contains("/e/"))
        { 
            HtmlNode newRoot = await GetHtmlRootAsync(videoUrl, cancellationToken);
            videoUrl = newRoot.SelectSingleNodeAttribute("//meta[@name='og:url']", "content");
        }

        // Get HTML document
        HtmlNode root = await GetHtmlRootAsync(videoUrl.Replace("/e/", "/v/"), cancellationToken);

        // Extract stream url from video
        logger?.LogInformation("[DownloadClient-GetStreamtapeStreamUrlAsync] Extracting voe stream url from video: {videoUrl}...", videoUrl);

        Match norobotLinkMatch = StreamtapeNoRobotRegex().Match(root.InnerHtml);
        if (!norobotLinkMatch.Success)
            throw new UrlExtractionFailedException(videoUrl);

        Match tokenMatch = StreamtapeTokenRegex().Match(norobotLinkMatch.Groups[1].Value);
        if (!tokenMatch.Success)
            throw new UrlExtractionFailedException(videoUrl);

        string hostUrl = root.SelectSingleNodeText("//div[@id='ideoooolink' and @style='display:none;']");
        return $"https://{hostUrl}&token={tokenMatch.Groups[1].Value}&dl=1s";
    }

    public async Task<string> GetDoodstreamStreamUrlAsync(
        string videoUrl,
        CancellationToken cancellationToken = default)
    {
        if (!IsExternalHosterUrl(videoUrl))
            videoUrl = await ResolvePlayUrlAsync(videoUrl, cancellationToken);

        // Get HTML document
        HtmlNode root = await GetHtmlRootAsync(videoUrl, cancellationToken);

        // Extract stream url from video
        logger?.LogInformation("[DownloadClient-GetDoodstreamStreamUrlAsync] Extracting voe stream url from video: {videoUrl}...", videoUrl);

        string js = root.SelectSingleNodeText("//script[contains(text(), '/pass_md5/')]");

        Match match = DoodstreamPassMd5Regex().Match(js);
        if (!match.Success)
            throw new UrlExtractionFailedException(videoUrl);

        string passMd5 = match.Groups[1].Value;
        string streamUrl = await requestHelper.GetAndValidateAsync($"https://dood.li/pass_md5/{passMd5}", null, [("Referer", videoUrl)], cancellationToken);
        long expiry = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        return $"{streamUrl}{RandomString(10)}?token={passMd5}&expiry={expiry}";
    }

    public async Task<string> GetVidozaStreamUrlAsync(
        string videoUrl,
        CancellationToken cancellationToken = default)
    {
        if (!IsExternalHosterUrl(videoUrl))
            videoUrl = await ResolvePlayUrlAsync(videoUrl, cancellationToken);

        // Get HTML document
        HtmlNode root = await GetHtmlRootAsync(videoUrl, cancellationToken);

        // Extract stream url from video
        logger?.LogInformation("[DownloadClient-GetVoeStreamUrlAsync] Extracting voe stream url from video: {videoUrl}...", videoUrl);

        return root.SelectSingleNodeAttribute("//video[@id='player']/source", "src");
    }


    /// <summary>
    /// If <paramref name="streamUrl"/> is an HLS master playlist, returns the highest-bandwidth media playlist URL.
    /// Absolute URLs are preserved; relative variant URIs are resolved against the master URL.
    /// </summary>
    public async Task<string> ResolvePlayableStreamUrlAsync(
        string streamUrl,
        (string key, string value)[]? headers = null,
        CancellationToken cancellationToken = default)
    {
        streamUrl = NormalizeStreamUrl(streamUrl);
        if (!streamUrl.Contains(".m3u8", StringComparison.OrdinalIgnoreCase))
            return streamUrl;

        try
        {
            string body = await requestHelper.GetAndValidateAsync(streamUrl, null, headers, cancellationToken)
                .ConfigureAwait(false);

            if (string.IsNullOrWhiteSpace(body) ||
                !body.Contains("#EXTM3U", StringComparison.OrdinalIgnoreCase))
            {
                ThrowIfChallengeHtml(body);
                return streamUrl;
            }

            string? mediaUrl = TrySelectBestVariantUrl(body, streamUrl);
            return mediaUrl ?? streamUrl;
        }
        catch (InvalidOperationException)
        {
            throw;
        }
        catch (HttpRequestException ex)
        {
            string msg = ex.Message ?? string.Empty;
            if (msg.Contains("403", StringComparison.Ordinal) ||
                msg.Contains("401", StringComparison.Ordinal) ||
                msg.Contains("404", StringComparison.Ordinal) ||
                msg.Contains("Forbidden", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"Stream-Vorprüfung fehlgeschlagen: {msg}. " +
                    "Oft fehlen Cookies/Referer oder die Stream-URL ist abgelaufen – Captcha erneut lösen.",
                    ex);
            }

            logger?.LogWarning(ex, "[DownloadClient-ResolvePlayableStreamUrlAsync] HLS resolve skipped.");
            return streamUrl;
        }
        catch (Exception ex)
        {
            logger?.LogWarning(ex, "[DownloadClient-ResolvePlayableStreamUrlAsync] HLS resolve skipped.");
            return streamUrl;
        }
    }

    /// <summary>
    /// Loads the HLS playlist via HttpClient (or uses <paramref name="playlistContent"/> from the WebView),
    /// resolves master→media, rewrites relative URIs to absolute, and writes a local .m3u8 for ffmpeg.
    /// Falls back to the (normalized) remote URL when materialization is not possible.
    /// </summary>
    public async Task<string> PrepareDownloadInputAsync(
        string streamUrl,
        (string key, string value)[]? headers = null,
        string? playlistContent = null,
        CancellationToken cancellationToken = default)
    {
        streamUrl = NormalizeStreamUrl(streamUrl);
        if (!streamUrl.Contains(".m3u8", StringComparison.OrdinalIgnoreCase))
            return streamUrl;

        string? body = null;
        if (!string.IsNullOrWhiteSpace(playlistContent) &&
            playlistContent.Contains("#EXTM3U", StringComparison.OrdinalIgnoreCase))
        {
            body = playlistContent;
        }
        else
        {
            try
            {
                body = await requestHelper.GetAndValidateAsync(streamUrl, null, headers, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (HttpRequestException ex)
            {
                logger?.LogWarning(ex, "[DownloadClient-PrepareDownloadInputAsync] Remote playlist fetch failed.");
                if (!string.IsNullOrWhiteSpace(playlistContent))
                    body = playlistContent;
                else
                    throw new InvalidOperationException(
                        $"HLS-Playlist konnte nicht geladen werden: {ex.Message}. " +
                        "Cookies/Referer prüfen oder Captcha erneut lösen.",
                        ex);
            }
        }

        if (string.IsNullOrWhiteSpace(body) ||
            !body.Contains("#EXTM3U", StringComparison.OrdinalIgnoreCase))
        {
            ThrowIfChallengeHtml(body);
            return streamUrl;
        }

        string playlistBaseUrl = streamUrl;
        if (body.Contains("#EXT-X-STREAM-INF", StringComparison.OrdinalIgnoreCase))
        {
            string? variantUrl = TrySelectBestVariantUrl(body, streamUrl);
            if (!string.IsNullOrWhiteSpace(variantUrl))
            {
                try
                {
                    string mediaBody = await requestHelper
                        .GetAndValidateAsync(variantUrl, null, headers, cancellationToken)
                        .ConfigureAwait(false);

                    if (!string.IsNullOrWhiteSpace(mediaBody) &&
                        mediaBody.Contains("#EXTM3U", StringComparison.OrdinalIgnoreCase))
                    {
                        body = mediaBody;
                        playlistBaseUrl = variantUrl;
                    }
                    else
                    {
                        // Master lokal belassen – ffmpeg wählt die Variante selbst
                        playlistBaseUrl = streamUrl;
                    }
                }
                catch (HttpRequestException ex)
                {
                    logger?.LogWarning(
                        ex,
                        "[DownloadClient-PrepareDownloadInputAsync] Variant fetch failed; using master playlist.");
                    playlistBaseUrl = streamUrl;
                }
            }
        }

        // VOE CDN segments are signed (t=/s=/e=). Fetch playlist with cookies via HttpClient,
        // rewrite relative → absolute, write local m3u8. FFmpeg gets the LOCAL file WITHOUT
        // -headers (HTTP options on local -i → exit 8). Signed segment URLs need no Cookie.
        string rewritten = RewritePlaylistUris(body, playlistBaseUrl);
        string tempPath = Path.Combine(
            Path.GetTempPath(),
            $"serienstream-{Guid.NewGuid():N}.m3u8");
        await File.WriteAllTextAsync(tempPath, rewritten, cancellationToken).ConfigureAwait(false);
        logger?.LogInformation(
            "[DownloadClient-PrepareDownloadInputAsync] Local playlist for ffmpeg: {path}",
            tempPath);
        return tempPath;
    }

    private static void ThrowIfChallengeHtml(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
            return;

        if (body.Contains("<html", StringComparison.OrdinalIgnoreCase) ||
            body.Contains("cf-browser-verification", StringComparison.OrdinalIgnoreCase) ||
            body.Contains("ddos-guard", StringComparison.OrdinalIgnoreCase) ||
            body.Contains("just a moment", StringComparison.OrdinalIgnoreCase) ||
            body.Contains("403 Forbidden", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "Stream-URL lieferte eine Browser-Challenge/HTML statt einer m3u8-Playlist. " +
                "Cookies aus dem Captcha-Dialog fehlen oder sind abgelaufen – bitte Captcha erneut lösen.");
        }
    }

    private static string? TrySelectBestVariantUrl(string body, string masterUrl)
    {
        if (!body.Contains("#EXT-X-STREAM-INF", StringComparison.OrdinalIgnoreCase))
            return null;

        string? bestUri = null;
        long bestBandwidth = -1;
        var lines = body.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i];
            if (!line.StartsWith("#EXT-X-STREAM-INF", StringComparison.OrdinalIgnoreCase))
                continue;

            long bandwidth = 0;
            Match bwMatch = Regex.Match(line, @"BANDWIDTH=(\d+)", RegexOptions.IgnoreCase);
            if (bwMatch.Success)
                long.TryParse(bwMatch.Groups[1].Value, out bandwidth);

            if (i + 1 >= lines.Length)
                break;

            string variant = lines[i + 1];
            if (variant.StartsWith('#') || string.IsNullOrWhiteSpace(variant))
                continue;

            if (bandwidth >= bestBandwidth)
            {
                bestBandwidth = bandwidth;
                bestUri = variant;
            }
        }

        if (string.IsNullOrWhiteSpace(bestUri))
            return null;

        if (Uri.TryCreate(bestUri, UriKind.Absolute, out _))
            return bestUri;

        if (Uri.TryCreate(masterUrl, UriKind.Absolute, out Uri? baseUri) &&
            Uri.TryCreate(baseUri, bestUri, out Uri? absolute))
            return absolute.ToString();

        return null;
    }

    private static string RewritePlaylistUris(string body, string baseUrl)
    {
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out Uri? baseUri))
            return body;

        var sb = new StringBuilder();
        using var reader = new StringReader(body);
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith('#'))
            {
                // Rewrite URI="..." attributes inside tags (e.g. EXT-X-KEY, EXT-X-MAP)
                if (line.StartsWith('#') && line.Contains("URI=\"", StringComparison.OrdinalIgnoreCase))
                {
                    line = Regex.Replace(
                        line,
                        @"URI=""([^""]+)""",
                        m =>
                        {
                            string inner = m.Groups[1].Value;
                            if (Uri.TryCreate(inner, UriKind.Absolute, out _))
                                return m.Value;
                            if (Uri.TryCreate(baseUri, inner, out Uri? abs))
                                return $"URI=\"{abs}\"";
                            return m.Value;
                        },
                        RegexOptions.IgnoreCase);
                }

                sb.AppendLine(line);
                continue;
            }

            if (Uri.TryCreate(line, UriKind.Absolute, out _))
            {
                sb.AppendLine(line);
                continue;
            }

            if (Uri.TryCreate(baseUri, line, out Uri? absolute))
                sb.AppendLine(absolute.ToString());
            else
                sb.AppendLine(line);
        }

        return sb.ToString();
    }

    public Task DownloadAsync(
        string streamUrl,
        string filePath,
        (string key, string value)[]? headers = null,
        IProgress<EncodingProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        logger?.LogInformation("[DownloadClient-DownloadAsync] Starting to download & encode stream...");

        StringBuilder stderr = new();
        Process encoder = CreateEncoder(streamUrl, filePath, headers, (s, e) =>
        {
            if (e.Data is null)
                return;

            lock (stderr)
                stderr.AppendLine(e.Data);

            if (progress is null)
                return;

            Match match = FFmpegEncodingProgressRegex().Match(e.Data);
            if (!match.Success)
                return;

            int framesProcessed = match.Groups[1].Value.ToInt32();
            double fps = match.Groups[2].Value.ToDouble();
            double quality = match.Groups[3].Value.ToDouble();
            int outputFileSizeKb = match.Groups[4].Value.ToInt32();
            TimeSpan timeElapsed = match.Groups[5].Value.ToTimeSpan();
            double bitrateKbps = match.Groups[6].Value.ToDouble();
            double speedMultiplier = match.Groups[7].Value.ToDouble();

            progress.Report(new(
                framesProcessed: framesProcessed,
                fps: fps,
                quality: quality,
                outputFileSizeKb: outputFileSizeKb,
                timeElapsed: timeElapsed,
                bitrateKbps: bitrateKbps,
                speedMultiplier: speedMultiplier));
        });

        cancellationToken.Register(async () =>
        {
            try
            {
                encoder.Kill();
                await Task.Delay(1000, CancellationToken.None);

                if (File.Exists(filePath))
                    File.Delete(filePath);
            }
            catch (Exception ex)
            {
                logger?.LogError(ex, "[DownloadClient-OnDownloadCancellationTokenCanceled] Failed to kill encoder and delete file: {exception}", ex.Message);
            }
        });

        try
        {
            encoder.Start();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or FileNotFoundException or DirectoryNotFoundException)
        {
            throw new InvalidOperationException(
                $"FFmpeg konnte nicht gestartet werden („{ffmpegLocation}“). " +
                "Bitte den FFmpeg-Pfad in den Einstellungen prüfen oder FFmpeg installieren.",
                ex);
        }

        encoder.BeginErrorReadLine();

        return WaitForDownloadAsync(encoder, filePath, stderr, cancellationToken);
    }

    private static async Task WaitForDownloadAsync(
        Process encoder,
        string filePath,
        StringBuilder stderr,
        CancellationToken cancellationToken)
    {
        await encoder.WaitForExitAsync(cancellationToken).ConfigureAwait(false);

        string stderrText;
        lock (stderr)
            stderrText = stderr.ToString().Trim();

        if (encoder.ExitCode != 0)
            throw new InvalidOperationException(FormatFfmpegFailure(encoder.ExitCode, stderrText));

        if (!File.Exists(filePath) || new FileInfo(filePath).Length <= 0)
            throw new InvalidOperationException("Download abgeschlossen, aber Ausgabedatei fehlt oder ist leer.");
    }

    private static string FormatFfmpegFailure(int exitCode, string stderrText)
    {
        string detail = SummarizeFfmpegStderr(stderrText);
        string raw = TruncateFfmpegStderr(stderrText, 600);

        if (!string.IsNullOrWhiteSpace(detail) && !string.IsNullOrWhiteSpace(raw))
            return $"FFmpeg-Download fehlgeschlagen: {detail} (Exit-Code {exitCode}).\n{raw}";

        if (!string.IsNullOrWhiteSpace(detail))
            return $"FFmpeg-Download fehlgeschlagen: {detail} (Exit-Code {exitCode}).";

        if (!string.IsNullOrWhiteSpace(raw))
            return $"FFmpeg-Download fehlgeschlagen (Exit-Code {exitCode}).\n{raw}";

        return exitCode switch
        {
            251 or 403 =>
                "FFmpeg-Download fehlgeschlagen: vermutlich HTTP 403/Forbidden – Referer/Origin/Cookies fehlen oder Stream-URL ist abgelaufen (Exit-Code 251).",
            _ => $"FFmpeg-Download fehlgeschlagen (Exit-Code {exitCode})."
        };
    }

    private static string SummarizeFfmpegStderr(string stderrText)
    {
        if (string.IsNullOrWhiteSpace(stderrText))
            return string.Empty;

        string lower = stderrText.ToLowerInvariant();
        // Prefer option/protocol errors over naive "not found" → HTTP 404 mapping
        if (lower.Contains("option") && lower.Contains("not found"))
            return "Ungültige FFmpeg-Option (z. B. user_agent/referer/reconnect bei lokalem Input)";
        if (lower.Contains("403") || lower.Contains("forbidden"))
            return "HTTP 403 Forbidden (Referer/Origin/Cookies prüfen oder Captcha erneut lösen)";
        // Require HTTP status context; bare "not found" is often "Option … not found"
        if (lower.Contains("404") || lower.Contains("http error 404") || lower.Contains("server returned 404"))
            return "HTTP 404 – Stream-URL ungültig oder abgelaufen";
        if (lower.Contains("401") || lower.Contains("unauthorized"))
            return "HTTP 401 Unauthorized";
        if (lower.Contains("timed out") || lower.Contains("timeout"))
            return "Zeitüberschreitung beim Netzwerkabruf";
        if (lower.Contains("ssl") || lower.Contains("certificate"))
            return "SSL/Zertifikatsfehler";
        if (lower.Contains("invalid data") || lower.Contains("error opening"))
            return "Stream konnte nicht geöffnet werden (oft Challenge-/HTML statt Media – Cookies nötig)";

        // Take last meaningful non-stats line
        string? last = stderrText
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .LastOrDefault(l => !l.Contains("frame=", StringComparison.OrdinalIgnoreCase)
                                && !l.Contains("size=", StringComparison.OrdinalIgnoreCase));
        if (string.IsNullOrWhiteSpace(last))
            return string.Empty;

        return last.Length > 180 ? last[..177] + "…" : last;
    }

    private static string TruncateFfmpegStderr(string stderrText, int maxChars)
    {
        if (string.IsNullOrWhiteSpace(stderrText))
            return string.Empty;

        var lines = stderrText
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(l => !l.Contains("frame=", StringComparison.OrdinalIgnoreCase)
                        || l.Contains("error", StringComparison.OrdinalIgnoreCase)
                        || l.Contains("fail", StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (lines.Count == 0)
            return string.Empty;

        // Prefer the last ~12 relevant lines (HTTP errors usually appear near the end)
        string joined = string.Join("\n", lines.Count <= 12 ? lines : lines.TakeLast(12));
        if (joined.Length <= maxChars)
            return joined;

        return "…" + joined[^(maxChars - 1)..];
    }
}
