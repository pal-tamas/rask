namespace Rask.Testing.Database.Tests;

/// <summary>
///     A tenant's mooring, kept when deleted — what a test started in a tenant writes, and what <c>Mooring.IgnoreQueryFilters()</c> reads
///     back across tenants and deletions (TestTenantTests).
/// </summary>
public sealed class Mooring : Aggregate<Guid>, IBelongsTo<Ledger>, ISoftDeletes
{
    private Mooring() { } // EF materialization

    public Guid? TenantId { get; private set; }

    public string Name { get; private set; } = "";

    public static Task<Mooring> Lay(string name) => Create<Mooring>(() => new Mooring { Name = name });

    public new void Delete() => base.Delete();
}
