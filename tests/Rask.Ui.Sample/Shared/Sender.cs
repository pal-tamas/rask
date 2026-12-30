using System.ComponentModel.DataAnnotations;
using System.Runtime.CompilerServices;
using Rask.Core.Forms;
using Rask.Values;
using Rask.Wire;

namespace Parcels;

public enum ParcelSize
{
    [Display(ResourceType = typeof(Words), Name = nameof(Words.Small))] Small,
    [Display(ResourceType = typeof(Words), Name = nameof(Words.Medium))] Medium,
    [Display(ResourceType = typeof(Words), Name = nameof(Words.Large))] Large,
}

/// <summary>What the form asks: a parcel's sender. In an app this is the aggregate's own update request, and the build writes it.</summary>
public sealed class Sender
{
    [Display(ResourceType = typeof(Words), Name = nameof(Words.Name))]
    public string Name { get; set; } = "";

    [Display(ResourceType = typeof(Words), Name = nameof(Words.Email))]
    public string? Email { get; set; }

    [Display(ResourceType = typeof(Words), Name = nameof(Words.Town))]
    public int? Town { get; set; }

    [Display(ResourceType = typeof(Words), Name = nameof(Words.Size))]
    public ParcelSize Size { get; set; } = ParcelSize.Medium;

    [Display(ResourceType = typeof(Words), Name = nameof(Words.Weight))]
    public decimal? Weight { get; set; }

    [Display(ResourceType = typeof(Words), Name = nameof(Words.Pickup))]
    public DateOnly? Pickup { get; set; }

    [Display(ResourceType = typeof(Words), Name = nameof(Words.HandedIn))]
    public DateTime? HandedIn { get; set; }

    [Display(ResourceType = typeof(Words), Name = nameof(Words.Contract))]
    public string Contract { get; set; } = "C-2027/118";

    [Display(ResourceType = typeof(Words), Name = nameof(Words.Insured), Description = nameof(Words.InsuredHelp))]
    public bool Insured { get; set; }

#pragma warning disable CA2255 // what the build writes for an aggregate's request, by hand for this one
    [ModuleInitializer]
    internal static void Registered()
    {
        RaskValidation.RegisterRequiredFields(typeof(Sender), static field => field is nameof(Name) or nameof(Town));
        RaskValidation.RegisterReadOnlyFields(typeof(Sender), static field => field is nameof(Contract)); // only a manager changes it
    }
#pragma warning restore CA2255
}

/// <summary>A stored sender.</summary>
public sealed record Stored(int Id, string Name, string? Email, int Town, ParcelSize Size, DateOnly Pickup);

public static class Senders
{
    private static readonly string[] First = ["Anna", "Béla", "Cecília", "Dénes", "Erika", "Ferenc", "Gizella", "Henrik"];
    private static readonly string[] Last = ["Kovács", "Szabó", "Tóth", "Nagy", "Varga", "Kiss", "Molnár"];

    private static List<Stored> _all = [.. Enumerable.Range(1, 56).Select(static i => new Stored(
        i, $"{Last[i % 7]} {First[i % 8]}", i % 5 == 0 ? null : $"sender{i}@example.com", (i * 37 % 5000) + 1, (ParcelSize)(i % 3), new DateOnly(2027, 1, 4).AddDays(i % 20)))];

    public static IReadOnlyList<Stored> Find(string? typed) =>
        [.. _all.Where(s => string.IsNullOrWhiteSpace(typed) || s.Name.Contains(typed.Trim(), StringComparison.CurrentCultureIgnoreCase)).OrderBy(static s => s.Id)];

    public static Sender Edit(int id) => _all.Single(s => s.Id == id) is var s
        ? new Sender { Name = s.Name, Email = s.Email, Town = s.Town, Size = s.Size, Pickup = s.Pickup }
        : new Sender();

    /// <summary>Saves, or refuses: another sender has the name. The refusal stands under the field it names.</summary>
    public static async Task Update(int id, Sender sender)
    {
        await Task.Yield();
        if (_all.Any(s => s.Id != id && s.Name == sender.Name))
        {
            throw UnprocessableContent.Of([new Problem(nameof(Sender.Name), Words.Taken)]);
        }

        _all = [.. _all.Select(s => s.Id == id ? s with { Name = sender.Name, Email = sender.Email, Town = sender.Town ?? s.Town, Size = sender.Size, Pickup = sender.Pickup ?? s.Pickup } : s)];
    }

    public static void Delete(int id) => _all = [.. _all.Where(s => s.Id != id)];
}

/// <summary>Five thousand towns, a page at a time: what <c>Town.Choices(t =&gt; t.Name)</c> is over a stored aggregate.</summary>
public static class Town
{
    private static readonly string[] Start = ["Alsó", "Felső", "Kis", "Nagy", "Új", "Ó", "Szent", "Bala", "Duna", "Tisza"];
    private static readonly string[] Middle = ["kér", "vár", "halom", "mező", "hegy", "liget", "forrás", "patak", "sziget", "bánya"];
    private static readonly string[] End = ["falva", "háza", "telek", "szállás", "szeg"];

    public static string NameOf(int id) => (id - 1) is var i ? $"{Start[i % 10]}{Middle[i / 10 % 10]}{End[i / 100 % 5]}{(i >= 500 ? " " + (i / 500 + 1) : "")}" : "";

    public static IChoiceSource<int> Choices() => new Rows();

    private sealed class Rows : IChoiceSource<int>
    {
        public object? Question => "towns";

        public Task<ChoiceRowPage<int>> Page(string typed, int skip, int take, IReadOnlyCollection<int>? picked = null, CancellationToken cancellationToken = default)
        {
            var found = Enumerable.Range(1, 5000).Where(id => NameOf(id).Contains(typed.Trim(), StringComparison.CurrentCultureIgnoreCase)).ToList();
            return Task.FromResult(new ChoiceRowPage<int>([.. found.Skip(skip).Take(take).Select(Row)], found.Count, [.. (picked ?? []).Where(static id => id is > 0 and <= 5000).Select(Row)]));
        }

        public Task<ChoiceRow<int>?> Find(int id, CancellationToken cancellationToken = default) => Task.FromResult<ChoiceRow<int>?>(id is > 0 and <= 5000 ? Row(id) : null);

        private static ChoiceRow<int> Row(int id) => new(id, NameOf(id), (1000 + id).ToString(System.Globalization.CultureInfo.InvariantCulture));
    }
}
