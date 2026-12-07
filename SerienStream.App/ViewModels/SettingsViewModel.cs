using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SerienStream.App.Localization;
using SerienStream.App.Models;
using SerienStream.App.Services;
using SerienStreamAPI.Enums;

namespace SerienStream.App.ViewModels;

public partial class SettingsViewModel : ViewModelBase
{
    private readonly SettingsService _settingsService;
    private readonly CatalogService _catalogService;
    private readonly LocalizationService _localization;
    private bool _loadingSettings;

    public SettingsViewModel(
        SettingsService settingsService,
        CatalogService catalogService,
        LocalizationService localization)
    {
        _settingsService = settingsService;
        _catalogService = catalogService;
        _localization = localization;
        _settingsService.SettingsChanged += (_, _) => LoadFromSettings();
        LoadFromSettings();
    }

    public ObservableCollection<Language> AudioLanguages { get; } =
    [
        Language.German,
        Language.English,
        Language.Japanese
    ];

    public ObservableCollection<string> SiteOptions { get; } = ["serie", "anime"];

    public UiLanguage[] UiLanguageOptions { get; } = [UiLanguage.German, UiLanguage.English];

    [ObservableProperty]
    public partial string HostUrl { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Site { get; set; } = "serie";

    [ObservableProperty]
    public partial bool IgnoreCertificateValidation { get; set; }

    [ObservableProperty]
    public partial string FfmpegPath { get; set; } = "ffmpeg";

    [ObservableProperty]
    public partial string DownloadFolder { get; set; } = string.Empty;

    [ObservableProperty]
    public partial Language PreferredAudioLanguage { get; set; } = Language.German;

    [ObservableProperty]
    public partial string FileNamePattern { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string PreferredHostersText { get; set; } = "VOE, Streamtape, Vidoza, Doodstream";

    [ObservableProperty]
    public partial UiLanguage UiLanguage { get; set; } = UiLanguage.German;

    [ObservableProperty]
    public partial string? StatusMessage { get; set; }

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    partial void OnUiLanguageChanged(UiLanguage value)
    {
        _localization.SetLanguage(value);
        if (_loadingSettings)
            return;

        var stored = _settingsService.Current;
        if (stored.UiLanguage == value)
            return;

        stored.UiLanguage = value;
        Language? syncedAudio = null;
        if (!stored.PreferredAudioLanguageManuallySet)
        {
            syncedAudio = AudioLanguageForUi(value);
            stored.PreferredAudioLanguage = syncedAudio.Value;
        }

        _settingsService.Save(stored);

        if (syncedAudio is not null)
        {
            _loadingSettings = true;
            PreferredAudioLanguage = syncedAudio.Value;
            _loadingSettings = false;
        }
    }

    partial void OnPreferredAudioLanguageChanged(Language value)
    {
        if (_loadingSettings)
            return;

        var stored = _settingsService.Current;
        if (stored.PreferredAudioLanguage == value)
            return;

        stored.PreferredAudioLanguage = value;
        stored.PreferredAudioLanguageManuallySet = value != AudioLanguageForUi(UiLanguage);
        _settingsService.Save(stored);
    }

    private void LoadFromSettings()
    {
        _loadingSettings = true;
        var s = _settingsService.Current;
        HostUrl = s.HostUrl;
        Site = s.Site;
        IgnoreCertificateValidation = s.IgnoreCertificateValidation;
        FfmpegPath = s.FfmpegPath;
        DownloadFolder = s.DownloadFolder;
        PreferredAudioLanguage = s.PreferredAudioLanguage;
        FileNamePattern = s.FileNamePattern;
        PreferredHostersText = string.Join(", ", s.PreferredHosters);
        UiLanguage = s.UiLanguage;
        StatusMessage = null;
        ErrorMessage = null;
        _loadingSettings = false;
    }

    [RelayCommand]
    private void Save()
    {
        ErrorMessage = null;
        try
        {
            if (string.IsNullOrWhiteSpace(HostUrl))
                throw new InvalidOperationException(_localization.Get("Settings.Error.HostUrlEmpty"));
            if (string.IsNullOrWhiteSpace(FfmpegPath))
                throw new InvalidOperationException(_localization.Get("Settings.Error.FfmpegEmpty"));
            if (string.IsNullOrWhiteSpace(DownloadFolder))
                throw new InvalidOperationException(_localization.Get("Settings.Error.DownloadFolderEmpty"));

            var hosters = ParseHosters(PreferredHostersText);
            if (hosters.Count == 0)
                throw new InvalidOperationException(_localization.Get("Settings.Error.HosterEmpty"));

            var settings = new AppSettings
            {
                HostUrl = HostUrl.Trim(),
                Site = Site.Trim(),
                IgnoreCertificateValidation = IgnoreCertificateValidation,
                FfmpegPath = FfmpegPath.Trim(),
                DownloadFolder = DownloadFolder.Trim(),
                PreferredAudioLanguage = PreferredAudioLanguage,
                PreferredAudioLanguageManuallySet =
                    PreferredAudioLanguage != AudioLanguageForUi(UiLanguage),
                PreferredHosters = hosters,
                FileNamePattern = string.IsNullOrWhiteSpace(FileNamePattern)
                    ? "{series}.S{season:00}E{episode:00}.mp4"
                    : FileNamePattern.Trim(),
                UiLanguage = UiLanguage,
                SetupCompleted = _settingsService.Current.SetupCompleted
            };

            Directory.CreateDirectory(settings.DownloadFolder);
            _settingsService.Save(settings);
            _localization.SetLanguage(settings.UiLanguage);
            _catalogService.Invalidate();
            StatusMessage = _localization.Get("Settings.Saved");
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    [RelayCommand]
    private void Reset() => LoadFromSettings();

    [RelayCommand]
    private void DetectFfmpeg()
    {
        ErrorMessage = null;
        var resolved = FfmpegLocator.TryResolve(null);
        if (resolved is null)
        {
            ErrorMessage = _localization.Get("Settings.Error.FfmpegNotFound");
            return;
        }

        FfmpegPath = resolved;
        StatusMessage = _localization.Format("Settings.FfmpegFound", resolved);
    }

    private static Language AudioLanguageForUi(UiLanguage ui) => ui switch
    {
        UiLanguage.English => Language.English,
        _ => Language.German
    };

    private static List<Hoster> ParseHosters(string text)
    {
        var result = new List<Hoster>();
        foreach (var part in text.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (Enum.TryParse<Hoster>(part, ignoreCase: true, out var hoster) && hoster != Hoster.Unknown)
                result.Add(hoster);
        }

        return result.Distinct().ToList();
    }
}