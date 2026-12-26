namespace Rask.Data.Tests;

// The four create openers over one aggregate (OpenerWriteTests): a draft and a before, a draft and an awaited before, a
// build, and an awaited build — each the entry of its name, run in one transaction, saved and handed back.
public sealed partial class Felucca : Aggregate<Guid>
{
    private Felucca() { } // EF materialization

    public string Name { get; private set; } = "";

    public string? Author { get; private set; }

    public static Task<Felucca> Create(CreateRequest r) => Create<Felucca>(r, f => f.Author = "before");

    public static Task<Felucca> Launch(CreateRequest r) => Create<Felucca>(r, async f =>
    {
        await Task.Yield();
        f.Author = "awaited";
    });

    public static Task<Felucca> Lay(string name) => Create<Felucca>(() => new Felucca { Name = name, Author = "built" });

    public static Task<Felucca> Fetch(string name) => Create<Felucca>(async () =>
    {
        await Task.Yield();
        return new Felucca { Name = name, Author = "fetched" };
    });

    public static void Configure(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<Felucca> builder) =>
        builder.Property(f => f.Name).HasMaxLength(10);
}

// A draft of the app's own, and an edit (DraftMappingWriteTests): each member mapped onto the stored member of its name,
// the amphorae as rows of the generated AmphoraRow, merged by id on the edit.
public sealed record DhowDraft(string Name, int? Crew, string? Flag = null, IEnumerable<AmphoraRow>? Amphorae = null);

public sealed record DhowEdit(int Crew, IEnumerable<AmphoraRow>? Amphorae);

public sealed partial class Dhow : Aggregate<Guid>
{
    private Dhow() { } // EF materialization

    public string Name { get; private set; } = "";

    public int Crew { get; private set; }

    public string? Flag { get; private set; }

    public HasMany<Amphora> Amphorae { get; } = [];

    public static Task<Dhow> Create(DhowDraft d) => Create<Dhow>(d);

    public void Update(DhowEdit e) => base.Update(e);
}

public sealed class Amphora : Entity<Guid>
{
    private Amphora() { } // EF materialization

    public int Litres { get; private set; }

    public string? Wine { get; private set; }
}
