using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace Rask.Core.Tests.Messaging;

/// <summary>A question from code, handed to the page with its own words, and what each answer becomes. The dialog itself is <c>KitQuestionTests</c>'.</summary>
public sealed class ConfirmTests
{
    [Fact]
    public async Task A_question_alone_leaves_every_word_to_the_apps_dialog()
    {
        var page = new Page(true);
        await using var services = page.Services();
        using var work = Ambient.Enter(services);

        var yes = await Confirm.Ask("Save it anyway?");

        Assert.True(yes);
        Assert.Equal(["Save it anyway?", null, null, null, null], page.Asked);
    }

    [Fact]
    public async Task The_words_and_the_tone_are_the_questions_own_in_any_order()
    {
        var page = new Page(false);
        await using var services = page.Services();
        using var work = Ambient.Enter(services);

        var yes = await Confirm.Primary().Yes("Igen").Heading("Km").No("Nem").Ask("Rögzíti a km-t?");

        Assert.False(yes);
        Assert.Equal(["Rögzíti a km-t?", "Km", "Nem", "Igen", "primary"], page.Asked);
    }

    [Fact]
    public async Task A_required_question_ends_the_work_on_any_answer_but_yes()
    {
        await using var services = new Page(false).Services();
        using var work = Ambient.Enter(services);

        var asked = () => Confirm.Heading("Km").Require("Save it anyway?");

        await Assert.ThrowsAsync<OperationCanceledException>(asked);
    }

    [Fact]
    public async Task A_page_with_no_dialog_says_what_to_place()
    {
        await using var services = new Page(null).Services();
        using var work = Ambient.Enter(services);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Confirm.Ask("Save it anyway?"));

        Assert.Contains("rask-confirm-dialog", error.Message, StringComparison.Ordinal);
    }

    // The runtime's side: what it was asked, and one answer.
    private sealed class Page(bool? answer) : IJSRuntime
    {
        public object?[]? Asked { get; private set; }

        public ServiceProvider Services() => new ServiceCollection().AddSingleton<IJSRuntime>(this).BuildServiceProvider();

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => InvokeAsync<TValue>(identifier, CancellationToken.None, args);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
        {
            Assert.Equal("__raskConfirm.ask", identifier);
            Asked = args;
            return ValueTask.FromResult((TValue)(object?)answer!);
        }
    }
}
