using Rask.Core;
using Rask.Core.Forms;
using Rask.Core.Routing;

namespace Rask.Server.E2E.Tests;

public enum CrateSize
{
    Any,
    Small,
    Large,
}

/// <summary>
///     A list whose search, size and page are its address, with a form that waits for its submit and one that asks before it is
///     left. Drawn by the server and, linked into the fixture, by the browser: <c>AddressListJourneys</c> walks both.
/// </summary>
[Route("/address-list")]
public sealed partial class AddressListPage : Component
{
    private readonly CrateStore _store = new();
    private readonly CrateNote _note = new();

    [QueryParam] public string? Search { get; set; }

    [QueryParam] public CrateSize Size { get; set; }

    [QueryParam] public int Page { get; set; } = 1;

    [QueryParam] public string? Wood { get; set; }

    [QueryParam] public bool Dry { get; set; }

    private Query<List<string>> Crates => Query(async () =>
        (await _store.Find(Search, Size)).Skip((Page - 1) * 3).Take(3).ToList());

    protected override Component? Render()
    {
        var crates = Crates;
        return Main[
            Input.Bind(() => Search).Id("search").AriaLabel("Search"),
            Select.Bind(() => Size).Id("size").AriaLabel("Size")[Enum.GetValues<CrateSize>().Select(static size => Option.Key(size).Value(size.ToString())[size.ToString()])],
            Button.Id("next").OnClick(() => Page++)["Next"],
            Button.Id("release").OnClick(_store.Release)["Release"],
            NavLink.Href("/address-list?search=red&page=2").Id("red")["Red, page 2"],
            P.Id("shown")[$"{Search}|{Size}|{Page}"],
            P.Id("rows")[string.Join(", ", crates.Data ?? [])],
            P.Id("reads")[_store.Reads.ToString(System.Globalization.CultureInfo.InvariantCulture)],
            Form.Model(this).Id("filter").OnSubmit(static () => { })[
                Input.Bind(() => Wood).Id("wood").AriaLabel("Wood"),
                Input.Bind(() => Dry).Id("dry").AriaLabel("Dry"),
                Button.Id("apply").Type(ButtonType.Submit)["Apply"]
            ],
            P.Id("filtered")[$"{Wood}|{Dry}"],
            Form.Model(_note).OnSubmit(static () => { }).ConfirmLeave("Leave without saving?")[Input.Bind(() => _note.Text).Id("note").AriaLabel("Note")]
        ];
    }
}

public sealed class CrateNote
{
    public string Text { get; set; } = "";
}

/// <summary>Twelve crates and how often they were asked for. The answer to "held" waits for <see cref="Release" />.</summary>
public sealed class CrateStore
{
    private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public int Reads { get; private set; }

    public void Release() => _released.TrySetResult();

    public async Task<IEnumerable<string>> Find(string? search, CrateSize size)
    {
        Reads++;
        if (search is "held")
        {
            await _released.Task;
            return ["held"];
        }

        return Enumerable.Range(1, 12)
            .Select(static n => $"{(n % 2 == 0 ? "red oak" : "red pine")} {(n > 4 ? "Large" : "Small")} {n}")
            .Where(name => name.Contains(search ?? "", StringComparison.Ordinal) && (size is CrateSize.Any || name.Contains(size.ToString(), StringComparison.Ordinal)));
    }
}
