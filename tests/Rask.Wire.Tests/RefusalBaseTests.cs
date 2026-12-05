using System.Reflection;

namespace Rask.Wire.Tests;

// The four refusal bases an app derives its cases from, and the cases Rask throws or rebuilds on its own side of a wire.
public sealed class RefusalBaseTests
{
    [Fact]
    public void An_app_case_of_each_base_says_its_sentence_as_its_message_and_as_one_failure_about_the_whole_request()
    {
        Exception[] refusals = [new DockClosed(), new NoSuchDock(), new DockNumberTaken(), new OnlyTheOffice()];

        var said = refusals.Select(static r => (r.Message, Assert.Single(((IFieldFailures)r).Failures).Message));

        Assert.Equal(
            [
                ("The dock is closed.", "The dock is closed."),
                ("There is no such dock.", "There is no such dock."),
                ("The dock number is taken.", "The dock number is taken."),
                ("Only the office may close it.", "Only the office may close it."),
            ],
            said);
    }

    [Fact]
    public void An_unprocessable_content_that_names_no_field_crosses_the_wire_under_the_empty_key()
    {
        var refused = new DockNumberTaken();

        var errors = refused.Errors;

        Assert.Equal(["The dock number is taken."], errors[""]);
    }

    [Fact]
    public void The_sentence_of_each_refusal_base_is_found_through_the_wrappers_a_task_or_reflection_adds()
    {
        Exception[] wrapped =
        [
            new AggregateException(new DockClosed()),
            new TargetInvocationException(new NoSuchDock()),
            new AggregateException(new TargetInvocationException(new DockNumberTaken())),
            new OnlyTheOffice(),
        ];

        var sentences = wrapped.Select(RefusalSentences.Of);

        Assert.Equal(["The dock is closed.", "There is no such dock.", "The dock number is taken.", "Only the office may close it."], sentences);
    }

    [Fact]
    public void A_failure_that_is_no_refusal_has_no_sentence_for_the_person()
    {
        var thrown = new AggregateException(new InvalidOperationException("A bug."));

        var sentence = RefusalSentences.Of(thrown);

        Assert.Null(sentence);
    }

    [Fact]
    public void A_conflict_said_across_a_wire_keeps_its_sentence_and_the_fields_it_named()
    {
        var refused = new SaidConflict("The slot is taken.", [new FieldFailure("The slot is taken.", ["Slot"])]);

        var failure = Assert.Single(refused.Failures);

        Assert.Equal(("The slot is taken.", "The slot is taken.", "Slot"), (refused.Sentence, refused.Message, Assert.Single(failure.Fields)));
    }

    [Fact]
    public void A_forbidden_said_across_a_wire_keeps_its_sentence()
    {
        var refused = new SaidForbidden("Only the office may close it.");

        var failure = Assert.Single(refused.Failures);

        Assert.Equal(("Only the office may close it.", 0), (failure.Message, failure.Fields.Count));
    }

    [Fact]
    public void A_stale_save_is_a_conflict_that_says_what_the_newer_record_refuses()
    {
        Conflict refused = new Stale("Közben módosították. Már beadva.", [new FieldFailure("Már beadva.", ["FiledOn"])]);

        var failure = Assert.Single(refused.Failures);

        Assert.Equal(("Közben módosították. Már beadva.", "FiledOn"), (refused.Sentence, Assert.Single(failure.Fields)));
    }

    [Fact]
    public void A_record_in_use_says_each_different_reason_once_or_that_it_is_in_use()
    {
        var held = new InUse([new FieldFailure("An order holds it.", []), new FieldFailure("An order holds it.", ["Order"])]);
        var bare = new InUse([]);

        var sentences = (held.Sentence, bare.Sentence);

        Assert.Equal(("An order holds it.", "It is in use."), sentences);
    }

    [Fact]
    public void Rask_s_own_unprocessable_content_says_its_failures_or_that_the_request_failed_validation()
    {
        var named = new FieldsRefused([new FieldFailure("Required.", ["Name"]), new FieldFailure("Too long.", ["Code"])]);
        var bare = new FieldsRefused(Array.Empty<FieldFailure>());
        var said = new FieldsRefused("The file is not a CSV.");

        var sentences = (named.Sentence, bare.Sentence, said.Sentence);

        Assert.Equal(("Required. Too long.", "The request failed validation.", "The file is not a CSV."), sentences);
    }

    [Fact]
    public void A_missing_row_says_what_is_missing_and_keeps_what_was_looked_for_for_the_log()
    {
        var missing = new RowMissing("Nincs ilyen rendelés.") { Subject = "Order", Key = 42 };

        var failure = Assert.Single(missing.Failures);

        Assert.Equal(("Nincs ilyen rendelés.", "Order", 42), (failure.Message, missing.Subject, missing.Key));
    }

    [Fact]
    public void An_authorize_refusal_tells_the_person_nothing_of_the_server_and_the_log_what_was_required()
    {
        var refused = new NotAdmitted("Close requires the role admin, which the signed-in user does not hold.", isAuthenticated: true);

        Forbidden asForbidden = refused;

        Assert.Equal(
            ("You are not permitted to do this.", "Close requires the role admin, which the signed-in user does not hold.", true),
            (asForbidden.Sentence, asForbidden.Message, refused.IsAuthenticated));
    }

    private sealed class DockClosed : Conflict
    {
        public override string Sentence => "The dock is closed.";
    }

    private sealed class NoSuchDock : NotFound
    {
        public override string Sentence => "There is no such dock.";
    }

    private sealed class DockNumberTaken : UnprocessableContent
    {
        public override string Sentence => "The dock number is taken.";
    }

    private sealed class OnlyTheOffice : Forbidden
    {
        public override string Sentence => "Only the office may close it.";
    }
}
