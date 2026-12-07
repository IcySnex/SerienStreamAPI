namespace SerienStreamAPI.Exceptions;

public class RedirectCaptchaRequiredException : Exception
{
    public RedirectCaptchaRequiredException(string sourceUrl)
        : base(
            "SerienStream verlangt eine Captcha-Freischaltung (Turnstile), bevor der Hoster-Link aufgelöst werden kann. " +
            "Das passiert oft nach mehreren Downloads hintereinander. Bitte Captcha im Browser lösen oder einige Minuten warten und erneut versuchen.")
    {
        SourceUrl = sourceUrl;
    }

    public string SourceUrl { get; }
}
