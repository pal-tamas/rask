namespace Rask.Wire.Tests;

// An app's refusal may say its Sentence from the failures it names; the base asks the Sentence only when none is named,
// so such a case never asks itself round and round.
public sealed class RefusalSentenceTests
{
    [Fact]
    public void A_case_that_says_its_sentence_from_its_failures_reads_both_without_asking_itself()
    {
        var refused = new SlotsTaken(new FieldFailure("The slot is taken.", ["Slot"]), new FieldFailure("The dock is closed.", ["Dock"]));

        Assert.Equal("The slot is taken. The dock is closed.", refused.Sentence);
        Assert.Equal(["Slot", "Dock"], refused.Failures.SelectMany(static f => f.Fields));
        Assert.Equal(refused.Sentence, refused.Message);
    }

    [Fact]
    public void A_case_that_names_no_field_is_one_failure_about_the_whole_request_saying_its_sentence()
    {
        var refused = new DockClosed();

        var failure = Assert.Single(refused.Failures);

        Assert.Equal(("The dock is closed.", 0), (failure.Message, failure.Fields.Count));
    }

    private sealed class SlotsTaken(params FieldFailure[] failures) : Conflict(failures)
    {
        public override string Sentence => string.Join(' ', Failures.Select(static f => f.Message));
    }

    private sealed class DockClosed : Conflict
    {
        public override string Sentence => "The dock is closed.";
    }
}
