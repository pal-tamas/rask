using System.Net.WebSockets;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core;
using Rask.Core.Live;
using Rask.Data;
using Rask.Server.Tests.Infrastructure;
using Rask.Tests.Shared;
using Rask.Values;

namespace Rask.Server.Tests.App;

/// <summary>A jetty's name: a text of one value, unique within the tenant.</summary>
public sealed partial record JettyName(string Value) : Text(Value, MaxLength: 100), Unique<Mooring>;

/// <summary>An existing table whose name is unique within the tenant, said by the property's type alone.</summary>
public sealed partial class Jetty : Aggregate<int>, IBelongsTo<Mooring>
{
    private Jetty() { }

    public int? TenantId { get; private set; }

    public JettyName Name { get; private set; }

    public static Task<Jetty> Create(CreateRequest r) => Create<Jetty>(r);

    public static void Configure(EntityTypeBuilder<Jetty> builder)
    {
        // The names the existing table has, stated, as Berth's are.
        builder.ToTable("Jetties");
        builder.Property(j => j.Id).HasColumnName("Id");
        builder.Property(j => j.Name).HasColumnName("Name");
        builder.Property(j => j.TenantId).HasColumnName("TenantId");
    }

    public new void Delete() => base.Delete();
}

public sealed class LegacyJetty
{
    public int Id { get; set; }

    // Every aggregate keeps a Version, which a new row starts at.
    public int Version { get; set; } = 1;

    public string Name { get; set; } = "";

    public int? TenantId { get; set; }
}

/// <summary>The context the app already had. It owns the schema, the unique index included.</summary>
public sealed class LegacyJettyContext(DbContextOptions<LegacyJettyContext> options) : DbContext(options)
{
    public DbSet<LegacyJetty> Jetties => Set<LegacyJetty>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.Entity<LegacyJetty>(b =>
        {
            b.ToTable("Jetties");
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Name).HasMaxLength(100);
            b.HasIndex(x => new { x.Name, x.TenantId }).IsUnique();
        });
}

/// <summary>A form over the aggregate's generated CreateRequest: the unique name bound as its text, made into the value object on commit.</summary>
public sealed partial class JettyFormApp : Component
{
    private readonly Jetty.CreateRequest _model = new();
    private int _saves;

    protected override Component? Render() =>
        Form.Model(_model).OnSubmit(Save)[
            Markup.P[$"saves={_saves}"],
            Markup.P[$"bound={TypeOf(() => _model.Name)}"],
            Input.Bind(() => _model.Name).Id("name"),
            Validation.Message.Template(messages => Markup.P.Class("name-error")[string.Join(" + ", messages)]).For(() => _model.Name),
            Button["save"]
        ];

    // The type the form's field holds, as the compiler sees it.
    private static string TypeOf<T>(System.Linq.Expressions.Expression<Func<T>> field) => field.Body.Type.Name;

    private async Task Save(Jetty.CreateRequest request)
    {
        await Jetty.Create(request);
        _saves++;
    }
}

/// <summary>
///     A <c>JettyName</c> saying <c>Unique&lt;Tenant&gt;</c> held by a property on a form over the generated CreateRequest: bound as its text,
///     with the name's own rules, and a name the tenant already holds told under the field — in the sentence made of the
///     type's name — before the save; a name only another tenant holds saves.
/// </summary>
[Collection(RaskAppCollection.Name)]
public sealed partial class FormUniqueValueTests : IDisposable
{
    private readonly InMemorySqlite _database = new();

    public void Dispose()
    {
        Db.Reset();
        _database.Dispose();
    }

    [Fact]
    public async Task A_unique_name_is_bound_as_the_name_and_one_the_tenant_holds_is_told_under_its_field()
    {
        using var host = await StartAsync();
        var page = await OpenAsync(host);
        using var ws = await AttachAsync(host, page);

        var taken = await CommitAsync(ws, page, "name", "Budapest");
        var free = await CommitAsync(ws, taken, "name", "Szeged");
        var saved = await SubmitAsync(ws, free);

        // The form model holds the name's text, as every value object's field is bound (Trailer's Plate); the value object
        // is made, with its rules, when the field is committed.
        Assert.True(page.Contains($"bound={nameof(String)}<", StringComparison.Ordinal), Body(page));
        Assert.Contains("aria-required=\"true\"", Field(page, "name"), StringComparison.Ordinal);
        Assert.Equal(Shown("A jetty with this name already exists."), NameError().Match(taken).Groups[1].Value);
        Assert.DoesNotContain("name-error", free, StringComparison.Ordinal);
        Assert.Contains("saves=1<", saved, StringComparison.Ordinal);
        Assert.Equal(["Budapest|7", "Szeged|7", "Szeged|8"], await JettiesAsync(host));
    }

    // The page's body, which is what a failed look at it has to show.
    private static string Body(string page) => page[Math.Max(0, page.IndexOf("<body", StringComparison.Ordinal))..];

