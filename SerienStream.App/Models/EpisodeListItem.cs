using CommunityToolkit.Mvvm.ComponentModel;
using SerienStreamAPI.Enums;
using SerienStreamAPI.Models;

namespace SerienStream.App.Models;

public partial class EpisodeListItem : ObservableObject
{
    public EpisodeListItem(Media media, int season, bool isMovie)
    {
        Media = media;
        Season = season;
        IsMovie = isMovie;
    }

    public Media Media { get; }
    public int Season { get; }
    public bool IsMovie { get; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    public int Number => Media.Number;
    public string Title => Media.Title;
    public string OriginalTitle => Media.OriginalTitle;
    public string HostersText => string.Join(", ", Media.Hosters.Where(h => h != Hoster.Unknown));
    public string LanguagesText => string.Join(", ", Media.Languages.Select(FormatLanguage));

    private static string FormatLanguage(MediaLanguage lang)
    {
        var audio = LanguageLabel(lang.Audio);
        return lang.Subtitle is { } sub && sub != Language.Unknown
            ? $"{audio} (+{LanguageLabel(sub)})"
            : audio;
    }

    private static string LanguageLabel(Language language) => language switch
    {
        Language.German => "DE",
        Language.English => "EN",
        Language.Japanese => "JP",
        _ => "?"
    };
}
