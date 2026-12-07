using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using SerienStream.App.Localization;
using SerienStream.App.Models;
using SerienStreamAPI.Client;

namespace SerienStream.App.Views;

public partial class CaptchaUnlockWindow : Window
{
    private static readonly string[] HosterPageMarkers =
    [
        "voe.", "streamtape.", "vidoza.", "dood.", "vide0.", "doodstream."
    ];

    private static readonly string[] CookieDomainHints =
    [
        "voe", "vide0", "streamtape", "vidoza", "dood",
        "serienstream", "aniworld", "cloudflare", "ddos-guard",
        "cloudwindow", "edgeon", "bandwidth", "cdn"
    ];

    private static readonly string BrowserUa =
        "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.4 Safari/605.1.15";

    private readonly string _episodeUrl;
    private readonly LocalizationService _localization;
    private string? _statusKey;
    private object[]? _statusArgs;
    private readonly DispatcherTimer _pollTimer;
    private bool _completed;
    private bool _promotedToHoster;
    private bool _waitingForBrowserCheck;
    private string? _pendingEmbedUrl;
    private DispatcherTimer? _embedWaitTimer;

    public string? HosterUrl { get; private set; }
    /// <summary>Hoster-Embed-Seite für ffmpeg Referer/Origin (nicht die m3u8-CDN-URL).</summary>
    public string? RefererPage { get; private set; }
    /// <summary>Cookie-Header aus dem WebView (cf_clearance / ddos-guard etc.) für ffmpeg.</summary>
    public string? CookieHeader { get; private set; }
    public string? UserAgent { get; private set; }
    /// <summary>Optional: m3u8-Text aus derselben WebView-Session (CORS erlauben vorausgesetzt).</summary>
    public string? PlaylistContent { get; private set; }
    public CaptchaUnlockOutcome Outcome { get; private set; } = CaptchaUnlockOutcome.Cancelled;

    public CaptchaUnlockWindow() : this("https://serienstream.to/", App.Services.GetRequiredService<LocalizationService>())
    {
    }

    public CaptchaUnlockWindow(string episodeUrl, LocalizationService localization)
    {
        _episodeUrl = episodeUrl;
        _localization = localization;
        InitializeComponent();
        ApplyChromeTexts();
        _localization.LanguageChanged += (_, _) => ApplyChromeTexts();
        SetStatus("Captcha.Status.LoadingPage");

        _pollTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _pollTimer.Tick += async (_, _) => await PollAsync();

        Opened += (_, _) =>
        {
            try { WebView.UserAgent = BrowserUa; } catch { /* adapter may not be ready */ }
            WebView.Source = new Uri(_episodeUrl);
            _pollTimer.Start();
        };

        Closing += (_, _) =>
        {
            _pollTimer.Stop();
            _embedWaitTimer?.Stop();
        };
    }

    private void OnNavigationStarted(object? sender, WebViewNavigationStartingEventArgs e)
    {
        if (e.Request is { } uri)
            TryAcceptHosterUrl(uri.ToString(), "Navigation");
    }

    private void OnNavigationCompleted(object? sender, WebViewNavigationCompletedEventArgs e)
    {
        if (_promotedToHoster)
        {
            SetStatus("Captcha.Status.HosterLoaded");
            _ = InjectHosterWatcherAsync();
            _ = CheckBrowserChallengeAsync();
        }
        else
        {
            SetStatus("Captcha.Status.PageLoaded");
            _ = InjectWatcherAsync();
        }
    }

