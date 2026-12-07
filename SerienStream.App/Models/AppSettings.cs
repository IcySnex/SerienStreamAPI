using SerienStream.App.Localization;
using SerienStreamAPI.Enums;

namespace SerienStream.App.Models;

public class AppSettings
{
    public string HostUrl { get; set; } = "https://s.to/";
    public string Site { get; set; } = "serie";
    public bool IgnoreCertificateValidation { get; set; }
    public string FfmpegPath { get; set; } = DetectDefaultFfmpeg();
    public string DownloadFolder { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "SerienStream");

    private static string DetectDefaultFfmpeg()
    {
        foreach (var path in new[] { "/opt/homebrew/bin/ffmpeg", "/usr/local/bin/ffmpeg", "/usr/bin/ffmpeg" })
        {
            if (File.Exists(path))
                return path;
        }

        return "ffmpeg";
    }
    public Language PreferredAudioLanguage { get; set; } = Language.English;

    /// <summary>
    /// When false, preferred audio tracks UI language (DE/EN). Set true after manual audio change.
    /// </summary>
    public bool PreferredAudioLanguageManuallySet { get; set; }
    public List<Hoster> PreferredHosters { get; set; } =
    [
        Hoster.VOE,
        Hoster.Streamtape,
        Hoster.Vidoza,
        Hoster.Doodstream
    ];
    public string FileNamePattern { get; set; } = "{series}.S{season:00}E{episode:00}.mp4";
    public UiLanguage UiLanguage { get; set; } = UiLanguage.English;

    public bool SetupCompleted { get; set; }
}
