using System.ComponentModel;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Rask.Auth;

/// <summary>
/// Stores a <see cref="SecretToken" /> as its hash: 64 hex characters in a fixed-length, non-Unicode column. Registered for
/// every aggregate that holds one by generated code; a context of the app's own registers it in
/// <c>ConfigureConventions</c>:
/// <c>configurationBuilder.Properties&lt;SecretToken&gt;().HaveConversion&lt;SecretTokenConverter&gt;();</c>
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class SecretTokenConverter()
    : ValueConverter<SecretToken, string>(
        static token => token.Hash,
        static stored => SecretToken.Stored(stored),
        new RelationalConverterMappingHints(size: SecretToken.HashLength, unicode: false, fixedLength: true));
