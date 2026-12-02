using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     .NET 11's async DataAnnotations in a real browser over the real socket: an <c>AsyncValidationAttribute</c> on the
///     model, nothing declared on the form. Leaving the field reads "checking" while the lookup is out and then shows
///     what it found; a lookup that throws is "could not be completed" and the form is not saved; a value changed while
///     the lookup is out shows only the latest answer. One journey, walked at a desktop and then at a phone width.
/// </summary>
/// <remarks>
///     The lookup is held by the test (<see cref="EmailLookup" />), so "while it is out" is a state the test chose, not
///     a race against a timer on a loaded machine. The messages' words for a Hungarian and an English reader, from the
///     app's own resources and from .NET's, are Rask.Core.Tests' <c>ValidationMessageLocalizationTests</c>.
/// </remarks>
public sealed class AsyncAttributeTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task An_email_is_looked_up_when_the_reader_leaves_it_and_only_its_latest_answer_is_told()
    {
        var lookup = new EmailLookup();
        await using var session = await HookSession.OpenAsync<SignUpPage>(
            playwright, new() { ViewportSize = new() { Width = 1280, Height = 800 } },
            services: s => s.AddSingleton(lookup), journey: nameof(AsyncAttributeTests));
        var page = session.Page;

        foreach (var width in new[] { 1280, 390 })
        {
            await session.StepAsync($"at {width} a taken email reads as checking, then is told under the field, and a free one is saved", async () =>
            {
                await page.SetViewportSizeAsync(width, 800);
                await AfreshAsync(page, lookup);

                await page.FillAsync("#email", "ada@rask.sh");
                await page.Locator("#email").BlurAsync();
                await Expect(page.Locator("#checking")).ToHaveTextAsync("checking");
                lookup.Answer("ada@rask.sh", taken: true);
                await Expect(page.Locator("#email-error")).ToHaveTextAsync("ada@rask.sh is already registered.");
                await Expect(page.Locator("#checking")).ToHaveCountAsync(0);
                await page.FillAsync("#email", "new@rask.sh");
                await page.Locator("#email").BlurAsync();
                lookup.Answer("new@rask.sh", taken: false);
                await Expect(page.Locator("#email-error")).ToHaveCountAsync(0);
                lookup.AnswerEveryOtherWith(taken: false);
                await page.ClickAsync("#save");

                await Expect(page.Locator("#saved")).ToHaveTextAsync("saved=new@rask.sh");
                Assert.Equal(["ada@rask.sh", "new@rask.sh"], lookup.Asked.Distinct());
            });

            await session.StepAsync($"at {width} a lookup that throws is told as not completed and the form is not saved", async () =>
            {
                await AfreshAsync(page, lookup);

                await page.FillAsync("#email", "down@rask.sh");
                await page.Locator("#email").BlurAsync();
                lookup.Fail("down@rask.sh");
                await Expect(page.Locator("#email-error")).ToHaveTextAsync("Validation could not be completed.");
                lookup.FailEveryOther();
                await page.ClickAsync("#save");

                await Expect(page.Locator("#email-error")).ToHaveTextAsync("Validation could not be completed.");
                await Expect(page.Locator("#saved")).ToHaveTextAsync("saved=");
            });

            await session.StepAsync($"at {width} a value changed while the lookup is out ends on the latest value's answer", async () =>
            {
                await AfreshAsync(page, lookup);

                await page.FillAsync("#email", "ada@rask.sh");
                await page.Locator("#email").BlurAsync();
                await Expect(page.Locator("#checking")).ToHaveTextAsync("checking");
                await page.FillAsync("#email", "new@rask.sh");
                await page.Locator("#email").BlurAsync();
                lookup.Answer("new@rask.sh", taken: false);
                lookup.Answer("ada@rask.sh", taken: true);
                await Expect(page.Locator("#checking")).ToHaveCountAsync(0);

                await Expect(page.Locator("#email-error")).ToHaveCountAsync(0);
                await Expect(page.Locator("#model")).ToHaveTextAsync("email=new@rask.sh");
            });
        }
    }

    // An empty form on a page of its own, over a directory that has answered nothing yet.
    private static async Task AfreshAsync(IPage page, EmailLookup lookup)
    {
        lookup.Forget();
        await page.ReloadAsync();
        await Expect(page.Locator("#saved")).ToHaveTextAsync("saved=");
    }
}

// The app's directory of users, held by the test: each address waits until the test answers for it.
public sealed class EmailLookup
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, TaskCompletionSource<bool>> _answers = new(StringComparer.Ordinal);
    private Func<string, Task<bool>>? _everyOther;

    public List<string> Asked { get; } = [];

    public Task<bool> IsTaken(string email, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            Asked.Add(email);
            return _everyOther?.Invoke(email) ?? Pending(email).Task;
        }
    }

    public void Answer(string email, bool taken)
    {
        lock (_gate)
        {
            Pending(email).TrySetResult(taken);
        }
    }

    public void Fail(string email)
    {
        lock (_gate)
        {
            Pending(email).TrySetException(new TimeoutException("The user directory did not answer."));
        }
    }

    public void AnswerEveryOtherWith(bool taken)
    {
        lock (_gate)
        {
            _everyOther = _ => Task.FromResult(taken);
        }
    }

    public void FailEveryOther()
    {
        lock (_gate)
        {
            _everyOther = _ => Task.FromException<bool>(new TimeoutException("The user directory did not answer."));
        }
    }

    /// <summary>Forgets every answer and every address asked: the next page starts over.</summary>
    public void Forget()
    {
        lock (_gate)
        {
            _answers.Clear();
            _everyOther = null;
            Asked.Clear();
        }
    }

    // One answer per address, made the first time either side asks for it.
    private TaskCompletionSource<bool> Pending(string email)
    {
        if (!_answers.TryGetValue(email, out var answer))
        {
            answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _answers[email] = answer;
        }

        return answer;
    }
}

[AttributeUsage(AttributeTargets.Property)]
public sealed class UniqueEmailAttribute() : AsyncValidationAttribute("{0} is already registered.")
{
    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext) =>
        throw new NotSupportedException("Looked up asynchronously.");

    protected override async Task<ValidationResult?> IsValidAsync(
        object? value, ValidationContext validationContext, CancellationToken cancellationToken)
    {
        var lookup = (EmailLookup)validationContext.GetService(typeof(EmailLookup))!;
        return await lookup.IsTaken((string)value!, cancellationToken)
            ? new ValidationResult(FormatErrorMessage((string)value!), [validationContext.MemberName!])
            : ValidationResult.Success;
    }
}

public sealed class SignUp
{
    [Required]
    [EmailAddress]
    [UniqueEmail]
    [Display(Name = "E-mail")]
    public string Email { get; set; } = "";
}

/// <summary>An email checked when the reader leaves it, with the indicator and the message beside it.</summary>
public sealed partial class SignUpPage : Component
{
    private readonly SignUp _signUp = new();
    private string _saved = "";

    protected override Component? HeadAssets => Markup.Title["async attribute"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
    [
        P.Id("saved")[$"saved={_saved}"],
        P.Id("model")[$"email={_signUp.Email}"],
        Form.Model(_signUp).OnSubmit(s => _saved = s.Email)[
            Input.Bind(() => _signUp.Email).Id("email").Blur(),
            Validation.Indicator.Template(() => Span.Id("checking")["checking"]).For(() => _signUp.Email),
            Validation.Message.Template(messages => P.Id("email-error")[messages[0]]).For(() => _signUp.Email),
            Button.Type(ButtonType.Submit).Id("save")["save"]
        ]
    ];
}
