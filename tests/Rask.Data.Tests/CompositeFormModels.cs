using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests.Companies;

/// <summary>
/// A company of an existing app, written through its generated Create and Update: the activities it does are a link
/// table, taken as the list of the activities' ids.
/// </summary>
public sealed class Company : Aggregate<int>, IUpdatable, IBelongsTo<NumberShop>
{
    public string Name { get; private set; } = "";

    public HasMany<CompanyActivity> Activities { get; } = [];

    public static void Configure(EntityTypeBuilder<Company> builder) =>
        builder.HasMany(c => c.Activities).WithOne().HasForeignKey(a => a.CompanyId);
}

/// <summary>An activity a company can do: one list for every tenant.</summary>
public sealed class Teaor : Aggregate<int>
{
    public string Code { get; private set; } = "";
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
