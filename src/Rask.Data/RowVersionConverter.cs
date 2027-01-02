using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Rask.Values;

namespace Rask.Data;

/// <summary>A <see cref="RowVersion" /> as the <c>int</c> its column holds.</summary>
internal sealed class RowVersionConverter() : ValueConverter<RowVersion, int>(static v => v.Value, static v => new RowVersion(v));