    // The message as the page carries it: text is encoded on its way into markup.
    private static string Shown(string message) => System.Text.Encodings.Web.HtmlEncoder.Default.Encode(message);

    private static async Task<string> OpenAsync(RaskTestHost host)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/start");
        request.Headers.Add(CurrentCustomer.Header, "7");
        using var response = await host.Http.SendAsync(request, TestContext.Current.CancellationToken);
        return await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
    }

    private static async Task<WebSocket> AttachAsync(RaskTestHost host, string page)
    {
        var sessionId = MarkupAssert.SessionId(page);
        host.WebSockets.ConfigureRequest = request => request.Headers[CurrentCustomer.Header] = "7";
        var ws = await host.WebSockets.ConnectAsync(host.WebSocketUri, CancellationToken.None);
        await ws.SendJsonAsync(new { type = "hello", session = sessionId }, ct: TestContext.Current.CancellationToken);
        await ws.AttachedAsync(host, sessionId);
        return ws;
    }

    // The keystrokes, where the field writes every one, and then the change a browser sends as the reader leaves it.
    private static async Task<string> CommitAsync(WebSocket ws, string page, string id, string value)
    {
        if (InputHandler().Match(Field(page, id)) is { Success: true } input)
        {
            await ws.SendJsonAsync(new { id = input.Groups[1].Value, type = "input", value }, ct: TestContext.Current.CancellationToken);
            page = LastHtml(await ws.SettledAsync()) ?? page;
        }

        var change = ChangeHandler().Match(Field(page, id)).Groups[1].Value;
        await ws.SendJsonAsync(new { id = change, type = "change", value }, ct: TestContext.Current.CancellationToken);
        return LastHtml(await ws.SettledAsync()) ?? page;
    }

    private static async Task<string> SubmitAsync(WebSocket ws, string page)
    {
        var handler = MarkupAssert.RequireAttr(page, "data-rask-on-submit");
        await ws.SendJsonAsync(new { id = handler, type = "submit", form = new { } }, ct: TestContext.Current.CancellationToken);
        return LastHtml(await ws.SettledAsync()) ?? page;
    }

    // The one <input …> tag with this id.
    private static string Field(string page, string id)
    {
        var start = page.IndexOf($"<input id=\"{id}\"", StringComparison.Ordinal);
        return page[start..(page.IndexOf('>', start) + 1)];
    }

    private static string? LastHtml(List<string> frames)
    {
        for (var i = frames.Count - 1; i >= 0; i--)
        {
            using var frame = JsonDocument.Parse(frames[i]);
            if (frame.RootElement.TryGetProperty("html", out var html))
            {
                return html.GetString();
            }
        }

        return null;
    }

    private static async Task<List<string>> JettiesAsync(RaskTestHost host)
    {
        await using var legacy = await host.Services.GetRequiredService<IDbContextFactory<LegacyJettyContext>>()
            .CreateDbContextAsync(TestContext.Current.CancellationToken);
        var rows = await legacy.Jetties.AsNoTracking().ToListAsync(TestContext.Current.CancellationToken);
        return [.. rows.Select(j => $"{j.Name}|{j.TenantId}").Order(StringComparer.Ordinal)];
    }

    // The documented hand-wired host over a schema somebody else created, its unique index included.
    private async Task<RaskTestHost> StartAsync()
    {
        Action<DbContextOptionsBuilder> database = o => o.UseSqlite(_database.ConnectionString);

        var host = RaskTestHost.Create<JettyFormApp>(
            configureServices: services =>
            {
                services.AddHttpContextAccessor();
                services.AddSingleton<CurrentCustomer>();
                services.AddDbContextFactory<LegacyJettyContext>(database);
                services.AddRaskTenant(sp => sp.GetRequiredService<CurrentCustomer>().TenantId);
                services.AddRaskData<QuayDomainContext>(database);
            },
            configureMiddleware: app => app.UseRaskData(),
            diffMode: LiveDiffMode.DisabledFull);

        await using var legacy = await host.Services.GetRequiredService<IDbContextFactory<LegacyJettyContext>>()
            .CreateDbContextAsync(TestContext.Current.CancellationToken);
        await legacy.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
        legacy.AddRange(
            new LegacyJetty { Id = 1, Name = "Budapest", TenantId = 7 },
            new LegacyJetty { Id = 2, Name = "Szeged", TenantId = 8 });
        await legacy.SaveChangesAsync(TestContext.Current.CancellationToken);

        return host;
    }

    [GeneratedRegex("<p class=\"name-error\">(.*?)</p>")]
    private static partial Regex NameError();

    [GeneratedRegex("data-rask-on-input=\"([^\"]+)\"")]
    private static partial Regex InputHandler();

    [GeneratedRegex("data-rask-on-change=\"([^\"]+)\"")]
    private static partial Regex ChangeHandler();
}
