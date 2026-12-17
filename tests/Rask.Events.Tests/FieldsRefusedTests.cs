using Rask.Wire;

namespace Rask.EventTests;

/// <summary>
/// A payload refused at its fields (<see cref="UnprocessableContent" />, 422) names the fields it is about (<see cref="IFieldFailures" />), which is what lets a form
/// show each message under its field — and it keeps the <c>Errors</c> dictionary that crosses the wire.
/// </summary>
public sealed class FieldsRefusedTests
{
    [Fact]
    public void A_validators_errors_become_one_failure_each_under_the_field_it_named()
    {
        var rejected = new FieldsRefused(
        [
            new RequestValidationError("Quantity", "Quantity must be at least 1."),
            new RequestValidationError("Lines[2].ValidFrom", "Starts before the order."),
        ]);

        var failures = rejected.Failures;

        Assert.Equal(
            [("Quantity must be at least 1.", "Quantity"), ("Starts before the order.", "Lines[2].ValidFrom")],
            failures.Select(f => (f.Message, f.Fields.Single())));
        Assert.All(failures, f => Assert.Null(f.Marked));
    }

    [Fact]
    public void A_rule_about_the_request_as_a_whole_is_a_failure_under_no_field()
    {
        var rejected = new FieldsRefused(new[] { new RequestValidationError("", "The request as a whole is wrong.") });

        var failure = Assert.Single(rejected.Failures);

        Assert.Empty(failure.Fields);
        Assert.Equal(["The request as a whole is wrong."], rejected.Errors[""]);
    }

    [Fact]
    public void One_failure_over_several_fields_stays_one_and_the_wire_shape_repeats_it_under_each()
    {
        var taken = new FieldFailure("That invoice number is taken.", ["Year", "Number"], Source: "IX_Invoice_Year_Number");

        var rejected = new FieldsRefused([taken]);

        Assert.Same(taken, Assert.Single(rejected.Failures));
        Assert.Equal(["That invoice number is taken."], rejected.Errors["Year"]);
        Assert.Equal(["That invoice number is taken."], rejected.Errors["Number"]);
        Assert.Equal(2, rejected.Errors.Count);
        Assert.Equal("That invoice number is taken.", rejected.Message);
    }

    [Fact]
    public void The_exception_behind_a_failure_is_kept_for_the_log()
    {
        var refusal = new InvalidOperationException("duplicate key");

        var rejected = new FieldsRefused([new FieldFailure("Taken.", ["Name"])], refusal);

        Assert.Same(refusal, rejected.InnerException);
    }

    [Theory]
    [InlineData("Nothing in particular.")]
    [InlineData("The request failed validation.")]
    public void An_exception_that_names_no_field_still_says_something_about_the_submission(string message)
    {
        var rejected = new FieldsRefused(message);

        var failure = Assert.Single(rejected.Failures);

        // Never empty: a form reads "no failures" as "nothing wrong" and would swallow the exception.
        Assert.Equal(message, failure.Message);
        Assert.Empty(failure.Fields);
        Assert.Equal([message], rejected.Errors[""]);
    }

    [Fact]
    public void A_refusal_of_the_whole_form_crosses_the_wire_as_a_failure_under_no_field()
    {
        var refused = new FieldsRefused("The period is closed.");

        RequestValidationError[] wire = [.. refused.Errors.SelectMany(static e => e.Value.Select(m => new RequestValidationError(e.Key, m)))];
        var rebuilt = new FieldsRefused(wire);

        var failure = Assert.Single(rebuilt.Failures);
        Assert.Equal(("The period is closed.", 0), (failure.Message, failure.Fields.Count));
    }

    [Fact]
    public void An_empty_list_of_failures_is_not_nothing_wrong_either()
    {
        var rejected = new FieldsRefused(Array.Empty<FieldFailure>());

        var failure = Assert.Single(rejected.Failures);

        Assert.Empty(failure.Fields);
    }

}
