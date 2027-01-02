using Rask.Testing.Fixture.Stands;

namespace Rask.Testing.Database.Tests;

/// <summary>The number on a locker's card.</summary>
public sealed partial record CardNumber(string Value) : Text(Value, MaxLength: 20);

/// <summary>A locker whose cards a form may leave as they are, set, or take away.</summary>
public sealed partial class Locker : Aggregate<Guid>
{
    private Locker() { } // EF materialization

    public CardNumber? Card { get; private set; }

    public CardNumber? Spare { get; private set; }

    public static Task<Locker> Create(CardNumber? card, CardNumber? spare) => Create<Locker>(() => new Locker { Card = card, Spare = spare });

    public void Change(Change<CardNumber?> card, Change<CardNumber?> spare) => (Card, Spare) = (card.Applied(Card), spare.Applied(Spare));
}

/// <summary>The generated request of a value that may be left alone, in the kit's field, over a store: what is saved is what the reader was told.</summary>
public sealed partial class StoredValueFormTests : ComponentTest
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_stored_value_left_empty_stays_and_one_ticked_to_go_is_gone_after_the_save()
    {
        await using var database = await TestDatabase.Start<StandsContext>(cancellationToken: Ct);
        var id = (await Locker.Create(CardNumber.Create("HU-42"), CardNumber.Create("HU-43"), Ct)).Id;
        var request = await Locker.ChangeRequest.Of(id, Ct);
        var page = Render(() => Form.Model(request).OnSubmit(r => Locker.Change(id, r, Ct))[
            Ui.Field.Bind(() => request.Card), Ui.Field.Bind(() => request.Spare), Ui.Button.Submit["Save"]]);

        await page.On("form").Submit();
        var kept = (await Locker.Find(id, Ct))!;
        await page.Check("Clear Card");
        await page.On("form").Submit();
        var saved = (await Locker.Find(id, Ct))!;

        Assert.Equal(("HU-42", "HU-43"), (kept.Card?.Value, kept.Spare?.Value));
        Assert.Null(saved.Card);
        Assert.Equal("HU-43", saved.Spare?.Value);
        Assert.DoesNotContain("HU-4", page.Html, StringComparison.Ordinal);
    }
}
