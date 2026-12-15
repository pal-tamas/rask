using Rask.Values;

namespace Rask.Core.Tests.Values;

/// <summary>
///     <c>UnprocessableContent.When(problems)</c> and <c>UnprocessableContent.Of(problems)</c>: a step refuses with every
///     problem it finds at once, as a <c>Saving()</c> tells them.
/// </summary>
public sealed class ProblemsRefusedTests
{
    [Fact]
    public void A_step_refuses_with_every_problem_it_finds_together_each_under_its_field()
    {
        var period = new Period(From: 5, To: 3);

        var refused = Assert.ThrowsAny<UnprocessableContent>(() => UnprocessableContent.When(period.Problems()));

        Assert.Equal(
            [("The last month is before the first.", "To"), ("A period is a year at most.", "From"), ("Not this one.", "")],
            refused.Failures.Select(static f => (f.Message, string.Join(",", f.Fields))));
    }

    [Fact]
    public void A_step_given_no_problem_goes_on()
    {
        var fine = new Period(From: 1, To: 2);

        var thrown = Record.Exception(() => UnprocessableContent.When(fine.Problems()));

        Assert.Null(thrown);
    }

    [Fact]
    public void Problems_already_known_are_told_in_the_order_given()
    {
        var to = 7;

        var refused = Assert.ThrowsAny<UnprocessableContent>(() => UnprocessableContent.When(Problem.At(to, "Too late."), Problem.Whole("No.")));

        Assert.Equal(["Too late.", "No."], refused.Failures.Select(static f => f.Message));
    }

    [Fact]
    public void A_problem_whose_condition_does_not_hold_is_left_out_and_alone_refuses_nothing()
    {
        var open = true;

        var thrown = Record.Exception(() => UnprocessableContent.When(Problem.When(() => !open, "Closed.")));
        var refused = Assert.ThrowsAny<UnprocessableContent>(() =>
            UnprocessableContent.When(Problem.When(() => !open, "Closed."), Problem.When(() => open, "Open.")));

        Assert.Null(thrown);
        Assert.Equal("Open.", Assert.Single(refused.Failures).Message);
    }

    [Fact]
    public void Of_is_the_refusal_to_throw_and_its_sentence_says_the_problem()
    {
        var refusal = UnprocessableContent.Of(Problem.Whole("Not this one."), Problem.Whole("Nor that."));

        var thrown = Assert.ThrowsAny<UnprocessableContent>(Throw);

        Assert.Equal(["Not this one.", "Nor that."], thrown.Failures.Select(static f => f.Message));
        Assert.False(string.IsNullOrWhiteSpace(thrown.Sentence));

        void Throw() => throw refusal;
    }

    [Fact]
    public void Of_with_no_problem_that_holds_is_a_bug_that_names_the_call_to_use_instead()
    {
        var wrong = Assert.Throws<ArgumentException>(() => UnprocessableContent.Of(Problem.When(() => false, "Never.")));

        Assert.Contains("UnprocessableContent.When", wrong.Message, StringComparison.Ordinal);
    }

    // A step's own rules, yielded as a Saving() yields them.
    private sealed record Period(int From, int To)
    {
        internal IEnumerable<Problem> Problems()
        {
            if (To < From)
            {
                yield return Problem.At(To, "The last month is before the first.");
            }

            if (From > 4)
            {
                yield return Problem.At(From, "A period is a year at most.");
            }

            if (From == 5)
            {
                yield return Problem.Whole("Not this one.");
            }
        }
    }
}
