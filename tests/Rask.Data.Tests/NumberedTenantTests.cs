using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests;

/// <summary>
/// A table that already exists, mapped as it is: an identity key, a tenant numbered by an <c>int</c>, a name
/// unique within the tenant, and none of the framework's columns.
/// </summary>
public sealed class Destination : Aggregate<int>, IBelongsTo<GuidShop>
{
    private Destination() { }

    public int? TenantId { get; private set; }

    public string Name { get; private set; } = "";

    public static Destination Named(string name) => new() { Name = name };

    public void Rename(string name) => Name = name;

    public static void Configure(EntityTypeBuilder<Destination> builder)
    {
        builder.ToTable("Destinations");
        builder.Property(d => d.Name).IsRequired().HasMaxLength(255);
        builder.HasIndex(d => new { d.Name, d.TenantId }).IsUnique();
    }

    public new void Delete() => base.Delete();
}

/// <summary>The same with a <c>long</c> tenant, and a child that keeps the tenant in its own column.</summary>
public sealed class Waybill : Aggregate<long>, IBelongsTo<GuidShop>
{
    public global::Rask.Values.Moment CreatedAt { get; }
    public global::Rask.Values.Moment UpdatedAt { get; }

    private readonly List<WaybillLine> _lines = [];

    private Waybill() { }

    public long? TenantId { get; private set; }

    public string Reference { get; private set; } = "";

    public IReadOnlyCollection<WaybillLine> Lines => _lines;

    public static Waybill For(string reference, params string[] goods)
    {
        var waybill = new Waybill { Reference = reference };
        waybill._lines.AddRange(goods.Select(WaybillLine.Of));
        return waybill;
    }

    public void Add(string goods) => _lines.Add(WaybillLine.Of(goods));

    public new void Delete() => base.Delete();
}

public sealed class WaybillLine : Entity<long>
{
    private WaybillLine() { }

    public long? TenantId { get; private set; }

    public string Goods { get; private set; } = "";

    internal static WaybillLine Of(string goods) => new() { Goods = goods };
}

/// <summary>A destination's name and the tenant it belongs to, read across tenants.</summary>
public sealed record DestinationOwner(string Name, int? Tenant);

/// <summary>Not an entity, so nothing maps it: only what a wrongly typed tenant is told.</summary>
public sealed class MistypedTenant
{
    public string TenantId { get; set; } = "";
}

/// <summary>Not an entity: what belonging to an int-keyed tenant gives a table that declares no <c>TenantId</c>.</summary>
public sealed class UndeclaredNumberedTenant;

/// <summary>Not an entity: a declared <c>TenantId</c> that disagrees with a long-keyed tenant.</summary>
public sealed class DisagreeingNumberedTenant
{
    public int? TenantId { get; set; }
}

/// <summary>
/// A tenant-scoped table whose tenant is a number keeps each customer's rows apart exactly as a
/// <see cref="Guid" /> one does: every read is filtered, every insert is stamped, in the column's own type.
/// </summary>
/// <remarks>
/// Each test that proves isolation writes rows for TWO tenants and reads as one, so a filter that compared
/// nothing — or the wrong thing — returns the other customer's row and fails the test.
/// </remarks>
public sealed class NumberedTenantTests : IDisposable
{
    private const int Acme = 7;
    private const int Globex = 8;

    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task The_column_is_the_declared_property_in_its_own_type()
    {
        await using var database = await StartDatabaseAsync();

        var destination = database.Context.Model.FindEntityType(typeof(Destination))!;
        var column = destination.FindProperty(Columns.TenantId)!;

        Assert.Equal("Destinations", destination.GetTableName());
        Assert.False(column.IsShadowProperty());
        Assert.Equal(typeof(int?), column.ClrType);
        Assert.Equal("tenant_id", column.GetColumnName());
    }

