using Rask.Backups;

namespace Rask.Server.Tests.Backups;

/// <summary>The name every backup carries holds whose it is, what it holds and when — read back without opening it.</summary>
public sealed class BackupNameTests
{
    private static readonly DateTimeOffset Taken = new(2026, 12, 3, 9, 15, 42, 500, TimeSpan.Zero);

    [Fact]
    public void A_log_backup_is_named_after_its_database_kind_and_second_in_utc()
    {
        var name = BackupName.At("shop", BackupKind.Log, Taken, label: null, "trn", gzipped: true);

        Assert.Equal("shop_log_20261203T091542Z.trn.gz", name.File);
        Assert.Equal("shop_log_20261203T091542Z.trn", name.ServerFile);
        Assert.Equal("shop/2026/12/shop_log_20261203T091542Z.trn.gz", name.Path);
    }

    [Fact]
    public void A_label_goes_after_the_stamp()
    {
        var name = BackupName.At("shop", BackupKind.Copy, Taken, "pre-deploy", "bak", gzipped: false);

        Assert.Equal("shop_copy_20261203T091542Z_pre-deploy.bak", name.File);
    }

    [Fact]
    public void A_name_parses_back_to_what_it_was_made_from_even_with_underscores_in_the_database()
    {
        var made = BackupName.At("tracker_app", BackupKind.Full, Taken, "pre-deploy", "bak", gzipped: true);

        var parsed = BackupName.Parse("tracker_app/2026/12/" + made.File);

        Assert.Equal(made, parsed);
    }

    [Fact]
    public void A_time_given_in_another_zone_is_named_in_utc()
    {
        var budapest = new DateTimeOffset(2026, 12, 3, 10, 15, 42, TimeSpan.FromHours(1));

        var name = BackupName.At("shop", BackupKind.Full, budapest, null, "bak", gzipped: false);

        Assert.Equal("shop_full_20261203T091542Z.bak", name.File);
    }

    [Theory]
    [InlineData("shop.bak")]
    [InlineData("shop_full_20261203T091542Z.bak.part")]
    [InlineData("shop_full_20261203T091542Z.bak.restore")]
    [InlineData("shop_weekly_20261203T091542Z.bak")]
    [InlineData(".rask-backups-shop.json")]
    public void A_file_that_is_no_backup_of_rasks_parses_to_nothing(string file)
    {
        var parsed = BackupName.Parse(file);

        Assert.Null(parsed);
    }

    [Fact]
    public void A_label_that_could_break_a_name_is_refused()
    {
        var refused = Assert.Throws<ArgumentException>(() => BackupName.At("shop", BackupKind.Copy, Taken, "../x", "bak", false));

        Assert.Contains("lower-case letters", refused.Message, StringComparison.Ordinal);
    }
}
