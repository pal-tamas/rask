using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests.Filters;

// A hand-written link child exactly as Eszaf writes one — Entity<(Report, Card)> with its own table, a Restrict key to the
// card, and the owner's ClientCascade in the owner's Configure — beside a ReferencesMany of the same target on the same
// aggregate. The move to ReferencesMany is the app's to make one set at a time: the link child keeps compiling and working.

/// <summary>A card's id, typed as Eszaf's are.</summary>
public readonly partial record struct FilterCardId(int Value);

/// <summary>A card a report can filter on.</summary>
public sealed partial class FilterCard : Aggregate<FilterCardId>
{
    public string Code { get; private set; } = "";

    public static Task<FilterCard> Create(CreateRequest r) => Create<FilterCard>(r);
}

/// <summary>A report filtering on cards through a hand-written link child, and keeping other cards aside as a set.</summary>
public sealed partial class FilterReport : Aggregate<int>
{
    public string Title { get; private set; } = "";

    public HasMany<FilterReportCard> Cards { get; } = [];

    public ReferencesMany<FilterCard> Spares { get; } = [];

    public static Task<FilterReport> Create(CreateRequest r) => Create<FilterReport>(r);

    public void Update(UpdateRequest r) => base.Update(r);

    public static void Configure(EntityTypeBuilder<FilterReport> builder) =>
        builder.HasMany(r => r.Cards).WithOne().HasForeignKey(f => f.FilterReportId).OnDelete(DeleteBehavior.ClientCascade);
}

/// <summary>Which cards a report filters on: the pair and nothing else, in the table the app named.</summary>
public sealed partial class FilterReportCard : Entity<(FilterReport, FilterCard)>
{
    public static void Configure(EntityTypeBuilder<FilterReportCard> builder)
    {
        builder.ToTable("FilterReportCardRows");
        builder.HasOne<FilterCard>().WithMany().HasForeignKey(f => f.FilterCardId).OnDelete(DeleteBehavior.Restrict);
    }
}
