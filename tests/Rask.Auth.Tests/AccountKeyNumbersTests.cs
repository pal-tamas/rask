using Rask.Data;

namespace Rask.Auth.Tests;

/// <summary>
///     A numbered account's key — an <see cref="int" />, a <see cref="long" />, or a typed id over either — and the
///     <see cref="Guid" /> Rask carries it as: the number in the last eight bytes, as a numbered tenant is.
/// </summary>
public sealed class AccountKeyNumbersTests
{
    private static readonly Guid NoNumber = Guid.CreateVersion7();

    [Fact]
    public void An_int_key_crosses_to_the_guid_holding_its_number_and_back()
    {
        var carried = CurrentKey.ToGuid(42);

        var key = AccountKey<int>.From(carried);

        Assert.Equal(carried, AccountKey<int>.Of(42));
        Assert.Equal(42, key);
        Assert.Equal(0, AccountKey<int>.New());
        Assert.True(AccountKey<int>.IsNumbered);
        Assert.True(AccountKey<int>.IsSupported);
        Assert.Equal(typeof(int), AccountKey<int>.NumberType);
    }

    [Fact]
    public void An_int_key_finds_no_account_in_a_guid_without_a_number_or_with_one_too_wide()
    {
        var tooWide = CurrentKey.ToGuid((long)int.MaxValue + 1);

        var keys = AccountKey<int>.KeysOf([NoNumber, tooWide, CurrentKey.ToGuid(7)]);

        Assert.Equal([7], keys);
        Assert.False(AccountKey<int>.TryFrom(NoNumber, out _));
        Assert.Throws<InvalidOperationException>(() => AccountKey<int>.From(tooWide));
    }

    [Fact]
    public void A_long_key_crosses_to_the_guid_holding_its_number_and_back()
    {
        var carried = CurrentKey.ToGuid(5_000_000_000L);

        var key = AccountKey<long>.From(carried);

        Assert.Equal(carried, AccountKey<long>.Of(5_000_000_000L));
        Assert.Equal(5_000_000_000L, key);
        Assert.Equal(0L, AccountKey<long>.New());
        Assert.Equal(typeof(long), AccountKey<long>.NumberType);
        Assert.False(AccountKey<long>.TryFrom(NoNumber, out _));
    }

    [Fact]
    public void A_typed_id_over_an_int_crosses_through_the_functions_it_was_named_with()
    {
        AccountKey<IntKey>.Numbered<int>(value => new IntKey(value), id => id.Value);

        var key = AccountKey<IntKey>.From(CurrentKey.ToGuid(9));

        Assert.Equal(new IntKey(9), key);
        Assert.Equal(CurrentKey.ToGuid(9), AccountKey<IntKey>.Of(new IntKey(9)));
        Assert.Equal(default, AccountKey<IntKey>.New());
        Assert.True(AccountKey<IntKey>.IsTyped);
        Assert.Equal(typeof(int), AccountKey<IntKey>.NumberType);
        Assert.False(AccountKey<IntKey>.TryFrom(NoNumber, out _));
        Assert.False(AccountKey<IntKey>.TryFrom(CurrentKey.ToGuid((long)int.MaxValue + 1), out _));
    }

    [Fact]
    public void A_typed_id_over_a_long_crosses_through_the_functions_it_was_named_with()
    {
        AccountKey<LongKey>.Numbered<long>(value => new LongKey(value), id => id.Value);

        var key = AccountKey<LongKey>.From(CurrentKey.ToGuid(5_000_000_000L));

        Assert.Equal(new LongKey(5_000_000_000L), key);
        Assert.Equal(CurrentKey.ToGuid(5_000_000_000L), AccountKey<LongKey>.Of(new LongKey(5_000_000_000L)));
        Assert.Equal(typeof(long), AccountKey<LongKey>.NumberType);
        Assert.Equal([new LongKey(3)], AccountKey<LongKey>.KeysOf([NoNumber, CurrentKey.ToGuid(3)]));
    }

    [Fact]
    public void A_key_that_is_no_number_guid_or_text_is_refused_with_the_ones_that_are()
    {
        var refused = Assert.Throws<NotSupportedException>(() => AccountKey<double>.Require(typeof(TestUser)));

        var number = Assert.Throws<InvalidOperationException>(() => AccountNumber.Of<int>(NoNumber));

        Assert.Contains("an int or a long", refused.Message, StringComparison.Ordinal);
        Assert.Contains(NoNumber.ToString(), number.Message, StringComparison.Ordinal);
        Assert.False(AccountKey<double>.IsNumbered);
    }

    [Fact]
    public void A_guid_account_names_itself_by_its_guid_and_reads_no_number_as_an_account()
    {
        var id = Guid.CreateVersion7();

        var text = AccountNumber.Text(id);

        Assert.Equal(id.ToString(), text);
        Assert.Equal(id, AccountNumber.Parse(text));
        Assert.Null(AccountNumber.Parse("42"));
        Assert.Null(AccountNumber.Parse(null));
        Assert.True(AccountNumber.Fits(CurrentKey.ToGuid(1), typeof(long)));
        Assert.False(AccountNumber.Fits(NoNumber, typeof(int)));
    }

    private readonly record struct IntKey(int Value);

    private readonly record struct LongKey(long Value);
}
