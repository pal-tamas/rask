using Microsoft.EntityFrameworkCore;
using Rask.Core.Forms;

namespace Rask.Data.Tests;

// A dinghy holds the terminal it is moored at and its oars only once a crew says so: both are nullable on the aggregate,
// while its Update takes them as values it must be given — a plain member each, held empty until it is set.
public sealed partial class Dinghy : Aggregate<Guid>
{
    private Dinghy() { } // EF materialization

    public string Name { get; private set; } = "";

#pragma warning disable RASK269 // a member held empty over a hand-held typed id is what this shape tests
    public TerminalId? TerminalId { get; private set; }
#pragma warning restore RASK269

    public int? Oars { get; private set; }

    public void Update(string name, TerminalId terminalId, int oars) => (Name, TerminalId, Oars) = (name, terminalId, oars);

    public static Task<Dinghy> Create(string name) => Create<Dinghy>(() => new Dinghy { Name = name });
}

// The generated Update request starts from the stored aggregate, a nullable property under a member held empty included.
public sealed class UpdateRequestFillTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_Update_request_starts_with_the_nullable_id_and_number_the_aggregate_holds()
    {
        await using var database = await StartDatabaseAsync();
        var terminal = await Terminal.Create("East", Token);
        var dinghy = await Dinghy.Create("Tern", Token);
        await Dinghy.Update(dinghy.Id, dinghy.Version, "Tern", terminal.Id, 2, Token);

        var request = await Dinghy.UpdateRequest.Of(dinghy.Id, Token);

        Assert.Equal(("Tern", terminal.Id, 2), (request.Name, request.TerminalId, request.Oars));
    }

    [Fact]
    public async Task The_Update_request_holds_them_unset_where_the_aggregate_holds_none()
    {
        await using var database = await StartDatabaseAsync();
        var dinghy = await Dinghy.Create("Tern", Token);

        var request = await Dinghy.UpdateRequest.Of(dinghy.Id, Token);

        Assert.Equal("Tern", request.Name);
        Assert.True(((IUnsetMembers)request).IsUnset(nameof(Dinghy.TerminalId)));
        Assert.True(((IUnsetMembers)request).IsUnset(nameof(Dinghy.Oars)));
    }

    private Task<TestDatabase> StartDatabaseAsync() => TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
