using System.Buffers.Text;
using System.Diagnostics.CodeAnalysis;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Rask.Server.Authentication;

namespace Rask.Server.Forms;

/// <summary>Seals and opens the field a form of a first page carries (<see cref="FormStamp" />).</summary>
/// <remarks>
///     It goes to the browser, so it is encrypted and authenticated, under a purpose of its own: a resume record is never a stamp, nor the other way round. It is no
///     credential: who posts is read from the request, and a stamp issued to another reader does not open for this one.
/// </remarks>
internal sealed class FormStamps(IDataProtectionProvider provider, TimeSpan lifetime)
{
    /// <summary>Refused before anything is spent on it: an address and five short values are far below, and the most rows it may hold fit.</summary>
    internal const int MaxChars = 16 * 1024;

    // Versioned: another shape of what is sealed is another purpose.
    private const string Purpose = "Rask.NativePost.v1";

    private readonly ITimeLimitedDataProtector _protector = provider.CreateProtector(Purpose).ToTimeLimitedDataProtector();

    /// <summary>The field for <paramref name="stamp" />, bound to <paramref name="reader" />.</summary>
    internal string Seal(FormStamp stamp, ClaimsPrincipal reader)
    {
        var bound = ReaderBinding.Of(reader);
        using var buffer = new MemoryStream();
        using (var writer = new BinaryWriter(buffer, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write((byte)bound.Length); // nobody has none
            writer.Write(bound);
            writer.Write(stamp.Once.ToByteArray());
            writer.Write(stamp.Address);
            Write(writer, stamp.Place);
            Write(writer, stamp.Look);
            writer.Write(stamp.Tenant is not null);
            writer.Write(stamp.Tenant ?? "");
            writer.Write(stamp.Shown);
            writer.Write(stamp.Rows?.Count ?? -1);
            foreach (var (row, version) in stamp.Rows ?? new Dictionary<ulong, int>())
            {
                writer.Write(row);
                writer.Write(version);
            }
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
            if (!CryptographicOperations.FixedTimeEquals(read.ReadBytes(read.ReadByte()), ReaderBinding.Of(reader)))
            {
                refusal = StampRefusal.AnotherReader;
                return false;
            }

            var once = new Guid(read.ReadBytes(16));
            var address = read.ReadString();
            var place = ReadWide(read);
            var look = ReadWide(read);
            var hasTenant = read.ReadBoolean();
            var tenant = read.ReadString();
            var shown = read.ReadUInt64();
            stamp = new FormStamp(once, address, place, look, hasTenant ? tenant : null, shown, Rows(read));
            refusal = StampRefusal.None;
            return true;
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException or IOException or ArgumentException)
        {
            return false; // no text of ours, too old, sealed under other keys, or cut short
        }
    }

    private static Dictionary<ulong, int>? Rows(BinaryReader read)
    {
        var count = read.ReadInt32();
        if (count < 0)
        {
            return null;
        }

        var rows = new Dictionary<ulong, int>();
        for (var i = 0; i < count; i++)
        {
            rows[read.ReadUInt64()] = read.ReadInt32();
        }

        return rows;
    }

    private static void Write(BinaryWriter writer, UInt128 number)
    {
        writer.Write((ulong)(number >> 64));
        writer.Write((ulong)number);
    }

    private static UInt128 ReadWide(BinaryReader read) => new(read.ReadUInt64(), read.ReadUInt64());
}
