using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia.Threading;
using SerienStream.App.Localization;
using SerienStream.App.Models;
using SerienStreamAPI.Client;
using SerienStreamAPI.Enums;
using SerienStreamAPI.Exceptions;
using SerienStreamAPI.Models;

namespace SerienStream.App.Services;

public class DownloadQueueService : IDisposable, INotifyPropertyChanged
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly SettingsService _settingsService;
    private readonly CatalogService _catalogService;
    private readonly HistoryService _historyService;
    private readonly CaptchaUnlockService _captchaUnlockService;
    private readonly LocalizationService _localization;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private CancellationTokenSource? _workerCts;
    private CancellationTokenSource? _currentJobCts;
    private Task? _workerTask;
    private bool _disposed;
    private bool _isPaused = true;

    public ObservableCollection<DownloadJob> Jobs { get; } = [];

    public bool IsPaused
    {
        get => _isPaused;
        private set
        {
            if (_isPaused == value)
                return;
            _isPaused = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsRunning));
        }
    }

    public bool IsRunning => !IsPaused;

    public event PropertyChangedEventHandler? PropertyChanged;

    public DownloadQueueService(
        SettingsService settingsService,
        CatalogService catalogService,
        HistoryService historyService,
        CaptchaUnlockService captchaUnlockService,
        LocalizationService localization)
    {
        _settingsService = settingsService;
        _catalogService = catalogService;
        _historyService = historyService;
        _captchaUnlockService = captchaUnlockService;
        _localization = localization;
        _localization.LanguageChanged += (_, _) => RefreshLocalizedProgress();
    }

    public void Load()
    {
        AppPaths.EnsureRoot();
        Jobs.Clear();

        if (!File.Exists(AppPaths.QueueFile))
            return;

        try
        {
            var json = File.ReadAllText(AppPaths.QueueFile);
            var list = JsonSerializer.Deserialize<List<DownloadJob>>(json, JsonOptions) ?? [];
            foreach (var job in list)
            {
                if (job.Status is DownloadJobStatus.Running)
                    job.Status = DownloadJobStatus.Queued;
                Jobs.Add(job);
            }
        }
        catch
        {
            // ignore corrupt queue
        }

        // Queue stays paused until the user starts it explicitly.
        IsPaused = true;
    }

    public void Enqueue(DownloadJob job)
    {
        Jobs.Add(job);
        Persist();
        // Do not auto-start; user starts the queue manually.
    }

    public void EnqueueMany(IEnumerable<DownloadJob> jobs)
    {
        foreach (var job in jobs)
            Jobs.Add(job);
        Persist();
    }

    public void StartQueue()
    {
        IsPaused = false;
        StartWorker();
    }

    public void PauseQueue()
    {
        IsPaused = true;
        _currentJobCts?.Cancel();

        foreach (var running in Jobs.Where(j => j.Status == DownloadJobStatus.Running).ToList())
        {
            running.Status = DownloadJobStatus.Queued;
            SetProgress(running, LocalizationKeys.ProgressPaused);
            running.ProgressPercent = 0;
        }

        Persist();
    }

    public void Cancel(DownloadJob job)
    {
        if (job.Status == DownloadJobStatus.Running)
            _currentJobCts?.Cancel();

        if (job.Status is DownloadJobStatus.Queued or DownloadJobStatus.Running)
        {
            job.Status = DownloadJobStatus.Cancelled;
            SetProgress(job, LocalizationKeys.ProgressCancelled);
            Persist();
        }
    }

    public void Retry(DownloadJob job)
    {
        if (job.Status is not (DownloadJobStatus.Failed or DownloadJobStatus.Cancelled or DownloadJobStatus.Completed))
            return;

        // Bestehende Ausgabe entfernen, damit ein erneuter Lauf nicht auf einer alten/leeren Datei „fertig“ wirkt.
        TryDeleteOutput(job.FilePath);

        job.Status = DownloadJobStatus.Queued;
        job.ErrorMessage = null;
        job.ProgressPercent = 0;
        SetProgress(job, null);
        job.CompletedAt = null;
        Persist();
        if (!IsPaused)
            StartWorker();
    }

    public void Remove(DownloadJob job)
    {
        if (job.Status == DownloadJobStatus.Running)
            return;

        Jobs.Remove(job);
        Persist();
    }

    public void ClearFinished()
    {
        var finished = Jobs
            .Where(j => j.Status is DownloadJobStatus.Completed or DownloadJobStatus.Failed or DownloadJobStatus.Cancelled)
            .ToList();
        foreach (var job in finished)
            Jobs.Remove(job);
        Persist();
    }

    private void StartWorker()
    {
        if (IsPaused)
            return;

        if (_workerTask is { IsCompleted: false })
            return;

        _workerCts = new CancellationTokenSource();
        _workerTask = Task.Run(() => WorkerLoopAsync(_workerCts.Token));
    }

    private async Task WorkerLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            if (IsPaused)
                break;

            var next = Jobs.FirstOrDefault(j => j.Status == DownloadJobStatus.Queued);
            if (next is null)
            {
                await Task.Delay(500, token).ConfigureAwait(false);
                if (IsPaused || !Jobs.Any(j => j.Status == DownloadJobStatus.Queued))
                    break;
                continue;
            }

            await ProcessJobAsync(next, token).ConfigureAwait(false);
        }
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    private async Task ProcessJobAsync(DownloadJob job, CancellationToken workerToken)
    {
        await _gate.WaitAsync(workerToken).ConfigureAwait(false);
        try
        {
            if (job.Status != DownloadJobStatus.Queued)
                return;

            _currentJobCts = CancellationTokenSource.CreateLinkedTokenSource(workerToken);
            var ct = _currentJobCts.Token;

            await UpdateUiAsync(() =>
            {
                job.Status = DownloadJobStatus.Running;
                SetProgress(job, LocalizationKeys.ProgressStarting);
                job.ProgressPercent = 0;
            }).ConfigureAwait(false);
            Persist();

            var settings = _settingsService.Current;
            Directory.CreateDirectory(settings.DownloadFolder);

            var ffmpegPath = FfmpegLocator.ResolveOrThrow(settings.FfmpegPath);
            var downloadClient = new DownloadClient(
                ffmpegLocation: ffmpegPath,
                ignoreCertificateValidation: settings.IgnoreCertificateValidation);

            await UpdateUiAsync(() => SetProgress(job, LocalizationKeys.ProgressLoadingStreamInfo)).ConfigureAwait(false);

            VideoDetails details = job.IsMovie
                ? await _catalogService.GetMovieVideoInfoAsync(job.SeriesSlug, job.EpisodeNumber, ct)
                : await _catalogService.GetEpisodeVideoInfoAsync(job.SeriesSlug, job.Season, job.EpisodeNumber, ct);

            var preferredAudio = job.PreferredAudio ?? settings.PreferredAudioLanguage;
            var preferredHosters = job.PreferredHoster is { } h
                ? new List<Hoster> { h }.Concat(settings.PreferredHosters).Distinct().ToList()
                : settings.PreferredHosters;

            var (stream, streamUrl, refererPage, cookieHeader, userAgent, playlistContent) =
                await ExtractWithFallbackAsync(
                    downloadClient,
                    details.Streams,
                    preferredAudio,
                    preferredHosters,
                    job,
                    ct).ConfigureAwait(false);

            var fileName = FormatFileName(settings.FileNamePattern, job);
            var filePath = Path.Combine(settings.DownloadFolder, SanitizeFileName(fileName));
            job.FilePath = filePath;
            // Neustart/Retry: alte Datei weg, sonst wirkt ein Sofort-Ende wie „Completed“.
            TryDeleteOutput(filePath);

            await UpdateUiAsync(() => SetProgress(job, LocalizationKeys.ProgressDownloading)).ConfigureAwait(false);

            var progress = new Progress<EncodingProgress>(p =>
            {
                Dispatcher.UIThread.Post(() =>
                {
                    job.ProgressMessageKey = null;
                    job.ProgressMessageArgs = null;
                    job.ProgressText =
                        $"{p.TimeElapsed:hh\\:mm\\:ss} · {p.SpeedMultiplier:0.0}x · {p.OutputFileSizeKb} KB";
                    // FFmpeg doesn't give total duration reliably; pulse progress by size/time
                    job.ProgressPercent = Math.Min(95, job.ProgressPercent < 5 ? 5 : job.ProgressPercent + 0.2);
                });
            });

            streamUrl = DownloadClient.NormalizeStreamUrl(streamUrl);

            var downloadHeaders = DownloadClient.StreamDownloadHeadersFor(
                streamUrl,
                refererPage,
                cookieHeader,
                userAgent);

            // Playlist mit Cookies laden, lokal (absolute Segment-URLs) an ffmpeg – ohne -headers.
            await UpdateUiAsync(() => SetProgress(job, LocalizationKeys.ProgressPreparingPlaylist)).ConfigureAwait(false);
            streamUrl = await downloadClient
                .PrepareDownloadInputAsync(streamUrl, downloadHeaders, playlistContent, ct)
                .ConfigureAwait(false);

            await UpdateUiAsync(() => SetProgress(job, LocalizationKeys.ProgressDownloading)).ConfigureAwait(false);
            await downloadClient.DownloadAsync(streamUrl, filePath, downloadHeaders, progress, ct).ConfigureAwait(false);

            if (!File.Exists(filePath) || new FileInfo(filePath).Length <= 0)
                throw new InvalidOperationException(_localization.Get("Error.DownloadMissingFile"));

            await UpdateUiAsync(() =>
            {
                job.Status = DownloadJobStatus.Completed;
                job.ProgressPercent = 100;
                SetProgress(job, LocalizationKeys.ProgressDone);
                job.CompletedAt = DateTime.UtcNow;
            }).ConfigureAwait(false);

            await UpdateUiAsync(() =>
            {
                _historyService.Add(new HistoryEntry
                {
                    SeriesTitle = job.SeriesTitle,
                    EpisodeTitle = job.EpisodeTitle,
                    Season = job.Season,
                    EpisodeNumber = job.EpisodeNumber,
                    IsMovie = job.IsMovie,
                    FilePath = filePath,
                    Hoster = stream.Hoster,
                    AudioLanguage = stream.Language.Audio,
                    CompletedAt = DateTime.UtcNow,
                    Success = true
                });
            }).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            await UpdateUiAsync(() =>
            {
                if (IsPaused)
                {
                    if (job.Status != DownloadJobStatus.Queued)
                        job.Status = DownloadJobStatus.Queued;
                    if (string.IsNullOrWhiteSpace(job.ProgressMessageKey) ||
                        job.ProgressMessageKey is LocalizationKeys.ProgressStarting or LocalizationKeys.ProgressCaptchaRequired)
                        SetProgress(job, LocalizationKeys.ProgressPaused);
                }
                else
                {
                    job.Status = DownloadJobStatus.Cancelled;
                    SetProgress(job, LocalizationKeys.ProgressCancelled);
                }
            }).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            var message = ex switch
            {
                RedirectCaptchaRequiredException => ex.Message,
                UrlExtractionFailedException => _localization.Get("Error.HosterUrlExtraction"),
                _ => ex.Message
            };

            await UpdateUiAsync(() =>
            {
                job.Status = DownloadJobStatus.Failed;
                job.ErrorMessage = message;
                SetProgress(job, LocalizationKeys.ProgressError);
                job.CompletedAt = DateTime.UtcNow;

                _historyService.Add(new HistoryEntry
                {
                    SeriesTitle = job.SeriesTitle,
                    EpisodeTitle = job.EpisodeTitle,
                    Season = job.Season,
                    EpisodeNumber = job.EpisodeNumber,
                    IsMovie = job.IsMovie,
                    FilePath = job.FilePath ?? string.Empty,
                    CompletedAt = DateTime.UtcNow,
                    Success = false,
                    ErrorMessage = message
                });
            }).ConfigureAwait(false);
        }
        finally
        {
            _currentJobCts?.Dispose();
            _currentJobCts = null;
            Persist();
            _gate.Release();
        }
    }

    private async Task<(VideoStream Stream, string StreamUrl, string? RefererPage, string? CookieHeader, string? UserAgent, string? PlaylistContent)> ExtractWithFallbackAsync(
        DownloadClient downloadClient,
        IEnumerable<VideoStream> streams,
        Language preferredAudio,
        IReadOnlyList<Hoster> preferredHosters,
        DownloadJob job,
        CancellationToken ct)
    {
        var list = streams.ToList();
        var byLang = list.Where(s => s.Language.Audio == preferredAudio).ToList();
        var pool = byLang.Count > 0 ? byLang : list;

        var ordered = preferredHosters
            .SelectMany(h => pool.Where(s => s.Hoster == h))
            .Concat(pool.Where(s => !preferredHosters.Contains(s.Hoster)))
            .Distinct()
            .ToList();

        if (ordered.Count == 0)
            throw new InvalidOperationException(_localization.Get("Error.NoMatchingStream"));

        Exception? lastError = null;
        var captchaSeen = false;

        foreach (var stream in ordered)
        {
            try
            {
                await UpdateUiAsync(() => SetProgress(job, LocalizationKeys.ProgressExtractingUrl, stream.Hoster))
                    .ConfigureAwait(false);
                var url = await ExtractStreamUrlAsync(downloadClient, stream, ct).ConfigureAwait(false);
                // stream.VideoUrl is often a SerienStream redirect – DownloadClient maps that to a hoster referer
                return (stream, DownloadClient.NormalizeStreamUrl(url), stream.VideoUrl, null, null, null);
            }
            catch (RedirectCaptchaRequiredException ex)
            {
                captchaSeen = true;
                lastError = ex;
            }
            catch (Exception ex)
            {
                lastError = ex;
            }
        }

        if (captchaSeen)
        {
            await UpdateUiAsync(() => SetProgress(job, LocalizationKeys.ProgressCaptchaRequired)).ConfigureAwait(false);
            var unlock = await _captchaUnlockService.RequestUnlockAsync(
                job.SeriesSlug,
                job.Season,
                job.EpisodeNumber,
                job.IsMovie,
                ordered[0].Hoster,
                ct).ConfigureAwait(false);

            if (unlock.Outcome == CaptchaUnlockOutcome.PauseAll)
            {
                await UpdateUiAsync(() =>
                {
                    PauseQueue();
                    job.Status = DownloadJobStatus.Queued;
                    SetProgress(job, LocalizationKeys.ProgressPausedCaptcha);
                    job.ProgressPercent = 0;
                }).ConfigureAwait(false);
                throw new OperationCanceledException(_localization.Get("Error.QueuePausedCaptcha"));
            }

            if (unlock.Outcome == CaptchaUnlockOutcome.Unlocked &&
                !string.IsNullOrWhiteSpace(unlock.HosterUrl))
            {
                var unlockedUrl = DownloadClient.NormalizeStreamUrl(unlock.HosterUrl);
                var stream = ordered[0];
                var cookies = unlock.CookieHeader;
                var ua = unlock.UserAgent;
                var playlist = unlock.PlaylistContent;

                // Direct media URL sniffed from the WebView player – best case
                if (DownloadClient.IsDirectMediaUrl(unlockedUrl))
                {
                    await UpdateUiAsync(() => SetProgress(
                            job,
                            string.IsNullOrWhiteSpace(cookies)
                                ? LocalizationKeys.ProgressDirectUrl
                                : LocalizationKeys.ProgressDirectUrlCookies))
                        .ConfigureAwait(false);
                    var referer = !string.IsNullOrWhiteSpace(unlock.RefererPage)
                        ? unlock.RefererPage
                        : "https://voe.sx/";
                    return (stream, unlockedUrl, referer, cookies, ua, playlist);
                }

                await UpdateUiAsync(() => SetProgress(job, LocalizationKeys.ProgressExtractingUrlUnlocked, stream.Hoster))
                    .ConfigureAwait(false);
                var url = await ExtractStreamUrlAsync(downloadClient, stream.Hoster, unlockedUrl, ct)
                    .ConfigureAwait(false);
                return (stream, DownloadClient.NormalizeStreamUrl(url), unlockedUrl, cookies, ua, playlist);
            }
        }

        throw lastError ?? new UrlExtractionFailedException(job.SeriesSlug, _localization.Get("Error.HosterUrlNotExtractable"));
    }

    private Task<string> ExtractStreamUrlAsync(
        DownloadClient downloadClient,
        VideoStream stream,
        CancellationToken ct) =>
        ExtractStreamUrlAsync(downloadClient, stream.Hoster, stream.VideoUrl, ct);

    private Task<string> ExtractStreamUrlAsync(
        DownloadClient downloadClient,
        Hoster hoster,
        string videoUrl,
        CancellationToken ct) =>
        hoster switch
        {
            Hoster.VOE => downloadClient.GetVoeStreamUrlAsync(videoUrl, ct),
            Hoster.Streamtape => downloadClient.GetStreamtapeStreamUrlAsync(videoUrl, ct),
            Hoster.Doodstream => downloadClient.GetDoodstreamStreamUrlAsync(videoUrl, ct),
            Hoster.Vidoza => downloadClient.GetVidozaStreamUrlAsync(videoUrl, ct),
            _ => throw new InvalidOperationException(_localization.Format("Error.HosterUnsupported", hoster))
        };

    private static string FormatFileName(string pattern, DownloadJob job)
    {
        var name = pattern
            .Replace("{series}", SanitizeFileName(job.SeriesSlug), StringComparison.OrdinalIgnoreCase)
            .Replace("{title}", SanitizeFileName(job.EpisodeTitle), StringComparison.OrdinalIgnoreCase)
            .Replace("{season:00}", job.Season.ToString("D2"), StringComparison.OrdinalIgnoreCase)
            .Replace("{season}", job.Season.ToString(), StringComparison.OrdinalIgnoreCase)
            .Replace("{episode:00}", job.EpisodeNumber.ToString("D2"), StringComparison.OrdinalIgnoreCase)
            .Replace("{episode}", job.EpisodeNumber.ToString(), StringComparison.OrdinalIgnoreCase);

        if (job.IsMovie && !name.Contains(".mp4", StringComparison.OrdinalIgnoreCase))
            name += ".mp4";
        if (!name.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase) &&
            !name.EndsWith(".mkv", StringComparison.OrdinalIgnoreCase))
            name += ".mp4";

        return name;
    }

    private static string SanitizeFileName(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');
        return name.Trim();
    }

    private static void TryDeleteOutput(string? filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            return;

        try
        {
            if (File.Exists(filePath))
                File.Delete(filePath);
        }
        catch
        {
            // best-effort; FFmpeg -y überschreibt ggf. trotzdem
        }
    }

    private void SetProgress(DownloadJob job, string? key, params object?[] args)
    {
        job.ProgressMessageKey = key;
        if (key is null)
        {
            job.ProgressMessageArgs = null;
            job.ProgressText = string.Empty;
            return;
        }

        job.ProgressMessageArgs = args.Length > 0
            ? args.Select(static a => a?.ToString() ?? string.Empty).ToArray()
            : null;
        job.ProgressText = args.Length > 0
            ? _localization.Format(key, args)
            : _localization.Get(key);
    }

    private void RefreshLocalizedProgress()
    {
        Dispatcher.UIThread.Post(() =>
        {
            foreach (var job in Jobs)
                _localization.RefreshJobProgress(job);
        });
    }

    private static async Task UpdateUiAsync(Action action) =>
        await Dispatcher.UIThread.InvokeAsync(action);

    private void Persist()
    {
        try
        {
            AppPaths.EnsureRoot();
            var snapshot = Jobs.ToList();
            var json = JsonSerializer.Serialize(snapshot, JsonOptions);
            File.WriteAllText(AppPaths.QueueFile, json);
        }
        catch
        {
            // best-effort persistence
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _workerCts?.Cancel();
        _currentJobCts?.Cancel();
        _gate.Dispose();
        GC.SuppressFinalize(this);
    }
}