    [Fact]
    public async Task The_read_face_keeps_the_tenant_in_the_same_type()
    {
        await using var database = await StartDatabaseAsync();
        await using var read = database.OpenRead();

        var face = read.Model.GetEntityTypes().Single(t => t.GetTableName() == "Destinations");

        Assert.Equal(typeof(int?), face.FindProperty(Columns.TenantId)!.ClrType);
        Assert.Contains(face.GetDeclaredQueryFilters(), f => f.Key == "Tenant");
    }

    [Fact]
    public async Task The_index_that_names_the_tenant_stays_as_the_table_has_it_and_the_tenant_gets_its_own()
    {
        await using var database = await StartDatabaseAsync();

        var indexes = database.Context.Model.FindEntityType(typeof(Destination))!.GetIndexes().ToList();

        var unique = Assert.Single(indexes, static i => i.IsUnique);
        Assert.Equal(["Name", "TenantId"], unique.Properties.Select(p => p.Name));
        Assert.Equal(["TenantId"], Assert.Single(indexes, static i => !i.IsUnique).Properties.Select(p => p.Name));
    }

    [Fact]
    public async Task Save_stamps_the_row_with_the_number_of_the_tenant_in_flight()
    {
        await using var database = await StartDatabaseAsync();

        var id = await SaveAsync(Acme, "Budapest");

        Assert.Equal(Acme, await StoredTenantAsync(database, id));
    }

    [Fact]
    public async Task The_aggregate_reads_its_own_tenant_after_the_save()
    {
        await using var database = await StartDatabaseAsync();
        var destination = Destination.Named("Budapest");

        using (TenantInFlight.Use(Acme))
        {
            await destination.Save(cancellationToken: TestContext.Current.CancellationToken);
        }

        Assert.Equal(Acme, destination.TenantId);
    }

