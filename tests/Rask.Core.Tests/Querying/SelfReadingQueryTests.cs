#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories
namespace Rask.Core.Tests.Querying;

using static Rask.Markup;

/// <summary>A query whose own rows are among the values it is known by is an error that names it: the stack it would fill ends the process, and every page with it.</summary>
public sealed class SelfReadingQueryTests
{
    static SelfReadingQueryTests()
    {
        // What the generator writes for a query that reads another one's rows.
        QuerySites.Add(typeof(Circle), "First", 0, null, static c => [((Circle)c).Second.Data]);
        QuerySites.Add(typeof(Circle), "Second", 0, null, static c => [((Circle)c).First.Data]);
        QuerySites.Add(typeof(Row), "First", 0, null, static c => [((Row)c).Second.Data]);
        QuerySites.Add(typeof(Row), "Second", 0, null, static _ => [1]);
    }

    [Fact]
    public void Two_queries_that_read_each_other_are_refused_by_name()
    {
        var refused = Assert.Throws<InvalidOperationException>(() => new Circle().First);

        Assert.StartsWith("The query Circle.First reads its own rows", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void And_refused_again_when_they_are_asked_again()
    {
        var circle = new Circle();
        Assert.Throws<InvalidOperationException>(() => circle.First);

        Assert.Throws<InvalidOperationException>(() => circle.Second);
    }

    [Fact]
    public void One_that_reads_another_ones_rows_is_read()
    {
        var page = Rendered.Render(new Row());

        page.Shows("2 of 1");
    }

    private sealed class Circle : Component
    {
        public Query<int> First => Query(() => Task.FromResult(Second.Data));

        public Query<int> Second => Query(() => Task.FromResult(First.Data));

        protected override Component? Render() => null;
    }

    private sealed class Row : Component
    {
        public Query<int> First => Query(() => Task.FromResult(Second.Data + 1));

        public Query<int> Second => Query(() => Task.FromResult(1));

        protected override Component? Render() => P[$"{First.Data} of {Second.Data}"];
    }
}
