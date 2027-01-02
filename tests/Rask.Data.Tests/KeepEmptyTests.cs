using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

/// <summary>A text kept empty (<c>KeepEmpty</c>) is marked on its column, and only a text column can be.</summary>
public sealed class KeepEmptyTests
{
    [Fact]
    public void KeepEmpty_marks_a_text_column_and_refuses_one_that_is_not_text()
    {
        var builder = new ModelBuilder();
        var plain = builder.Entity<Plain>();

        plain.KeepEmpty(p => p.Name);
        var refused = Assert.Throws<InvalidOperationException>(() => plain.KeepEmpty(p => p.Count));

        Assert.True((bool)plain.Metadata.FindProperty(nameof(Plain.Name))!.FindAnnotation("Rask:KeepEmpty")!.Value!);
        Assert.Contains("'Plain.Count' is stored as a Int32", refused.Message, StringComparison.Ordinal);
    }

    private sealed class Plain
    {
        public int Id { get; set; }

        public string? Name { get; set; }

        public int Count { get; set; }
    }
}
