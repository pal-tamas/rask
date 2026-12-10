using System.ComponentModel;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Rask.Auth;

/// <summary>
/// Stores a <see cref="PasswordHash" /> as its hash text, in a column of at most 256 characters. Registered for every
/// aggregate that holds one by generated code; a context of the app's own registers it in <c>ConfigureConventions</c>:
/// <c>configurationBuilder.Properties&lt;PasswordHash&gt;().HaveConversion&lt;PasswordHashConverter&gt;();</c>
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class PasswordHashConverter()
    : ValueConverter<PasswordHash, string>(
        static hash => hash.Encoded,
        static stored => PasswordHash.Stored(stored),
        new ConverterMappingHints(size: PasswordHash.MaxLength));
