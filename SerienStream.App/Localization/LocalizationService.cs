using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using SerienStream.App.Models;

namespace SerienStream.App.Localization;

public sealed class LocalizationService : INotifyPropertyChanged
{
    private static readonly Dictionary<string, string> German = BuildGerman();
    private static readonly Dictionary<string, string> English = BuildEnglish();

    private UiLanguage _language = UiLanguage.English;

    public event EventHandler? LanguageChanged;
    public event PropertyChangedEventHandler? PropertyChanged;

    public UiLanguage Language
    {
        get => _language;
        private set => _language = value;
    }

    public void SetLanguage(UiLanguage language)
    {
        if (_language == language)
            return;
        _language = language;
        LanguageChanged?.Invoke(this, EventArgs.Empty);
        OnPropertyChanged(nameof(Language));
    }

    public string Get(string key)
    {
        var table = _language == UiLanguage.English ? English : German;
        if (table.TryGetValue(key, out var value))
            return value;
        return German.TryGetValue(key, out var fallback) ? fallback : key;
    }

    public string Format(string key, params object?[] args)
    {
        var template = Get(key);
        return args.Length == 0 ? template : string.Format(CultureInfo.CurrentCulture, template, args);
    }

    public string FormatDisplayName(string seriesTitle, string episodeTitle, int season, int episodeNumber, bool isMovie) =>
        isMovie
            ? Format("DisplayName.Movie", seriesTitle, episodeNumber, episodeTitle)
            : Format("DisplayName.Episode", seriesTitle, season, episodeNumber, episodeTitle);

    public string FormatJobStatus(DownloadJobStatus status) => status switch
    {
        DownloadJobStatus.Queued => Get("JobStatus.Queued"),
        DownloadJobStatus.Running => Get("JobStatus.Running"),
        DownloadJobStatus.Completed => Get("JobStatus.Completed"),
        DownloadJobStatus.Failed => Get("JobStatus.Failed"),
        DownloadJobStatus.Cancelled => Get("JobStatus.Cancelled"),
        _ => status.ToString()
    };

    public string UiLanguageLabel(UiLanguage language) => language switch
    {
        UiLanguage.English => Get("Settings.Language.English"),
        _ => Get("Settings.Language.German")
    };

