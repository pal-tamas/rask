namespace Rask.Testing.Database.Tests;

/// <summary>
///     A tenant's mooring, kept when archived — what a test started in a tenant writes, and what <c>Mooring.IgnoreQueryFilters()</c> reads
///     back across tenants and archived rows (TestTenantTests).
/// </summary>
public sealed class Mooring : Aggregate<Guid>, IBelongsTo<Ledger>
{
    private Mooring() { } // EF materialization

    public Timestamp? ArchivedAt { get; }

    public new void Archive() => base.Archive();

    public new void Restore() => base.Restore();

    public Guid? TenantId { get; private set; }

    public string Name { get; private set; } = "";

    public static Task<Mooring> Lay(string name) => Create<Mooring>(() => new Mooring { Name = name });

    public new void Delete() => base.Delete();
}
