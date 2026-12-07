using System.Collections.ObjectModel;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SerienStream.App.Localization;
using SerienStream.App.Models;
using SerienStream.App.Services;
using SerienStreamAPI.Enums;
using SerienStreamAPI.Models;

namespace SerienStream.App.ViewModels;

public partial class SeriesDetailViewModel : ViewModelBase
{
    private readonly CatalogService _catalogService;
    private readonly DownloadQueueService _downloadQueue;
    private readonly NavigationService _navigation;
    private readonly SettingsService _settingsService;
    private readonly HomeViewModel _homeViewModel;
    private readonly LocalizationService _localization;

    public SeriesDetailViewModel(
        CatalogService catalogService,
        DownloadQueueService downloadQueue,
        NavigationService navigation,
        SettingsService settingsService,
        HomeViewModel homeViewModel,
        LocalizationService localization)
    {
        _catalogService = catalogService;
        _downloadQueue = downloadQueue;
        _navigation = navigation;
        _settingsService = settingsService;
        _homeViewModel = homeViewModel;
        _localization = localization;
        _localization.LanguageChanged += (_, _) => OnLanguageChanged();
    }

    public ObservableCollection<int> Seasons { get; } = [];
    public ObservableCollection<EpisodeListItem> Episodes { get; } = [];
    public ObservableCollection<StreamOption> StreamOptions { get; } = [];

    [ObservableProperty]
    public partial string SeriesSlug { get; set; } = string.Empty;

    [ObservableProperty]
    public partial Series? Series { get; set; }

    [ObservableProperty]
    public partial Bitmap? BannerImage { get; set; }

    [ObservableProperty]
    public partial int SelectedSeason { get; set; } = 1;

    [ObservableProperty]
    public partial bool ShowMovies { get; set; }

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial string? StatusMessage { get; set; }

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    [ObservableProperty]
    public partial EpisodeListItem? SelectedEpisode { get; set; }

    [ObservableProperty]
    public partial StreamOption? SelectedStream { get; set; }

    [ObservableProperty]
    public partial bool IsStreamPanelOpen { get; set; }

    public string YearText => Series is null
        ? string.Empty
        : Series.YearEnd is { } end
            ? $"{Series.YearStart}–{end}"
            : Series.YearStart.ToString();

    public string MetaText => Series is null
        ? string.Empty
        : string.Join(" · ", new[]
        {
            YearText,
            Series.Genres.Length > 0 ? string.Join(", ", Series.Genres.Take(3)) : null,
            Series.AgeRating > 0 ? $"FSK {Series.AgeRating}" : null,
            _localization.Format("Series.MetaSeasons", Series.SeasonsCount)
        }.Where(s => !string.IsNullOrWhiteSpace(s)));

    public async Task LoadAsync(string slug, Series series)
    {
        SeriesSlug = slug;
        Series = series;
        OnPropertyChanged(nameof(YearText));
        OnPropertyChanged(nameof(MetaText));
        _ = LoadBannerAsync(series.BannerUrl);

        Seasons.Clear();
        for (var i = 1; i <= series.SeasonsCount; i++)
            Seasons.Add(i);

        ShowMovies = false;
        SelectedSeason = series.SeasonsCount >= 1 ? 1 : 0;
        await LoadEpisodesAsync();
    }

    private async Task LoadBannerAsync(string? url)
    {
        BannerImage = null;
        if (string.IsNullOrWhiteSpace(url))
            return;

        try
        {
            using var http = new HttpClient();
            var bytes = await http.GetByteArrayAsync(url);
            await using var stream = new MemoryStream(bytes);
            BannerImage = new Bitmap(stream);
        }
        catch
        {
            BannerImage = null;
        }
    }

    [RelayCommand]
    private async Task SelectSeasonAsync(int season)
    {
        ShowMovies = false;
        SelectedSeason = season;
        await LoadEpisodesAsync();
    }

    [RelayCommand]
    private async Task SelectMoviesAsync()
    {
        if (Series is not { HasMovies: true })
            return;
        ShowMovies = true;
        await LoadEpisodesAsync();
    }