    public void RefreshJobProgress(DownloadJob job)
    {
        if (string.IsNullOrEmpty(job.ProgressMessageKey))
            return;

        job.ProgressText = job.ProgressMessageArgs is { Length: > 0 } args
            ? Format(job.ProgressMessageKey, args.Select(static a => (object?)a).ToArray())
            : Get(job.ProgressMessageKey);
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    private static Dictionary<string, string> BuildGerman() => new()
    {
        ["App.Subtitle"] = "Desktop Downloader",

        ["Setup.Title"] = "Willkommen bei SerienStream",
        ["Setup.Subtitle"] = "Kurz einrichten: Sprache, Download-Ordner und FFmpeg — danach kann es losgehen.",
        ["Setup.Continue"] = "Einrichtung abschließen",
        ["Setup.BrowseFolder"] = "Ordner wählen",
        ["Setup.BrowseFfmpeg"] = "Datei wählen",
        ["Setup.FfmpegHint"] = "Leer lassen ist nicht möglich. „Erkennen“ nutzt gängige Installationspfade.",
        ["Nav.Search"] = "Suche",
        ["Nav.Downloads"] = "Downloads",
        ["Nav.History"] = "Historie",
        ["Nav.Settings"] = "Einstellungen",

        ["Home.Subtitle"] = "Serie oder Anime per Titel laden, Streams wählen und mit FFmpeg herunterladen.",
        ["Home.TitleOrSlug"] = "Titel oder Slug",
        ["Home.SearchPlaceholder"] = "z. B. My Dress-Up Darling oder my-dress-up-darling",
        ["Home.SlugPreview"] = "Slug: {0}",
        ["Home.SiteSerienStream"] = "SerienStream (serie)",
        ["Home.SiteAniWorld"] = "AniWorld (anime)",
        ["Home.LoadSeries"] = "Serie laden",
        ["Home.Loading"] = "Serie wird geladen…",
        ["Home.NoticeTitle"] = "Hinweis",
        ["Home.NoticeBody"] = "Die API hat keine Freitext-Suche. Der Titel wird zu einem URL-Slug normalisiert. Wenn nichts gefunden wird, prüfe den Slug auf der Website (z. B. navy-cis-la).",
        ["Home.Error.EmptyQuery"] = "Bitte einen Serientitel oder Slug eingeben.",
        ["Home.Error.NotFound"] = "Serie „{0}“ wurde nicht gefunden. Prüfe Titel/Slug und die Site-Einstellung.",
        ["Home.Error.Generic"] = "Fehler: {0}",

        ["Series.BackToSearch"] = "← Zurück zur Suche",
        ["Series.SeasonChip"] = "Staffel {0}",
        ["Series.Movies"] = "Filme",
        ["Series.SelectAll"] = "Alle auswählen",
        ["Series.QueueSelection"] = "Auswahl zur Queue",
        ["Series.Streams"] = "Streams",
        ["Series.PickStream"] = "Stream wählen",
        ["Series.AddToQueue"] = "Zur Queue hinzufügen",
        ["Series.MetaSeasons"] = "{0} Staffeln",
        ["Series.Status.Movies"] = "{0} Filme",
        ["Series.Status.Episodes"] = "Staffel {0}: {1} Episoden",
        ["Series.Error.NoStreams"] = "Keine Streams für diese Episode gefunden.",
        ["Series.QueueAddedOne"] = "„{0}“ zur Queue hinzugefügt (pausiert – unter Downloads starten).",
        ["Series.QueueNoneSelected"] = "Keine Episoden ausgewählt.",
        ["Series.QueueAddedMany"] = "{0} Einträge zur Queue hinzugefügt (pausiert – unter Downloads starten).",

        ["Downloads.Title"] = "Downloads",
        ["Downloads.QueuePaused"] = "Queue pausiert – Downloads starten nicht automatisch.",
        ["Downloads.QueueRunning"] = "Queue läuft…",
        ["Downloads.StartQueue"] = "Queue starten",
        ["Downloads.Pause"] = "Pausieren",
        ["Downloads.ClearFinished"] = "Fertige entfernen",
        ["Downloads.Cancel"] = "Abbrechen",
        ["Downloads.Retry"] = "Erneut",
        ["Downloads.Remove"] = "Entfernen",

        ["JobStatus.Queued"] = "Wartend",
        ["JobStatus.Running"] = "Läuft",
        ["JobStatus.Completed"] = "Fertig",
        ["JobStatus.Failed"] = "Fehler",
        ["JobStatus.Cancelled"] = "Abgebrochen",

        ["History.Title"] = "Historie",
        ["History.Clear"] = "Historie leeren",
        ["History.CompletedAt"] = "Abgeschlossen: {0:g}",
        ["History.OpenFolder"] = "Ordner",

        ["Settings.Title"] = "Einstellungen",
        ["Settings.HostUrl"] = "Host-URL",
        ["Settings.Site"] = "Site",
        ["Settings.SiteHint"] = "„serie“ für SerienStream, „anime“ für AniWorld",
        ["Settings.IgnoreCert"] = "Zertifikatsprüfung ignorieren (unsichere Hosts)",
        ["Settings.FfmpegPath"] = "FFmpeg-Pfad",
        ["Settings.DetectFfmpeg"] = "Erkennen",
        ["Settings.DownloadFolder"] = "Download-Ordner",
        ["Settings.PreferredAudio"] = "Bevorzugte Audiosprache",
        ["Settings.HosterOrder"] = "Hoster-Reihenfolge",
        ["Settings.FileNamePattern"] = "Dateinamen-Muster",
        ["Settings.FileNameHint"] = "Platzhalter: {series}, {title}, {season}, {season:00}, {episode}, {episode:00}",
        ["Settings.UiLanguage"] = "Sprache",
        ["Settings.Language.German"] = "Deutsch",
        ["Settings.Language.English"] = "English",
        ["Settings.Save"] = "Speichern",
        ["Settings.Reset"] = "Zurücksetzen",
        ["Settings.Saved"] = "Einstellungen gespeichert.",
        ["Settings.Error.HostUrlEmpty"] = "Host-URL darf nicht leer sein.",
        ["Settings.Error.FfmpegEmpty"] = "FFmpeg-Pfad darf nicht leer sein.",
        ["Settings.Error.DownloadFolderEmpty"] = "Download-Ordner darf nicht leer sein.",
        ["Settings.Error.HosterEmpty"] = "Mindestens einen Hoster angeben (z. B. VOE, Streamtape).",
        ["Settings.Error.FfmpegNotFound"] = "FFmpeg nicht gefunden. Bitte Pfad manuell setzen (z. B. /opt/homebrew/bin/ffmpeg).",
        ["Settings.FfmpegFound"] = "FFmpeg gefunden: {0}",

        ["DisplayName.Movie"] = "{0} – Film {1}: {2}",
        ["DisplayName.Episode"] = "{0} – S{1:D2}E{2:D2}: {3}",

        ["Progress.Starting"] = "Starte…",
        ["Progress.LoadingStreamInfo"] = "Lade Stream-Infos…",
        ["Progress.Downloading"] = "Download läuft…",
        ["Progress.PreparingPlaylist"] = "Playlist wird vorbereitet…",
        ["Progress.Done"] = "Fertig",
        ["Progress.Paused"] = "Pausiert",
        ["Progress.Cancelled"] = "Abgebrochen",
        ["Progress.Error"] = "Fehler",
        ["Progress.CaptchaRequired"] = "Captcha erforderlich…",
        ["Progress.PausedCaptcha"] = "Pausiert (Captcha)",
        ["Progress.ExtractingUrl"] = "Extrahiere URL ({0})…",
        ["Progress.ExtractingUrlUnlocked"] = "Extrahiere URL ({0}, freigeschaltet)…",
        ["Progress.DirectUrl"] = "Direkte Stream-URL erkannt…",
        ["Progress.DirectUrlCookies"] = "Direkte Stream-URL + Cookies…",

        ["Error.FfmpegNotFound"] = "FFmpeg wurde nicht gefunden. Bitte unter Einstellungen den FFmpeg-Pfad setzen (z. B. /opt/homebrew/bin/ffmpeg) oder FFmpeg installieren (brew install ffmpeg).",
        ["Error.DownloadMissingFile"] = "Download meldete Erfolg, aber die Datei fehlt oder ist leer.",
        ["Error.NoMatchingStream"] = "Kein passender Stream gefunden (Sprache/Hoster).",
        ["Error.HosterUrlExtraction"] = "Hoster-URL konnte nicht extrahiert werden. Oft Captcha/Rate-Limit bei SerienStream — Captcha im Dialog lösen oder später erneut versuchen.",
        ["Error.QueuePausedCaptcha"] = "Queue pausiert wegen Captcha.",
        ["Error.HosterUnsupported"] = "Hoster {0} wird nicht unterstützt.",
        ["Error.HosterUrlNotExtractable"] = "Keine Hoster-URL extrahierbar.",

        ["Stream.Language.German"] = "Deutsch",
        ["Stream.Language.English"] = "Englisch",
        ["Stream.Language.Japanese"] = "Japanisch",
        ["Stream.Language.Unknown"] = "Unbekannt",
        ["Stream.SubtitleSuffix"] = "UT",

        ["Captcha.Title"] = "Captcha freischalten",
        ["Captcha.Heading"] = "Captcha im eingebetteten Browser lösen",
        ["Captcha.Instructions"] = "1) Captcha lösen und „Weiter“  ·  2) Falls ein Browser-Check (voe.sx) erscheint: kurz warten, bis er durchläuft  ·  3) Die Stream-URL wird automatisch erkannt (nicht zu früh schließen).",
        ["Captcha.Status.LoadingPage"] = "Seite wird geladen…",
        ["Captcha.PauseAll"] = "Alles pausieren",
        ["Captcha.PauseAll.Tooltip"] = "Queue stoppen – keine weiteren Captcha-Dialoge",
        ["Captcha.Cancel"] = "Abbrechen",
        ["Captcha.Confirm"] = "URL übernehmen",
        ["Captcha.Status.HosterLoaded"] = "Hoster geladen – Browser-Check abwarten, danach Stream erkennen…",
        ["Captcha.Status.PageLoaded"] = "Seite geladen – Captcha lösen und auf Weiter tippen…",
        ["Captcha.Status.BrowserCheckRunning"] = "Browser-Check läuft – bitte kurz warten (nicht schließen)…",
        ["Captcha.Status.BrowserCheckDone"] = "Browser-Check fertig – warte auf Stream-URL…",
        ["Captcha.Status.PlayerDetected"] = "Hoster-Player erkannt – warte auf Stream-URL…",
        ["Captcha.Status.HosterTopLevel"] = "Hoster wird top-level geöffnet – Browser-Check kann jetzt durchlaufen…",
        ["Captcha.Status.NoDirectUrl"] = "Keine direkte Stream-URL gefunden – nutze Hoster-Seite…",
        ["Captcha.Status.StreamDetected"] = "Stream erkannt ({0}) – Session wird übernommen…",
        ["Captcha.Status.LoadingPlaylist"] = "Playlist wird aus WebView geladen…",
        ["Captcha.Status.NoUrlYet"] = "Noch keine URL erkannt. Captcha lösen und warten, bis der Player startet.",
        ["Captcha.Status.AdoptingSession"] = "Session wird übernommen…",
    };

    private static Dictionary<string, string> BuildEnglish() => new()
    {
        ["App.Subtitle"] = "Desktop downloader",

        ["Setup.Title"] = "Welcome to SerienStream",
        ["Setup.Subtitle"] = "Quick setup: language, download folder, and FFmpeg — then you're ready.",
        ["Setup.Continue"] = "Finish setup",
        ["Setup.BrowseFolder"] = "Choose folder",
        ["Setup.BrowseFfmpeg"] = "Choose file",
        ["Setup.FfmpegHint"] = "Cannot be empty. Use Detect for common install locations.",
        ["Nav.Search"] = "Search",
        ["Nav.Downloads"] = "Downloads",
        ["Nav.History"] = "History",
        ["Nav.Settings"] = "Settings",

        ["Home.Subtitle"] = "Load a series or anime by title, pick streams, and download with FFmpeg.",
        ["Home.TitleOrSlug"] = "Title or slug",
        ["Home.SearchPlaceholder"] = "e.g. My Dress-Up Darling or my-dress-up-darling",
        ["Home.SlugPreview"] = "Slug: {0}",
        ["Home.SiteSerienStream"] = "SerienStream (serie)",
        ["Home.SiteAniWorld"] = "AniWorld (anime)",
        ["Home.LoadSeries"] = "Load series",
        ["Home.Loading"] = "Loading series…",
        ["Home.NoticeTitle"] = "Note",
        ["Home.NoticeBody"] = "The API has no free-text search. The title is normalized to a URL slug. If nothing is found, check the slug on the website (e.g. navy-cis-la).",
        ["Home.Error.EmptyQuery"] = "Please enter a series title or slug.",
        ["Home.Error.NotFound"] = "Series “{0}” was not found. Check the title/slug and site setting.",
        ["Home.Error.Generic"] = "Error: {0}",

        ["Series.BackToSearch"] = "← Back to search",
        ["Series.SeasonChip"] = "Season {0}",
        ["Series.Movies"] = "Movies",
        ["Series.SelectAll"] = "Select all",
        ["Series.QueueSelection"] = "Add selection to queue",
        ["Series.Streams"] = "Streams",
        ["Series.PickStream"] = "Choose stream",
        ["Series.AddToQueue"] = "Add to queue",
        ["Series.MetaSeasons"] = "{0} seasons",
        ["Series.Status.Movies"] = "{0} movies",
        ["Series.Status.Episodes"] = "Season {0}: {1} episodes",
        ["Series.Error.NoStreams"] = "No streams found for this episode.",
        ["Series.QueueAddedOne"] = "“{0}” added to the queue (paused — start under Downloads).",
        ["Series.QueueNoneSelected"] = "No episodes selected.",
        ["Series.QueueAddedMany"] = "{0} items added to the queue (paused — start under Downloads).",

        ["Downloads.Title"] = "Downloads",
        ["Downloads.QueuePaused"] = "Queue paused — downloads do not start automatically.",
        ["Downloads.QueueRunning"] = "Queue running…",
        ["Downloads.StartQueue"] = "Start queue",
        ["Downloads.Pause"] = "Pause",
        ["Downloads.ClearFinished"] = "Remove finished",
        ["Downloads.Cancel"] = "Cancel",
        ["Downloads.Retry"] = "Retry",
        ["Downloads.Remove"] = "Remove",

        ["JobStatus.Queued"] = "Queued",
        ["JobStatus.Running"] = "Running",
        ["JobStatus.Completed"] = "Completed",
        ["JobStatus.Failed"] = "Failed",
        ["JobStatus.Cancelled"] = "Cancelled",

        ["History.Title"] = "History",
        ["History.Clear"] = "Clear history",
        ["History.CompletedAt"] = "Completed: {0:g}",
        ["History.OpenFolder"] = "Folder",

        ["Settings.Title"] = "Settings",
        ["Settings.HostUrl"] = "Host URL",
        ["Settings.Site"] = "Site",
        ["Settings.SiteHint"] = "“serie” for SerienStream, “anime” for AniWorld",
        ["Settings.IgnoreCert"] = "Ignore certificate validation (insecure hosts)",
        ["Settings.FfmpegPath"] = "FFmpeg path",
        ["Settings.DetectFfmpeg"] = "Detect",
        ["Settings.DownloadFolder"] = "Download folder",
        ["Settings.PreferredAudio"] = "Preferred audio language",
        ["Settings.HosterOrder"] = "Hoster priority",
        ["Settings.FileNamePattern"] = "File name pattern",
        ["Settings.FileNameHint"] = "Placeholders: {series}, {title}, {season}, {season:00}, {episode}, {episode:00}",
        ["Settings.UiLanguage"] = "Language",
        ["Settings.Language.German"] = "Deutsch",
        ["Settings.Language.English"] = "English",
        ["Settings.Save"] = "Save",
        ["Settings.Reset"] = "Reset",
        ["Settings.Saved"] = "Settings saved.",
        ["Settings.Error.HostUrlEmpty"] = "Host URL must not be empty.",
        ["Settings.Error.FfmpegEmpty"] = "FFmpeg path must not be empty.",
        ["Settings.Error.DownloadFolderEmpty"] = "Download folder must not be empty.",
        ["Settings.Error.HosterEmpty"] = "Specify at least one hoster (e.g. VOE, Streamtape).",
        ["Settings.Error.FfmpegNotFound"] = "FFmpeg not found. Set the path manually (e.g. /opt/homebrew/bin/ffmpeg).",
        ["Settings.FfmpegFound"] = "FFmpeg found: {0}",

        ["DisplayName.Movie"] = "{0} – Movie {1}: {2}",
        ["DisplayName.Episode"] = "{0} – S{1:D2}E{2:D2}: {3}",

        ["Progress.Starting"] = "Starting…",
        ["Progress.LoadingStreamInfo"] = "Loading stream info…",
        ["Progress.Downloading"] = "Downloading…",
        ["Progress.PreparingPlaylist"] = "Preparing playlist…",
        ["Progress.Done"] = "Done",
        ["Progress.Paused"] = "Paused",
        ["Progress.Cancelled"] = "Cancelled",
        ["Progress.Error"] = "Error",
        ["Progress.CaptchaRequired"] = "Captcha required…",
        ["Progress.PausedCaptcha"] = "Paused (captcha)",
        ["Progress.ExtractingUrl"] = "Extracting URL ({0})…",
        ["Progress.ExtractingUrlUnlocked"] = "Extracting URL ({0}, unlocked)…",
        ["Progress.DirectUrl"] = "Direct stream URL detected…",
        ["Progress.DirectUrlCookies"] = "Direct stream URL + cookies…",

        ["Error.FfmpegNotFound"] = "FFmpeg was not found. Set the FFmpeg path in Settings (e.g. /opt/homebrew/bin/ffmpeg) or install FFmpeg (brew install ffmpeg).",
        ["Error.DownloadMissingFile"] = "Download reported success, but the file is missing or empty.",
        ["Error.NoMatchingStream"] = "No matching stream found (language/hoster).",
        ["Error.HosterUrlExtraction"] = "Could not extract hoster URL. Often captcha/rate limit on SerienStream — solve captcha in the dialog or try again later.",
        ["Error.QueuePausedCaptcha"] = "Queue paused due to captcha.",
        ["Error.HosterUnsupported"] = "Hoster {0} is not supported.",
        ["Error.HosterUrlNotExtractable"] = "No hoster URL could be extracted.",

        ["Stream.Language.German"] = "German",
        ["Stream.Language.English"] = "English",
        ["Stream.Language.Japanese"] = "Japanese",
        ["Stream.Language.Unknown"] = "Unknown",
        ["Stream.SubtitleSuffix"] = "SUB",

        ["Captcha.Title"] = "Unlock captcha",
        ["Captcha.Heading"] = "Solve the captcha in the embedded browser",
        ["Captcha.Instructions"] = "1) Solve the captcha and continue  ·  2) If a browser check (voe.sx) appears: wait until it finishes  ·  3) The stream URL is detected automatically (do not close too early).",
        ["Captcha.Status.LoadingPage"] = "Loading page…",
        ["Captcha.PauseAll"] = "Pause all",
        ["Captcha.PauseAll.Tooltip"] = "Stop the queue — no further captcha dialogs",
        ["Captcha.Cancel"] = "Cancel",
        ["Captcha.Confirm"] = "Use URL",
        ["Captcha.Status.HosterLoaded"] = "Hoster loaded — wait for browser check, then stream detection…",
        ["Captcha.Status.PageLoaded"] = "Page loaded — solve captcha and tap continue…",
        ["Captcha.Status.BrowserCheckRunning"] = "Browser check running — please wait (do not close)…",
        ["Captcha.Status.BrowserCheckDone"] = "Browser check done — waiting for stream URL…",
        ["Captcha.Status.PlayerDetected"] = "Hoster player detected — waiting for stream URL…",
        ["Captcha.Status.HosterTopLevel"] = "Opening hoster top-level — browser check can proceed…",
        ["Captcha.Status.NoDirectUrl"] = "No direct stream URL — using hoster page…",
        ["Captcha.Status.StreamDetected"] = "Stream detected ({0}) — adopting session…",
        ["Captcha.Status.LoadingPlaylist"] = "Loading playlist from WebView…",
        ["Captcha.Status.NoUrlYet"] = "No URL yet. Solve the captcha and wait until the player starts.",
        ["Captcha.Status.AdoptingSession"] = "Adopting session…",
    };
}