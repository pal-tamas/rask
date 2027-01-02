using System.Net.WebSockets;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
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

/// <summary>A consignor's tax number, declared with no region: of the app's home region.</summary>
public sealed partial record ConsignorTaxNumber(string Value) : TaxNumber(Value);

/// <summary>An existing table with a tax number in it.</summary>
public sealed partial class Consignor : Aggregate<int>
{
    private Consignor() { }

    public ConsignorTaxNumber TaxNumber { get; private set; }

    public static Task<Consignor> Create(CreateRequest r) => Create<Consignor>(r);

    public static void Configure(EntityTypeBuilder<Consignor> builder)
    {
        builder.ToTable("Consignors");
        builder.Property(c => c.Id).HasColumnName("Id");
        builder.Property(c => c.TaxNumber).HasColumnName("TaxNumber");
    }

    public new void Delete() => base.Delete();
}

public sealed class LegacyConsignor
{
    public int Id { get; set; }

    // Every aggregate keeps a Version, which a new row starts at.
    public int Version { get; set; } = 1;

    public string TaxNumber { get; set; } = "";
}

/// <summary>The context the app already had. It owns the schema.</summary>
public sealed class LegacyConsignorContext(DbContextOptions<LegacyConsignorContext> options) : DbContext(options)
{
    public DbSet<LegacyConsignor> Consignors => Set<LegacyConsignor>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.Entity<LegacyConsignor>(b => b.ToTable("Consignors"));
}

public sealed class ConsignorDomainContext(DbContextOptions<ConsignorDomainContext> options) : RaskDbContext(options);

/// <summary>A form over the aggregate's generated CreateRequest: the tax number bound, no rule written.</summary>
public sealed partial class ConsignorFormApp : Component
{
    private readonly Consignor.CreateRequest _model = new();
    private int _saves;

    protected override Component? Render() =>
        Form.Model(_model).OnSubmit(Save)[
            Markup.P[$"saves={_saves}"],
            Input.Bind(() => _model.TaxNumber).Id("tax"),
            Validation.Message.Template(messages => Markup.P.Class("tax-error")[string.Join(" + ", messages)]).For(() => _model.TaxNumber),
            Button["save"]
        ];

    private async Task Save(Consignor.CreateRequest request)
    {
        await Consignor.Create(request);
        _saves++;
    }
}

/// <summary>
///     A tax number through the whole culture pipeline: the app's languages in <c>Rask:Cultures</c>, the reader's on
///     the culture cookie, a form over the generated CreateRequest driven over the socket, and the row in the database.
///     The app's first language (Hungarian) makes a number without a prefix Hungarian, and the reader's language
///     words the refusal — never the other way round.
/// </summary>
[Collection(RaskAppCollection.Name)]
public sealed partial class TaxNumberFormCultureTests : IDisposable
{
    private readonly InMemorySqlite _database = new();

    public void Dispose()
    {
        Db.Reset();
        _database.Dispose();
    }

    [Theory]
    [InlineData("hu", "Érvényes adószámot adjon meg, pl. 12345676-2-41.")]
    [InlineData("en", "Enter a valid tax number, e.g. 12345676-2-41.")]
    public async Task A_wrong_tax_number_is_refused_in_the_readers_language_with_an_example_of_the_apps_country(
        string language, string sentence)
    {
        using var host = await StartAsync(language);
        var page = await OpenAsync(host);
        using var ws = await AttachAsync(host, page, language);

        var committed = await CommitAsync(ws, page, "tax", "12345678-2-41");
        var submitted = await SubmitAsync(ws, committed);

        Assert.Equal(Shown(sentence), TaxError().Match(committed).Groups[1].Value);
        Assert.Contains("saves=0<", submitted, StringComparison.Ordinal);
        Assert.Empty(await RowsAsync(host));
    }

    [Fact]
    public async Task A_hungarian_reader_who_corrects_the_number_saves_it_with_its_country_and_all_its_digits()
    {
        using var host = await StartAsync("hu");
        var page = await OpenAsync(host);
        using var ws = await AttachAsync(host, page, "hu");

        var refused = await CommitAsync(ws, page, "tax", "12345678");
        var corrected = await CommitAsync(ws, refused, "tax", "12345676-2-41");
        var saved = await SubmitAsync(ws, corrected);

        Assert.Contains("tax-error", refused, StringComparison.Ordinal);
        Assert.DoesNotContain("tax-error", corrected, StringComparison.Ordinal);
        Assert.Contains("saves=1<", saved, StringComparison.Ordinal);
        Assert.Equal(["HU12345676241"], await RowsAsync(host));
    }

