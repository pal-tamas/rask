using System.ComponentModel;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Rask.Data;

/// <summary>
///     Stores a <see cref="SecretHash" /> as its hash: 64 hex characters in a fixed-length, non-Unicode column — hex rather
///     than base64, so a column under a case-insensitive collation still tells every hash apart. Registered for each one a
///     model holds by generated code.
/// </summary>
/// <typeparam name="T">The hashed secret.</typeparam>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class SecretHashConverter<T>()
    : ValueConverter<T, string>(
        static hash => hash.Hash,
        static stored => Load(stored),
        new RelationalConverterMappingHints(size: SecretHash.HashLength, unicode: false, fixedLength: true))
    where T : SecretHash, IStoredSecret<T>
{
    // A static interface member cannot sit in the conversion's expression tree, so it is called from here.
    private static T Load(string stored) => T.FromStore(stored);
}
