namespace Rask.Core.Tests.Values;

/// <summary>
///     <c>Conflict.When(cond, sentence)</c> and <c>UnprocessableContent.When(cond, () =&gt; field, sentence)</c>: a step's
///     refusal in one line, the row as a whole or under one field.
/// </summary>
public sealed class RefusedWhenTests
{
    private const string Closed = "The period is closed.";
    private const string EndsBeforeStart = "The last day is before the first.";

    // A maybe-null the compiler cannot see through: a `name.Length` after Conflict.When compiles only through [DoesNotReturnIf].
    private static readonly string[] Names = ["Ada"];

    [Fact]
    public void A_conflict_whose_condition_holds_refuses_the_whole_row_with_its_sentence()
    {
        var period = new Period { IsClosed = true };

        var refused = Assert.ThrowsAny<Conflict>(period.Close);

        Assert.Equal(Closed, refused.Sentence);
        Assert.Equal(Closed, refused.Message);
        var failure = Assert.Single(refused.Failures);
        Assert.Empty(failure.Fields);
    }

    [Fact]
    public void A_conflict_whose_condition_does_not_hold_lets_the_step_go_on()
    {
        var period = new Period();

        period.Close();

        Assert.True(period.IsClosed);
    }

    [Fact]
    public void A_field_refusal_over_a_steps_parameter_is_under_the_field_the_form_names_it_by()
    {
        var period = new Period();

        var refused = Assert.ThrowsAny<UnprocessableContent>(() => period.SetDays(firstDay: 10, lastDay: 3));

        var failure = Assert.Single(refused.Failures);
        Assert.Equal(EndsBeforeStart, failure.Message);
        Assert.Equal(["LastDay"], failure.Fields);
        Assert.Equal(EndsBeforeStart, refused.Sentence);
        Assert.Equal([EndsBeforeStart], refused.Errors["LastDay"]);
    }

    [Fact]
    public void A_field_refusal_over_the_aggregates_own_member_is_under_that_member()
    {
        var period = new Period { IsClosed = true };

        var refused = Assert.ThrowsAny<UnprocessableContent>(period.Reopen);

        Assert.Equal(["IsClosed"], Assert.Single(refused.Failures).Fields);
    }

    [Fact]
    public void A_field_refusal_on_a_row_of_a_list_is_under_that_rows_field()
    {
        int[] quantities = [1, -2, 3];

        var refused = Assert.ThrowsAny<UnprocessableContent>(() => Period.Count(quantities));

        Assert.Equal(["Quantities[1]"], Assert.Single(refused.Failures).Fields);
    }

    [Fact]
    public void A_field_refusal_whose_condition_does_not_hold_lets_the_step_go_on()
    {
        var period = new Period();

        period.SetDays(firstDay: 3, lastDay: 10);

        Assert.Equal((3, 10), (period.FirstDay, period.LastDay));
    }

    [Fact]
    public void A_blank_sentence_is_a_bug_even_while_the_condition_does_not_hold()
    {
        var day = 1;

        var conflict = Record.Exception(() => Conflict.When(false, " "));
        var field = Record.Exception(() => UnprocessableContent.When(false, () => day, ""));

        Assert.IsType<ArgumentException>(conflict);
        Assert.IsType<ArgumentException>(field);
    }

    [Fact]
    public void After_the_call_the_compiler_knows_the_condition_did_not_hold()
    {
        var name = Names.FirstOrDefault();

        Conflict.When(name is null, "A name is needed.");
        var length = name.Length;

        Assert.Equal(3, length);
    }

    // An aggregate's steps, refusing as an app's would.
    private sealed class Period
    {
        public bool IsClosed { get; set; }

        public int FirstDay { get; private set; }

        public int LastDay { get; private set; }

        public void Close()
        {
            Conflict.When(IsClosed, Closed);
            IsClosed = true;
        }

        public void Reopen() => UnprocessableContent.When(IsClosed, () => IsClosed, "Reopen it from the list.");

        public void SetDays(int firstDay, int lastDay)
        {
            UnprocessableContent.When(lastDay < firstDay, () => lastDay, EndsBeforeStart);
            (FirstDay, LastDay) = (firstDay, lastDay);
        }

        public static void Count(int[] quantities)
        {
            for (var i = 0; i < quantities.Length; i++)
            {
                UnprocessableContent.When(quantities[i] < 0, () => quantities[i], "Not below zero.");
            }
        }
    }
}