    [Fact]
    public async Task A_hungarian_reader_who_leaves_it_empty_is_told_it_is_required_in_hungarian()
    {
        using var host = await StartAsync("hu");
        var page = await OpenAsync(host);
        using var ws = await AttachAsync(host, page, "hu");

        var refused = await SubmitAsync(ws, page);

        Assert.Equal(Shown("Kötelező kitölteni."), TaxError().Match(refused).Groups[1].Value);
        Assert.Contains("saves=0<", refused, StringComparison.Ordinal);
    }

    private static string Shown(string message) => System.Text.Encodings.Web.HtmlEncoder.Default.Encode(message);

    private static string Cookie(string language) => $".AspNetCore.Culture=c%3D{language}%7Cuic%3D{language}";

    private async Task<RaskTestHost> StartAsync(string language)
    {
        Action<DbContextOptionsBuilder> database = o => o.UseSqlite(_database.ConnectionString);

        var host = RaskTestHost.Create<ConsignorFormApp>(
            configureServices: services =>
            {
                services.AddHttpContextAccessor();
                services.AddSingleton<CurrentCustomer>();
                services.AddDbContextFactory<LegacyConsignorContext>(database);
                services.AddRaskTenant(sp => sp.GetRequiredService<CurrentCustomer>().TenantId);
                services.AddRaskData<ConsignorDomainContext>(database);
            },
            configureMiddleware: app => app.UseRaskData(),
            diffMode: LiveDiffMode.DisabledFull,
            // Rask:Cultures as an app names them: Hungarian first, so Hungary is the home region.
            configureCulture: c =>
            {
                c.SupportedCultures.Add(Culture.Hu);
                c.SupportedCultures.Add(Culture.En);
            });

        host.Http.DefaultRequestHeaders.Add("Cookie", Cookie(language));

        await using var legacy = await host.Services.GetRequiredService<IDbContextFactory<LegacyConsignorContext>>()
            .CreateDbContextAsync(TestContext.Current.CancellationToken);
        await legacy.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
        return host;
    }

    private static async Task<string> OpenAsync(RaskTestHost host)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/start");
        request.Headers.Add(CurrentCustomer.Header, "7");
        using var response = await host.Http.SendAsync(request, TestContext.Current.CancellationToken);
        return await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
    }

    private static async Task<WebSocket> AttachAsync(RaskTestHost host, string page, string language)
    {
        var sessionId = MarkupAssert.SessionId(page);
        host.WebSockets.ConfigureRequest = request =>
        {
            request.Headers[CurrentCustomer.Header] = "7";
            request.Headers["Cookie"] = Cookie(language);
        };
        var ws = await host.WebSockets.ConnectAsync(host.WebSocketUri, CancellationToken.None);
        await ws.SendJsonAsync(new { type = "hello", session = sessionId }, ct: TestContext.Current.CancellationToken);
        await ws.AttachedAsync(host, sessionId);
        return ws;
    }

    // The reader typed the number and left the field: the keystrokes, then the change that commits it.
    private static async Task<string> CommitAsync(WebSocket ws, string page, string id, string value)
    {
        if (InputHandler().Match(Field(page, id)) is { Success: true } typed)
        {
            await ws.SendJsonAsync(new { id = typed.Groups[1].Value, type = "input", value }, ct: TestContext.Current.CancellationToken);
            page = LastHtml(await ws.SettledAsync()) ?? page;
        }

        var handler = ChangeHandler().Match(Field(page, id)).Groups[1].Value;
        await ws.SendJsonAsync(new { id = handler, type = "change", value }, ct: TestContext.Current.CancellationToken);
        return LastHtml(await ws.SettledAsync()) ?? page;
    }

    private static async Task<string> SubmitAsync(WebSocket ws, string page)
    {
        var handler = MarkupAssert.RequireAttr(page, "data-rask-on-submit");
        await ws.SendJsonAsync(new { id = handler, type = "submit", form = new { } }, ct: TestContext.Current.CancellationToken);
        return LastHtml(await ws.SettledAsync()) ?? page;
    }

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

    private static async Task<List<string>> RowsAsync(RaskTestHost host)
    {
        await using var legacy = await host.Services.GetRequiredService<IDbContextFactory<LegacyConsignorContext>>()
            .CreateDbContextAsync(TestContext.Current.CancellationToken);
        return [.. (await legacy.Consignors.AsNoTracking().ToListAsync(TestContext.Current.CancellationToken)).Select(c => c.TaxNumber)];
    }

    [GeneratedRegex("<p class=\"tax-error\">(.*?)</p>")]
    private static partial Regex TaxError();

    [GeneratedRegex("data-rask-on-input=\"([^\"]+)\"")]
    private static partial Regex InputHandler();

    [GeneratedRegex("data-rask-on-change=\"([^\"]+)\"")]
    private static partial Regex ChangeHandler();
}
