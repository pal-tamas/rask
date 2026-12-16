namespace Rask.Site.Features;

// What the demos' models take for an e-mail address: one '@', with something on both sides of it.
public static class EmailShape
{
    public static bool Fits(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var at = text.IndexOf('@', StringComparison.Ordinal);
        return at > 0 && at == text.LastIndexOf('@') && at < text.Length - 1;
    }
}
