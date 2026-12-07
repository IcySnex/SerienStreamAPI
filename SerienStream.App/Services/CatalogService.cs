using SerienStream.App.Models;
using SerienStreamAPI.Client;
using SerienStreamAPI.Models;

namespace SerienStream.App.Services;

public class CatalogService
{
    private readonly SettingsService _settingsService;
    private SerienStreamClient? _client;
    private string? _clientKey;

    public CatalogService(SettingsService settingsService)
    {
        _settingsService = settingsService;
        _settingsService.SettingsChanged += (_, _) => Invalidate();
    }

    public void Invalidate()
    {
        _client = null;
        _clientKey = null;
    }

    private SerienStreamClient GetClient()
    {
        var s = _settingsService.Current;
        var key = $"{s.HostUrl}|{s.Site}|{s.IgnoreCertificateValidation}";
        if (_client is null || _clientKey != key)
        {
            _client = new SerienStreamClient(
                hostUrl: NormalizeHost(s.HostUrl),
                site: s.Site,
                ignoreCertificateValidation: s.IgnoreCertificateValidation);
            _clientKey = key;
        }

        return _client;
    }

    private static string NormalizeHost(string hostUrl)
    {
        hostUrl = hostUrl.Trim();
        if (!hostUrl.EndsWith('/'))
            hostUrl += "/";
        return hostUrl;
    }

    public async Task<Series> GetSeriesAsync(string titleOrSlug, CancellationToken ct = default)
    {
        var slug = SlugHelper.ToSlug(titleOrSlug.Trim());
        return await GetClient().GetSeriesAsync(slug, ct);
    }

    public async Task<Media[]> GetEpisodesAsync(string titleOrSlug, int season, CancellationToken ct = default)
    {
        var slug = SlugHelper.ToSlug(titleOrSlug.Trim());
        return await GetClient().GetEpisodesAsync(slug, season, ct);
    }

    public async Task<Media[]> GetMoviesAsync(string titleOrSlug, CancellationToken ct = default)
    {
        var slug = SlugHelper.ToSlug(titleOrSlug.Trim());
        return await GetClient().GetMoviesAsync(slug, ct);
    }

    public async Task<VideoDetails> GetEpisodeVideoInfoAsync(
        string titleOrSlug,
        int season,
        int number,
        CancellationToken ct = default)
    {
        var slug = SlugHelper.ToSlug(titleOrSlug.Trim());
        return await GetClient().GetEpisodeVideoInfoAsync(slug, number, season, ct);
    }

    public async Task<VideoDetails> GetMovieVideoInfoAsync(
        string titleOrSlug,
        int number,
        CancellationToken ct = default)
    {
        var slug = SlugHelper.ToSlug(titleOrSlug.Trim());
        return await GetClient().GetMovieVideoInfoAsync(slug, number, ct);
    }

    public string ResolveSlug(string titleOrSlug) => SlugHelper.ToSlug(titleOrSlug.Trim());
}