    [RelayCommand]
    private void GoHome() => _navigation.NavigateTo(_homeViewModel);

    private async Task LoadEpisodesAsync()
    {
        if (Series is null)
            return;

        IsBusy = true;
        ErrorMessage = null;
        Episodes.Clear();
        IsStreamPanelOpen = false;

        try
        {
            Media[] media = ShowMovies
                ? await _catalogService.GetMoviesAsync(SeriesSlug)
                : await _catalogService.GetEpisodesAsync(SeriesSlug, SelectedSeason);

            foreach (var item in media)
                Episodes.Add(new EpisodeListItem(item, ShowMovies ? 0 : SelectedSeason, ShowMovies));

            StatusMessage = ShowMovies
                ? _localization.Format("Series.Status.Movies", Episodes.Count)
                : _localization.Format("Series.Status.Episodes", SelectedSeason, Episodes.Count);
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void ToggleSelectAll()
    {
        var allSelected = Episodes.Count > 0 && Episodes.All(e => e.IsSelected);
        foreach (var ep in Episodes)
            ep.IsSelected = !allSelected;
    }

    [RelayCommand]
    private async Task OpenStreamsAsync(EpisodeListItem? item)
    {
        if (item is null)
            return;

        SelectedEpisode = item;
        StreamOptions.Clear();
        SelectedStream = null;
        IsStreamPanelOpen = true;
        IsBusy = true;
        ErrorMessage = null;

        try
        {
            VideoDetails details = item.IsMovie
                ? await _catalogService.GetMovieVideoInfoAsync(SeriesSlug, item.Number)
                : await _catalogService.GetEpisodeVideoInfoAsync(SeriesSlug, item.Season, item.Number);

            foreach (var stream in details.Streams)
                StreamOptions.Add(new StreamOption(stream, _localization));

            SelectedStream = StreamOptions.FirstOrDefault();
            if (StreamOptions.Count == 0)
                ErrorMessage = _localization.Get("Series.Error.NoStreams");
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void QueueSelectedStream()
    {
        if (SelectedEpisode is null || Series is null)
            return;

        var job = CreateJob(SelectedEpisode, SelectedStream?.Hoster, SelectedStream?.Audio);
        _downloadQueue.Enqueue(job);
        StatusMessage = _localization.Format(
            "Series.QueueAddedOne",
            _localization.FormatDisplayName(job.SeriesTitle, job.EpisodeTitle, job.Season, job.EpisodeNumber, job.IsMovie));
        IsStreamPanelOpen = false;
    }

    [RelayCommand]
    private void QueueSelectedEpisodes()
    {
        if (Series is null)
            return;

        var selected = Episodes.Where(e => e.IsSelected).ToList();
        if (selected.Count == 0)
        {
            StatusMessage = _localization.Get("Series.QueueNoneSelected");
            return;
        }

        var jobs = selected.Select(e => CreateJob(e, null, null));
        _downloadQueue.EnqueueMany(jobs);
        StatusMessage = _localization.Format("Series.QueueAddedMany", selected.Count);
        foreach (var e in selected)
            e.IsSelected = false;
    }

    private DownloadJob CreateJob(EpisodeListItem item, Hoster? hoster, Language? audio) => new()
    {
        SeriesSlug = SeriesSlug,
        SeriesTitle = Series?.Title ?? SeriesSlug,
        EpisodeTitle = item.Title,
        Season = item.Season,
        EpisodeNumber = item.Number,
        IsMovie = item.IsMovie,
        PreferredHoster = hoster,
        PreferredAudio = audio ?? _settingsService.Current.PreferredAudioLanguage
    };

    private void OnLanguageChanged()
    {
        OnPropertyChanged(nameof(MetaText));
        if (StreamOptions.Count > 0)
        {
            var streams = StreamOptions.Select(option => option.Stream).ToList();
            StreamOptions.Clear();
            foreach (var stream in streams)
                StreamOptions.Add(new StreamOption(stream, _localization));
        }
    }
}
