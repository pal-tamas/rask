using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests.Shapes.OneRow;

/// <summary>A filling station's pump island (here: lagoon): it holds its faucets.</summary>
public sealed class Lagoon : Aggregate<Guid>
{
    private Lagoon() { } // EF materialization

    public string Name { get; private set; } = "";

    public HasMany<Faucet> Faucets { get; } = [];

    internal static Lagoon Named(string name, params string[] faucets)
    {
        var lagoon = new Lagoon { Name = name };
        lagoon.Faucets.Add(faucets.Select(Faucet.Numbered));
        return lagoon;
    }
}

/// <summary>A faucet of an lagoon, drawing from the vat whose <see cref="VatFaucet" /> names it — or from none.</summary>
public sealed class Faucet : Entity<Guid>
{
    private Faucet() { } // EF materialization

    public string Number { get; private set; } = "";

    public BelongsToThrough<Vat, VatFaucet> Vat { get; }

    internal static Faucet Numbered(string number) => new() { Number = number };
}

/// <summary>A vat: it says which faucets draw from it.</summary>
public sealed class Vat : Aggregate<Guid>
{
    private Vat() { } // EF materialization

    public string Name { get; private set; } = "";

    public HasMany<VatFaucet> Drawn { get; } = [];

    internal static Vat Feeding(string name, params Faucet[] faucets)
    {
        var vat = new Vat { Name = name };
        vat.Drawn.Add(faucets.Select(VatFaucet.Of));
        return vat;
    }
}

/// <summary>A faucet drawing from the vat: the link the faucet's <c>Vat</c> is read through.</summary>
public sealed class VatFaucet : Entity<Guid>
{
    private VatFaucet() { } // EF materialization

    public References<Faucet> Faucet { get; private set; }

    internal static VatFaucet Of(Faucet faucet) => new() { Faucet = faucet };
}

/// <summary>A folio, and the one scan of it kept apart from it.</summary>
public sealed class Folio : Aggregate<Guid>
{
    private Folio() { } // EF materialization

    public string Title { get; private set; } = "";

    public HasOne<FolioScan> Scan { get; }

    internal static Folio Titled(string title) => new() { Title = title };
}

/// <summary>The scan of a folio: one a folio, naming it.</summary>
public sealed class FolioScan : Aggregate<Guid>
{
    private FolioScan() { } // EF materialization

    public References<Folio> Folio { get; private set; }

    public int Pages { get; private set; }

    internal static FolioScan Of(Folio folio, int pages) => new() { Folio = folio, Pages = pages };

    public static void Configure(EntityTypeBuilder<FolioScan> b) => b.HasIndex(s => s.Folio).IsUnique();
}
