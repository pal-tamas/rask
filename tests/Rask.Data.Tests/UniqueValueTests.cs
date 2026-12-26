using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests.Uniques;

/// <summary>
///     A value no other row holds, said by a type — a value object saying <c>Unique&lt;…&gt;</c> of itself — and refused by the database's index on save: under the property's field, in a
///     sentence made of the [Display] names, within what the type arguments name (the tenant, the parent, a reference), among
///     the rows a value's <c>UniqueWhen&lt;T&gt;</c> keeps, or across every tenant when they name none.
/// </summary>
/// <remarks>Each test that proves a scope writes rows for two tenants or two parents, so a key that left one out shows.</remarks>
public sealed class UniqueValueTests : IDisposable
{
    private static readonly Guid Acme = new("0f9d5a3c-7c1e-4d52-9a54-2b6f1f0c8e11");
    private static readonly Guid Globex = new("a1b2c3d4-0000-4000-8000-00000000beef");

    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task A_name_another_rider_of_the_tenant_holds_is_refused_under_the_field_in_the_display_name_of_the_type()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, () => Rider.Named("Ada").Save(cancellationToken: Ct));

        var refused = await RefusedAsync(Acme, () => Rider.Named("Ada").Save(cancellationToken: Ct));

        var failure = Assert.Single(refused.Failures);
        Assert.Equal(["Name"], failure.Fields);
        Assert.Equal(["A courier with this name already exists."], refused.Errors["Name"]);
    }

    [Fact]
    public async Task A_taken_value_other_than_the_name_is_said_in_the_words_of_its_display_name()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, () => Rider.Named("Ada", badge: "B-7").Save(cancellationToken: Ct));

        var refused = await RefusedAsync(Acme, () => Rider.Named("Bob", badge: "B-7").Save(cancellationToken: Ct));

        Assert.Equal(["Badge"], Assert.Single(refused.Failures).Fields);
        Assert.Equal(["A courier with this badge number already exists."], refused.Errors["Badge"]);
    }

    [Fact]
    public async Task The_name_another_tenant_holds_is_free_to_save()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, () => Rider.Named("Ada", badge: "B-7").Save(cancellationToken: Ct));

        await SaveAsync(Globex, () => Rider.Named("Ada", badge: "B-7").Save(cancellationToken: Ct));

        Assert.Equal(["Ada"], await NamesAsync(Acme));
        Assert.Equal(["Ada"], await NamesAsync(Globex));
    }

    [Fact]
    public async Task Riders_holding_no_badge_never_clash_over_it()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, () => Rider.Named("Ada").Save(cancellationToken: Ct));

        await SaveAsync(Acme, () => Rider.Named("Bob").Save(cancellationToken: Ct));

        Assert.Equal(["Ada", "Bob"], await NamesAsync(Acme));
    }

    [Fact]
    public async Task A_value_unique_with_no_tenant_named_is_refused_in_another_tenant_too()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, () => Rider.Named("Ada", licence: "L-1").Save(cancellationToken: Ct));

        var refused = await RefusedAsync(Globex, () => Rider.Named("Bob", licence: "L-1").Save(cancellationToken: Ct));

        Assert.Equal(["Licence"], Assert.Single(refused.Failures).Fields);
        Assert.Equal(["A courier with this licence already exists."], refused.Errors["Licence"]);
    }

    [Fact]
    public async Task A_rename_to_a_name_another_rider_holds_is_refused_and_the_row_keeps_its_name()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, () => Rider.Named("Ada").Save(cancellationToken: Ct));
        var bob = Rider.Named("Bob");
        await SaveAsync(Acme, () => bob.Save(cancellationToken: Ct));

        Exception? refused;
        using (TenantInFlight.Use(Acme))
        {
            refused = await Record.ExceptionAsync(() => Rider.Update(bob.Id, r => r.Rename("Ada"), cancellationToken: Ct));
        }

        Assert.Equal(["A courier with this name already exists."], Assert.IsAssignableFrom<UnprocessableContent>(refused).Errors["Name"]);
        Assert.Equal(["Ada", "Bob"], await NamesAsync(Acme));
    }

    [Fact]
    public async Task A_row_saved_again_with_its_own_value_never_clashes_with_itself()
    {
        await using var database = await StartDatabaseAsync();
        var ada = Rider.Named("Ada", badge: "B-7");
        await SaveAsync(Acme, () => ada.Save(cancellationToken: Ct));

        using (TenantInFlight.Use(Acme))
        {
            await Rider.Update(ada.Id, r => r.Rename("Ada"), cancellationToken: Ct);
        }

        Assert.Equal(["Ada"], await NamesAsync(Acme));
    }

    [Fact]
    public async Task A_value_a_deleted_row_held_is_free_again()
    {
        await using var database = await StartDatabaseAsync();
        var ada = Rider.Named("Ada", badge: "B-7");
        await SaveAsync(Acme, () => ada.Save(cancellationToken: Ct));
        using (TenantInFlight.Use(Acme))
        {
            await Rider.Delete(ada.Id, cancellationToken: Ct);
        }

        await SaveAsync(Acme, () => Rider.Named("Ada", badge: "B-7").Save(cancellationToken: Ct));

        Assert.Equal(["Ada"], await NamesAsync(Acme));
    }

    [Fact]
    public async Task The_same_gate_number_in_two_concourses_is_saved()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, () => Concourse.Named("North").Opening(1).Opening(2).Save(cancellationToken: Ct));

        await SaveAsync(Acme, () => Concourse.Named("South").Opening(1).Save(cancellationToken: Ct));

        using (TenantInFlight.Use(Acme))
        {
            Assert.Equal(2, await Concourse.Count(Ct));
        }
    }

    [Fact]
    public async Task A_gate_number_twice_in_one_concourse_is_refused_under_the_gates_row()
    {
        await using var database = await StartDatabaseAsync();

        var refused = await RefusedAsync(Acme, () => Concourse.Named("North").Opening(1).Opening(2).Opening(1).Save(cancellationToken: Ct));

        var failure = Assert.Single(refused.Failures);
        Assert.Equal("A concourse gate with this number already exists.", failure.Message);
        Assert.Contains("Gates[2].Number", failure.Fields);
        Assert.All(failure.Fields, field => Assert.Matches(@"^Gates\[\d\]\.Number$", field));
    }

    [Fact]
    public async Task A_bill_number_is_free_for_another_biller_and_refused_for_the_same_one_under_both_fields()
    {
        await using var database = await StartDatabaseAsync();
        var north = Biller.Named("North");
        var south = Biller.Named("South");
        await SaveAsync(Acme, () => north.Save(cancellationToken: Ct));
        await SaveAsync(Acme, () => south.Save(cancellationToken: Ct));
        await SaveAsync(Acme, () => Bill.Of(north, "B-1").Save(cancellationToken: Ct));

        await SaveAsync(Acme, () => Bill.Of(south, "B-1").Save(cancellationToken: Ct));
        var refused = await RefusedAsync(Acme, () => Bill.Of(north, "B-1").Save(cancellationToken: Ct));

        var failure = Assert.Single(refused.Failures);
        Assert.Equal(["Biller", "Number"], failure.Fields);
        Assert.Equal("A bill with this number already exists.", failure.Message);
    }

    [Fact]
    public async Task Only_the_rows_the_condition_keeps_clash_and_a_row_it_lets_go_frees_the_value()
    {
        await using var database = await StartDatabaseAsync();
        var first = Dispatch.To("Globex Ltd");
        await SaveAsync(Acme, () => first.Save(cancellationToken: Ct));

        var whileWaiting = await RefusedAsync(Acme, () => Dispatch.To("Globex Ltd").Save(cancellationToken: Ct));
        using (TenantInFlight.Use(Acme))
        {
            await Dispatch.Update(first.Id, d => d.Send(), cancellationToken: Ct);
        }

        await SaveAsync(Acme, () => Dispatch.To("Globex Ltd").Save(cancellationToken: Ct));
        Assert.Equal(["Company"], Assert.Single(whileWaiting.Failures).Fields);
        using (TenantInFlight.Use(Acme))
        {
            Assert.Equal(2, await Dispatch.Count(Ct));
        }
    }

    [Fact]
    public async Task A_value_saying_it_is_unique_carries_its_rule_and_is_refused_under_its_field()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, () => Bale.Of("L-1", "S-1").Save(cancellationToken: Ct));

        var refused = await RefusedAsync(Acme, () => Bale.Of("L-1", "S-2").Save(cancellationToken: Ct));
        await SaveAsync(Globex, () => Bale.Of("L-1", "S-1").Save(cancellationToken: Ct));

        Assert.Equal(["Label"], Assert.Single(refused.Failures).Fields);
        Assert.Equal(["A bale with this label already exists."], refused.Errors["Label"]);
    }

    [Fact]
    public async Task A_value_saying_it_is_unique_with_a_condition_clashes_only_among_the_rows_it_keeps()
    {
        await using var database = await StartDatabaseAsync();
        var closed = Bale.Of("L-1", "S-1");
        await SaveAsync(Acme, () => closed.Save(cancellationToken: Ct));
        using (TenantInFlight.Use(Acme))
        {
            await Bale.Update(closed.Id, b => b.Close(), cancellationToken: Ct);
        }

        await SaveAsync(Acme, () => Bale.Of("L-2", "S-1").Save(cancellationToken: Ct));
        var refused = await RefusedAsync(Acme, () => Bale.Of("L-3", "S-1").Save(cancellationToken: Ct));

        Assert.Equal(["Seal"], Assert.Single(refused.Failures).Fields);
    }

    [Fact]
    public async Task A_unique_value_held_by_two_aggregates_is_unique_among_each_ones_rows()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, () => Bale.Of("L-1", "S-1").Save(cancellationToken: Ct));

        await SaveAsync(Acme, () => Wagon.Of("L-1", "P-1").Save(cancellationToken: Ct));
        var refused = await RefusedAsync(Acme, () => Wagon.Of("L-1", "P-2").Save(cancellationToken: Ct));

        Assert.Equal(["Load"], Assert.Single(refused.Failures).Fields);
        Assert.Equal(["A wagon with this load already exists."], refused.Errors["Load"]);
    }

    [Fact]
    public async Task A_value_saying_it_is_unique_with_no_scope_is_refused_in_another_tenant_too()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, () => Wagon.Of("L-1", "P-1").Save(cancellationToken: Ct));

        var refused = await RefusedAsync(Globex, () => Wagon.Of("L-2", "P-1").Save(cancellationToken: Ct));

        Assert.Equal(["Plate"], Assert.Single(refused.Failures).Fields);
        Assert.Equal(["A wagon with this plate already exists."], refused.Errors["Plate"]);
    }

    [Fact]
    public async Task Find_or_create_by_a_conditioned_unique_value_finds_only_among_the_rows_the_condition_keeps()
    {
        await using var database = await StartDatabaseAsync();
        using var tenant = TenantInFlight.Use(Acme);
        var (first, firstCreated) = await Dispatch.FindOrCreate(WaitingCompany.Create("Globex Ltd"), create: () => Dispatch.To("Globex Ltd"), Ct);

        var (found, foundCreated) = await Dispatch.FindOrCreate(WaitingCompany.Create("Globex Ltd"), create: () => Dispatch.To("Globex Ltd"), Ct);
        await Dispatch.Update(first.Id, d => d.Send(), cancellationToken: Ct);
        var (next, nextCreated) = await Dispatch.FindOrCreate(WaitingCompany.Create("Globex Ltd"), create: () => Dispatch.To("Globex Ltd"), Ct);

        Assert.True(firstCreated);
        Assert.Equal((first.Id, false), (found.Id, foundCreated));
        Assert.True(nextCreated);
        Assert.NotEqual(first.Id, next.Id);
    }

    [Fact]
    public async Task Create_or_update_by_a_unique_value_finds_the_row_holding_it()
    {
        await using var database = await StartDatabaseAsync();
        using var tenant = TenantInFlight.Use(Acme);
        var (bale, _) = await Bale.CreateOrUpdate(BaleLabel.Create("L-1"), create: () => Bale.Of("L-1", "S-1"), update: _ => { }, Ct);

        var (same, created) = await Bale.CreateOrUpdate(BaleLabel.Create("L-1"), create: () => Bale.Of("L-1", "S-2"), update: b => b.Close(), Ct);

        Assert.False(created);
        Assert.Equal(bale.Id, same.Id);
        Assert.Equal(BaleState.Closed, (await Bale.Find(bale.Id, Ct)).State);
    }

    // TA (2026-12-19): a VAT number's and a pump host's clash is said in TA's words, as an index's .Refused(…) is.
    [Fact]
    public async Task A_value_saying_UniqueRefused_is_refused_under_its_field_in_the_apps_own_words_in_the_readers_language()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, () => Radio.Called("ALPHA").Save(cancellationToken: Ct));
        await SaveAsync(Globex, () => Radio.Called("ALPHA").Save(cancellationToken: Ct));
        var before = System.Globalization.CultureInfo.CurrentUICulture;

        UnprocessableContent hungarian;
        UnprocessableContent english;
        try
        {
            System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo("hu-HU");
            hungarian = await RefusedAsync(Acme, () => Radio.Called("ALPHA").Save(cancellationToken: Ct));
            System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo("en-US");
            english = await RefusedAsync(Acme, () => Radio.Called("ALPHA").Save(cancellationToken: Ct));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = before;
        }

        Assert.Equal(["Callsign"], Assert.Single(hungarian.Failures).Fields);
        Assert.Equal(["Ez a hívójel már foglalt."], hungarian.Errors["Callsign"]);
        Assert.Equal(["That callsign is taken."], english.Errors["Callsign"]);
    }

    // Eszaf (2026-12-20): a VAT number's clash names the company that holds it — "Ez az adószám már XY Kft.-é."
    [Fact]
    public async Task A_value_saying_UniqueRefused_of_its_holder_names_the_tenants_row_holding_it_in_the_readers_language()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, () => Station.Named("Kút Kft.", vat: "HU1").Save(cancellationToken: Ct));
        await SaveAsync(Globex, () => Station.Named("Globex Kft.", vat: "HU1").Save(cancellationToken: Ct));

        var (hungarian, english) = await InHungarianAndEnglishAsync(
            () => RefusedAsync(Acme, () => Station.Named("Másik Kft.", vat: "HU1").Save(cancellationToken: Ct)));

        Assert.Equal(["Vat"], Assert.Single(hungarian.Failures).Fields);
        Assert.Equal(["Ez az adószám már a(z) Kút Kft. állomásé."], hungarian.Errors["Vat"]);
        Assert.Equal(["This VAT number is already Kút Kft.'s."], english.Errors["Vat"]);
    }

    [Fact]
    public async Task A_changed_row_taking_the_value_another_holds_names_the_other_row_never_itself()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, () => Station.Named("Kút Kft.", vat: "HU1").Save(cancellationToken: Ct));
        var other = Station.Named("Másik Kft.", vat: "HU2");
        await SaveAsync(Acme, () => other.Save(cancellationToken: Ct));

        var refused = await RefusedAsync(Acme, async () =>
        {
            var station = await Station.Find(other.Id, Ct);
            station.Register("HU1");
            await station.Save(cancellationToken: Ct);
        });

        Assert.Equal(["This VAT number is already Kút Kft.'s."], refused.Errors["Vat"]);
    }

    [Fact]
    public async Task A_value_unique_across_every_tenant_names_a_holder_of_the_refused_rows_own_tenant_and_never_reads_another_tenants()
    {
        var selects = new SelectLog();
        await using var database = await TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString).AddInterceptors(selects), cancellationToken: Ct);
        await SaveAsync(Globex, () => Station.Named("Globex Kft.", licence: "L-1").Save(cancellationToken: Ct));
        await SaveAsync(Acme, () => Station.Named("Kút Kft.", licence: "L-2").Save(cancellationToken: Ct));
        StationLicence.Handed.Clear();

        selects.Clear();
        var acrossTenants = await RefusedAsync(Acme, () => Station.Named("Másik Kft.", licence: "L-1").Save(cancellationToken: Ct));
        var readAcross = selects.Texts;
        var handedAcross = StationLicence.Handed.ToArray();
        selects.Clear();
        var withinTenant = await RefusedAsync(Acme, () => Station.Named("Másik Kft.", licence: "L-2").Save(cancellationToken: Ct));

        // Another tenant's holder: no row's columns are read — the key lookup, pinned to the tenant, finds none — and
        // nothing is named.
        Assert.Equal(["A station with this licence already exists."], acrossTenants.Errors["Licence"]);
        Assert.DoesNotContain(readAcross, static sql => sql.Contains("\"name\"", StringComparison.OrdinalIgnoreCase));
        Assert.Empty(handedAcross);

        // The tenant's own holder: its read face is read, and named.
        Assert.Equal(["The licence is Kút Kft.'s."], withinTenant.Errors["Licence"]);
        Assert.Contains(selects.Texts, static sql => sql.Contains("\"name\"", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(["Kút Kft."], StationLicence.Handed);
    }

    [Fact]
    public async Task A_refused_save_inside_a_transaction_names_the_holder_and_leaves_the_transaction_usable()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, () => Station.Named("Kút Kft.", vat: "HU1").Save(cancellationToken: Ct));

        UnprocessableContent? refused = null;
        using (TenantInFlight.Use(Acme))
        {
            await Db.Transaction(async () =>
            {
                refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Station.Named("Másik Kft.", vat: "HU1").Save(cancellationToken: Ct));
                await Station.Named("Harmadik Kft.", vat: "HU3").Save(cancellationToken: Ct);
            }, manyAggregates: "The refused station and the one saved after it", cancellationToken: Ct);
        }

        Assert.Equal(["This VAT number is already Kút Kft.'s."], refused!.Errors["Vat"]);
        using (TenantInFlight.Use(Acme))
        {
            Assert.Equal(["Harmadik Kft.", "Kút Kft."], await Station.OrderBy(s => s.Name).Select(s => s.Name));
        }
    }

    [Fact]
    public async Task A_dry_run_names_the_holder_as_the_save_would()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(Acme, () => Station.Named("Kút Kft.", vat: "HU1").Save(cancellationToken: Ct));
        var other = Station.Named("Másik Kft.", vat: "HU2");
        await SaveAsync(Acme, () => other.Save(cancellationToken: Ct));

        using var acme = TenantInFlight.Use(Acme);
        var failures = await Station.DryRunRegister(other.Id, other.Version, "HU1", Ct);

        var failure = Assert.Single(failures);
        Assert.Equal("This VAT number is already Kút Kft.'s.", failure.Message);
        Assert.Contains("Vat", failure.Fields);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<(T Hungarian, T English)> InHungarianAndEnglishAsync<T>(Func<Task<T>> said)
    {
        var before = System.Globalization.CultureInfo.CurrentUICulture;
        try
        {
            System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo("hu-HU");
            var hungarian = await said();
            System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo("en-US");
            return (hungarian, await said());
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = before;
        }
    }

    private static async Task SaveAsync(Guid tenant, Func<Task> save)
    {
        using (TenantInFlight.Use(tenant))
        {
            await save();
        }
    }

    private static async Task<UnprocessableContent> RefusedAsync(Guid tenant, Func<Task> save)
    {
        using (TenantInFlight.Use(tenant))
        {
            return await Assert.ThrowsAnyAsync<UnprocessableContent>(save);
        }
    }

    private static async Task<List<string>> NamesAsync(Guid tenant)
    {
        using (TenantInFlight.Use(tenant))
        {
            var riders = await Rider.OrderBy(r => r.Name).Take(10).Select(r => r.Name);
            return [.. riders.Select(static name => name.Value)];
        }
    }

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));

    // The SELECTs the contexts send, the write side's and the read side's.
    private sealed class SelectLog : Microsoft.EntityFrameworkCore.Diagnostics.DbCommandInterceptor
    {
        private readonly System.Collections.Concurrent.ConcurrentQueue<string> _texts = new();

        public List<string> Texts => [.. _texts];

        public void Clear() => _texts.Clear();

        public override ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader>> ReaderExecutingAsync(
            System.Data.Common.DbCommand command,
            Microsoft.EntityFrameworkCore.Diagnostics.CommandEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase))
            {
                _texts.Enqueue(command.CommandText);
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
