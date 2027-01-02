using System.Buffers.Binary;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;

namespace Rask.Server.Authentication;

/// <summary>Who a reader is, as what was issued to them is bound: a page's resume record.</summary>
/// <remarks>
///     <para>Nobody, somebody with an id or a name, and somebody signed in with neither are three kinds that never equal one another.</para>
///     <para>
///         Of the third kind Rask knows only what the sign-in says, so they are told apart by all of it: each claim's type, value and issuer, and the kind of sign-in. Two
///         people whose sign-ins say exactly the same are one person to it, and somebody whose claims have changed, a role taken away, is not the one they were.
///     </para>
///     <para>
///         Good enough for a record, which holds an address and what the app kept for its reader, and without which the page of such a reader would reload for ever. Not for
///         the live session: it holds everything the page has in memory, and two people who only share a role would be given each other's. So it goes to nobody whose sign-in
///         says no id and no name (<see cref="RaskEndpointExtensions.SameSessionUser" />).
///     </para>
///     <para>
///         A plain hash and nothing keyed: it has to come out the same in another process than the one that sealed it. It never leaves the sealed envelope, and who can
///         open that can forge records outright.
///     </para>
/// </remarks>
internal static class ReaderBinding
{
    // What a sign-in says of itself and not of the person: it is another one each time a token is issued.
    private static readonly HashSet<string> OfTheTokenOnly = new(StringComparer.Ordinal)
    {
        "exp", "iat", "nbf", "jti", "auth_time", "rat", "nonce", "at_hash", "c_hash", "s_hash", ClaimTypes.Expiration, ClaimTypes.Expired, ClaimTypes.AuthenticationInstant,
    };

    /// <summary>What binds to <paramref name="reader" />: empty for nobody, 32 bytes for anybody signed in.</summary>
    internal static byte[] Of(ClaimsPrincipal? reader)
    {
        if (reader?.Identity?.IsAuthenticated != true)
        {
            return [];
        }

        return RaskEndpointExtensions.UserKey(reader) is { } key
            ? SHA256.HashData(Encoding.UTF8.GetBytes("Rask.Resume.User\0" + key))
            : OfAllThatIsSaid(reader);
    }

    private static byte[] OfAllThatIsSaid(ClaimsPrincipal reader)
    {
        // In an order of their own: a token's claims come in any.
        var said = reader.Identities.Where(static identity => identity.IsAuthenticated)
            .SelectMany(static identity => identity.Claims.Where(static claim => !OfTheTokenOnly.Contains(claim.Type))
                .Select(claim => Digest(identity.AuthenticationType, claim.Type, claim.Value, claim.Issuer))
                .Append(Digest(identity.AuthenticationType)))
            .Order(StringComparer.Ordinal);
        return SHA256.HashData(Encoding.UTF8.GetBytes("Rask.Reader.Said\0" + string.Join('\n', said)));
    }

    // Each part with its length before it, so that no two lists of parts read the same.
    private static string Digest(params ReadOnlySpan<string?> parts)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> length = stackalloc byte[sizeof(int)];
        foreach (var part in parts)
        {
            var bytes = Encoding.UTF8.GetBytes(part ?? "");
            BinaryPrimitives.WriteInt32LittleEndian(length, bytes.Length);
            hash.AppendData(length);
            hash.AppendData(bytes);
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }
}
