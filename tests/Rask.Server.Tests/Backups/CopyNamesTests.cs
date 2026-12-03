using Rask.Backups;

namespace Rask.Server.Tests.Backups;

/// <summary>Every throwaway database is named so that nothing can mistake the app's own for one — and nothing drops the app's own.</summary>
public sealed class CopyNamesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 9, 15, 42, TimeSpan.Zero);

    [Fact]
    public void A_copy_is_named_after_the_database_its_purpose_and_the_second()
    {
        var name = CopyNames.For("ta", "rehearsal", Now);

        Assert.Equal("ta_rehearsal_20261203091542", name);
        Assert.True(CopyNames.IsCopyOf("ta", name));
    }

    [Theory]
    [InlineData("ta")]
    [InlineData("ta_app")]
    [InlineData("ta_rehearsal_")]
    [InlineData("ta_rehearsal_2026120309154")]
    [InlineData("tax_rehearsal_20261203091542")]
    [InlineData("ta_rehearsal_20261203091542]; DROP DATABASE [ta")]
    public void Anything_but_a_copy_of_the_database_is_refused(string name)
    {
        var refused = Assert.Throws<InvalidOperationException>(() => CopyNames.Ensure("ta", name));

        Assert.Contains("refused", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_purpose_that_is_not_a_copys_is_refused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => CopyNames.For("ta", "prod", Now));
    }

    [Theory]
    [InlineData("ta_app", true)]
    [InlineData("Shop2", true)]
    [InlineData("ta]app", false)]
    [InlineData("ta app", false)]
    [InlineData("2ta", false)]
    public void Only_a_plain_name_is_written_into_sql(string name, bool plain)
    {
        Assert.Equal(plain, CopyNames.IsPlain(name));
    }
}
