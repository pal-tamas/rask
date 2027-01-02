using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     A value object put where the value it holds is taken is an error of the compiler's; the quick-fix reads the value, whatever
///     the value object calls it, and never a password's or a secret's.
/// </summary>
public class HeldValueCodeFixTests
{
    private static readonly string[] Ids = ["CS0029", "CS0266", "CS1503"];

    [Theory]
    // A member of a request, for each base.
    [InlineData("Take(new() { Name = name });", "Take(new() { Name = name.Value });")]
    [InlineData("Take(new() { Price = price });", "Take(new() { Price = price.Value });")]
    [InlineData("Take(new() { Pieces = pieces });", "Take(new() { Pieces = pieces.Value });")]
    [InlineData("Take(new() { DueOn = dueOn });", "Take(new() { DueOn = dueOn.Value });")]
    [InlineData("Take(new() { PaidAt = paidAt });", "Take(new() { PaidAt = paidAt.Utc.UtcDateTime });")]
    [InlineData("Take(new() { SeenAt = paidAt });", "Take(new() { SeenAt = paidAt.Utc });")]
    [InlineData("Take(new() { PaidAt = Moment.Now });", "Take(new() { PaidAt = Moment.Now.Utc.UtcDateTime });")]
    [InlineData("Take(new() { Package = package });", "Take(new() { Package = package.Kind });")]
    [InlineData("Take(new() { Total = pieces });", "Take(new() { Total = pieces.Value });")]
    // An optional one, where the member may be empty.
    [InlineData("Take(new() { Name = other });", "Take(new() { Name = other?.Value });")]
    [InlineData("Take(new() { Discount = noPrice });", "Take(new() { Discount = noPrice?.Value });")]
    [InlineData("Take(new() { PaidAt = noMoment });", "Take(new() { PaidAt = noMoment?.Utc.UtcDateTime });")]
    // Known not to be null where it is read.
    [InlineData("if (noPrice is not null) Take(new() { Price = noPrice });", "if (noPrice is not null) Take(new() { Price = noPrice.Value });")]
    // Read off a member, a call, an expression that needs brackets, a branch, an arm.
    [InlineData("Take(new() { Name = held.Name });", "Take(new() { Name = held.Name.Value });")]
    [InlineData("Take(new() { Name = held.Named() });", "Take(new() { Name = held.Named().Value });")]
    [InlineData("Take(new() { Name = other ?? name });", "Take(new() { Name = (other ?? name).Value });")]
    [InlineData("Take(new() { Name = yes ? name : \"x\" });", "Take(new() { Name = yes ? name.Value : \"x\" });")]
    [InlineData("Take(new() { Name = yes switch { true => name, _ => \"x\" } });", "Take(new() { Name = yes switch { true => name.Value, _ => \"x\" } });")]
    [InlineData("Take(new() { Name = (name) });", "Take(new() { Name = (name.Value) });")]
    // A member set later, a row, a collection's item, an argument by place, by name and of params, a local.
    [InlineData("request.Name = name;", "request.Name = name.Value;")]
    [InlineData("Take(new() { Rows = [new() { Name = name }] });", "Take(new() { Rows = [new() { Name = name.Value }] });")]
    [InlineData("Take(new() { Tags = [name] });", "Take(new() { Tags = [name.Value] });")]
    [InlineData("Take(new() { Tags = new() { name } });", "Take(new() { Tags = new() { name.Value } });")]
    [InlineData("request.Tags.Add(name);", "request.Tags.Add(name.Value);")]
    [InlineData("Send(1, name);", "Send(1, name.Value);")]
    [InlineData("Send(text: name, id: 1);", "Send(text: name.Value, id: 1);")]
    [InlineData("Join(\"a\", name);", "Join(\"a\", name.Value);")]
    [InlineData("string text = name;", "string text = name.Value;")]
    // What is written around it stays.
    [InlineData("Take(new() { Name = /* its */ name /* own */ });", "Take(new() { Name = /* its */ name.Value /* own */ });")]
    public async Task The_value_it_holds_is_read(string written, string expected)
    {
        var source = Source(written);

        var fixed_ = await CodeFixHarness.ApplyCompilerFixForAnyAsync(new HeldValueCodeFixProvider(), Ids, source);

        Assert.Equal(Source(expected), fixed_);
    }