    private void OnWebMessageReceived(object? sender, WebMessageReceivedEventArgs e)
    {
        var body = e.Body?.Trim();
        if (string.IsNullOrWhiteSpace(body))
            return;

        try
        {
            if (body.StartsWith('{'))
            {
                using var doc = JsonDocument.Parse(body);
                if (doc.RootElement.TryGetProperty("challenge", out var challengeProp) &&
                    challengeProp.ValueKind == JsonValueKind.True)
                {
                    MarkBrowserCheck(active: true);
                    return;
                }

                if (doc.RootElement.TryGetProperty("challenge", out var doneProp) &&
                    doneProp.ValueKind == JsonValueKind.False)
                {
                    MarkBrowserCheck(active: false);
                }

                if (doc.RootElement.TryGetProperty("url", out var urlProp))
                    TryAcceptHosterUrl(urlProp.GetString(), "Player-Frame");
            }
            else
            {
                TryAcceptHosterUrl(body.Trim('"'), "Player-Frame");
            }
        }
        catch
        {
            TryAcceptHosterUrl(body, "Player-Frame");
        }
    }

    private void OnWebResourceRequested(object? sender, WebResourceRequestedEventArgs e)
    {
        var url = e.Request?.Uri?.ToString();
        if (string.IsNullOrWhiteSpace(url))
            return;

        // Only sniff direct media – hoster HTML/challenge URLs must not reset timers
        // or be treated as ready embed pages while DDoS-Guard/CF runs.
        if (DownloadClient.IsDirectMediaUrl(url))
            TryAcceptHosterUrl(url, "Netzwerk");
    }

    private async Task InjectWatcherAsync()
    {
        try
        {
            await WebView.InvokeScript(
                """
                (function () {
                  if (window.__ssHosterWatch) return true;
                  window.__ssHosterWatch = true;
                  function isUseful(u) {
                    if (!u) return false;
                    u = String(u).toLowerCase();
                    return u.indexOf('.m3u8') >= 0 || u.indexOf('.mp4') >= 0 ||
                           u.indexOf('/e/') >= 0 || u.indexOf('/v/') >= 0 ||
                           u.indexOf('voe.') >= 0 || u.indexOf('streamtape.') >= 0 ||
                           u.indexOf('vidoza.') >= 0 || u.indexOf('dood.') >= 0 ||
                           u.indexOf('vide0.') >= 0;
                  }
                  function check() {
                    try {
                      var f = document.getElementById('player-iframe');
                      if (!f) return;
                      var u = f.src || '';
                      try { if (f.contentWindow && f.contentWindow.location) u = f.contentWindow.location.href || u; } catch (_) {}
                      if (isUseful(u) && window.invokeCSharpAction) {
                        window.invokeCSharpAction(JSON.stringify({ url: u }));
                      }
                    } catch (_) {}
                  }
                  setInterval(check, 1200);
                  check();
                  return true;
                })();
                """);
        }
        catch
        {
            // Script injection can fail before adapter is ready; polling still helps.
        }
    }

    private async Task InjectHosterWatcherAsync()
    {
        try
        {
            await WebView.InvokeScript(
                """
                (function () {
                  if (window.__ssMediaWatch) return true;
                  window.__ssMediaWatch = true;
                  function isChallenge() {
                    try {
                      var t = (document.title || '') + ' ' + (document.body && document.body.innerText ? document.body.innerText.slice(0, 500) : '');
                      t = t.toLowerCase();
                      return t.indexOf('checking your browser') >= 0 ||
                             t.indexOf('just a moment') >= 0 ||
                             t.indexOf('please wait a few seconds') >= 0 ||
                             t.indexOf('ddos-guard') >= 0 ||
                             !!document.querySelector('#challenge-form, .cf-browser-verification, #cf-challenge-running');
                    } catch (_) { return false; }
                  }
                  function reportChallenge() {
                    if (!window.invokeCSharpAction) return;
                    window.invokeCSharpAction(JSON.stringify({ challenge: !!isChallenge() }));
                  }
                  function sniffMedia() {
                    try {
                      var entries = performance.getEntriesByType('resource') || [];
                      for (var i = 0; i < entries.length; i++) {
                        var u = entries[i].name || '';
                        if (u.indexOf('.m3u8') >= 0 || u.indexOf('.mp4') >= 0) {
                          if (window.invokeCSharpAction)
                            window.invokeCSharpAction(JSON.stringify({ url: u, challenge: false }));
                          return;
                        }
                      }
                    } catch (_) {}
                  }
                  setInterval(function () {
                    reportChallenge();
                    if (!isChallenge()) sniffMedia();
                  }, 1500);
                  reportChallenge();
                  return true;
                })();
                """);
        }
        catch
        {
            // ignore
        }
    }

