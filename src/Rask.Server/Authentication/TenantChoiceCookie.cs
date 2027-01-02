using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;

namespace Rask.Server.Authentication;

/// <summary>
/// The <c>rask-tenant</c> cookie <c>TenantChoiceOptions.Cookie</c> keeps a choice in: the tenant and a hash of the sign-in
/// it was made in, protected by Data Protection so the browser can neither read nor alter it.
/// </summary>
/// <remarks>
/// The flags are fixed: script never reads it (<c>HttpOnly</c>), it never crosses plain HTTP (<c>Secure</c>), another
/// site's request never carries it but a link followed here (<c>SameSite=Lax</c>), and it ends with the browser session.
/// </remarks>
internal sealed class TenantChoiceCookie(IDataProtectionProvider protection)
{
    /// <summary>The cookie's name.</summary>
    internal const string Name = "rask-tenant";

    // The tenant and the sign-in's hash, one per line: neither can hold a line break.
    private const char Separator = '\n';

    private readonly IDataProtector _protector = protection.CreateProtector("Rask.Server.TenantChoice.v1");

    /// <summary>Writes <paramref name="tenant" /> (a claim value) as chosen in the sign-in <paramref name="signIn" /> hashes to.</summary>
    internal void Write(HttpResponse response, string tenant, string signIn) =>
        response.Cookies.Append(Name, _protector.Protect(tenant + Separator + signIn), Flags);

    /// <summary>Deletes the cookie, with the path it was written with.</summary>
    internal static void Delete(HttpResponse response) => response.Cookies.Delete(Name, Flags);

    /// <summary>
    /// The tenant the request's cookie names, when it was written in the sign-in <paramref name="signIn" /> hashes to;
    /// <see langword="null" /> for no cookie, one of another sign-in, or one that was altered.
    /// </summary>
    internal string? Read(HttpRequest request, string signIn)
    {
        if (!request.Cookies.TryGetValue(Name, out var value) || string.IsNullOrEmpty(value))
        {
            return null;
        }

        string text;
        try
        {
            text = _protector.Unprotect(value);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            // Altered, or written under keys this app no longer has: there is no choice to read.
            return null;
        }

        var split = text.IndexOf(Separator, StringComparison.Ordinal);
        return split > 0 && CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(text[(split + 1)..]), Encoding.UTF8.GetBytes(signIn))
            ? text[..split]
            : null;
    }

    /// <summary>
    /// What a sign-in's name is kept as: the first 16 bytes of its SHA-256, so neither the cookie nor the memory of open
    /// pages holds the session id or token it may be.
    /// </summary>
    internal static string Hash(string signIn)
    {
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(Encoding.UTF8.GetBytes(signIn), hash);
        return Convert.ToHexString(hash[..16]);
    }

    private static CookieOptions Flags => new()
    {
        Path = "/",
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Lax,
        IsEssential = true,
    };
}
