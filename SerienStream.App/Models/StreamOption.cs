using SerienStream.App.Localization;
using SerienStreamAPI.Enums;
using SerienStreamAPI.Models;

namespace SerienStream.App.Models;

public class StreamOption(VideoStream stream, LocalizationService localization)
{
    public VideoStream Stream { get; } = stream;
    public Hoster Hoster => Stream.Hoster;
    public Language Audio => Stream.Language.Audio;
    public Language? Subtitle => Stream.Language.Subtitle;

    public string Display => Subtitle is { } sub && sub != Language.Unknown
        ? $"{Hoster} · {Label(Audio)} / {localization.Get("Stream.SubtitleSuffix")} {Label(sub)}"
        : $"{Hoster} · {Label(Audio)}";

    private string Label(Language language) => language switch
    {
        Language.German => localization.Get("Stream.Language.German"),
        Language.English => localization.Get("Stream.Language.English"),
        Language.Japanese => localization.Get("Stream.Language.Japanese"),
        _ => localization.Get("Stream.Language.Unknown")
    };
}
