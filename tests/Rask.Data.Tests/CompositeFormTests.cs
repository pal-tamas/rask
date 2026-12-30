using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Rask.Data.Tests.Companies;
using Rask.Data.Tests.Package;

namespace Rask.Data.Tests;

/// <summary>
/// A link table on an aggregate's generated Create and Update: the list of the other part's ids, saved as a set in the
/// aggregate's one save.
/// </summary>
public sealed class CompositeFormTests : IAsyncLifetime
{
    private const int Acme = 7;
    private const int Globex = 8;

    private readonly InMemorySqlite _sqlite = new();
    private readonly SqlCommandLog _log = new();
    private ServiceProvider _app;
    private int[] _teaors = [];

    // The model surface pointed at this class's app for the test's flow alone (Db.Use): a constructor runs in the flow
    // its test does, which InitializeAsync, being async, does not hand on.
    private readonly IDisposable _db;

    public CompositeFormTests()
    {
        var connection = _sqlite.ConnectionString;
        var services = new ServiceCollection();
        services.AddRaskEvents();
        services.AddRaskData<PackageContext>();
        services.AddDbContextFactory<PackageContext>((sp, o) => o
            .UseSqlite(connection)
            .AddInterceptors(sp.GetServices<ISaveChangesInterceptor>())
            .AddInterceptors(_log));
        services.AddDbContextFactory<RaskReadDbContext>(o => o.UseSqlite(connection));

        _app = services.BuildServiceProvider(validateScopes: true);
        _db = Db.Use(_app);
    }

    public async ValueTask InitializeAsync()
    {
        await using var context = await OpenAsync();
        await context.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);

        var teaors = new List<int>();
        foreach (var code in new[] { "0111", "0112", "0113", "0114" })
        {
            teaors.Add((await Teaor.Create(new() { Code = code }, TestContext.Current.CancellationToken)).Id);
        }