    private async Task CheckBrowserChallengeAsync()
    {
        try
        {
            var result = await WebView.InvokeScript(
                """
                (function () {
                  try {
                    var t = (document.title || '') + ' ' + (document.body && document.body.innerText ? document.body.innerText.slice(0, 500) : '');
                    t = t.toLowerCase();
                    return (t.indexOf('checking your browser') >= 0 ||
                            t.indexOf('just a moment') >= 0 ||
                            t.indexOf('please wait a few seconds') >= 0 ||
                            t.indexOf('ddos-guard') >= 0) ? '1' : '0';
                  } catch (_) { return '0'; }
                })();
                """);

            var active = (result ?? "").Trim().Trim('"') == "1";
            MarkBrowserCheck(active);
            if (!active && !string.IsNullOrWhiteSpace(_pendingEmbedUrl))
                EnsureEmbedWaitTimer();
        }
        catch
        {
            // ignore
        }
    }

    private void MarkBrowserCheck(bool active)
    {
        if (_completed)
            return;

        _waitingForBrowserCheck = active;
        if (active)
        {
            _embedWaitTimer?.Stop();
            SetStatus("Captcha.Status.BrowserCheckRunning");
        }
        else if (_promotedToHoster)
        {
            SetStatus("Captcha.Status.BrowserCheckDone");
            EnsureEmbedWaitTimer();
        }
    }

    private async Task PollAsync()
    {
        if (_completed)
            return;

        try
        {
            if (_promotedToHoster)
            {
                // While the check runs, avoid heavy scripting; only lightweight challenge probe.
                await CheckBrowserChallengeAsync();
                if (_waitingForBrowserCheck)
                    return;

                var media = await WebView.InvokeScript(
                    """
                    (function () {
                      try {
                        var entries = performance.getEntriesByType('resource') || [];
                        for (var i = 0; i < entries.length; i++) {
                          var u = entries[i].name || '';
                          if (u.indexOf('.m3u8') >= 0 || u.indexOf('.mp4') >= 0) return u;
                        }
                      } catch (_) {}
                      return '';
                    })();
                    """);

                if (!string.IsNullOrWhiteSpace(media))
                {
                    var url = media.Trim().Trim('"');
                    url = Regex.Unescape(url);
                    TryAcceptHosterUrl(url, "Polling");
                }

                return;
            }

            var result = await WebView.InvokeScript(
                """
                (function () {
                  var f = document.getElementById('player-iframe');
                  if (!f) return '';
                  var u = f.src || '';
                  try { if (f.contentWindow && f.contentWindow.location) u = f.contentWindow.location.href || u; } catch (_) {}
                  return u || '';
                })();
                """);

            if (!string.IsNullOrWhiteSpace(result))
            {
                var url = result.Trim().Trim('"');
                url = Regex.Unescape(url);
                TryAcceptHosterUrl(url, "Polling");
            }
        }
        catch
        {
            // ignore transient script errors
        }
    }

    private static bool IsChallengeOrNoiseUrl(string url)
    {
        return url.Contains("cdn-cgi", StringComparison.OrdinalIgnoreCase) ||
               url.Contains("challenge-platform", StringComparison.OrdinalIgnoreCase) ||
               url.Contains("__cf_chl", StringComparison.OrdinalIgnoreCase) ||
               url.Contains("ddos-guard", StringComparison.OrdinalIgnoreCase) ||
               url.Contains("/.well-known/", StringComparison.OrdinalIgnoreCase);
    }

