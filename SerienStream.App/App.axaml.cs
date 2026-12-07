using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
using SerienStream.App.Localization;
using SerienStream.App.Services;
using SerienStream.App.ViewModels;
using SerienStream.App.Views;

namespace SerienStream.App;

public partial class App : Application
{
    public static IServiceProvider Services { get; private set; } = null!;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        var services = new ServiceCollection();
        ConfigureServices(services);
        Services = services.BuildServiceProvider();

        var settings = Services.GetRequiredService<SettingsService>();
        settings.Load();
        var localization = Services.GetRequiredService<LocalizationService>();
        var initialLanguage = settings.Current.SetupCompleted
            ? settings.Current.UiLanguage
            : UiLanguage.English;
        localization.SetLanguage(initialLanguage);
        Services.GetRequiredService<HistoryService>().Load();
        Services.GetRequiredService<DownloadQueueService>().Load();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new MainWindow
            {
                DataContext = Services.GetRequiredService<MainViewModel>(),
            };

            desktop.Exit += (_, _) =>
            {
                Services.GetService<DownloadQueueService>()?.Dispose();
            };
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<LocalizationService>();
        services.AddSingleton<SettingsService>();
        services.AddSingleton<HistoryService>();
        services.AddSingleton<CatalogService>();
        services.AddSingleton<CaptchaUnlockService>();
        services.AddSingleton<DownloadQueueService>();
        services.AddSingleton<NavigationService>();
        services.AddSingleton<FolderPickerService>();

        services.AddSingleton<HomeViewModel>();
        services.AddSingleton<DownloadsViewModel>();
        services.AddSingleton<HistoryViewModel>();
        services.AddSingleton<SettingsViewModel>();
        services.AddSingleton<SetupViewModel>();
        services.AddTransient<SeriesDetailViewModel>();
        services.AddSingleton<Func<SeriesDetailViewModel>>(sp =>
            () => sp.GetRequiredService<SeriesDetailViewModel>());

        services.AddSingleton<MainViewModel>();
    }
}
