using Microsoft.Playwright;
using Rask.Wasm.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Wasm.E2E.Tests;

/// <summary>
///     A WASM app's validation messages from its own resources, the .NET 11 way: <c>AddLocalization()</c> and
///     <c>AddValidation(o =&gt; o.LocalizerProvider = …)</c> in Program.cs, <c>Messages/ValidationMessages.hu.resx</c>
///     beside it. A Hungarian reader reads the app's sentence with the field's display name looked up in the same
///     resources; an English reader reads .NET's own. The Server's half is <c>AsyncAttributeTests</c> in
///     <c>Rask.Server.E2E.Tests</c>.
/// </summary>
/// <remarks>
///     Only a browser proves the resources reach the reader: the Hungarian satellite assembly has to be published,
///     downloaded and found by the resource manager inside the WebAssembly runtime. One journey per reader's language,
///     each a context of its own (the language is the context's); the viewport plays no part in which words are found.
/// </remarks>
public sealed class ValidationMessagesJourneyTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    // The first WASM boot downloads and starts the runtime.
    private static readonly LocatorAssertionsToHaveTextOptions Boot = new() { Timeout = 60_000 };
    private static readonly LocatorAssertionsToHaveTextOptions Settled = new() { Timeout = 15_000 };

    [Theory]
    [InlineData("hu-HU", "A(z) E-mail-cím megadása kötelező.")]
    [InlineData("en-US", "The E-mail field is required.")]
    public async Task A_hungarian_reader_reads_the_apps_own_resources_and_an_english_one_reads_dotnets_words(string locale, string message)
    {
        await using var host = await SignInHost.StartAsync();
        await using var journey = await Journey.StartAsync(
            playwright.Browser, "wasm", $"{nameof(ValidationMessagesJourneyTests)}-{locale}", new() { Locale = locale });
        var page = journey.Page;

        await journey.StepAsync("the sign-up form boots", async () =>
        {
            await page.GotoAsync(host.BaseUrl + "/signup");
            await Expect(page.Locator("#save")).ToHaveTextAsync("save", Boot);
        });

        await journey.StepAsync("a save with no e-mail is refused in the reader's language", async () =>
        {
            await page.ClickAsync("#save");
            await Expect(page.Locator("#email-error")).ToHaveTextAsync(message, Settled);
        });
    }
}
