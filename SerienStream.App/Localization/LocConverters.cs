using System.Globalization;
using Avalonia.Data.Converters;
using Microsoft.Extensions.DependencyInjection;
using SerienStream.App.Models;

namespace SerienStream.App.Localization;

public sealed class LocJobDisplayNameConverter : IValueConverter
{
    public static readonly LocJobDisplayNameConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not DownloadJob job)
            return value;

        var loc = App.Services.GetRequiredService<LocalizationService>();
        return loc.FormatDisplayName(job.SeriesTitle, job.EpisodeTitle, job.Season, job.EpisodeNumber, job.IsMovie);
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class LocHistoryDisplayNameConverter : IValueConverter
{
    public static readonly LocHistoryDisplayNameConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not HistoryEntry entry)
            return value;

        var loc = App.Services.GetRequiredService<LocalizationService>();
        return loc.FormatDisplayName(entry.SeriesTitle, entry.EpisodeTitle, entry.Season, entry.EpisodeNumber, entry.IsMovie);
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class LocJobStatusConverter : IValueConverter
{
    public static readonly LocJobStatusConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not DownloadJobStatus status)
            return value;

        return App.Services.GetRequiredService<LocalizationService>().FormatJobStatus(status);
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class LocSeasonChipConverter : IValueConverter
{
    public static readonly LocSeasonChipConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is int season)
            return App.Services.GetRequiredService<LocalizationService>().Format("Series.SeasonChip", season);
        return value;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class LocDateFormatConverter : IValueConverter
{
    public static readonly LocDateFormatConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not DateTime dateTime)
            return value;

        var key = parameter as string ?? "History.CompletedAt";
        return App.Services.GetRequiredService<LocalizationService>().Format(key, dateTime);
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class LocUiLanguageConverter : IValueConverter
{
    public static readonly LocUiLanguageConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not UiLanguage language)
            return value;

        return App.Services.GetRequiredService<LocalizationService>().UiLanguageLabel(language);
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}