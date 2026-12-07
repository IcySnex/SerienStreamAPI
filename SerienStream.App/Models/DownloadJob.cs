using CommunityToolkit.Mvvm.ComponentModel;
using SerienStreamAPI.Enums;

namespace SerienStream.App.Models;

public partial class DownloadJob : ObservableObject
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string SeriesSlug { get; set; } = string.Empty;
    public string SeriesTitle { get; set; } = string.Empty;
    public string EpisodeTitle { get; set; } = string.Empty;
    public int Season { get; set; }
    public int EpisodeNumber { get; set; }
    public bool IsMovie { get; set; }
    public Hoster? PreferredHoster { get; set; }
    public Language? PreferredAudio { get; set; }
    public string? FilePath { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAt { get; set; }

    [ObservableProperty]
    public partial DownloadJobStatus Status { get; set; } = DownloadJobStatus.Queued;

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    [ObservableProperty]
    public partial double ProgressPercent { get; set; }

    [ObservableProperty]
    public partial string ProgressText { get; set; } = string.Empty;

    public string? ProgressMessageKey { get; set; }
    public string[]? ProgressMessageArgs { get; set; }

    public void NotifyLocalizationChanged()
    {
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(DisplayName));
        OnPropertyChanged(nameof(ProgressText));
    }

    public string DisplayName => IsMovie
        ? $"{SeriesTitle} – Film {EpisodeNumber}: {EpisodeTitle}"
        : $"{SeriesTitle} – S{Season:D2}E{EpisodeNumber:D2}: {EpisodeTitle}";
}
