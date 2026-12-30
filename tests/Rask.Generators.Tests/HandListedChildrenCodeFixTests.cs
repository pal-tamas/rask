using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>The RASK193 quick-fix: an aggregate's children held by hand become one HasMany&lt;X&gt;.</summary>
public class HandListedChildrenCodeFixTests
{
    private static string Source(string members) => $$"""
        using System;
        using System.Collections.Generic;
        using System.Linq;
        using Rask.Data;
        namespace Armory;
        public sealed class Shelf : Entity<Guid>
        {
            public int Calibre { get; private set; }
        }
        public sealed class Rack : Aggregate<Guid>
        {
            {{members}}
        }
        """;

    private static Task<string> Fix(string source) =>
        CodeFixHarness.ApplyAnalyzerFixAsync(
            new HandListedChildrenAnalyzer(), new HandListedChildrenCodeFixProvider(), "RASK193", source, "Rask.Data", "Rask.Wire");

    private static Task<bool> Offered(string source) =>
        CodeFixHarness.IsAnalyzerFixOfferedAsync(
            new HandListedChildrenAnalyzer(), new HandListedChildrenCodeFixProvider(), "RASK193", source, "Rask.Data", "Rask.Wire");

    [Fact]
    public async Task The_fix_turns_a_private_list_and_its_view_into_one_HasMany_and_its_uses_into_the_propertys()
    {
        var source = Source("""
            private readonly List<Shelf> _shelves = [];

            /// <summary>The shelves on the rack.</summary>
            public IReadOnlyList<Shelf> Shelves => _shelves;

            public void Hang(Shelf p) => _shelves.Add(p);
            public void HangAll(IEnumerable<Shelf> ps) => _shelves.AddRange(ps);
            public bool Take(Shelf p) => this._shelves.Remove(p);
            public int Small() => _shelves.RemoveAll(p => p.Calibre < 9);
            public void Empty() => _shelves.Clear();
            public int Heaviest() => _shelves.Count == 0 ? 0 : _shelves.Max(p => p.Calibre) + _shelves[0].Calibre;
            """);

        var fixed_ = await Fix(source);

        Assert.Contains("public sealed class Rack : Aggregate<Guid>", fixed_, StringComparison.Ordinal);
        Assert.Contains("/// <summary>The shelves on the rack.</summary>", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("= new();", fixed_, StringComparison.Ordinal);
        Assert.Contains("public HasMany<Shelf> Shelves { get; } = [];", fixed_, StringComparison.Ordinal);
        Assert.Contains("public void Hang(Shelf p) => Shelves.Add(p);", fixed_, StringComparison.Ordinal);
        Assert.Contains("public void HangAll(IEnumerable<Shelf> ps) => Shelves.Add(ps);", fixed_, StringComparison.Ordinal);
        Assert.Contains("public bool Take(Shelf p) => this.Shelves.Remove(p);", fixed_, StringComparison.Ordinal);
        Assert.Contains("Shelves.RemoveAll(p => p.Calibre < 9)", fixed_, StringComparison.Ordinal);
        Assert.Contains("Shelves.Clear()", fixed_, StringComparison.Ordinal);
        Assert.Contains("Shelves.Count == 0 ? 0 : Shelves.Max(p => p.Calibre) + Shelves[0].Calibre", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("_shelves", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_fix_turns_a_public_list_into_a_HasMany_and_its_AddRange_into_Add()
    {
        var source = Source("""
            public List<Shelf> Shelves { get; private set; } = [];
            public void HangAll(IEnumerable<Shelf> ps) => Shelves.AddRange(ps);
            """);

        var fixed_ = await Fix(source);

        Assert.Contains("public HasMany<Shelf> Shelves { get; } = [];", fixed_, StringComparison.Ordinal);
        Assert.Contains("=> Shelves.Add(ps);", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("List<Shelf>", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_fix_turns_a_public_IList_into_a_HasMany()
    {
        var source = Source("""
            public IList<Shelf> Shelves { get; } = [];
            public void Hang(Shelf p) => Shelves.Add(p);
            """);

        var fixed_ = await Fix(source);

        Assert.Contains("public HasMany<Shelf> Shelves { get; } = [];", fixed_, StringComparison.Ordinal);
        Assert.Contains("=> Shelves.Add(p);", fixed_, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("private readonly List<Shelf> _shelves = []; public IReadOnlyList<Shelf> Shelves => _shelves; public void First(Shelf p) => _shelves.Insert(0, p);")]
    [InlineData("private readonly List<Shelf> _shelves = []; public IReadOnlyList<Shelf> Shelves => _shelves; public void Swap(Shelf p) => _shelves[0] = p;")]
    [InlineData("private readonly List<Shelf> _shelves = []; public IReadOnlyList<Shelf> Shelves => _shelves; public void Keep(List<Shelf> into) => Keep(_shelves);")]
    [InlineData("private readonly List<Shelf> _shelves = []; public IReadOnlyList<Shelf> Shelves => _shelves; public int Drop() => _shelves.RemoveAll(IsSmall); private static bool IsSmall(Shelf p) => p.Calibre < 9;")]
    [InlineData("private List<Shelf> _shelves = []; public IReadOnlyList<Shelf> Shelves => _shelves; public void Reset() => _shelves = [];")]
    [InlineData("private readonly List<Shelf> _shelves = [new()]; public IReadOnlyList<Shelf> Shelves => _shelves;")]
    [InlineData("public List<Shelf> Shelves { get; private set; } = []; public void Reset() => Shelves = [];")]
    [InlineData("public HashSet<Shelf> Shelves { get; } = [];")]
    [InlineData("public ISet<Shelf> Shelves { get; } = new HashSet<Shelf>();")]
    public async Task The_fix_is_withheld_where_HasMany_would_not_do_what_the_list_did(string members)
    {
        var source = Source(members);

        var offered = await Offered(source);

        Assert.False(offered);
    }
}
