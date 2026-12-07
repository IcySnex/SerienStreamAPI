namespace SerienStream.App.Models;

public enum CaptchaUnlockOutcome
{
    Cancelled,
    Unlocked,
    PauseAll
}

public sealed record CaptchaUnlockResult(
    CaptchaUnlockOutcome Outcome,
    string? HosterUrl = null,
    string? RefererPage = null,
    string? CookieHeader = null,
    string? UserAgent = null,
    string? PlaylistContent = null);
