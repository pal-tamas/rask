using System.ComponentModel.DataAnnotations;
using Rask.Core.Forms;
using Rask.Testing;

namespace UiTests;

/// <summary>
///     What a browser never sends and a hand-written event does: a write to a control that is drawn disabled, to a member that is not the reader's to
///     change, and a value no row, radio or day on the page offered. The handler is the page's to keep, so nothing of it is written.
/// </summary>
/// <remarks>Each control is attacked as it is open too: an attack that wrote nothing there would prove nothing.</remarks>
public sealed partial class ForgedWritesTests : MarkupTest
{
    public enum Size
    {
        Small,
        Large,
    }

    /// <summary>What the controls write.</summary>
    public sealed class Parcel
    {
        public string Name { get; set; } = "";

        public string Note { get; set; } = "";

        public string Town { get; set; } = "";

        public List<string> Towns { get; set; } = [];

        public Size? Size { get; set; }

        public bool Agreed { get; set; }

        public int Weight { get; set; }

        public DateOnly? Day { get; set; }

        public string Code { get; set; } = "";

        internal string All => $"{Name}|{Note}|{Town}|{string.Join(',', Towns)}|{Size}|{Agreed}|{Weight}|{Day:yyyy-MM-dd}|{Code}";
    }

    /// <summary>The same, every member of it shown and not the reader's to change.</summary>
    public sealed class Kept
    {
        [Editable(false)] public string Name { get; set; } = "";

        [Editable(false)] public string Note { get; set; } = "";

        [Editable(false)] public string Town { get; set; } = "";

        [Editable(false)] public List<string> Towns { get; set; } = [];

        [Editable(false)] public Size? Size { get; set; }

        [Editable(false)] public bool Agreed { get; set; }

        [Editable(false)] public int Weight { get; set; }

        [Editable(false)] public DateOnly? Day { get; set; }

        [Editable(false)] public string Code { get; set; } = "";

        internal string All => $"{Name}|{Note}|{Town}|{string.Join(',', Towns)}|{Size}|{Agreed}|{Weight}|{Day:yyyy-MM-dd}|{Code}";
    }

    private static readonly string[] Offered = ["Oslo", "Porto"];

    // The control over a parcel that is open or kept, drawn disabled or not, and what is sent to it by hand.
    private static readonly Dictionary<string, (Func<Parcel, Kept?, bool, Component> Drawn, string Sent)> Controls = new(StringComparer.Ordinal)
    {
        ["input"] = ((p, k, off) => k is null ? Ui.Input.Bind(() => p.Name).Disabled(off) : Ui.Input.Bind(() => k.Name), "Mallory"),
        ["textarea"] = ((p, k, off) => k is null ? Ui.Textarea.Bind(() => p.Note).Disabled(off) : Ui.Textarea.Bind(() => k.Note), "Mallory"),
        ["native select"] = ((p, k, off) => k is null ? Ui.NativeSelect.Bind(() => p.Town).Disabled(off)[Towns()] : Ui.NativeSelect.Bind(() => k.Town)[Towns()], "Porto"),
        ["select"] = ((p, k, off) => k is null ? Ui.Select.Bind(() => p.Town).Items(Offered).Disabled(off) : Ui.Select.Bind(() => k.Town).Items(Offered), "Porto"),
        ["select of several"] = ((p, k, off) => k is null ? Ui.Select.Bind(() => p.Towns).Items(Offered).Disabled(off) : Ui.Select.Bind(() => k.Towns).Items(Offered), "Porto"),
        ["combobox"] = ((p, k, off) => k is null ? Ui.Combobox.Bind(() => p.Town).Items(Offered).Disabled(off) : Ui.Combobox.Bind(() => k.Town).Items(Offered), "Porto"),
        ["combobox of several"] = ((p, k, off) => k is null ? Ui.Combobox.Bind(() => p.Towns).Items(Offered).Disabled(off) : Ui.Combobox.Bind(() => k.Towns).Items(Offered), "Porto"),
        ["radio group"] = ((p, k, off) => k is null ? Ui.RadioGroup.Bind(() => p.Town).Disabled(off)[Radios()] : Ui.RadioGroup.Bind(() => k.Town)[Radios()], "Porto"),
        ["toggle group"] = ((p, k, off) => k is null ? Ui.ToggleGroup.Bind(() => p.Size).Disabled(off) : Ui.ToggleGroup.Bind(() => k.Size), "Large"),
        ["checkbox"] = ((p, k, off) => k is null ? Ui.Checkbox.Bind(() => p.Agreed).Disabled(off) : Ui.Checkbox.Bind(() => k.Agreed), "true"),
        ["switch"] = ((p, k, off) => k is null ? Ui.Switch.Bind(() => p.Agreed).Disabled(off) : Ui.Switch.Bind(() => k.Agreed), "true"),
        ["toggle"] = ((p, k, off) => k is null ? Ui.Toggle.Bind(() => p.Agreed).Disabled(off)["Agreed"] : Ui.Toggle.Bind(() => k.Agreed)["Agreed"], "true"),
        ["slider"] = ((p, k, off) => k is null ? Ui.Slider.Bind(() => p.Weight).Disabled(off) : Ui.Slider.Bind(() => k.Weight), "80"),
        ["calendar"] = ((p, k, off) => k is null ? Ui.Calendar.Bind(() => p.Day).Month(March).Disabled(off) : Ui.Calendar.Bind(() => k.Day).Month(March), "2026-03-05"),
        ["code"] = ((p, k, off) => k is null ? Ui.InputOTP.Bind(() => p.Code).MaxLength(4).Disabled(off) : Ui.InputOTP.Bind(() => k.Code).MaxLength(4), "4321"),
    };