        _teaors = [.. teaors];
    }

    public async ValueTask DisposeAsync()
    {
        _db.Dispose();
        await _app.DisposeAsync();
        _sqlite.Dispose();
    }

    [Fact]
    public async Task A_company_created_with_activity_ids_links_each_one()
    {
        var company = await CreateAsync(Acme, "Acme", [_teaors[0], _teaors[1]]);

        Assert.Equal([_teaors[0], _teaors[1]], await ActivitiesAsync(Acme, company.Id));
    }

    [Fact]
    public async Task An_id_given_twice_is_one_link_on_a_create_and_on_an_update()
    {
        var company = await CreateAsync(Acme, "Acme", [_teaors[0], _teaors[0], _teaors[1]]);

        await UpdateAsync(Acme, company.Id, [_teaors[1], _teaors[2], _teaors[2]]);

        Assert.Equal([_teaors[1], _teaors[2]], await ActivitiesAsync(Acme, company.Id));
    }

    [Fact]
    public async Task An_id_added_to_the_list_inserts_one_link_bumps_the_companys_version_and_nothing_else()
    {
        var company = await CreateAsync(Acme, "Acme", [_teaors[0]]);
        _log.Clear();

        await UpdateAsync(Acme, company.Id, [_teaors[0], _teaors[2]]);

        // A change to a link is a change to the company: its Version is bumped, alone.
        var writes = Writes();
        Assert.Equal(2, writes.Count);
        Assert.Single(writes, static w => w.StartsWith("INSERT INTO \"CompanyTeaors\"", StringComparison.Ordinal));
        Assert.Single(writes, IsVersionBump);
        Assert.Equal([_teaors[0], _teaors[2]], await ActivitiesAsync(Acme, company.Id));
    }

    [Fact]
    public async Task An_id_taken_off_the_list_deletes_its_link_bumps_the_companys_version_and_nothing_else()
    {
        var company = await CreateAsync(Acme, "Acme", [_teaors[0], _teaors[1]]);
        _log.Clear();

        await UpdateAsync(Acme, company.Id, [_teaors[1]]);

        var writes = Writes();
        Assert.Equal(2, writes.Count);
        Assert.Single(writes, static w => w.StartsWith("DELETE FROM \"CompanyTeaors\"", StringComparison.Ordinal));
        Assert.Single(writes, IsVersionBump);
        Assert.Equal([_teaors[1]], await ActivitiesAsync(Acme, company.Id));
    }

    [Fact]
    public async Task Ids_added_and_taken_off_in_one_save_insert_and_delete_by_key_and_update_only_the_companys_version()
    {
        var company = await CreateAsync(Acme, "Acme", [_teaors[0], _teaors[1]]);
        _log.Clear();

        await UpdateAsync(Acme, company.Id, [_teaors[1], _teaors[2], _teaors[3]]);

        var writes = Writes();
        Assert.Equal(4, writes.Count);
        Assert.Single(writes, IsVersionBump);
        Assert.Equal(2, writes.Count(static w => w.StartsWith("INSERT INTO \"CompanyTeaors\"", StringComparison.Ordinal)));
        Assert.Single(writes, static w => w.StartsWith("DELETE FROM \"CompanyTeaors\"", StringComparison.Ordinal));
        Assert.Equal([_teaors[1], _teaors[2], _teaors[3]], await ActivitiesAsync(Acme, company.Id));
    }

    [Fact]
    public async Task The_same_set_in_another_order_writes_nothing()
    {
        var company = await CreateAsync(Acme, "Acme", [_teaors[0], _teaors[1]]);
        _log.Clear();

        await UpdateAsync(Acme, company.Id, [_teaors[1], _teaors[0]]);

        Assert.Empty(Writes());
        Assert.Equal([_teaors[0], _teaors[1]], await ActivitiesAsync(Acme, company.Id));
    }

    [Fact]
    public async Task An_id_that_names_no_activity_is_refused_under_the_list_of_ids()
    {
        var company = await CreateAsync(Acme, "Acme", [_teaors[0]]);

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(
            () => UpdateAsync(Acme, company.Id, [_teaors[0], 99_999]));

        var failure = Assert.Single(refused.Failures);
        Assert.Equal(["ActivityIds"], failure.Fields);
        Assert.Equal(HeldRowReference.Message, failure.Message);
        Assert.Equal([_teaors[0]], await ActivitiesAsync(Acme, company.Id));
    }

    [Fact]
    public async Task A_refused_id_is_told_in_the_sentence_the_host_handed_over()
    {
        var company = await CreateAsync(Acme, "Acme", [_teaors[0]]);
        HeldRowReference.SayInFlow(static () => "Az itt kiválasztott elem nem létezik.");

        UnprocessableContent refused;
        try
        {
            refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(
                () => UpdateAsync(Acme, company.Id, [99_999]));
        }
        finally
        {
            HeldRowReference.SayInFlow(null);
        }

        Assert.Equal("Az itt kiválasztott elem nem létezik.", Assert.Single(refused.Failures).Message);
    }

    [Fact]
    public async Task Another_tenants_company_cannot_be_given_links_and_its_own_are_kept()
    {
        var theirs = await CreateAsync(Globex, "Globex", [_teaors[0]]);

        await Assert.ThrowsAnyAsync<NotFound>(
            () => UpdateAsync(Acme, theirs.Id, [_teaors[1]]));

        await using var context = await OpenAsync();
        Assert.True(context.Model.FindEntityType(typeof(CompanyActivity))!.FindProperty(Columns.TenantId) is { IsNullable: true });
        Assert.Equal([_teaors[0]], await ActivitiesAsync(Globex, theirs.Id));
        Assert.Empty(await ActivitiesAsync(Acme, theirs.Id));
    }

    [Fact]
    public async Task A_refused_id_in_one_transaction_keeps_every_company_saved_in_it_as_it_was()
    {
        var first = await CreateAsync(Acme, "First", [_teaors[0]]);
        var second = await CreateAsync(Acme, "Second", [_teaors[1]]);

        UnprocessableContent refused;
        using (TenantInFlight.Use(Acme))
        {
            refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Db.Transaction(async () =>
            {
                await Company.Update(first.Id, new() { Name = "First", ActivityIds = [_teaors[3]] }, TestContext.Current.CancellationToken);
                await Company.Update(second.Id, new() { Name = "Second", ActivityIds = [99_999] }, TestContext.Current.CancellationToken);
            }, cancellationToken: TestContext.Current.CancellationToken));
        }

        Assert.Equal(["ActivityIds"], Assert.Single(refused.Failures).Fields);
        Assert.Equal([_teaors[0]], await ActivitiesAsync(Acme, first.Id));
        Assert.Equal([_teaors[1]], await ActivitiesAsync(Acme, second.Id));
    }

    private static async Task<Company> CreateAsync(int tenant, string name, int[] activityIds)
    {
        using (TenantInFlight.Use(tenant))
        {
            return await Company.Create(new() { Name = name, ActivityIds = [.. activityIds] }, TestContext.Current.CancellationToken);
        }
    }

    // The stored company saved back with these activities, as its edit form posts it.
    private static async Task UpdateAsync(int tenant, int id, int[] activityIds)
    {
        using (TenantInFlight.Use(tenant))
        {
            await Company.Update(id, new() { Name = "Acme", ActivityIds = [.. activityIds] }, TestContext.Current.CancellationToken);
        }
    }

    private async Task<List<int>> ActivitiesAsync(int tenant, int companyId)
    {
        await using var context = await OpenAsync();
        using (TenantInFlight.Use(tenant))
        {
            var rows = await context.Set<CompanyActivity>().AsNoTracking()
                .Where(a => a.CompanyId == companyId)
                .ToListAsync(TestContext.Current.CancellationToken);
            return [.. rows.Select(static a => a.TeaorId).Order()];
        }
    }

    // The INSERT, UPDATE and DELETE statements the saves since the last Clear sent, one per row.
    // The root's own write when only a link changed: its Version, nothing else of it.
    private static bool IsVersionBump(string write) =>
        write.StartsWith("UPDATE \"companies\" SET \"version\" = @p", StringComparison.Ordinal)
        && !write.Contains(',', StringComparison.Ordinal);

    private List<string> Writes() =>
        [.. _log.Texts
            .SelectMany(static t => t.Split(';'))
            .Select(static s => s.Trim())
            .Where(static s => s.StartsWith("INSERT", StringComparison.Ordinal)
                               || s.StartsWith("UPDATE", StringComparison.Ordinal)
                               || s.StartsWith("DELETE", StringComparison.Ordinal))];

    private Task<PackageContext> OpenAsync() =>
        _app.GetRequiredService<IDbContextFactory<PackageContext>>().CreateDbContextAsync(TestContext.Current.CancellationToken);
}
