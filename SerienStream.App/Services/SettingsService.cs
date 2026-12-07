using System.Text.Json;
using System.Text.Json.Serialization;
using SerienStream.App.Models;

namespace SerienStream.App.Services;

public class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    private AppSettings _settings = new();
    private readonly object _lock = new();

    public AppSettings Current
    {
        get
        {
            lock (_lock)
                return Clone(_settings);
        }
    }

    public event EventHandler? SettingsChanged;

    public void Load()
    {
        AppPaths.EnsureRoot();
        lock (_lock)
        {
            if (!File.Exists(AppPaths.SettingsFile))
            {
                _settings = new AppSettings();
                EnsureResolvedFfmpegUnlocked();
                SaveUnlocked();
                return;
            }

            try
            {
                var json = File.ReadAllText(AppPaths.SettingsFile);
                _settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
                if (!json.Contains("\"setupCompleted\"", StringComparison.OrdinalIgnoreCase))
                    _settings.SetupCompleted = true;
            }
            catch
            {
                _settings = new AppSettings();
            }

            if (EnsureResolvedFfmpegUnlocked())
                SaveUnlocked();
        }
    }

    /// <summary>
    /// Replaces bare/missing ffmpeg paths with a resolved absolute path when possible.
    /// </summary>
    private bool EnsureResolvedFfmpegUnlocked()
    {
        var current = _settings.FfmpegPath;
        var needsResolve = string.IsNullOrWhiteSpace(current)
            || string.Equals(current.Trim(), "ffmpeg", StringComparison.OrdinalIgnoreCase)
            || (Path.IsPathRooted(current) && !File.Exists(current));

        if (!needsResolve && File.Exists(current))
            return false;

        var resolved = FfmpegLocator.TryResolve(current);
        if (resolved is null || string.Equals(resolved, current, StringComparison.Ordinal))
            return false;

        _settings.FfmpegPath = resolved;
        return true;
    }

    public void Save(AppSettings settings)
    {
        lock (_lock)
        {
            _settings = Clone(settings);
            SaveUnlocked();
        }

        SettingsChanged?.Invoke(this, EventArgs.Empty);
    }

    private void SaveUnlocked()
    {
        AppPaths.EnsureRoot();
        var json = JsonSerializer.Serialize(_settings, JsonOptions);
        File.WriteAllText(AppPaths.SettingsFile, json);
    }

    private static AppSettings Clone(AppSettings s) => new()
    {
        HostUrl = s.HostUrl,
        Site = s.Site,
        IgnoreCertificateValidation = s.IgnoreCertificateValidation,
        FfmpegPath = s.FfmpegPath,
        DownloadFolder = s.DownloadFolder,
        PreferredAudioLanguage = s.PreferredAudioLanguage,
        PreferredAudioLanguageManuallySet = s.PreferredAudioLanguageManuallySet,
        PreferredHosters = [.. s.PreferredHosters],
        FileNamePattern = s.FileNamePattern,
        UiLanguage = s.UiLanguage,
        SetupCompleted = s.SetupCompleted
    };
}
