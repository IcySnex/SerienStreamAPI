using CommunityToolkit.Mvvm.ComponentModel;
using SerienStreamAPI.Enums;

namespace SerienStream.App.Models;

public partial class HistoryEntry : ObservableObject
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string SeriesTitle { get; set; } = string.Empty;
    public string EpisodeTitle { get; set; } = string.Empty;
    public int Season { get; set; }
    public int EpisodeNumber { get; set; }
    public bool IsMovie { get; set; }
    public string FilePath { get; set; } = string.Empty;
    public Hoster Hoster { get; set; }
    public Language AudioLanguage { get; set; }
    public DateTime CompletedAt { get; set; } = DateTime.UtcNow;
    public bool Success { get; set; } = true;
    public string? ErrorMessage { get; set; }

    public void NotifyLocalizationChanged()
    {
        OnPropertyChanged(nameof(DisplayName));
        OnPropertyChanged(nameof(CompletedAt));
    }

    public string DisplayName => IsMovie
        ? $"{SeriesTitle} – Film {EpisodeNumber}: {EpisodeTitle}"
        : $"{SeriesTitle} – S{Season:D2}E{EpisodeNumber:D2}: {EpisodeTitle}";
}
