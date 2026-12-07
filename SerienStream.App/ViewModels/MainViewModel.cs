using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SerienStream.App.Services;

namespace SerienStream.App.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    private readonly NavigationService _navigation;
    private readonly SettingsService _settingsService;

    public MainViewModel(
        NavigationService navigation,
        SettingsService settingsService,
        HomeViewModel home,
        DownloadsViewModel downloads,
        HistoryViewModel history,
        SettingsViewModel settings,
        SetupViewModel setup)
    {
        _navigation = navigation;
        _settingsService = settingsService;
        Home = home;
        Downloads = downloads;
        History = history;
        Settings = settings;
        Setup = setup;

        setup.SetupCompleted += (_, _) =>
        {
            IsSetupActive = false;
            NavigateHome();
        };

        _navigation.Configure(vm =>
        {
            CurrentPage = vm;
            if (vm is HomeViewModel)
                SelectedNavIndex = 0;
        });

        if (_settingsService.Current.SetupCompleted)
        {
            IsSetupActive = false;
            CurrentPage = home;
            SelectedNavIndex = 0;
        }
        else
        {
            IsSetupActive = true;
            CurrentPage = setup;
        }
    }

    public HomeViewModel Home { get; }
    public DownloadsViewModel Downloads { get; }
    public HistoryViewModel History { get; }
    public SettingsViewModel Settings { get; }
    public SetupViewModel Setup { get; }

    [ObservableProperty]
    public partial bool IsSetupActive { get; set; }

    [ObservableProperty]
    public partial ViewModelBase CurrentPage { get; set; }

    [ObservableProperty]
    public partial int SelectedNavIndex { get; set; }

    partial void OnSelectedNavIndexChanged(int value)
    {
        CurrentPage = value switch
        {
            1 => Downloads,
            2 => History,
            3 => Settings,
            _ => Home
        };
    }

    [RelayCommand]
    private void NavigateHome()
    {
        SelectedNavIndex = 0;
        CurrentPage = Home;
    }

    [RelayCommand]
    private void NavigateDownloads()
    {
        SelectedNavIndex = 1;
        CurrentPage = Downloads;
    }

    [RelayCommand]
    private void NavigateHistory()
    {
        SelectedNavIndex = 2;
        CurrentPage = History;
    }

    [RelayCommand]
    private void NavigateSettings()
    {
        SelectedNavIndex = 3;
        CurrentPage = Settings;
    }
}
