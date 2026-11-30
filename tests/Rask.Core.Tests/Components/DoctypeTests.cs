namespace Rask.Core.Tests.Components;

using static Rask.Core.Tests.Markup;

public partial class DoctypeTests
{
    [Fact]
    public void It_renders_the_doctype_declaration() => Assert.Equal("<!DOCTYPE html>", Doctype.ToHtml());
}
