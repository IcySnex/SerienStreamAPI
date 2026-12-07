using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using SerienStream.App.Localization;
using SerienStream.App.Models;
using SerienStream.App.Views;
using SerienStreamAPI.Enums;

namespace SerienStream.App.Services;

public class CaptchaUnlockService
{
    private readonly SettingsService _settingsService;
    private readonly LocalizationService _localization;

    public CaptchaUnlockService(SettingsService settingsService, LocalizationService localization)
    {
        _settingsService = settingsService;
        _localization = localization;
    }

    public Task<CaptchaUnlockResult> RequestUnlockAsync(
        string seriesSlug,
        int season,
        int episode,
        bool isMovie,
        Hoster preferredHoster,
        CancellationToken cancellationToken = default)
    {
        var host = _settingsService.Current.HostUrl.TrimEnd('/');
        var site = _settingsService.Current.Site;

        var episodeUrl = isMovie
            ? $"{host}/{site}/{seriesSlug}/filme/film-{episode}"
            : $"{host}/{site}/{seriesSlug}/staffel-{season}/episode-{episode}";

        return Dispatcher.UIThread.InvokeAsync(async () =>
        {
            if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop ||
                desktop.MainWindow is null)
            {
                return new CaptchaUnlockResult(CaptchaUnlockOutcome.Cancelled);
            }

            var dialog = new CaptchaUnlockWindow(episodeUrl, _localization);
            var outcome = await dialog.ShowDialog<CaptchaUnlockOutcome>(desktop.MainWindow);
            return outcome switch
            {
                CaptchaUnlockOutcome.Unlocked => new CaptchaUnlockResult(
                    CaptchaUnlockOutcome.Unlocked,
                    dialog.HosterUrl,
                    dialog.RefererPage,
                    dialog.CookieHeader,
                    dialog.UserAgent,
                    dialog.PlaylistContent),
                CaptchaUnlockOutcome.PauseAll => new CaptchaUnlockResult(CaptchaUnlockOutcome.PauseAll),
                _ => new CaptchaUnlockResult(CaptchaUnlockOutcome.Cancelled)
            };
        });
    }
}
