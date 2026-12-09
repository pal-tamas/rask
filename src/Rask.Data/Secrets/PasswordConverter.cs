using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Rask.Data;

/// <summary>
///     Stores a <see cref="Password" /> as its hash, never the password: one typed in is hashed as it is written, one read
///     back keeps the hash it was read with. Registered for each password type a model holds by generated code.
/// </summary>
/// <typeparam name="T">The password: <c>record UserPassword(string Value) : Password(Value, New: true)</c>.</typeparam>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class PasswordConverter<[DynamicallyAccessedMembers(OneTextValue.Built)] T>()
    : ValueConverter<T, string>(password => Hashed(password), stored => Read(stored), new ConverterMappingHints(size: MaxHashLength))
    where T : Password
{
    // Room for every hash the host's hasher reads: PBKDF2, bcrypt, ASP.NET Core Identity's.
    private const int MaxHashLength = 256;

    private static readonly Func<string, T> Build = OneTextValue.Maker<T>();

    static PasswordConverter() => Password.Verifier ??= static (hash, typed) => PasswordKeeping.Current.Verify(hash, typed);

    private static string Hashed(T password) => password.StoredHash ?? PasswordKeeping.Current.Hash(password.Value);

    // A stored hash loads past the password's rules: it is no password a reader typed.
    private static T Read(string stored)
    {
        T password;
        using (RowLoading.Begin())
        {
            password = Build(stored);
        }

        password.Keep(stored);
        return password;
    }
}
