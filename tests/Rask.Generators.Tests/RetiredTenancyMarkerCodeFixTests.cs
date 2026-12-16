using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     RASK351 over the last markers: <c>IBelongsTo&lt;Tenant&gt;</c> becomes <c>public BelongsTo&lt;Tenant&gt; Tenant { get; }</c>
///     (the class's own <c>TenantId</c> and its uses moved onto it), <c>ITenant</c> the base <c>TenantAggregate&lt;TKey&gt;</c>,
///     <c>IUser</c> the base <c>UserAggregate&lt;TKey&gt;</c>.
/// </summary>
public class RetiredTenancyMarkerCodeFixTests
{
    private static string Normal(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);

    private static Task<string> Fix(string source) =>
        CodeFixHarness.ApplyAnalyzerFixAsync(new RetiredMarkerAnalyzer(), new RetiredMarkerCodeFixProvider(), "RASK351", source, "Rask.Data");

    private static Task<string> FixAll(string source) =>
        CodeFixHarness.ApplyAnalyzerFixAllAsync(new RetiredMarkerAnalyzer(), new RetiredMarkerCodeFixProvider(), "RASK351", source, "Rask.Data");

    [Fact]
    public async Task IBelongsTo_alone_becomes_the_get_only_Tenant_reference_and_no_Create_opener_is_written()
    {
        const string source = """
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Tenant : TenantAggregate<Guid> { }
            public sealed class Supply : Aggregate<Guid>, IBelongsTo<Tenant>
            {
                public string Note { get; private set; } = "";
            }
            """;

        var fixed_ = Normal(await Fix(source));

        Assert.Contains("class Supply : Aggregate<Guid>\n{\n    public BelongsTo<Tenant> Tenant { get; }\n\n    public string Note", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("IBelongsTo", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("Create", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("BelongsTo<Tenant>?", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task One_fix_all_over_IBelongsTo_IUpdatable_and_IDeletable_writes_every_member_once_with_no_edit_lost()
    {
        const string source = """
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Tenant : TenantAggregate<Guid> { }
            public sealed class Supply : Aggregate<Guid>, IBelongsTo<Tenant>, IUpdatable, IDeletable
            {
                public string Note { get; private set; } = "";
            }
            """;

        var fixed_ = Normal(await FixAll(source));

        Assert.Equal("""
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Tenant : TenantAggregate<Guid> { }
            public sealed partial class Supply : Aggregate<Guid>
            {
                public BelongsTo<Tenant> Tenant { get; }

                public static Task<Supply> Create(CreateRequest r) => Create<Supply>(r);

                public void Update(UpdateRequest r) => base.Update(r);

                public string Note { get; private set; } = "";

                public new void Delete() => base.Delete();
            }
            """, fixed_);
    }

    [Fact]
    public async Task The_Eszaf_shape_loses_its_TenantId_and_its_index_and_hand_written_key_name_the_Tenant()
    {
        const string source = """
            using Microsoft.EntityFrameworkCore;
            using Microsoft.EntityFrameworkCore.Metadata.Builders;
            using Rask.Data;
            namespace Eszaf;
            public sealed class Tenant : TenantAggregate<int> { }
            public sealed partial class FuelCard : Aggregate<int>, IBelongsTo<Tenant>
            {
                public int? TenantId { get; private set; }

                public string Provider { get; private set; } = "";

                public static void Configure(EntityTypeBuilder<FuelCard> builder)
                {
                    builder.HasIndex(c => new { c.TenantId, c.Provider });
                    builder.HasOne<Tenant>().WithMany().HasForeignKey(c => c.TenantId).OnDelete(DeleteBehavior.Restrict);
                }
            }
            """;

        var fixed_ = Normal(await Fix(source));

        Assert.Contains("public sealed partial class FuelCard : Aggregate<int>\n{\n    public BelongsTo<Tenant> Tenant { get; }\n", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("TenantId", fixed_, StringComparison.Ordinal);
        Assert.Contains("builder.HasIndex(c => new { c.Tenant, c.Provider });", fixed_, StringComparison.Ordinal);
        Assert.Contains("builder.Reference(c => c.Tenant).OnDelete(DeleteBehavior.Restrict);", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("HasOne", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_TA_shape_of_a_string_keyed_tenant_keeps_its_column_configuration_on_the_Tenant()
    {
        const string source = """
            using System;
            using Microsoft.EntityFrameworkCore;
            using Microsoft.EntityFrameworkCore.Metadata.Builders;
            using Rask.Data;
            namespace Ta;
            public sealed class Tenant : TenantAggregate<string> { }
            public sealed partial class Pump : Aggregate<Guid>, IBelongsTo<Tenant>
            {
                public string Name { get; private set; } = "";

                public Guid? TenantId { get; private set; }

                public static void Configure(EntityTypeBuilder<Pump> builder)
                {
                    builder.Property(c => c.TenantId).HasColumnName("tenantId").HasMaxLength(1000).HasConversion<string>();
                    builder.HasIndex(c => new { c.TenantId, c.Name });
                }
            }
            """;

        var fixed_ = Normal(await Fix(source));

        Assert.Contains("public sealed partial class Pump : Aggregate<Guid>\n{\n    public BelongsTo<Tenant> Tenant { get; }\n", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("TenantId", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("Guid?", fixed_, StringComparison.Ordinal);
        Assert.Contains("builder.Property(c => c.Tenant).HasColumnName(\"tenantId\").HasMaxLength(1000)", fixed_, StringComparison.Ordinal);
        Assert.Contains("builder.HasIndex(c => new { c.Tenant, c.Name });", fixed_, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("IBelongsTo<Tenants.Tenant>")]
    [InlineData("Rask.Data.IBelongsTo<Tenants.Tenant>")]
    public async Task A_qualified_tenant_is_named_in_the_Tenant_reference_as_it_was_written(string marker)
    {
        var source = $$"""
            using System;
            using Rask.Data;
            namespace Shop.Tenants
            {
                public sealed class Tenant : TenantAggregate<Guid> { }
            }
            namespace Shop
            {
                public sealed class Supply : Aggregate<Guid>, {{marker}}
                {
                    public string Note { get; private set; } = "";
                }
            }
            """;

        var fixed_ = Normal(await Fix(source));

        Assert.Contains("class Supply : Aggregate<Guid>\n    {\n        public BelongsTo<Tenants.Tenant> Tenant { get; }\n", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("IBelongsTo", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_user_that_belongs_to_a_tenant_gets_an_optional_Tenant_and_the_UserAggregate_base_in_one_fix_all()
    {
        const string source = """
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Tenant : TenantAggregate<Guid> { }
            public sealed class User : Aggregate<string>, IUser, IBelongsTo<Tenant>
            {
                public string Name { get; private set; } = "";
            }
            """;

        var fixed_ = Normal(await FixAll(source));

        Assert.Contains("class User : UserAggregate<string>\n{\n    public BelongsTo<Tenant>? Tenant { get; }\n\n    public string Name", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("IUser", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("IBelongsTo", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("Create", fixed_, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("ITenant")]
    [InlineData("Rask.Data.ITenant")]
    public async Task ITenant_becomes_the_TenantAggregate_base_of_the_same_key(string marker)
    {
        var source = $$"""
            using Rask.Data;
            namespace Eszaf;
            public sealed class Tenant : Aggregate<int>, {{marker}}
            {
                public string Name { get; private set; } = "";
            }
            """;

        var fixed_ = Normal(await Fix(source));

        Assert.Contains("public sealed class Tenant : TenantAggregate<int>\n{\n    public string Name", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("ITenant", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_Eszaf_tenant_moves_off_IDeletable_and_ITenant_in_one_fix_all()
    {
        const string source = """
            using Rask.Data;
            namespace Eszaf;
            public sealed class Tenant : Aggregate<int>, IDeletable, Rask.Data.ITenant
            {
                public string Name { get; private set; } = "";
            }
            """;

        var fixed_ = Normal(await FixAll(source));

        Assert.Contains("class Tenant : TenantAggregate<int>\n{", fixed_, StringComparison.Ordinal);
        Assert.Contains("    public new void Delete() => base.Delete();\n}", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("ITenant", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("IDeletable", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task IUser_becomes_the_UserAggregate_base_of_the_same_key()
    {
        const string source = """
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class User : Aggregate<Guid>, IUser
            {
                public string Name { get; private set; } = "";
            }
            """;

        var fixed_ = Normal(await Fix(source));

        Assert.Contains("public sealed class User : UserAggregate<Guid>\n{\n    public string Name", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("IUser", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("BelongsTo", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task What_the_fix_writes_for_the_tenancy_markers_is_no_RASK351_again()
    {
        const string source = """
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Tenant : Aggregate<Guid>, ITenant { }
            public sealed class User : Aggregate<Guid>, IUser, IBelongsTo<Tenant>
            {
                public string Name { get; private set; } = "";
            }
            public sealed class Supply : Aggregate<Guid>, IBelongsTo<Tenant>
            {
                public string Note { get; private set; } = "";
            }
            """;

        var fixed_ = await FixAll(source);

        var again = await CodeFixHarness.AnalyzerDiagnosticsAsync(new RetiredMarkerAnalyzer(), fixed_, "Rask.Data");
        Assert.DoesNotContain(again, static d => d.Id == "RASK351");
    }
}
