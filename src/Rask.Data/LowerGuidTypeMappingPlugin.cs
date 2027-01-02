using Microsoft.EntityFrameworkCore.Storage;

namespace Rask.Data;

/// <summary>
///     Hands SQLite <see cref="LowerGuidTypeMapping" /> for every <see cref="Guid" /> kept as text, ahead of the provider's
///     own; on any other provider it hands out nothing.
/// </summary>
/// <param name="provider">The context's database provider.</param>
internal sealed class LowerGuidTypeMappingPlugin(IDatabaseProvider provider) : IRelationalTypeMappingSourcePlugin
{
    private readonly bool _sqlite = string.Equals(provider.Name, ProviderNames.Sqlite, StringComparison.Ordinal);

    public RelationalTypeMapping? FindMapping(in RelationalTypeMappingInfo mappingInfo) =>
        _sqlite
        && (Nullable.GetUnderlyingType(mappingInfo.ClrType ?? typeof(object)) ?? mappingInfo.ClrType) == typeof(Guid)
        && LowerGuidTypeMapping.Writes(mappingInfo.StoreTypeName)
            ? LowerGuidTypeMapping.Default
            : null;
}
