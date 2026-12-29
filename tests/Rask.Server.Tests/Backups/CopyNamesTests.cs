using Rask.Backups;

namespace Rask.Server.Tests.Backups;

/// <summary>Every throwaway database is named so that nothing can mistake the app's own for one — and nothing drops the app's own.</summary>
public sealed class CopyNamesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 9, 15, 42, TimeSpan.Zero);

    [Fact]
    public void A_copy_is_named_after_the_database_its_purpose_and_the_second()
    {
        var name = CopyNames.For("tracker", "rehearsal", Now);

        Assert.Equal("tracker_rehearsal_20261203091542", name);
        Assert.True(CopyNames.IsCopyOf("tracker", name));
    }

    [Theory]
    [InlineData("tracker")]
    [InlineData("tracker_app")]
    [InlineData("tracker_rehearsal_")]
    [InlineData("tracker_rehearsal_2026120309154")]
    [InlineData("trackers_rehearsal_20261203091542")]
    [InlineData("tracker_rehearsal_20261203091542]; DROP DATABASE [tracker")]
    public void Anything_but_a_copy_of_the_database_is_refused(string name)
    {
        var refused = Assert.Throws<InvalidOperationException>(() => CopyNames.Ensure("tracker", name));

        Assert.Contains("refused", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_purpose_that_is_not_a_copys_is_refused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => CopyNames.For("tracker", "prod", Now));
    }

    [Theory]
    [InlineData("tracker_app", true)]
    [InlineData("Shop2", true)]
    [InlineData("tracker]app", false)]
    [InlineData("tracker app", false)]
    [InlineData("2tracker", false)]
    public void Only_a_plain_name_is_written_into_sql(string name, bool plain)
    {
        Assert.Equal(plain, CopyNames.IsPlain(name));
    }
}