    [Fact]
    public async Task Where_returns_only_the_tenants_own_rows()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, "Budapest");
        await SaveAsync(Globex, "Vienna");

        using (TenantInFlight.Use(Acme))
        {
            Assert.Equal(["Budapest"], await Destination.Where(d => d.Name != "").Select(d => d.Name));
        }

        using (TenantInFlight.Use(Globex))
        {
            Assert.Equal(["Vienna"], await Destination.OrderBy(d => d.Name).Take(15).Select(d => d.Name));
        }
    }

    [Fact]
    public async Task A_read_across_tenants_tells_whose_row_each_one_is_by_its_number()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, "Budapest");
        await SaveAsync(Globex, "Vienna");

        IReadOnlyList<DestinationOwner> owners;
        using (TenantInFlight.Across())
        {
            owners = await Destination.OrderBy(d => d.Name).Select(d => new DestinationOwner(d.Name, d.TenantId));
        }

        Assert.Equal([new DestinationOwner("Budapest", Acme), new DestinationOwner("Vienna", Globex)], owners);
    }

    [Fact]
    public async Task Count_counts_only_the_tenants_own_rows()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, "Budapest");
        await SaveAsync(Acme, "Szeged");
        await SaveAsync(Globex, "Vienna");

        using (TenantInFlight.Use(Globex))
        {
            Assert.Equal(1, await Destination.Count(cancellationToken: TestContext.Current.CancellationToken));
            Assert.Equal(0, await Destination.Count(d => d.Name == "Budapest", TestContext.Current.CancellationToken));
        }
    }

    [Fact]
    public async Task The_filter_binds_the_tenant_as_a_parameter_and_never_writes_it_into_the_sql()
    {
        await using var database = await StartDatabaseAsync();
        await using var read = database.OpenRead();

        string write, face;
        using (TenantInFlight.Use(987654))
        {
            write = database.Context.Set<Destination>().ToQueryString();
            face = read.Set<DestinationRead>().ToQueryString();
        }

        // A literal here would be cached with the query and served to the next tenant.
        Assert.Contains("\"tenant_id\" = @", write.Split("\n\n")[^1], StringComparison.Ordinal);
        Assert.Contains("\"tenant_id\" = @", face.Split("\n\n")[^1], StringComparison.Ordinal);
        Assert.DoesNotContain("987654", write.Split("\n\n")[^1], StringComparison.Ordinal);
        Assert.DoesNotContain("987654", face.Split("\n\n")[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Find_does_not_return_another_tenants_row_by_its_key()
    {
        await using var database = await StartDatabaseAsync();
        var theirs = await SaveAsync(Acme, "Budapest");

        using (TenantInFlight.Use(Globex))
        {
            Assert.Null(await Destination.FindOrDefault(theirs, cancellationToken: TestContext.Current.CancellationToken));
        }

        using (TenantInFlight.Use(Acme))
        {
            Assert.NotNull(await Destination.FindOrDefault(theirs, cancellationToken: TestContext.Current.CancellationToken));
        }
    }

    [Fact]
    public async Task Update_cannot_reach_another_tenants_row()
    {
        await using var database = await StartDatabaseAsync();
        var theirs = await SaveAsync(Acme, "Budapest");

        using (TenantInFlight.Use(Globex))
        {
            await Assert.ThrowsAnyAsync<NotFound>(() => Destination.Update(
                theirs, d => d.Rename("taken"), cancellationToken: TestContext.Current.CancellationToken));
        }

        Assert.Equal("Budapest", await StoredNameAsync(database, theirs));
    }

    [Fact]
    public async Task Update_changes_the_tenants_own_row_and_leaves_its_tenant_alone()
    {
        await using var database = await StartDatabaseAsync();
        var mine = await SaveAsync(Acme, "Budapest");

        using (TenantInFlight.Use(Acme))
        {
            await Destination.Update(mine, d => d.Rename("Pest"), cancellationToken: TestContext.Current.CancellationToken);
        }

        Assert.Equal("Pest", await StoredNameAsync(database, mine));
        Assert.Equal(Acme, await StoredTenantAsync(database, mine));
    }

    [Fact]
    public async Task Delete_cannot_reach_another_tenants_row()
    {
        await using var database = await StartDatabaseAsync();
        var theirs = await SaveAsync(Acme, "Budapest");

        using (TenantInFlight.Use(Globex))
        {
            await Assert.ThrowsAnyAsync<NotFound>(
                () => Destination.Delete(theirs, cancellationToken: TestContext.Current.CancellationToken));
        }

        Assert.Equal("Budapest", await StoredNameAsync(database, theirs));
    }

    [Fact]
    public async Task A_batch_update_and_a_batch_delete_touch_only_the_tenants_own_rows()
    {
        await using var database = await StartDatabaseAsync();
        var theirs = await SaveAsync(Acme, "Budapest");
        await SaveAsync(Globex, "Vienna");

        using (TenantInFlight.Use(Globex))
        {
            await database.Context.Set<Destination>()
                .ExecuteUpdateAsync(s => s.SetProperty(d => d.Name, d => d.Name + "!"), TestContext.Current.CancellationToken);
            await database.Context.Set<Destination>().ExecuteDeleteAsync(TestContext.Current.CancellationToken);
        }

        Assert.Equal("Budapest", await StoredNameAsync(database, theirs));
    }

    [Fact]
    public async Task Sql_composed_over_the_set_is_filtered_like_any_other_read()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, "Budapest");
        await SaveAsync(Globex, "Vienna");

        List<string> names;
        using (TenantInFlight.Use(Globex))
        {
            names = await database.Context.Set<Destination>()
                .FromSql($"SELECT * FROM Destinations")
                .Select(d => d.Name)
                .ToListAsync(TestContext.Current.CancellationToken);
        }

        Assert.Equal(["Vienna"], names);
    }

    [Fact]
    public async Task Saving_a_copy_found_in_one_tenant_while_in_another_writes_nothing()
    {
        await using var database = await StartDatabaseAsync();
        var id = await SaveAsync(Acme, "Budapest");
        Destination found;
        using (TenantInFlight.Use(Acme))
        {
            found = (await Destination.Find(id, cancellationToken: TestContext.Current.CancellationToken))!;
        }

        found.Rename("taken");
        using (TenantInFlight.Use(Globex))
        {
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => found.Save(cancellationToken: TestContext.Current.CancellationToken));
        }

        Assert.Equal("Budapest", await StoredNameAsync(database, id));
        Assert.Equal(Acme, await StoredTenantAsync(database, id));
    }

    [Fact]
    public async Task A_row_loaded_in_one_tenant_and_saved_in_another_is_refused_and_nothing_is_written()
    {
        await using var database = await StartDatabaseAsync();
        var id = await SaveAsync(Acme, "Budapest");
        var loaded = await LoadTrackedAsync(database, Acme, id);

        loaded.Rename("taken");
        InvalidOperationException refused;
        using (TenantInFlight.Use(Globex))
        {
            refused = await Assert.ThrowsAsync<InvalidOperationException>(
                () => database.Context.SaveChangesAsync(TestContext.Current.CancellationToken));
        }

        Assert.Contains("belongs to tenant 7 and is being saved in tenant 8", refused.Message, StringComparison.Ordinal);
        Assert.Contains("Tenant.Across()", refused.Message, StringComparison.Ordinal);
        Assert.Equal("Budapest", await StoredNameAsync(database, id));
        Assert.Equal(Acme, await StoredTenantAsync(database, id));
    }

    [Fact]
    public async Task A_row_loaded_in_one_tenant_is_not_deleted_from_another()
    {
        await using var database = await StartDatabaseAsync();
        var id = await SaveAsync(Acme, "Budapest");
        var loaded = await LoadTrackedAsync(database, Acme, id);

        database.Context.Remove(loaded);
        using (TenantInFlight.Use(Globex))
        {
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => database.Context.SaveChangesAsync(TestContext.Current.CancellationToken));
        }

        Assert.Equal("Budapest", await StoredNameAsync(database, id));
    }

    [Fact]
    public async Task A_row_loaded_in_a_tenant_is_not_saved_once_no_tenant_is_in_flight()
    {
        await using var database = await StartDatabaseAsync();
        var id = await SaveAsync(Acme, "Budapest");
        var loaded = await LoadTrackedAsync(database, Acme, id);

        loaded.Rename("taken");
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(
            () => database.Context.SaveChangesAsync(TestContext.Current.CancellationToken));

        Assert.Contains("with no tenant in flight", refused.Message, StringComparison.Ordinal);
        Assert.Equal("Budapest", await StoredNameAsync(database, id));
    }

    [Fact]
    public async Task A_row_loaded_in_one_tenant_is_saved_from_another_inside_Across()
    {
        await using var database = await StartDatabaseAsync();
        var id = await SaveAsync(Acme, "Budapest");
        var loaded = await LoadTrackedAsync(database, Acme, id);

        loaded.Rename("Pest");
        using (TenantInFlight.Use(Globex))
        using (TenantInFlight.Across())
        {
            await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        Assert.Equal("Pest", await StoredNameAsync(database, id));
        Assert.Equal(Acme, await StoredTenantAsync(database, id));
    }

    [Fact]
    public async Task A_row_loaded_and_saved_in_the_same_tenant_is_saved_as_ever()
    {
        await using var database = await StartDatabaseAsync();
        var id = await SaveAsync(Acme, "Budapest");
        var loaded = await LoadTrackedAsync(database, Acme, id);

        loaded.Rename("Pest");
        using (TenantInFlight.Use(Acme))
        {
            await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        Assert.Equal("Pest", await StoredNameAsync(database, id));
    }

    // Save() adds a copy whose row is gone. One that still says another tenant must not be added back into it.
    [Fact]
    public async Task A_copy_whose_row_was_deleted_is_not_inserted_into_the_tenant_it_was_found_in_from_another()
    {
        await using var database = await StartDatabaseAsync();
        var id = await SaveAsync(Acme, "Budapest");
        Destination found;
        using (TenantInFlight.Use(Acme))
        {
            found = (await Destination.Find(id, cancellationToken: TestContext.Current.CancellationToken))!;
            await Destination.Delete(id, cancellationToken: TestContext.Current.CancellationToken);
        }

        found.Rename("taken");
        using (TenantInFlight.Use(Globex))
        {
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => found.Save(cancellationToken: TestContext.Current.CancellationToken));
        }

        using (TenantInFlight.Across())
        {
            Assert.Equal(0, await Destination.Count(cancellationToken: TestContext.Current.CancellationToken));
        }
    }

    [Fact]
    public async Task A_row_of_no_tenant_loaded_inside_Across_is_saved_only_inside_Across()
    {
        await using var database = await StartDatabaseAsync();
        var orphan = await InsertOrphanAsync(database, "Nowhere");
        Destination loaded;
        using (TenantInFlight.Across())
        {
            loaded = await database.Context.Set<Destination>().SingleAsync(d => d.Id == orphan, TestContext.Current.CancellationToken);
        }

        loaded.Rename("claimed");
        using (TenantInFlight.Use(Acme))
        {
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => database.Context.SaveChangesAsync(TestContext.Current.CancellationToken));
        }

        // The refused change is let go with its save, as a request's context would be: it is made again.
        using (TenantInFlight.Across())
        {
            loaded = await database.Context.Set<Destination>().SingleAsync(d => d.Id == orphan, TestContext.Current.CancellationToken);
            loaded.Rename("claimed");
            await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        Assert.Equal("claimed", await StoredNameAsync(database, orphan));
        Assert.Null(await StoredTenantAsync(database, orphan));
    }

    // The child has no tenant until it is stamped, and would be stamped with the wrong one.
    [Fact]
    public async Task A_child_is_not_added_to_an_aggregate_loaded_in_another_tenant()
    {
        await using var database = await StartDatabaseAsync();
        using (TenantInFlight.Use(Acme))
        {
            await Waybill.For("W-ACME", "glass").Save(cancellationToken: TestContext.Current.CancellationToken);
        }

        Waybill loaded;
        using (TenantInFlight.Use(Acme))
        {
            loaded = await database.Context.Set<Waybill>().Include(w => w.Lines).SingleAsync(TestContext.Current.CancellationToken);
        }

        loaded.Add("sand");
        using (TenantInFlight.Use(Globex))
        {
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => database.Context.SaveChangesAsync(TestContext.Current.CancellationToken));
        }

        database.Context.ChangeTracker.Clear();
        using (TenantInFlight.Across())
        {
            Assert.Equal(["glass"], await WaybillLine.Select(l => l.Goods));
        }
    }

    [Fact]
    public async Task A_row_that_belongs_to_no_tenant_is_invisible_to_every_tenant()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, "Budapest");
        var orphan = await InsertOrphanAsync(database, "Nowhere");

        using (TenantInFlight.Use(Acme))
        {
            Assert.Equal(["Budapest"], await Destination.Select(d => d.Name));
            Assert.Null(await Destination.FindOrDefault(orphan, cancellationToken: TestContext.Current.CancellationToken));
            await Assert.ThrowsAnyAsync<NotFound>(() => Destination.Update(
                orphan, d => d.Rename("claimed"), cancellationToken: TestContext.Current.CancellationToken));
        }
    }

    [Fact]
    public async Task A_row_cannot_be_moved_to_another_tenant_by_an_update()
    {
        await using var database = await StartDatabaseAsync();
        var id = await SaveAsync(Acme, "Budapest");

        using (TenantInFlight.Use(Acme))
        {
            var tracked = await database.Context.Set<Destination>().SingleAsync(TestContext.Current.CancellationToken);
            database.Context.Entry(tracked).Property(d => d.TenantId).CurrentValue = Globex;

            await Assert.ThrowsAsync<InvalidOperationException>(
                () => database.Context.SaveChangesAsync(TestContext.Current.CancellationToken));
        }

        database.Context.ChangeTracker.Clear();
        Assert.Equal(Acme, await StoredTenantAsync(database, id));
    }

    [Fact]
    public async Task Across_sees_every_tenants_rows_and_the_ones_that_belong_to_none()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, "Budapest");
        await SaveAsync(Globex, "Vienna");
        await InsertOrphanAsync(database, "Nowhere");

        using (TenantInFlight.Across())
        {
            Assert.Equal(
                ["Budapest", "Nowhere", "Vienna"],
                (await Destination.Select(d => d.Name)).Order(StringComparer.Ordinal));
        }
    }

    [Fact]
    public async Task An_insert_inside_Across_is_refused_because_it_names_no_tenant()
    {
        await using var database = await StartDatabaseAsync();

        using (TenantInFlight.Across())
        {
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => Destination.Named("Budapest").Save(cancellationToken: TestContext.Current.CancellationToken));
            Assert.Equal(0, await Destination.Count(cancellationToken: TestContext.Current.CancellationToken));
        }
    }

    [Fact]
    public async Task A_read_with_no_tenant_throws_and_so_does_a_write()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, "Budapest");

        await Assert.ThrowsAsync<InvalidOperationException>(async () => await Destination.All);
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Destination.Named("Vienna").Save(cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_tenant_that_is_not_a_number_is_refused_rather_than_compared()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, "Budapest");

        using (TenantInFlight.Use(Guid.NewGuid()))
        {
            var read = await Assert.ThrowsAsync<InvalidOperationException>(async () => await Destination.All);
            var write = await Assert.ThrowsAsync<InvalidOperationException>(
                () => Destination.Named("Vienna").Save(cancellationToken: TestContext.Current.CancellationToken));

            Assert.Contains("Tenant.Use(42)", read.Message, StringComparison.Ordinal);
            Assert.Contains("Tenant.Use(42)", write.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_number_too_large_for_the_column_is_refused_rather_than_truncated()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, "Budapest");

        // 2^32 + 7 truncates to 7 — the other customer's number.
        using (TenantInFlight.Use((1L << 32) + Acme))
        {
            await Assert.ThrowsAsync<InvalidOperationException>(async () => await Destination.All);
        }
    }

    [Fact]
    public async Task Two_tenants_can_use_one_name_and_one_tenant_cannot_use_it_twice()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, "Budapest");

        await SaveAsync(Globex, "Budapest");

        await Assert.ThrowsAnyAsync<UnprocessableContent>(() => SaveAsync(Acme, "Budapest"));
    }

    [Fact]
    public async Task A_long_tenant_filters_and_stamps_the_root_and_its_child()
    {
        await using var database = await StartDatabaseAsync();
        const long Big = 5_000_000_000;
        using (TenantInFlight.Use(Big))
        {
            await Waybill.For("W-BIG", "steel").Save(cancellationToken: TestContext.Current.CancellationToken);
        }

        using (TenantInFlight.Use(Acme))
        {
            await Waybill.For("W-ACME", "glass", "sand").Save(cancellationToken: TestContext.Current.CancellationToken);
        }

        using (TenantInFlight.Use(Big))
        {
            Assert.Equal(["W-BIG"], await Waybill.Select(w => w.Reference));
            Assert.Equal(["steel"], await WaybillLine.Select(l => l.Goods));
        }

        using (TenantInFlight.Across())
        {
            var lines = await database.Context.Set<WaybillLine>().AsNoTracking().ToListAsync(TestContext.Current.CancellationToken);
            Assert.Equal([Acme, Acme, Big], lines.Select(l => l.TenantId!.Value).Order());
        }
    }

    [Fact]
    public void A_number_travels_as_a_guid_whose_last_eight_bytes_are_the_number()
    {
        using (TenantInFlight.Use(42))
        {
            Assert.Equal(new Guid("00000000-0000-0000-0000-00000000002a"), TenantInFlight.Key);
        }

        using (TenantInFlight.Use(long.MaxValue))
        {
            Assert.Equal(new Guid("00000000-0000-0000-7fff-ffffffffffff"), TenantInFlight.Key);
        }
    }

    [Theory]
    [InlineData(1L)]
    [InlineData(42L)]
    [InlineData(-1L)]
    [InlineData(int.MaxValue)]
    [InlineData(long.MaxValue)]
    [InlineData(long.MinValue)]
    public void A_number_reads_back_as_itself(long number)
    {
        var carried = TenantNumber.ToGuid(number);

        var isNumber = TenantNumber.TryRead(carried, out var read);

        Assert.True(isNumber);
        Assert.Equal(number, read);
    }

    [Fact]
    public void An_identifier_a_library_generated_is_never_read_as_a_number()
    {
        Guid[] identifiers = [Guid.NewGuid(), Guid.CreateVersion7(), new("00000000-0000-0001-0000-00000000002a")];

        var read = identifiers.Select(id => TenantNumber.TryRead(id, out _));

        Assert.All(read, Assert.False);
    }

    [Fact]
    public void A_tenant_declared_in_a_type_no_tenant_is_kept_in_is_refused_with_the_types_that_are()
    {
        var refused = Assert.Throws<InvalidOperationException>(() => TenantColumn.TypeFor(typeof(MistypedTenant)));

        Assert.Contains("'String'", refused.Message, StringComparison.Ordinal);
        Assert.Contains("public int? TenantId { get; private set; }", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void PerTenant_of_int_gives_a_table_with_no_TenantId_an_int_column()
    {
        ConventionRegistry.DeclareTenantKey(typeof(UndeclaredNumberedTenant), typeof(int));

        var column = TenantColumn.TypeFor(typeof(UndeclaredNumberedTenant));

        Assert.Equal(typeof(int?), column);
    }

    [Fact]
    public void A_declared_TenantId_that_disagrees_with_PerTenant_of_TKey_is_refused_with_both_types()
    {
        ConventionRegistry.DeclareTenantKey(typeof(DisagreeingNumberedTenant), typeof(long));

        var refused = Assert.Throws<InvalidOperationException>(() => TenantColumn.TypeFor(typeof(DisagreeingNumberedTenant)));

        Assert.Contains("belongs to a tenant keyed by Int64", refused.Message, StringComparison.Ordinal);
        Assert.Contains("'Int32?'", refused.Message, StringComparison.Ordinal);
    }

    private static async Task<int> SaveAsync(int tenant, string name)
    {
        using (TenantInFlight.Use(tenant))
        {
            var destination = Destination.Named(name);
            await destination.Save(cancellationToken: TestContext.Current.CancellationToken);
            return destination.Id;
        }
    }

    // Tracked by the test's own context, as a page that keeps a row between two events keeps it.
    private static async Task<Destination> LoadTrackedAsync(TestDatabase database, int tenant, int id)
    {
        using (TenantInFlight.Use(tenant))
        {
            return await database.Context.Set<Destination>().SingleAsync(d => d.Id == id, TestContext.Current.CancellationToken);
        }
    }

    // Straight to the table, past every filter and stamp: what the database holds, whoever is asking.
    private static async Task<int?> StoredTenantAsync(TestDatabase database, int id) =>
        (await database.Context.Database
            .SqlQuery<int?>($"SELECT tenant_id AS Value FROM Destinations WHERE id = {id}")
            .ToListAsync(TestContext.Current.CancellationToken)).Single();

    private static async Task<string> StoredNameAsync(TestDatabase database, int id) =>
        (await database.Context.Database
            .SqlQuery<string>($"SELECT name AS Value FROM Destinations WHERE id = {id}")
            .ToListAsync(TestContext.Current.CancellationToken)).Single();

    private static async Task<int> InsertOrphanAsync(TestDatabase database, string name)
    {
        await database.Context.Database.ExecuteSqlAsync(
            $"INSERT INTO Destinations (name, tenant_id, version) VALUES ({name}, NULL, 1)", TestContext.Current.CancellationToken);

        return (await database.Context.Database
            .SqlQuery<int>($"SELECT id AS Value FROM Destinations WHERE name = {name}")
            .ToListAsync(TestContext.Current.CancellationToken)).Single();
    }

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