    private static DateOnly March => new(2026, 3, 1);

    public static TheoryData<string> Names() => [.. Controls.Keys];

    private static IEnumerable<Component> Towns() => Offered.Select(static town => Ui.NativeSelectOption.Key(town).Value(town)[town]);

    private static IEnumerable<Component> Radios() => Offered.Select(static town => Ui.RadioGroupItem.Key(town).Value(town));

    [Theory]
    [MemberData(nameof(Names))]
    public async Task A_disabled_control_and_one_over_a_kept_member_take_no_write_sent_by_hand(string control)
    {
        var (drawn, sent) = Controls[control];
        var (open, shut, kept) = (new Parcel(), new Parcel(), new Kept());

        var written = false;
        await Attack(Render(() => drawn(open, null, false)), sent, () => written |= open.All != new Parcel().All);
        await Attack(Render(() => drawn(shut, null, true)), sent);
        await Attack(Render(() => drawn(new Parcel(), kept, false)), sent);

        Assert.True(written);
        Assert.Equal(new Parcel().All, shut.All);
        Assert.Equal(new Parcel().All, kept.All);
    }

    [Theory]
    [InlineData("native select")]
    [InlineData("select")]
    [InlineData("select of several")]
    [InlineData("combobox")]
    [InlineData("combobox of several")]
    [InlineData("radio group")]
    [InlineData("toggle group")]
    public async Task A_value_the_page_never_offered_is_not_written(string control)
    {
        var parcel = new Parcel();

        await Attack(Render(() => Controls[control].Drawn(parcel, null, false)), "Atlantis", clicks: false);

        Assert.Equal(new Parcel().All, parcel.All);
    }

    [Theory]
    [InlineData("2026-03-02")]
    [InlineData("2026-03-20")]
    [InlineData("2026-03-09")]
    public async Task A_day_out_of_bounds_or_unavailable_is_not_written(string day)
    {
        var parcel = new Parcel();
        var page = Render(() => Ui.Calendar.Bind(() => parcel.Day).Month(March).Min(new DateOnly(2026, 3, 4)).Max(new DateOnly(2026, 3, 14)).Unavailable([new DateOnly(2026, 3, 9)]));

        await Attack(page, day, clicks: false);

        Assert.Null(parcel.Day);
    }

    // Every handler a page of this size can have, with every event a control hears: what somebody tries who has only the wire.
    private static async Task Attack(Rendered page, string value, Action? after = null, bool clicks = true)
    {
        string[] payloads =
        [
            "{\"type\":\"change\",\"value\":\"" + value + "\"}",
            "{\"type\":\"input\",\"value\":\"" + value + "\"}",
            "{\"type\":\"change\",\"values\":[\"" + value + "\"]}",
            "{\"type\":\"change\",\"checked\":true,\"value\":\"" + value + "\"}",
        ];
        for (var id = 0; id < 60; id++)
        {
            foreach (var payload in clicks ? payloads.Append("{\"type\":\"click\"}") : payloads)
            {
                try
                {
                    await page.TryInvoke("h" + id.ToString(System.Globalization.CultureInfo.InvariantCulture), payload);
                }
                catch (Exception e) when (e is InvalidOperationException or System.Text.Json.JsonException or FormatException)
                {
                    // Not an event this handler can read: nobody's write.
                }

                after?.Invoke();
            }
        }
    }
}
