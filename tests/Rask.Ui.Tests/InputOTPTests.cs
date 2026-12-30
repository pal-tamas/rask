using Rask.Testing;

namespace UiTests;

public sealed class Entry
{
    public string Code { get; set; } = "";
}

public sealed partial class InputOTPTests : ComponentTest
{
    private const string Held = "input[type=\"hidden\"]";

    private readonly Entry _entry = new();

    // What rask-otp.ts writes into the one field once a character is typed.
    private static Task Type(Rendered page, string code) => page.On(Held).Raise("change", "{\"value\":\"" + code + "\"}");

    [Fact]
    public async Task A_code_typed_into_its_cells_is_written_to_the_member()
    {
        var page = Render(() => Ui.InputOTP.Bind(() => _entry.Code).MaxLength(4).Digits);

        await Type(page, "1234");

        Assert.Equal("1234", _entry.Code);
        Assert.Equal(4, page.FindAll("[data-slot=\"input-otp-slot\"]").Count);
        Assert.Equal("", page.Find("[data-slot=\"input-otp\"]").Attribute("data-rask-otp"));
    }

    [Fact]
    public void Cells_are_numbered_through_their_groups_and_Tab_reaches_the_first_empty_one()
    {
        _entry.Code = "12";

        var page = Render(() => Ui.InputOTP.Bind(() => _entry.Code)[Ui.InputOTPGroup[Ui.InputOTPSlot, Ui.InputOTPSlot], Ui.InputOTPSeparator, Ui.InputOTPGroup[Ui.InputOTPSlot, Ui.InputOTPSlot]]);

        var cells = page.FindAll("[data-slot=\"input-otp-slot\"]");
        Assert.Equal("Character 3 of 4", cells[2].Attribute("aria-label"));
        Assert.Equal(["-1", "-1", "0", "-1"], cells.Select(static c => c.Attribute("tabindex")));
        Assert.Equal("one-time-code", cells[0].Attribute("autocomplete"));
    }

    [Fact]
    public async Task The_whole_code_is_said_once_its_last_character_is_there()
    {
        List<string> whole = [];
        var page = Render(() => Ui.InputOTP.Value(_entry.Code).OnChange(typed => _entry.Code = typed).OnComplete(whole.Add).MaxLength(3));

        await Type(page, "12");
        await Type(page, "123");

        Assert.Equal(["123"], whole);
        Assert.Equal("123", _entry.Code);
    }

    [Fact]
    public void A_field_names_the_group_and_marks_its_cells()
    {
        var page = Render(() => Ui.Field[Ui.FieldLabel["Code"], Ui.InputOTP.Bind(() => _entry.Code)]);

        var group = page.Find("[data-slot=\"input-otp\"]");

        Assert.Equal(page.Find("label").Attribute("id"), group.Attribute("aria-labelledby"));
        Assert.Equal(page.Find("label").Attribute("for"), page.FindAll("[data-slot=\"input-otp-slot\"]")[0].Attribute("id"));
    }
}
