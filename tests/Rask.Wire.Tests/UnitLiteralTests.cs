namespace Rask.Wire.Tests;

// The unit literals live in Rask.Wire so a front-end or battery app has them too: a length says its CSS unit, a size its
// bytes, a duration its TimeSpan — for an int, a long and a double alike.
public sealed class UnitLiteralTests
{
    [Fact]
    public void An_int_length_writes_its_css_unit()
    {
        string[] written = [$"{12.Px}", $"{12.Rem}", $"{12.Em}", $"{12.Ch}", $"{12.Vw}", $"{12.Vh}", $"{12.Dvw}", $"{12.Dvh}", $"{12.Percent}"];

        Assert.Equal(["12px", "12rem", "12em", "12ch", "12vw", "12vh", "12dvw", "12dvh", "12%"], written);
    }

    [Fact]
    public void A_double_length_writes_its_css_unit_in_the_invariant_culture()
    {
        string[] written = [$"{1.5.Px}", $"{1.5.Rem}", $"{1.5.Em}", $"{1.5.Ch}", $"{1.5.Vw}", $"{1.5.Vh}", $"{1.5.Dvw}", $"{1.5.Dvh}", $"{1.5.Percent}"];

        Assert.Equal(["1.5px", "1.5rem", "1.5em", "1.5ch", "1.5vw", "1.5vh", "1.5dvw", "1.5dvh", "1.5%"], written);
    }

    [Fact]
    public void A_size_counts_bytes_in_powers_of_1024()
    {
        long[] sizes = [3.Bytes, 3.Byte, 3.Kilobytes, 1.Kilobyte, 3.Megabytes, 1.Megabyte, 3.Gigabytes, 1.Gigabyte,
            3L.Bytes, 3L.Kilobytes, 3L.Megabytes, 3L.Gigabytes];

        Assert.Equal([3, 3, 3072, 1024, 3 * 1024 * 1024, 1024 * 1024, 3L * 1024 * 1024 * 1024, 1024L * 1024 * 1024,
            3, 3072, 3 * 1024 * 1024, 3L * 1024 * 1024 * 1024], sizes);
    }

    [Fact]
    public void A_size_too_big_for_a_long_overflows_rather_than_wrapping()
    {
        var huge = long.MaxValue / 2;

        var overflowed = Record.Exception(() => huge.Gigabytes);

        Assert.IsType<OverflowException>(overflowed);
    }

    [Fact]
    public void A_double_duration_keeps_its_fraction()
    {
        TimeSpan[] spans = [0.5.Milliseconds, 1.5.Seconds, 2.5.Minutes, 1.5.Hours, 0.5.Days, 1.5.Weeks];

        Assert.Equal(
            [TimeSpan.FromMilliseconds(0.5), TimeSpan.FromSeconds(1.5), TimeSpan.FromSeconds(150), TimeSpan.FromMinutes(90),
                TimeSpan.FromHours(12), TimeSpan.FromDays(10.5)],
            spans);
    }

    [Fact]
    public void An_int_duration_reads_in_both_numbers()
    {
        TimeSpan[] spans = [1.Millisecond, 2.Milliseconds, 1.Second, 2.Seconds, 1.Minute, 2.Minutes, 1.Hour, 2.Hours, 1.Day, 2.Days, 1.Week, 2.Weeks];

        Assert.Equal(
            [TimeSpan.FromMilliseconds(1), TimeSpan.FromMilliseconds(2), TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2),
                TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(2), TimeSpan.FromHours(1), TimeSpan.FromHours(2),
                TimeSpan.FromDays(1), TimeSpan.FromDays(2), TimeSpan.FromDays(7), TimeSpan.FromDays(14)],
            spans);
    }
}
