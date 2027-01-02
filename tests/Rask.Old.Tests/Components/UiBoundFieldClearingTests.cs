using Rask.Core;
using Rask.Core.Forms;
using Rask.Core.Routing;
using Rendered = Rask.Testing.Rendered;

namespace Rask.OldTests.Components;

using static Rask.Markup;

/// <summary>A form over a model whose Nick may be cleared, registered as a generated operation form registers it.</summary>
[Route("/ui-bound-field/clearing")]
public sealed partial class BoundFieldClearingPage : Component
{
    private readonly ClearingInput _input = new();

    static BoundFieldClearingPage() =>
        RaskValidation.RegisterClearing(typeof(ClearingInput), static property => property == "Nick" ? "NickCleared" : null);

    /// <summary>The input the page is over.</summary>
    public ClearingInput Input => _input;

    /// <inheritdoc />
    protected override Component? Render() =>
        Form.Model(_input)[
            Ui.Field.Bind(() => _input.Nick),
            Ui.Field.Bind(() => _input.Name)
        ];

    /// <summary>A nickname that may be cleared, and a name that may not.</summary>
    public sealed class ClearingInput
    {
        /// <summary>The nickname; empty keeps the stored one.</summary>
        public string? Nick { get; set; }

        /// <summary>Whether the nickname is to be cleared.</summary>
        public bool NickCleared { get; set; }

        /// <summary>The name.</summary>
        public string? Name { get; set; }
    }
}

/// <summary>
///     A form over a stored secret, as a generated operation form is: the key's field never holds it, says whether one is
///     stored, and a nullable one may be cleared on save; the password may not.
/// </summary>
[Route("/ui-bound-field/stored-secret")]
public sealed partial class StoredSecretPage : Component
{
    private readonly SecretInput _input = new() { ApiKeyStored = true };

    static StoredSecretPage() => SecretInput.Register();

    /// <summary>The input the page is over: what a save would be given.</summary>
    public SecretInput Input => _input;

    /// <inheritdoc />
    protected override Component? Render() =>
        Form.Model(_input)[
            Ui.Input.Bind(() => _input.ApiKey).Type(InputType.Password).Id("key"),
            Ui.Input.Bind(() => _input.Password).Type(InputType.Password).Id("password")
        ];
}

/// <summary>The same form with no key stored: nothing to clear.</summary>
[Route("/ui-bound-field/no-secret")]
public sealed partial class NoSecretPage : Component
{
    private readonly SecretInput _input = new();

    static NoSecretPage() => SecretInput.Register();

    /// <inheritdoc />
    protected override Component? Render() =>
        Form.Model(_input)[
            Ui.Input.Bind(() => _input.ApiKey).Type(InputType.Password).Id("key"),
            Ui.Input.Bind(() => _input.Password).Type(InputType.Password).Id("password")
        ];
}

/// <summary>A key that may be cleared, and a password that may only be replaced.</summary>
public sealed class SecretInput
{
    /// <summary>A key typed in; empty keeps the stored one.</summary>
    public string? ApiKey { get; set; }

    /// <summary>Whether the key is to be cleared on save.</summary>
    public bool ApiKeyCleared { get; set; }

    /// <summary>Whether a key is stored.</summary>
    public bool ApiKeyStored { get; init; }

    /// <summary>A password typed in; empty keeps the stored one.</summary>
    public string? Password { get; set; }

    internal static void Register() =>
        RaskValidation.RegisterClearing(typeof(SecretInput), static property => property == "ApiKey" ? "ApiKeyCleared" : null);
}

/// <summary>F-09: a field whose stored value may be taken away gets Flux's ×, bound to the model's own flag.</summary>
public sealed partial class UiBoundFieldClearingTests
{
    [Fact]
    public void A_field_that_may_be_cleared_has_a_clear_in_it_and_one_that_may_not_has_none()
    {
        var page = Rendered.Visit("/ui-bound-field/clearing");

        var clears = page.FindAll("input[type=\"checkbox\"]");

        Assert.Single(clears);
        Assert.Contains("Clear", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_stored_nullable_secret_shows_its_x_inside_the_box_and_a_password_shows_none()
    {
        var page = Rendered.Visit("/ui-bound-field/stored-secret");

        var marks = page.FindAll("[data-ui-stored-clear]");

        Assert.Single(marks);
        Assert.Single(page.FindAll("[data-ui-input] [data-ui-stored-clear]"));
        Assert.Single(page.FindAll("input[type=\"checkbox\"]"));
        Assert.Empty(page.FindAll("[data-ui-stored-cleared]"));
    }

    [Fact]
    public void Nothing_stored_shows_no_x()
    {
        var page = Rendered.Visit("/ui-bound-field/no-secret");

        var marks = page.FindAll("[data-ui-stored-clear]");

        Assert.Empty(marks);
        Assert.Empty(page.FindAll("input[type=\"checkbox\"]"));
    }

    [Fact]
    public async Task Clicking_the_x_marks_the_key_cleared_on_save_and_undo_keeps_it()
    {
        var page = Rendered.Visit("/ui-bound-field/stored-secret");

        await page.On("#key-clear").Change("true");
        var note = page.TextOf("[data-ui-stored-cleared]");
        var locked = page.Find("#key").Attribute("disabled");
        var x = page.FindAll("[data-ui-stored-clear]");
        await page.On("#key-clear").Change("false");

        Assert.Contains("Cleared on save", note, StringComparison.Ordinal);
        Assert.Contains("Undo", note, StringComparison.Ordinal);
        Assert.NotNull(locked);
        Assert.Empty(x);
        Assert.Empty(page.FindAll("[data-ui-stored-cleared]"));
        Assert.Single(page.FindAll("[data-ui-stored-clear]"));
    }

    [Fact]
    public void A_secret_field_starts_empty_and_writes_no_value_into_the_page()
    {
        var page = Rendered.Visit("/ui-bound-field/stored-secret");

        var key = page.Find("#key");

        Assert.Equal("password", key.Attribute("type"));
        Assert.True(string.IsNullOrEmpty(key.Attribute("value")));
    }

    [Fact]
    public async Task Save_clears_the_key_after_the_x_and_keeps_it_after_the_undo()
    {
        var page = Rendered.Render(new StoredSecretPage());

        await page.On("#key-clear").Change("true");
        var clearedThen = page.Instance.Input.ApiKeyCleared;
        await page.On("#key-clear").Change("false");

        Assert.True(clearedThen);
        Assert.False(page.Instance.Input.ApiKeyCleared);
        Assert.Null(page.Instance.Input.ApiKey);
    }

    [Fact]
    public void Save_keeps_the_key_when_nothing_was_done_to_the_field()
    {
        var page = Rendered.Render(new StoredSecretPage());

        Assert.False(page.Instance.Input.ApiKeyCleared);
        Assert.Null(page.Instance.Input.ApiKey);
        Assert.Empty(page.FindAll("[data-ui-stored-cleared]"));
    }

    [Fact]
    public async Task A_key_typed_in_is_what_a_save_sets_and_it_is_not_marked_cleared()
    {
        var page = Rendered.Render(new StoredSecretPage());

        await page.On("#key").Change("new-key-1");

        Assert.Equal("new-key-1", page.Instance.Input.ApiKey);
        Assert.False(page.Instance.Input.ApiKeyCleared);
    }

    [Fact]
    public async Task The_cleared_key_leaves_the_password_field_alone()
    {
        var page = Rendered.Render(new StoredSecretPage());

        await page.On("#key-clear").Change("true");

        Assert.Empty(page.FindAll("#password-clear"));
        Assert.Null(page.Find("#password").Attribute("disabled"));
    }
}
