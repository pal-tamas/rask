
namespace Rask.Core.Tests.Live;

// Regression guard for the date-input value desync (E2E:
// Validation_ValidatableObject_AttributeAndInterfaceErrors_SurfaceTogether).
//
// Symptom: after the user filled #v11-arrival and blurred, the input flipped back
// to the model default. A re-render the server computed BEFORE the change reached
// it landed afterwards; the shared morph (rask-morph.ts) treats a change-only
// input's rendered value as canonical and set the stale value back. The focus
// guard didn't help — a change commits on blur, so focus had already moved on.
//
// Fix: raskNotePendingValue records the committed value on dispatch;
// raskShouldSuppressValue suppresses any server value that doesn't match it until
// the server echoes it back (frames arrive in send order, so the stale frame
// precedes the echo), then releases so server-canonical values win again.
//
// This exercises the production rask-morph.ts in-process on Jint with a stub
// DOM. Pairs with the E2E coverage on the Server host.
public sealed class MorphValueGuardTests
{
    [Fact]
    public void A_stale_render_does_not_clobber_the_committed_value_then_releases_on_echo()
    {
        var root = ScriptFixture.Run("MorphValueGuardFixture");

        // The stale re-render (carrying the model default) must NOT overwrite the
        // value the user just committed. This is the assertion that fails pre-fix.
        Assert.Equal("2019-12-31", root.GetProperty("afterStale").GetString());

        // The server's echo of the committed value confirms and clears the guard;
        // the value is unchanged.
        Assert.Equal("2019-12-31", root.GetProperty("afterEcho").GetString());

        // A genuine later server-driven change wins — the guard released after the
        // echo, so the framework didn't permanently pin the user's value.
        Assert.Equal("2030-01-01", root.GetProperty("afterLater").GetString());

        // A server CORRECTION (clear a non-nullable int → model snaps to 0) differs
        // from both the user's input and the pre-edit value, so it's authoritative
        // and must apply. Recording the PRE-EDIT value (not the user's) is what keeps
        // this from being suppressed — guards the Binding_NonNullableInt_Clear E2E.
        Assert.Equal("0", root.GetProperty("afterCorrection").GetString());
    }

    [Fact]
    public void What_waits_for_the_next_action_is_kept_over_a_render_that_carries_another_value_until_it_was_sent()
    {
        var root = ScriptFixture.Run("MorphValueGuardFixture");

        var (whileUnsent, rendered, onceSent) =
            (root.GetProperty("whileUnsent").GetString(), root.GetProperty("renderedMeanwhile").GetString(), root.GetProperty("onceSent").GetString());

        Assert.Equal(("Typed", "Theirs", ""), (whileUnsent, rendered, onceSent));
    }
}
