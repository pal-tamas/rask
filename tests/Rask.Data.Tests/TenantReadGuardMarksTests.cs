using System.Linq.Expressions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

/// <summary>
///     The read guard's two cheap checks, on their own: which queries lift the tenant filter (the tag it stands aside
///     for), and whether a command names the tenant in flight (the check that covers a projection).
/// </summary>
public sealed class TenantReadGuardMarksTests
{
    private static readonly Guid Acme = Guid.Parse("6f9619ff-8b86-d011-b42d-00c04fc964ff");

    [Fact]
    public void IgnoreQueryFilters_of_every_filter_or_of_the_tenants_is_marked_and_of_another_is_not()
    {
        var rows = Array.Empty<string>().AsQueryable().Expression;

        var all = Marked(Ignoring(rows));
        var tenant = Marked(Ignoring(rows, ModelBuilderExtensions.TenantFilter));
        var softDelete = Marked(Ignoring(rows, ModelBuilderExtensions.SoftDeleteFilter));
        var plain = Marked(rows);

        Assert.True(all);
        Assert.True(tenant);
        Assert.False(softDelete);
        Assert.False(plain);
    }

    [Theory]
    [InlineData("-- rask:tenant-unfiltered\n\nSELECT 1", true)]
    [InlineData("-- rask:for-update\r\n-- rask:tenant-unfiltered\r\n\r\nSELECT 1", true)]
    [InlineData("SELECT 1 -- rask:tenant-unfiltered", false)]
    [InlineData("-- rask:tenant-unfiltered-not\n\nSELECT 1", false)]
    [InlineData("SELECT '-- rask:tenant-unfiltered'", false)]
    public void Only_a_leading_tag_line_marks_a_command(string sql, bool marked)
    {
        var answer = UnfilteredReads.IsMarked(sql);

        Assert.Equal(marked, answer);
    }

    [Theory]
    [InlineData("guid")]
    [InlineData("text")]
    [InlineData("upper")]
    [InlineData("bytes")]
    public void A_command_that_binds_the_tenant_in_any_form_names_it(string form)
    {
        using var command = new SqliteCommand("SELECT * FROM \"safes\" AS s WHERE s.\"TenantId\" = @t");
        command.Parameters.AddWithValue("@t", form switch
        {
            "guid" => (object)Acme,
            "text" => Acme.ToString(),
            "upper" => Acme.ToString().ToUpperInvariant(),
            _ => Acme.ToByteArray(),
        });

        var names = TenantTables.Names(command, Acme);

        Assert.True(names);
    }

    [Fact]
    public void A_command_that_binds_another_tenant_or_none_does_not_name_it()
    {
        using var other = new SqliteCommand("SELECT * FROM \"safes\" AS s WHERE s.\"TenantId\" = @t");
        other.Parameters.AddWithValue("@t", Guid.NewGuid());
        using var none = new SqliteCommand("SELECT * FROM \"safes\"");

        var names = (Other: TenantTables.Names(other, Acme), None: TenantTables.Names(none, Acme));

        Assert.False(names.Other);
        Assert.False(names.None);
    }

    [Fact]
    public void A_tenant_inlined_as_a_literal_names_it()
    {
        using var command = new SqliteCommand($"SELECT * FROM \"safes\" AS s WHERE s.\"TenantId\" = '{Acme}'");

        var names = TenantTables.Names(command, Acme);

        Assert.True(names);
    }

    [Fact]
    public void A_numbered_tenant_is_named_by_its_number_as_a_parameter_or_a_whole_literal()
    {
        var tenant = TenantNumber.ToGuid(42);
        using var bound = new SqliteCommand("SELECT * FROM \"depots\" AS d WHERE d.\"TenantId\" = @t");
        bound.Parameters.AddWithValue("@t", 42);
        using var inlined = new SqliteCommand("SELECT * FROM \"depots\" AS d WHERE d.\"TenantId\" = 42");
        using var inside = new SqliteCommand("SELECT * FROM \"depots\" AS d WHERE d.\"TenantId\" = 420 AND d.\"n42\" = 1");

        var names = (Bound: TenantTables.Names(bound, tenant), Inlined: TenantTables.Names(inlined, tenant), Inside: TenantTables.Names(inside, tenant));

        Assert.True(names.Bound);
        Assert.True(names.Inlined);
        Assert.False(names.Inside);
    }

    // The call as EF Core's query holds it; EF's own extension hands back a query of another provider untouched.
    private static Expression Ignoring(Expression rows, params string[] keys)
    {
        var method = typeof(EntityFrameworkQueryableExtensions).GetMethods()
            .Single(m => string.Equals(m.Name, nameof(EntityFrameworkQueryableExtensions.IgnoreQueryFilters), StringComparison.Ordinal) && m.GetParameters().Length == (keys.Length == 0 ? 1 : 2))
            .MakeGenericMethod(typeof(string));
        return keys.Length == 0
            ? Expression.Call(method, rows)
            : Expression.Call(method, rows, Expression.Constant(keys, typeof(IReadOnlyCollection<string>)));
    }

    private static bool Marked(Expression query) =>
        UnfilteredReads.Mark(query) is var marked && marked.ToString().Contains(UnfilteredReads.Tag, StringComparison.Ordinal);
}
