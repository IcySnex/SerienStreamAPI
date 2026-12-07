using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SerienStream.App.Localization;
using SerienStream.App.Services;

namespace SerienStream.App.ViewModels;

public partial class HomeViewModel : ViewModelBase
{
    private readonly CatalogService _catalogService;
    private readonly NavigationService _navigation;
    private readonly SettingsService _settingsService;
    private readonly Func<SeriesDetailViewModel> _seriesFactory;
    private readonly LocalizationService _localization;

    public HomeViewModel(
        CatalogService catalogService,
        NavigationService navigation,
        SettingsService settingsService,
        Func<SeriesDetailViewModel> seriesFactory,
        LocalizationService localization)
    {
        _catalogService = catalogService;
        _navigation = navigation;
        _settingsService = settingsService;
        _seriesFactory = seriesFactory;
        _localization = localization;
        _localization.LanguageChanged += (_, _) => OnLanguageChanged();

        var settings = settingsService.Current;
        SelectedSiteIndex = settings.Site == "anime" ? 1 : 0;
    }

    [ObservableProperty]
    public partial string SearchQuery { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int SelectedSiteIndex { get; set; }

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    [ObservableProperty]
    public partial string SlugPreview { get; set; } = string.Empty;

    public string SiteSerienStreamLabel => _localization.Get("Home.SiteSerienStream");
    public string SiteAniWorldLabel => _localization.Get("Home.SiteAniWorld");
    public string[] SiteLabels => [SiteSerienStreamLabel, SiteAniWorldLabel];

    partial void OnSearchQueryChanged(string value) =>
        SlugPreview = string.IsNullOrWhiteSpace(value)
            ? string.Empty
            : _localization.Format("Home.SlugPreview", SoftSlug(value));

    private static string SoftSlug(string value) => SlugHelper.ToSlug(value);

    [RelayCommand]
    private async Task SearchAsync()
    {
        ErrorMessage = null;
        if (string.IsNullOrWhiteSpace(SearchQuery))
        {
            ErrorMessage = _localization.Get("Home.Error.EmptyQuery");
            return;
        }

        ApplySiteToSettings();

        IsBusy = true;
        try
        {
            var slug = _catalogService.ResolveSlug(SearchQuery);
            var series = await _catalogService.GetSeriesAsync(slug);
            var vm = _seriesFactory();
            await vm.LoadAsync(slug, series);
            _navigation.NavigateTo(vm);
        }
        catch (Exception ex)
        {
            var notFound = ex.GetType().Name.Contains("NotFound", StringComparison.OrdinalIgnoreCase);
            ErrorMessage = notFound
                ? _localization.Format("Home.Error.NotFound", SearchQuery)
                : _localization.Format("Home.Error.Generic", ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void ApplySiteToSettings()
    {
        var settings = _settingsService.Current;
        if (SelectedSiteIndex == 1)
        {
            settings.Site = "anime";
            if (settings.HostUrl.Contains("s.to", StringComparison.OrdinalIgnoreCase) ||
                settings.HostUrl.Contains("serienstream", StringComparison.OrdinalIgnoreCase))
                settings.HostUrl = "https://aniworld.to/";
        }
        else
        {
            settings.Site = "serie";
            if (settings.HostUrl.Contains("aniworld", StringComparison.OrdinalIgnoreCase) ||
                settings.HostUrl.Contains("anicloud", StringComparison.OrdinalIgnoreCase))
                settings.HostUrl = "https://s.to/";
        }

        _settingsService.Save(settings);
        _catalogService.Invalidate();
    }

    private void OnLanguageChanged()
    {
        OnPropertyChanged(nameof(SiteSerienStreamLabel));
        OnPropertyChanged(nameof(SiteAniWorldLabel));
        OnPropertyChanged(nameof(SiteLabels));
        if (!string.IsNullOrWhiteSpace(SearchQuery))
            SlugPreview = _localization.Format("Home.SlugPreview", SoftSlug(SearchQuery));
    }
}