    private void TryAcceptHosterUrl(string? url, string source)
    {
        if (_completed || string.IsNullOrWhiteSpace(url))
            return;

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return;

        if (uri.Scheme is not ("http" or "https"))
            return;

        if (IsChallengeOrNoiseUrl(url))
            return;

        var host = uri.Host.ToLowerInvariant();
        var isMedia = DownloadClient.IsDirectMediaUrl(url);
        var isHosterEmbed = HosterPageMarkers.Any(m => host.Contains(m, StringComparison.Ordinal)) &&
                            (url.Contains("/e/", StringComparison.OrdinalIgnoreCase) ||
                             url.Contains("/v/", StringComparison.OrdinalIgnoreCase));
        var isVoeHostLanding = host.Contains("voe", StringComparison.Ordinal) &&
                               !isMedia &&
                               (uri.AbsolutePath == "/" || string.IsNullOrEmpty(uri.AbsolutePath.Trim('/')));

        // Direct media URLs (any CDN) are ideal – accept immediately.
        // VOE-Beacons mit mu=…master.m3u8 werden hier auf die echte CDN-URL normalisiert.
        if (isMedia)
        {
            Accept(DownloadClient.NormalizeStreamUrl(url), source);
            return;
        }

        // Promote hoster embed out of the SerienStream iframe so DDoS-Guard/CF can finish
        // as a first-party top-level navigation (iframe challenges often loop forever).
        if (isHosterEmbed && !_promotedToHoster)
        {
            PromoteToHoster(url);
            return;
        }

        if (isHosterEmbed || (isVoeHostLanding && _promotedToHoster))
        {
            _pendingEmbedUrl = isHosterEmbed ? url : (_pendingEmbedUrl ?? url);
            HosterUrl = _pendingEmbedUrl;
            RefererPage = _pendingEmbedUrl;
            ConfirmButton.IsEnabled = true;

            if (!_waitingForBrowserCheck)
            {
                SetStatus("Captcha.Status.PlayerDetected");
                EnsureEmbedWaitTimer();
            }
        }
    }

    private void PromoteToHoster(string url)
    {
        if (_promotedToHoster || _completed)
            return;

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return;

        _promotedToHoster = true;
        _waitingForBrowserCheck = true;
        _pendingEmbedUrl = url;
        HosterUrl = url;
        RefererPage = url;
        ConfirmButton.IsEnabled = true;
        _embedWaitTimer?.Stop();
        SetStatus("Captcha.Status.HosterTopLevel");

        // Pause iframe polling briefly; resumed via same timer after navigation.
        try { WebView.UserAgent = BrowserUa; } catch { /* ignore */ }
        WebView.Navigate(uri);
    }

