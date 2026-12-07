using System.Text;

namespace SerienStream.App.Services;

/// <summary>
/// Mirrors SerienStreamAPI.Internal.Extensions.ToRelativePath (internal to the library).
/// </summary>
public static class SlugHelper
{
    private static readonly HashSet<char> Replacements =
    [
        ':', ',', '(', ')', '~', '.', '&', '\'', '+', '!', 'ü', 'ä', 'ö',
    ];

    public static string ToSlug(string text)
    {
        var builder = new StringBuilder();
        var lastWasDash = false;

        foreach (var c in text.ToLowerInvariant())
        {
            if (Replacements.Contains(c))
                continue;

            if (c == ' ')
            {
                if (!lastWasDash)
                {
                    builder.Append('-');
                    lastWasDash = true;
                }
                continue;
            }

            if (c == 'ß')
            {
                builder.Append("ss");
                lastWasDash = false;
                continue;
            }

            builder.Append(c);
            lastWasDash = false;
        }

        return builder.ToString().Trim('-');
    }
}
