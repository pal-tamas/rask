using Microsoft.CodeAnalysis;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     The server-only classification the readiness rules and the browser build share: a type of a server-only assembly, an app
///     type that reaches one through what it is made of, an app service, or a type the browser compiles as written.
/// </summary>
public class ServerOnlySymbolsTests
{
    private const string Source = """
        namespace Fleet
        {
            using System.Collections.Generic;
            using Microsoft.EntityFrameworkCore;
            using Microsoft.EntityFrameworkCore.Metadata.Builders;
            using Rask.Data;

            public sealed class FleetDb(DbContextOptions<FleetDb> options) : DbContext(options);

            public sealed class Exports(IDbContextFactory<FleetDb> contexts);

            public sealed class Talk
            {
                private readonly System.Net.Sockets.TcpClient _client = new();
            }

            public sealed class Lanes(Talk talk);

            public sealed class Sockets
            {
                public List<System.Net.Sockets.Socket> Open { get; } = [];
            }

            public sealed class Board
            {
                public int Count() => 0;
            }

            public interface IRows
            {
                int Count { get; }
            }

            public sealed record Row(int Id, string Name);

            public sealed partial class Driver : Aggregate<int>
            {
                public static void Configure(EntityTypeBuilder<Driver> builder) { }
            }
        }
        """;

    private static (ServerOnlySymbols Symbols, Compilation Compilation) Classify()
    {
        var compilation = ModelStateAnalyzerHarness.Compile(Source);
        return (new ServerOnlySymbols(compilation), compilation);
    }

    [Theory]
    [InlineData("Fleet.FleetDb", nameof(SymbolReach.ServerOnly))]
    [InlineData("Fleet.Exports", nameof(SymbolReach.ServerOnly))]
    [InlineData("Fleet.Talk", nameof(SymbolReach.ServerOnly))]
    [InlineData("Fleet.Lanes", nameof(SymbolReach.ServerOnly))]
    [InlineData("Fleet.Sockets", nameof(SymbolReach.ServerOnly))]
    [InlineData("Fleet.Board", nameof(SymbolReach.Service))]
    [InlineData("Fleet.IRows", nameof(SymbolReach.Service))]
    [InlineData("Fleet.Row", nameof(SymbolReach.Browser))]
    [InlineData("Fleet.Driver", nameof(SymbolReach.Browser))]
    [InlineData("Microsoft.EntityFrameworkCore.DbContext", nameof(SymbolReach.ServerOnly))]
    [InlineData("System.Net.Sockets.TcpClient", nameof(SymbolReach.ServerOnly))]
    [InlineData("System.String", nameof(SymbolReach.Browser))]
    public void A_type_is_server_only_a_service_or_compiled_for_the_browser(string type, string expected)
    {
        var (symbols, compilation) = Classify();

        var reach = symbols.Classify(compilation.GetTypeByMetadataName(type));

        Assert.Equal(expected, reach.ToString());
    }

    [Theory]
    [InlineData("Microsoft.EntityFrameworkCore", true)]
    [InlineData("Microsoft.EntityFrameworkCore.Relational", true)]
    [InlineData("Microsoft.Data.SqlClient", true)]
    [InlineData("UglyToad.PdfPig", true)]
    [InlineData("ClosedXML", true)]
    [InlineData("Rask.Server", true)]
    [InlineData("Rask.SQLite", true)]
    [InlineData("Rask.SQLite.Browser", false)]
    [InlineData("Rask.Data", false)]
    [InlineData("Rask.Xlsx", false)]
    [InlineData("System.Net.Http", false)]
    public void An_assembly_is_server_only_when_the_list_names_it(string assembly, bool serverOnly)
    {
        var listed = ServerOnlySymbols.IsServerOnlyAssembly(assembly);

        Assert.Equal(serverOnly, listed);
    }

    [Fact]
    public void A_DbContext_its_factory_and_the_service_container_are_known_by_name()
    {
        var (_, compilation) = Classify();

        var db = compilation.GetTypeByMetadataName("Fleet.FleetDb");
        var factory = compilation.GetTypeByMetadataName("Microsoft.EntityFrameworkCore.IDbContextFactory`1")!.Construct(db!);
        var provider = compilation.GetTypeByMetadataName("System.IServiceProvider");

        Assert.True(ServerOnlySymbols.IsDbContext(db) && ServerOnlySymbols.IsDbContext(factory));
        Assert.True(ServerOnlySymbols.IsServiceProvider(provider) && !ServerOnlySymbols.IsDbContext(provider));
    }
}
