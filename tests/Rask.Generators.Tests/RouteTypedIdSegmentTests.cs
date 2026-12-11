using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Rask.Generators.Tests;

/// <summary>
///     A typed id is what its segment must be — <c>{Id}</c> over a <c>DriverId</c>, with no constraint — and the
///     generated route takes the typed id, a typed id declared here or compiled into a referenced library alike.
/// </summary>
public class RouteTypedIdSegmentTests
{
    private const string Page = """
                                [Route("/drivers/{Id}")]
                                public sealed partial class DriverPage : Component
                                {
                                    public required DriverId Id { get; init; }
                                    public override Component? Render() => this;
                                }
                                """;

    [Theory]
    [InlineData("System.Guid")]
    [InlineData("int")]
    [InlineData("long")]
    public void A_typed_id_fills_its_segment_and_the_route_takes_the_typed_id(string value)
    {
        var src = $$"""
                    using Rask.Core;
                    using Rask.Core.Routing;
                    namespace Demo;
                    public readonly partial record struct DriverId({{value}} Value);
                    {{Page}}
                    """;

        var run = GeneratorDriverFixture.RunRoutes(src);

        Assert.DoesNotContain(run.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
        Assert.Contains("public static global::Rask.Core.Routing.RouteUrl DriverPage(global::Demo.DriverId Id)",
            run.GeneratedSource("Routes.g.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_typed_id_from_a_referenced_assembly_fills_its_segment()
    {
        var library = ReferencedTypedId();

        var run = GeneratorDriverFixture.RunRoutes($$"""
                                                     using Lib;
                                                     using Rask.Core;
                                                     using Rask.Core.Routing;
                                                     namespace Demo;
                                                     {{Page}}
                                                     """, [library]);

        Assert.DoesNotContain(run.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
        Assert.Contains("DriverPage(global::Lib.DriverId Id)", run.GeneratedSource("Routes.g.cs"), StringComparison.Ordinal);
    }

    // The typed id as TypedIdGenerator completes it, compiled into a library: read from metadata, with no declaration.
    private static MetadataReference ReferencedTypedId()
    {
        var tree = CSharpSyntaxTree.ParseText("""
                                              using System;
                                              namespace Lib;
                                              public readonly record struct DriverId(Guid Value) : ISpanParsable<DriverId>
                                              {
                                                  public static DriverId Parse(string s, IFormatProvider? provider) => new(Guid.Parse(s, provider));
                                                  public static bool TryParse(string? s, IFormatProvider? provider, out DriverId result)
                                                  {
                                                      var parsed = Guid.TryParse(s, provider, out var value);
                                                      result = new(value);
                                                      return parsed;
                                                  }
                                                  public static DriverId Parse(ReadOnlySpan<char> s, IFormatProvider? provider) => new(Guid.Parse(s, provider));
                                                  public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out DriverId result)
                                                  {
                                                      var parsed = Guid.TryParse(s, provider, out var value);
                                                      result = new(value);
                                                      return parsed;
                                                  }
                                              }
                                              """, new CSharpParseOptions(LanguageVersion.Latest));
        var compilation = CSharpCompilation.Create(
            "Lib", [tree], GeneratorDriverFixture.BuildReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        using var stream = new MemoryStream();
        var emit = compilation.Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(emit.Success, string.Join("\n", emit.Diagnostics));
        return MetadataReference.CreateFromImage(stream.ToArray());
    }
}
