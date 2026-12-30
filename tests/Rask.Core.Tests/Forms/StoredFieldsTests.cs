using Rask.Core.Forms;

namespace Rask.Core.Tests.Forms;

/// <summary>What a row showed, compared with what it holds now.</summary>
public sealed class StoredFieldsTests
{
    // An aggregate's reference hands its id out as an object: a number there is a value, not a thing to walk into.
    [Fact]
    public void An_id_held_as_an_object_is_compared_by_its_value()
    {
        var shown = StoredFields.OfAny(new Holder([new Named(1), new Named(2)]));

        var same = StoredFields.OfAny(new Holder([new Named(1), new Named(2)]));
        var other = StoredFields.OfAny(new Holder([new Named(1), new Named(3)]));

        Assert.Equal((true, false), (shown.ShowsAs(same), shown.ShowsAs(other)));
    }

    private sealed record Holder(IReadOnlyList<Named> Held);

    private sealed record Named(object? Key);
}
