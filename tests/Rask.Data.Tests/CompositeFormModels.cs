using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests.Companies;

/// <summary>
/// A company of an existing app, written through its generated Create and Update: the activities it does are a link
/// table, taken as the list of the activities' ids.
/// </summary>
public sealed partial class Company : Aggregate<int>
{
    public BelongsTo<NumberShop>? Tenant { get; }

    public string Name { get; private set; } = "";

    public HasMany<CompanyActivity> Activities { get; } = [];

    public static Task<Company> Create(CreateRequest r) => Create<Company>(r);
    public void Update(UpdateRequest r) => base.Update(r);

    public static void Configure(EntityTypeBuilder<Company> builder) =>
        builder.HasMany(c => c.Activities).WithOne().HasForeignKey(a => a.CompanyId);
}

/// <summary>An activity a company can do: one list for every tenant.</summary>
public sealed partial class Teaor : Aggregate<int>
{
    public string Code { get; private set; } = "";

    public static Task<Teaor> Create(CreateRequest r) => Create<Teaor>(r);
}

/// <summary>Which activities a company does: the pair and nothing else, in the table the old app made.</summary>
public sealed partial class CompanyActivity : Entity<(Company, Teaor)>
{
    public static void Configure(EntityTypeBuilder<CompanyActivity> builder)
    {
        builder.ToTable("CompanyTeaors");
        builder.HasOne<Teaor>().WithMany().HasForeignKey(a => a.TeaorId);
    }
}
