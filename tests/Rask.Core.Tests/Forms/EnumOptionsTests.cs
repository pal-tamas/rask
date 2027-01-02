using System.ComponentModel.DataAnnotations;
using Rask.Core.Forms;

namespace Rask.Core.Tests.Forms;

/// <summary>What an enum's members are called where nothing registered them: by their [Display], else by their names in words.</summary>
public sealed class EnumOptionsTests
{
    private enum Stage
    {
        InProgress,

        [Display(Name = "Waiting for payment", Order = 1)]
        AwaitsPayment,

        VIN,
    }

    private enum Told
    {
        [Display(Name = nameof(Texts.Ready), ResourceType = typeof(Texts))]
        Ready,
    }

    public static class Texts
    {
        public static string Ready { get; set; } = "Ready";
    }

    [Fact]
    public void A_member_is_called_by_its_Display_or_by_its_name_in_words()
    {
        var options = EnumOptions.Of(typeof(Stage?));

        Assert.Equal(["Waiting for payment", "In progress", "VIN"], options.Select(option => option.Label));
        Assert.Equal(Stage.AwaitsPayment, options[0].Value);
    }

    [Fact]
    public void A_name_from_resources_is_read_each_time_for_it_may_be_another_language_by_then()
    {
        Texts.Ready = "Ready";
        var english = EnumOptions.Of(typeof(Told))[0].Label;
        Texts.Ready = "Kész";

        Assert.Equal(("Ready", "Kész"), (english, EnumOptions.Of(typeof(Told))[0].Label));
    }
}
