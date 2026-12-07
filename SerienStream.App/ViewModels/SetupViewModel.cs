using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SerienStream.App.Localization;
using SerienStream.App.Services;
using SerienStreamAPI.Enums;

namespace SerienStream.App.ViewModels;

public partial class SetupViewModel : ViewModelBase
{
    private readonly SettingsService _settingsService;
    private readonly LocalizationService _localization;
    private readonly FolderPickerService _folderPicker;

    public SetupViewModel(
        SettingsService settingsService,
        LocalizationService localization,
        FolderPickerService folderPicker)
    {
        _settingsService = settingsService;
        _localization = localization;
        _folderPicker = folderPicker;
        LoadFromSettings();
        _localization.SetLanguage(UiLanguage);
    }

    public event EventHandler? SetupCompleted;

    public UiLanguage[] UiLanguageOptions { get; } = [UiLanguage.English, UiLanguage.German];

    [ObservableProperty]
    public partial UiLanguage UiLanguage { get; set; } = UiLanguage.English;

    [ObservableProperty]
    public partial string FfmpegPath { get; set; } = "ffmpeg";

    [ObservableProperty]
    public partial string DownloadFolder { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    [ObservableProperty]
    public partial string? WarningMessage { get; set; }

    partial void OnUiLanguageChanged(UiLanguage value) => _localization.SetLanguage(value);

    private void LoadFromSettings()
    {
        var s = _settingsService.Current;
        UiLanguage = s.UiLanguage;
        FfmpegPath = s.FfmpegPath;
        DownloadFolder = s.DownloadFolder;
        ErrorMessage = null;
        WarningMessage = null;
    }

    [RelayCommand]
    private async Task BrowseDownloadFolderAsync()
    {
        var path = await _folderPicker.PickFolderAsync(_localization.Get("Setup.BrowseFolder")).ConfigureAwait(true);
        if (!string.IsNullOrWhiteSpace(path))
            DownloadFolder = path;
    }

    [RelayCommand]
    private async Task BrowseFfmpegAsync()
    {
        var path = await _folderPicker.PickFileAsync(_localization.Get("Setup.BrowseFfmpeg")).ConfigureAwait(true);
        if (!string.IsNullOrWhiteSpace(path))
            FfmpegPath = path;
    }

    [RelayCommand]
    private void DetectFfmpeg()
    {
        ErrorMessage = null;
        WarningMessage = null;
        var resolved = FfmpegLocator.TryResolve(null);
        if (resolved is null)
        {
            WarningMessage = _localization.Get("Settings.Error.FfmpegNotFound");
            return;
        }

        FfmpegPath = resolved;
    }

    [RelayCommand]
    private void Complete()
    {
        ErrorMessage = null;
        WarningMessage = null;

        try
        {
            if (string.IsNullOrWhiteSpace(DownloadFolder))
                throw new InvalidOperationException(_localization.Get("Settings.Error.DownloadFolderEmpty"));
            if (string.IsNullOrWhiteSpace(FfmpegPath))
                throw new InvalidOperationException(_localization.Get("Settings.Error.FfmpegEmpty"));

            var trimmedFfmpeg = FfmpegPath.Trim();
            if (!File.Exists(trimmedFfmpeg) && FfmpegLocator.TryResolve(trimmedFfmpeg) is null)
                WarningMessage = _localization.Get("Settings.Error.FfmpegNotFound");

            var settings = _settingsService.Current;
            settings.SetupCompleted = true;
            settings.UiLanguage = UiLanguage;
            settings.DownloadFolder = DownloadFolder.Trim();
            settings.FfmpegPath = trimmedFfmpeg;
            settings.PreferredAudioLanguage = AudioLanguageForUi(UiLanguage);
            settings.PreferredAudioLanguageManuallySet = false;

            Directory.CreateDirectory(settings.DownloadFolder);
            _settingsService.Save(settings);
            _localization.SetLanguage(settings.UiLanguage);
            SetupCompleted?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
    }

    private static Language AudioLanguageForUi(UiLanguage ui) => ui switch
    {
        UiLanguage.English => Language.English,
        _ => Language.German
    };
}