    [Theory]
    // A password and a secret are read by whoever writes it, never by a quick-fix.
    [InlineData("Take(new() { Name = password });")]
    [InlineData("Send(1, password);")]
    [InlineData("Take(new() { Name = apiKey });")]
    // An optional number where one must be given; a value of another kind; one of several values; no value object at all.
    [InlineData("Take(new() { Price = noPrice });")]
    [InlineData("Take(new() { Price = name });")]
    [InlineData("Take(new() { Name = price });")]
    [InlineData("Take(new() { Name = stay });")]
    [InlineData("Take(new() { Name = 3 });")]
    public async Task Nothing_is_offered_where_the_value_is_masked_or_does_not_go(string written)
    {
        var offered = await CodeFixHarness.IsCompilerFixOfferedForAnyAsync(new HeldValueCodeFixProvider(), Ids, Source(written));

        Assert.False(offered);
    }

    [Fact]
    public async Task Fix_all_reads_every_one_of_the_document()
    {
        var source = Source("Take(new() { Name = name, Price = price, PaidAt = noMoment, Rows = [new() { Name = other }] });");

        var fixed_ = await CodeFixHarness.ApplyCompilerFixAllAsync(new HeldValueCodeFixProvider(), "CS0029", source);

        Assert.Equal(Source("Take(new() { Name = name.Value, Price = price.Value, PaidAt = noMoment?.Utc.UtcDateTime, Rows = [new() { Name = other?.Value }] });"), fixed_);
    }

    private static string Source(string body) => $$"""
        #nullable enable
        using System;
        using System.Collections.Generic;
        using Rask.Values;
        namespace Shop;

        public enum Package { Box, Tube }

        public sealed record ProductName(string Value) : Text(Value, MaxLength: 200);
        public sealed record Price(decimal Value) : Number(Value, Min: 0);
        public sealed record Pieces(int Value) : Integer(Value, Min: 0);
        public sealed record DueOn(DateOnly Value) : Day(Value);
        public sealed record PaidAt(DateTime Value) : Moment(Value);
        public sealed record PackageKind(Package Kind) : Value;
        public sealed record Stay(string From, string To) : Value;
        public sealed record SignInPassword(string Value) : Password(Value);
        public sealed record ApiKey(string Value) : Secret;

        public sealed class Held { public ProductName Name { get; } = new("Tea"); public ProductName Named() => Name; }

        public sealed class CreateRequest
        {
            public string? Name { get; set; }
            public decimal Price { get; set; }
            public decimal? Discount { get; set; }
            public int Pieces { get; set; }
            public long Total { get; set; }
            public DateOnly DueOn { get; set; }
            public DateTime? PaidAt { get; set; }
            public DateTimeOffset SeenAt { get; set; }
            public Package Package { get; set; }
            public List<string> Tags { get; set; } = [];
            public List<Row> Rows { get; set; } = [];
            public sealed class Row { public string? Name { get; set; } }
        }

        public static class Page
        {
            private static void Take(CreateRequest request) { }
            private static void Send(int id, string text) { }
            private static void Join(params string[] texts) { }

            public static void Run(ProductName name, ProductName? other, Price price, Price? noPrice, Pieces pieces, DueOn dueOn, PaidAt paidAt, PaidAt? noMoment,
                PackageKind package, Stay stay, SignInPassword password, ApiKey apiKey, Held held, CreateRequest request, bool yes)
            {
                {{body}}
            }
        }
        """;
}
