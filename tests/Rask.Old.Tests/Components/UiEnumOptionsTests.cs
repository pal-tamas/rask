using System.ComponentModel.DataAnnotations;
using Rendered = Rask.Testing.Rendered;

namespace Rask.OldTests.Components;

/// <summary>
///     A select or a radio group bound to an enum and given no options offers the enum's members, each shown as its
///     <c>[Display(Name)]</c> in its <c>[Display(Order)]</c> — the list the generator writes for the enum, no reflection.
/// </summary>
public class UiEnumOptionsTests
{
    // Who holds an account: its members shown in Hungarian, the second one offered first. Internal, not private:
    // the generator writes the list from a file of its own, which must name the enum.
    internal enum AccountOwnerKind
    {
        [Display(Name = "Kérelmező", Order = 2)]
        Kerelmezo,

        [Display(Name = "Képviselő", Order = 1)]
        Kepviselo,

        Meghatalmazott,
    }

    private sealed class Account
    {
        public AccountOwnerKind Owner { get; set; } = AccountOwnerKind.Kerelmezo;

        public AccountOwnerKind? Maybe { get; set; }
    }

    [Fact]
    public void A_select_of_an_enum_offers_its_members_by_their_display_names_in_their_display_order()
    {
        var account = new Account();

        var html = Rendered.Render(() => Ui.Select.Bind(() => account.Owner)).Html.AsText();

        var representative = html.IndexOf(">Képviselő<", StringComparison.Ordinal);
        var applicant = html.IndexOf(">Kérelmező<", StringComparison.Ordinal);
        var authorised = html.IndexOf(">Meghatalmazott<", StringComparison.Ordinal);
        Assert.True(representative >= 0 && representative < applicant && applicant < authorised, html);
        Assert.Contains("selected value=\"Kerelmezo\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_select_of_a_nullable_enum_offers_an_empty_option_first()
    {
        var account = new Account();

        var html = Rendered.Render(() => Ui.Select.Bind(() => account.Maybe)).Html.AsText();

        var empty = html.IndexOf("value=\"\"></option>", StringComparison.Ordinal);
        Assert.True(empty >= 0 && empty < html.IndexOf(">Képviselő<", StringComparison.Ordinal), html);
    }

    [Fact]
    public void Options_written_as_children_are_offered_instead_of_the_members()
    {
        var account = new Account();

        var html = Rendered.Render(() => Ui.Select.Bind(() => account.Owner)[
            Ui.SelectOption.Value(AccountOwnerKind.Kerelmezo)["Applicant"]
        ]).Html.AsText();

        Assert.Contains(">Applicant<", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Képviselő", html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_radio_group_of_an_enum_draws_a_radio_a_member_by_its_display_name_in_its_display_order()
    {
        var account = new Account();

        var html = Rendered.Render(() => Ui.RadioGroup.Bind(() => account.Owner).Label("Owner")).Html.AsText();

        var representative = html.IndexOf("Képviselő", StringComparison.Ordinal);
        var applicant = html.IndexOf("Kérelmező", StringComparison.Ordinal);
        Assert.True(representative >= 0 && representative < applicant, html);
        Assert.Contains("value=\"Kerelmezo\" checked", html, StringComparison.Ordinal);
        Assert.Contains("Meghatalmazott", html, StringComparison.Ordinal);
    }
}
