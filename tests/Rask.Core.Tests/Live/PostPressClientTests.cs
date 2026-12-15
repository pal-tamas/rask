using System.Text.Json;

namespace Rask.Core.Tests.Live;

/// <summary>
///     A press that POSTs — <c>data-rask-post</c>, the frame's sign-out: asked first when it says so, then posted as a
///     plain form the browser submits, carrying the page's proof in a <c>rask-page</c> field.
/// </summary>
/// <remarks>
///     Drives the production <c>rask-post.ts</c> and <c>rask-confirm.ts</c> in-process on Jint (<c>PostPressFixture.ts</c>).
///     One press signing out in a real browser is <c>FrameSignOutTests</c> in <c>Rask.Server.E2E.Tests</c>.
/// </remarks>
public sealed class PostPressClientTests
{
    private static JsonElement Run() => ScriptFixture.Run("PostPressFixture");

    [Fact]
    public void A_press_that_asks_nothing_posts_at_once_and_takes_the_press()
    {
        var root = Run();

        var now = root.GetProperty("plainNow").GetString();
        var prevented = root.GetProperty("plainPrevented").GetBoolean();
        var asked = root.GetProperty("askedOfPlain").GetInt32();

        Assert.Equal("https://app.test/kilepes", now);
        Assert.True(prevented);
        Assert.Equal(0, asked);
    }

    [Fact]
    public void A_press_said_no_to_posts_nothing()
    {
        var root = Run();

        var now = root.GetProperty("refusedNow").ValueKind;
        var later = root.GetProperty("refusedLater").GetArrayLength();
        var asked = root.GetProperty("askedWhenRefused").EnumerateArray().Select(e => e.GetString()).ToArray();

        Assert.Equal(JsonValueKind.Null, now);
        Assert.Equal(0, later);
        Assert.Equal(["Sign out?"], asked);
    }

    [Fact]
    public void A_press_said_yes_to_posts_once_by_the_press_made_again()
    {
        var root = Run();

        var now = root.GetProperty("acceptedNow").ValueKind;
        var later = root.GetProperty("acceptedLater").EnumerateArray().Select(e => e.GetString()).ToArray();
        var asked = root.GetProperty("askedWhenAccepted").EnumerateArray().Select(e => e.GetString()).ToArray();

        Assert.Equal(JsonValueKind.Null, now);
        Assert.Equal(["https://app.test/kilepes"], later);
        Assert.Equal(["Sign out?"], asked);
    }

    [Fact]
    public void A_press_never_posts_the_proof_to_another_origin_and_a_disabled_one_is_left_alone()
    {
        var root = Run();

        var elsewhere = root.GetProperty("elsewhereNow").ValueKind;
        var disabled = root.GetProperty("disabledNow").ValueKind;
        var disabledPrevented = root.GetProperty("disabledPrevented").GetBoolean();

        Assert.Equal(JsonValueKind.Null, elsewhere);
        Assert.Equal(JsonValueKind.Null, disabled);
        Assert.False(disabledPrevented);
    }

    [Fact]
    public void The_post_is_a_hidden_form_with_the_page_proof_that_the_browser_submits()
    {
        var root = Run();

        var form = (Tag: root.GetProperty("formTag").GetString(), Method: root.GetProperty("formMethod").GetString(),
            Action: root.GetProperty("formAction").GetString(), Hidden: root.GetProperty("formHidden").GetBoolean(),
            Submitted: root.GetProperty("formSubmitted").GetInt32(), Fields: root.GetProperty("fieldsInForm").GetInt32());
        var field = (Type: root.GetProperty("fieldType").GetString(), Name: root.GetProperty("fieldName").GetString(),
            Value: root.GetProperty("fieldValue").GetString());
        var withoutCookie = root.GetProperty("valueWithoutCookie").GetString();

        Assert.Equal(("form", "post", "https://app.test/kilepes", true, 1, 1), form);
        Assert.Equal(("hidden", "rask-page", "proof-123"), field);
        Assert.Equal("", withoutCookie);
    }
}
