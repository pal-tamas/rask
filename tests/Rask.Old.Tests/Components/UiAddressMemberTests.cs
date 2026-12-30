using Rask.Core;
using Rask.Core.Routing;
using Rendered = Rask.Testing.Rendered;

namespace Rask.OldTests.Components;

using static Rask.Markup;

/// <summary>Pickers over members of the page's address, on their own and in a form with a submit.</summary>
[Route("/ui-address-tests/crates")]
public sealed partial class AddressCratesPage : Component
{
    [QueryParam] public string? Driver { get; set; }

    [QueryParam] public string? Wood { get; set; }

    [QueryParam] public bool Dry { get; set; }

    [QueryParam] public string? Yard { get; set; }

    /// <inheritdoc />
    protected override Component? Render() => Main[
        Ui.Select.Bind(() => Driver).Label("Driver")[Ui.SelectOption.Value("ada")["Ada Lovelace"]],
        Ui.RadioGroup.Bind(() => Wood).Label("Wood")[Ui.Radio.Value("oak").Label("Oak"), Ui.Radio.Value("ash").Label("Ash")],
        Ui.Switch.Bind(() => Dry).Label("Dry"),
        Ui.Form.Model(this).OnSubmit(static _ => Task.CompletedTask)[_ => [
            Ui.Select.Bind(() => Yard).Label("Yard")[Ui.SelectOption.Value("north")["North"]],
            Ui.Button.Submit["Apply"]
        ]]
    ];
}

/// <summary>A control over a <c>[QueryParam]</c> member moves the address as it is used; in a form with a submit, the submit does.</summary>
public sealed class UiAddressMemberTests
{
    private readonly Rendered _page = Rendered.Visit("/ui-address-tests/crates");

    [Fact]
    public async Task A_pick_moves_the_address()
    {
        await _page.Pick("Ada Lovelace").From("Driver");

        _page.IsAt("/ui-address-tests/crates?driver=ada");
    }

    [Fact]
    public async Task A_radio_and_a_switch_move_the_address()
    {
        await _page.On("[value=\"ash\"]").Change("ash");
        await _page.Check("Dry");

        _page.IsAt("/ui-address-tests/crates?wood=ash&dry=true");
    }

    [Fact]
    public async Task In_a_form_with_a_submit_the_submit_moves_it()
    {
        await _page.Pick("North").From("Yard");
        await _page.Check("Dry");
        _page.IsAt("/ui-address-tests/crates?dry=true");

        await _page.Click("Apply");

        _page.IsAt("/ui-address-tests/crates?dry=true&yard=north");
    }
}
