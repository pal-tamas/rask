using System.Buffers.Text;
using System.Diagnostics.CodeAnalysis;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;

namespace Rask.Server.Forms;

/// <summary>Seals and opens the field a form of a first page carries (<see cref="FormStamp" />).</summary>
/// <remarks>
///     It goes to the browser, so it is encrypted and authenticated, under a purpose of its own: a resume record is never a stamp, nor the other way round. It is no
///     credential: who posts is read from the request, and a stamp issued to another reader does not open for this one.
/// </remarks>
internal sealed class FormStamps(IDataProtectionProvider provider, TimeSpan lifetime)
{
    /// <summary>The name of the hidden field. No field of an app's own may be called so.</summary>
    internal const string Field = "__rask";

    /// <summary>Refused before anything is spent on it: an address and five short values are far below.</summary>
    internal const int MaxChars = 16 * 1024;

    // Versioned: another shape of what is sealed is another purpose.
    private const string Purpose = "Rask.NativePost.v1";

    private readonly ITimeLimitedDataProtector _protector = provider.CreateProtector(Purpose).ToTimeLimitedDataProtector();

    /// <summary>The field for <paramref name="stamp" />, bound to <paramref name="reader" />; null when the reader is signed in and nothing says as whom.</summary>
    internal string? Seal(FormStamp stamp, ClaimsPrincipal reader)
    {
        if (ReaderOf(reader) is not { } bound)
        {
            return null;
        }

        using var buffer = new MemoryStream();
        using (var writer = new BinaryWriter(buffer, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(bound);
            writer.Write(stamp.Once.ToByteArray());
            writer.Write(stamp.Address);
            writer.Write((ulong)(stamp.Place >> 64));
            writer.Write((ulong)stamp.Place);
            writer.Write(stamp.Tenant is not null);
            writer.Write(stamp.Tenant ?? "");
            writer.Write(stamp.Shown);
        }

        return Base64Url.EncodeToString(_protector.Protect(buffer.ToArray(), lifetime));
    }

    /// <summary>Opens what <paramref name="reader" /> posted. Nothing throws: every input is somebody else's.</summary>
    internal bool TryOpen(string? field, ClaimsPrincipal reader, [NotNullWhen(true)] out FormStamp? stamp, out StampRefusal refusal)
    {
        stamp = null;
        if (string.IsNullOrEmpty(field))
        {
            refusal = StampRefusal.Missing;
            return false;
        }

        refusal = StampRefusal.Unreadable;
        if (field.Length > MaxChars)
        {
            return false;
        }

        try
        {
            using var read = new BinaryReader(new MemoryStream(_protector.Unprotect(Base64Url.DecodeFromChars(field)), writable: false), Encoding.UTF8);
            var bound = read.ReadBytes(SHA256.HashSizeInBytes);
            if (ReaderOf(reader) is not { } asks || !CryptographicOperations.FixedTimeEquals(bound, asks))
            {
                refusal = StampRefusal.AnotherReader;
                return false;
            }

            var once = new Guid(read.ReadBytes(16));
            var address = read.ReadString();
            var place = new UInt128(read.ReadUInt64(), read.ReadUInt64());
            var hasTenant = read.ReadBoolean();
            var tenant = read.ReadString();
            stamp = new FormStamp(once, address, place, hasTenant ? tenant : null, read.ReadUInt64());
            refusal = StampRefusal.None;
            return true;
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException or IOException or ArgumentException)
        {
            return false; // no text of ours, too old, sealed under other keys, or cut short
        }
    }

    // Three kinds of reader, never equal to one another: nobody signed in, somebody, and somebody of whom nothing says who it is, for whom nothing is sealed.
    private static byte[]? ReaderOf(ClaimsPrincipal reader)
    {
        if (reader.Identity?.IsAuthenticated != true)
        {
            return SHA256.HashData("Rask.NativePost.Anonymous"u8);
        }

        return RaskEndpointExtensions.UserKey(reader) is { Length: > 0 } key
            ? SHA256.HashData(Encoding.UTF8.GetBytes("Rask.NativePost.Reader\0" + key))
            : null;
    }
}