    private void EnsureEmbedWaitTimer()
    {
        if (_completed || _waitingForBrowserCheck || string.IsNullOrWhiteSpace(_pendingEmbedUrl))
            return;

        _embedWaitTimer ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(18) };
        _embedWaitTimer.Stop();
        _embedWaitTimer.Tick -= OnEmbedWaitElapsed;
        _embedWaitTimer.Tick += OnEmbedWaitElapsed;
        _embedWaitTimer.Start();
    }

    private void OnEmbedWaitElapsed(object? sender, EventArgs e)
    {
        _embedWaitTimer?.Stop();
        if (_completed || _waitingForBrowserCheck)
            return;

        if (!string.IsNullOrWhiteSpace(_pendingEmbedUrl))
        {
            SetStatus("Captcha.Status.NoDirectUrl");
            Accept(_pendingEmbedUrl, "Hoster-Seite");
        }
    }

    private void Accept(string url, string source)
    {
        if (_completed)
            return;

        _completed = true;
        _pollTimer.Stop();
        _embedWaitTimer?.Stop();
        HosterUrl = DownloadClient.NormalizeStreamUrl(url);
        var isMedia = DownloadClient.IsDirectMediaUrl(HosterUrl);
        RefererPage = !string.IsNullOrWhiteSpace(_pendingEmbedUrl)
            ? _pendingEmbedUrl
            : isMedia ? "https://voe.sx/" : url;
        Outcome = CaptchaUnlockOutcome.Unlocked;
        SetStatus("Captcha.Status.StreamDetected", source);
        ConfirmButton.IsEnabled = true;

        _ = FinishUnlockedAsync();
    }

    private async Task FinishUnlockedAsync()
    {
        await CaptureWebViewSessionAsync().ConfigureAwait(true);

        if (HosterUrl is not null && Outcome == CaptchaUnlockOutcome.Unlocked)
            Close(CaptchaUnlockOutcome.Unlocked);
    }

    private async Task CaptureWebViewSessionAsync()
    {
        UserAgent = string.IsNullOrWhiteSpace(WebView.UserAgent) ? BrowserUa : WebView.UserAgent;

        try
        {
            var mgr = WebView.TryGetCookieManager();
            if (mgr is null)
            {
                // Fallback: non-HttpOnly cookies only
                CookieHeader = await TryReadDocumentCookiesAsync().ConfigureAwait(true);
            }
            else
            {
                var cookies = await mgr.GetCookiesAsync().ConfigureAwait(true);
                // GetCookiesAsync liefert den gesamten Jar (kein Domain-Filter in der API).
                // Wir bauen den Cookie-Header für Hoster + CDN manuell (Parent-Domain-Cookies
                // werden mitgeschickt, auch wenn der Stream auf cloudwindow-route liegt).
                CookieHeader = BuildCookieHeader(cookies, HosterUrl, RefererPage);
                if (string.IsNullOrWhiteSpace(CookieHeader))
                    CookieHeader = await TryReadDocumentCookiesAsync().ConfigureAwait(true);
            }
        }
        catch
        {
            try
            {
                CookieHeader = await TryReadDocumentCookiesAsync().ConfigureAwait(true);
            }
            catch
            {
                // best-effort
            }
        }

        if (HosterUrl is not null &&
            HosterUrl.Contains(".m3u8", StringComparison.OrdinalIgnoreCase))
        {
            SetStatus("Captcha.Status.LoadingPlaylist");
            PlaylistContent = await TryFetchPlaylistViaWebViewAsync(HosterUrl).ConfigureAwait(true);
        }
    }

    private async Task<string?> TryFetchPlaylistViaWebViewAsync(string mediaUrl)
    {
        try
        {
            // Sync XHR: InvokeScript kann kein echtes async/await zurückgeben.
            // credentials=true nutzt dieselbe Cookie-Session wie der Player.
            var payload = JsonSerializer.Serialize(mediaUrl);
            var script =
                "(function(){try{" +
                "var u=" + payload + ";" +
                "var x=new XMLHttpRequest();" +
                "x.open('GET',u,false);" +
                "x.withCredentials=true;" +
                "x.setRequestHeader('Accept','application/vnd.apple.mpegurl,application/x-mpegURL,*/*');" +
                "x.send(null);" +
                "if(x.status>=200&&x.status<300&&x.responseText&&x.responseText.indexOf('#EXTM3U')>=0)" +
                "return x.responseText;" +
                "return '';" +
                "}catch(e){return '';}})();";

            var raw = await WebView.InvokeScript(script).ConfigureAwait(true);
            var text = UnwrapScriptString(raw);
            if (!string.IsNullOrWhiteSpace(text) &&
                text.Contains("#EXTM3U", StringComparison.OrdinalIgnoreCase))
                return text;
        }
        catch
        {
            // CORS oder Adapter-Fehler – HttpClient-Materialisierung ist Fallback
        }

        return null;
    }

    private static string? UnwrapScriptString(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        var text = raw.Trim();
        if (text.Length >= 2 && text[0] == '"' && text[^1] == '"')
        {
            try { text = JsonSerializer.Deserialize<string>(text) ?? text; }
            catch { text = text.Trim('"'); }
        }

        return string.IsNullOrWhiteSpace(text) ? null : text;
    }

    private async Task<string?> TryReadDocumentCookiesAsync()
    {
        try
        {
            var raw = await WebView.InvokeScript("document.cookie || ''");
            var cookie = raw?.Trim().Trim('"');
            return string.IsNullOrWhiteSpace(cookie) ? null : cookie;
        }
        catch
        {
            return null;
        }
    }

    private static string? BuildCookieHeader(
        IReadOnlyList<Cookie> cookies,
        string? hosterUrl,
        string? refererPage)
    {
        if (cookies.Count == 0)
            return null;

        var hosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var url in new[] { hosterUrl, refererPage })
        {
            if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
                hosts.Add(uri.Host);
        }

        bool IsRelevant(Cookie c)
        {
            var domain = (c.Domain ?? string.Empty).TrimStart('.').ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(domain))
                return false;

            if (hosts.Any(h => h.Equals(domain, StringComparison.OrdinalIgnoreCase) ||
                               h.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase) ||
                               domain.EndsWith("." + h, StringComparison.OrdinalIgnoreCase) ||
                               h.Contains(domain, StringComparison.OrdinalIgnoreCase)))
                return true;

            return CookieDomainHints.Any(hint => domain.Contains(hint, StringComparison.Ordinal));
        }

        // Keep first value per name (WebView may return duplicates across paths)
        string? Build(IEnumerable<Cookie> source)
        {
            var pairs = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var cookie in source)
            {
                if (string.IsNullOrWhiteSpace(cookie.Name) || !seen.Add(cookie.Name))
                    continue;
                pairs.Add($"{cookie.Name}={cookie.Value}");
            }

            return pairs.Count == 0 ? null : string.Join("; ", pairs);
        }

        var filtered = Build(cookies.Where(IsRelevant));
        if (!string.IsNullOrWhiteSpace(filtered))
            return filtered;

        // Fallback: gesamter Jar – ffmpeg/CDN ignorieren unpassende Namen meist
        return Build(cookies);
    }

    private void OnPauseAll(object? sender, RoutedEventArgs e)
    {
        _completed = true;
        _pollTimer.Stop();
        _embedWaitTimer?.Stop();
        HosterUrl = null;
        Outcome = CaptchaUnlockOutcome.PauseAll;
        Close(CaptchaUnlockOutcome.PauseAll);
    }

    private void OnCancel(object? sender, RoutedEventArgs e)
    {
        HosterUrl = null;
        Outcome = CaptchaUnlockOutcome.Cancelled;
        Close(CaptchaUnlockOutcome.Cancelled);
    }

    private async void OnConfirm(object? sender, RoutedEventArgs e)
    {
        if (_completed && Outcome == CaptchaUnlockOutcome.Unlocked)
            return;

        if (string.IsNullOrWhiteSpace(HosterUrl))
        {
            SetStatus("Captcha.Status.NoUrlYet");
            return;
        }

        _completed = true;
        _pollTimer.Stop();
        _embedWaitTimer?.Stop();
        if (!string.IsNullOrWhiteSpace(HosterUrl))
            HosterUrl = DownloadClient.NormalizeStreamUrl(HosterUrl);
        RefererPage ??= _pendingEmbedUrl ?? HosterUrl;
        Outcome = CaptchaUnlockOutcome.Unlocked;
        SetStatus("Captcha.Status.AdoptingSession");
        await CaptureWebViewSessionAsync();
        Close(CaptchaUnlockOutcome.Unlocked);
    }

    private void SetStatus(string key, params object[] args)
    {
        _statusKey = key;
        _statusArgs = args;
        StatusText.Text = args.Length > 0
            ? _localization.Format(key, args)
            : _localization.Get(key);
    }

    private void ApplyChromeTexts()
    {
        Title = _localization.Get("Captcha.Title");
        if (_statusKey is not null)
        {
            StatusText.Text = _statusArgs is { Length: > 0 } args
                ? _localization.Format(_statusKey, args)
                : _localization.Get(_statusKey);
        }
    }
}
