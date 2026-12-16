using System.Data.Common;
using System.Net.WebSockets;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core;
using Rask.Core.Live;
using Rask.Data;
using Rask.Server.Tests.Infrastructure;
using Rask.Tests.Shared;
using Rask.Values;

namespace Rask.Server.Tests.App;

/// <summary>A name that is a value object, and states its own rule where the value is.</summary>
public sealed partial record BerthName(string Value) : Text(Value)
{
    public const int MaxLength = 255;
    // A blank name is its base's to refuse, in the framework's sentence: the reader's language, here English.
    public const string Required = "This field is required.";
    public const string TooShort = "A berth's name has at least two characters.";
    public const string TooLong = "A berth's name is at most 255 characters.";

    // Everything about the name: the base refuses a blank one as required, in the reader's language, and no
    // attribute says any of it.
    protected override IEnumerable<Problem> Rules()
    {
        if (Value.Length == 0)
        {
            yield break;
        }

        if (Value.Length < 2)
        {
            yield return Problem.Whole(TooShort);
        }
        else if (Value.Length > MaxLength)
        {
            yield return Problem.Whole(TooLong);
        }
    }
}

/// <summary>An existing table whose unique rule is over a value object's column.</summary>
public sealed partial class Berth : Aggregate<int>, IBelongsTo<Mooring>
{
    public const string NameTaken = "Ilyen néven már létezik kikötőhely.";

    private Berth() { }

    public int? TenantId { get; private set; }

    public BerthName Name { get; private set; }

    public static Task<Berth> Create(CreateRequest r) => Create<Berth>(r);
    public void Update(UpdateRequest r) => base.Update(r);

    public static void Configure(EntityTypeBuilder<Berth> builder)
    {
        // The names the existing table has, stated: Rask's own (berths, tenant_id, uq_…) are for the tables it makes.
        builder.ToTable("Berths");
        builder.Property(b => b.Id).HasColumnName("Id");
#pragma warning disable RASK169 // the name's length is its own Rules()' word here (its own TooLong sentence); the column is the adopted table's
        builder.Property(b => b.Name).HasColumnName("Name").HasMaxLength(255);
#pragma warning restore RASK169
        builder.Property(b => b.TenantId).HasColumnName("TenantId");
        builder.HasIndex(b => new { b.Name, b.TenantId }).HasDatabaseName("IX_Berths_Name_TenantId").IsUnique().HasAnnotation("Rask:ViolationMessage", NameTaken);
    }

    public new void Delete() => base.Delete();
}

/// <summary>An aggregate of plain properties: nothing but their types says what must be filled.</summary>
public sealed partial class Trailer : Aggregate<int>
{
    private Trailer() { }

    public int Weight { get; private set; }

    public string Plate { get; private set; } = "";

    public int? Axles { get; private set; }

    public static Task<Trailer> Create(CreateRequest r) => Create<Trailer>(r);

    // The names the existing table has, stated, as Berth's are.
    public static void Configure(EntityTypeBuilder<Trailer> builder)
    {
        builder.ToTable("Trailers");
        builder.Property(t => t.Id).HasColumnName("Id");
        builder.Property(t => t.Weight).HasColumnName("Weight");
        builder.Property(t => t.Plate).HasColumnName("Plate");
        builder.Property(t => t.Axles).HasColumnName("Axles");
    }

    public new void Delete() => base.Delete();
}

public sealed class LegacyTrailer
{
    public int Id { get; set; }

    // Every aggregate keeps a Version, which a new row starts at.
    public int Version { get; set; } = 1;

    public int Weight { get; set; }

    public string Plate { get; set; } = "";

    public int? Axles { get; set; }
}

public sealed class LegacyBerth
{
    public int Id { get; set; }

    // Every aggregate keeps a Version, which a new row starts at.
    public int Version { get; set; } = 1;

    public string Name { get; set; } = "";

    public int? TenantId { get; set; }
}

/// <summary>The context the app already had. It owns the schema, indexes included.</summary>
public sealed class LegacyQuayContext(DbContextOptions<LegacyQuayContext> options) : DbContext(options)
{
    public DbSet<LegacyBerth> Berths => Set<LegacyBerth>();

    public DbSet<LegacyCrane> Cranes => Set<LegacyCrane>();

    public DbSet<LegacyTrailer> Trailers => Set<LegacyTrailer>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<LegacyTrailer>().ToTable("Trailers");

        modelBuilder.Entity<LegacyBerth>(b =>
        {
            b.ToTable("Berths");
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Name).HasMaxLength(255);
            b.HasIndex(x => new { x.Name, x.TenantId }).IsUnique();
        });

        modelBuilder.Entity<LegacyCrane>(b =>
        {
            b.ToTable("Cranes");
            b.HasIndex(c => new { c.Pier, c.Slot, c.TenantId }).IsUnique();
        });
    }
}

public sealed class QuayDomainContext(DbContextOptions<QuayDomainContext> options) : RaskDbContext(options);

/// <summary>
///     The same form with a field sent at every keystroke: the one binding whose value reaches the member before it is
///     committed, so a submit can find a name nothing has checked yet.
/// </summary>
public sealed partial class BerthEveryKeyFormApp : Component
{
    private int _saves;

    private BerthName? Name;

    protected override Component? Render() =>
        Form.Model(this).OnSubmit(Save)[
            Markup.P[$"saves={_saves}"],
            Input.Bind(() => Name).Debounce(TimeSpan.Zero).Id("name"),
            Validation.Message.Template(messages => Markup.P.Class("name-error")[string.Join(" + ", messages)]).For(() => Name),
            Button["save"],
        ];

    private async Task Save()
    {
        await Berth.Create(Name!);
        _saves++;
    }
}

/// <summary>A plain form over the aggregate's GENERATED Create: the name a member of the page's own, no rule written.</summary>
public sealed partial class BerthFormApp : Component
{
    private int _saves;

    private BerthName? Name;

    protected override Component? Render() =>
        Form.Model(this).OnSubmit(Save)[
            Markup.P[$"saves={_saves}"],
            Input.Bind(() => Name).Id("name"),
            Validation.Message.Template(messages => Markup.P.Class("name-error")[string.Join(" + ", messages)]).For(() => Name),
            Button["save"],
        ];

    private async Task Save()
    {
        await Berth.Create(Name!);
        _saves++;
    }
}

/// <summary>A model somebody wrote by hand: the same field, and nothing that ties it to the aggregate.</summary>
public sealed class BerthDraft
{
    public string? Name { get; set; }
}

public sealed partial class BerthDraftFormApp : Component
{
    private readonly BerthDraft _model = new();

    protected override Component? Render() =>
        Form.Model(_model).OnSubmit(_ => Task.CompletedTask)[
            Input.Bind(() => _model.Name).Id("name"),
            Validation.Message.Template(messages => Markup.P.Class("name-error")[string.Join(" + ", messages)]).For(() => _model.Name),
            Button["save"]
        ];
}

/// <summary>A plain create form that starts blank: a weight nobody has typed yet, and nothing validating it.</summary>
public sealed partial class TrailerFormApp : Component
{
    private const string Plate = "ABC-123";

    private int _saves;

    private int Weight;

    private int? Axles;

    protected override Component? Render() =>
        Form.Model(this).OnSubmit(Save)[
            Markup.P[$"saves={_saves}"],
            Input.Bind(() => Weight).Id("weight"),
            Validation.Message.Template(messages => Markup.P.Class("weight-error")[string.Join(" + ", messages)]).For(() => Weight),
            Input.Bind(() => Axles).Id("axles"),
            Validation.Message.Template(messages => Markup.P.Class("axles-error")[string.Join(" + ", messages)]).For(() => Axles),
            Button["save"],
        ];

    private async Task Save()
    {
        await Trailer.Create(weight: Weight, plate: Plate, axles: Axles);
        _saves++;
    }
}

/// <summary>
///     The rules a plain form over an aggregate's generated Create asks with no step written on the field: the value
///     object's own rule as its field is committed, what a member's type says must be filled, and the store's refusal
///     of the save under the field it names. Driven as a browser drives it — over the socket, on a hand-wired host,
///     with the tenant from the request.
/// </summary>
[Collection(RaskAppCollection.Name)]
public sealed partial class FormAutomaticRulesTests : IDisposable
{
    private readonly InMemorySqlite _database = new();
    private readonly StoreQuestions _questions = new();

    public void Dispose()
    {
        Db.Reset();
        _database.Dispose();
    }

    [Fact]
    public async Task A_value_objects_rule_is_told_under_the_field_with_no_validate_step_written()
    {
        using var host = await StartAsync<BerthFormApp>();
        var page = await OpenAsync(host, tenant: 7);
        using var ws = await AttachAsync(host, page);

        var tooShort = await CommitAsync(ws, page, "name", "A");
        var fine = await CommitAsync(ws, tooShort, "name", "Almasfuzito");

        Assert.Contains($"<p class=\"name-error\">{Shown(BerthName.TooShort)}</p>", tooShort, StringComparison.Ordinal);
        Assert.DoesNotContain("name-error", fine, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_taken_name_typed_into_a_field_sent_at_every_key_is_told_on_submit_and_does_not_reach_the_save()
    {
        using var host = await StartAsync<BerthEveryKeyFormApp>();
        var page = await OpenAsync(host, tenant: 7);
        using var ws = await AttachAsync(host, page);

        var typed = await TypeAsync(ws, page, "name", "Budapest");
        var refused = await SubmitAsync(ws, typed);

        Assert.Contains($"<p class=\"name-error\">{Shown(Berth.NameTaken)}</p>", refused, StringComparison.Ordinal);
        Assert.Contains("saves=0<", refused, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_model_written_by_hand_gets_neither_the_value_objects_rule_nor_the_question_to_the_store()
    {
        using var host = await StartAsync<BerthDraftFormApp>();
        var page = await OpenAsync(host, tenant: 7);
        using var ws = await AttachAsync(host, page);

        var tooShort = await CommitAsync(ws, page, "name", "A");
        var taken = await CommitAsync(ws, tooShort, "name", "Budapest");

        Assert.DoesNotContain("name-error", tooShort, StringComparison.Ordinal);
        Assert.DoesNotContain("name-error", taken, StringComparison.Ordinal);
        Assert.Equal(0, _questions.Count);
    }

    [Fact]
    public async Task With_no_attribute_anywhere_the_value_object_says_what_is_required_and_what_is_too_long()
    {
        using var host = await StartAsync<BerthFormApp>();
        var page = await OpenAsync(host, tenant: 7);
        using var ws = await AttachAsync(host, page);

        var untouched = await SubmitAsync(ws, page);
        var tooLong = await CommitAsync(ws, untouched, "name", new string('x', BerthName.MaxLength + 1));
        var submittedTooLong = await SubmitAsync(ws, tooLong);

        Assert.Contains($"<p class=\"name-error\">{Shown(BerthName.Required)}</p>", untouched, StringComparison.Ordinal);
        Assert.Contains("saves=0<", untouched, StringComparison.Ordinal);
        Assert.Contains($"<p class=\"name-error\">{Shown(BerthName.TooLong)}</p>", tooLong, StringComparison.Ordinal);
        Assert.Contains("saves=0<", submittedTooLong, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("hu", "Kötelező kitölteni.")]
    [InlineData("en", "This field is required.")]
    public async Task An_unfilled_number_that_cannot_be_null_says_the_catalogs_sentence_in_the_readers_language(
        string language, string sentence)
    {
        var strings = Rask.Core.Globalization.RaskStrings.Source;
        Rask.Core.Globalization.RaskStrings.UseSource(new HungarianRequired());
        try
        {
            using var host = await StartAsync<TrailerFormApp>(language);
            var page = await OpenAsync(host, tenant: 7);
            using var ws = await AttachAsync(host, page);

            var refused = await SubmitAsync(ws, page);

            // The weight is required by its type; the axles are optional, and nothing is said about them.
            Assert.Contains($"<p class=\"weight-error\">{Shown(sentence)}</p>", refused, StringComparison.Ordinal);
            Assert.DoesNotContain("axles-error", refused, StringComparison.Ordinal);
            Assert.Contains("saves=0<", refused, StringComparison.Ordinal);
        }
        finally
        {
            Rask.Core.Globalization.RaskStrings.UseSource(strings!);
        }
    }

    [Fact]
    public async Task A_member_that_is_required_by_its_type_says_so_to_assistive_technology_and_an_optional_one_does_not()
    {
        using var host = await StartAsync<TrailerFormApp>();

        var trailer = await OpenAsync(host, tenant: 7);

        // A plain int: from its type, with no attribute on the member.
        Assert.Contains("aria-required=\"true\"", Field(trailer, "weight"), StringComparison.Ordinal);
        Assert.DoesNotContain("aria-required", Field(trailer, "axles"), StringComparison.Ordinal);
        Assert.DoesNotContain(" required", Field(trailer, "weight"), StringComparison.Ordinal);
    }

    // The message as the page carries it: text is encoded on its way into markup, accents included.
    private static string Shown(string message) => System.Text.Encodings.Web.HtmlEncoder.Default.Encode(message);

    private static async Task<string> OpenAsync(RaskTestHost host, int tenant)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/start");
        request.Headers.Add(CurrentCustomer.Header, tenant.ToString(System.Globalization.CultureInfo.InvariantCulture));
        using var response = await host.Http.SendAsync(request, TestContext.Current.CancellationToken);
        return await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
    }

    // The socket carries the tenant as the page's request did: each event asks the resolver again.
    private static async Task<WebSocket> AttachAsync(RaskTestHost host, string page)
    {
        var sessionId = MarkupAssert.SessionId(page);
        host.WebSockets.ConfigureRequest = request => request.Headers[CurrentCustomer.Header] = "7";
        var ws = await host.WebSockets.ConnectAsync(host.WebSocketUri, CancellationToken.None);
        await ws.SendJsonAsync(new { type = "hello", session = sessionId }, ct: TestContext.Current.CancellationToken);
        await ws.AttachedAsync(host, sessionId);
        return ws;
    }

    // A keystroke, where the field writes every one. A field that waits for the reader sends nothing yet,
    // and then there is nothing to send here either.
    private static async Task<string> TypeAsync(WebSocket ws, string page, string id, string value)
    {
        if (InputHandler().Match(Field(page, id)) is not { Success: true } handler)
        {
            return page;
        }

        await ws.SendJsonAsync(new { id = handler.Groups[1].Value, type = "input", value }, ct: TestContext.Current.CancellationToken);
        return LastHtml(await ws.SettledAsync()) ?? page;
    }

    // The reader stopped: the field's value is committed, which is when its rules — and the store's — are asked.
    // What a browser sends for that is the keystrokes and then a change, which carries the value again.
    private static async Task<string> CommitAsync(WebSocket ws, string page, string id, string value)
    {
        page = await TypeAsync(ws, page, id, value);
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

    // The documented hand-wired host over a schema somebody else created, unique indexes included.
    private async Task<RaskTestHost> StartAsync<TApp>(string? language = null)
        where TApp : Component
    {
        Action<DbContextOptionsBuilder> database = o => o.UseSqlite(_database.ConnectionString);

        var host = RaskTestHost.Create<TApp>(
            configureServices: services =>
            {
                services.AddHttpContextAccessor();
                services.AddSingleton<CurrentCustomer>();
                services.AddDbContextFactory<LegacyQuayContext>(database);
                services.AddRaskTenant(sp => sp.GetRequiredService<CurrentCustomer>().TenantId);
                services.AddRaskData<QuayDomainContext>(o =>
                {
                    database(o);
                    o.AddInterceptors(_questions);
                });
            },
            configureMiddleware: app => app.UseRaskData(),
            diffMode: LiveDiffMode.DisabledFull,
            configureCulture: language is null
                ? null
                : c =>
                {
                    c.SupportedCultures.Add("en");
                    c.SupportedCultures.Add("hu");
                });

        // The reader's language rides on the culture cookie, on the page request and on the socket alike.
        if (language is not null)
        {
            var cookie = $".AspNetCore.Culture=c%3D{language}%7Cuic%3D{language}";
            host.Http.DefaultRequestHeaders.Add("Cookie", cookie);
            host.WebSockets.ConfigureRequest = r => r.Headers["Cookie"] = cookie;
        }

        await using var legacy = await host.Services.GetRequiredService<IDbContextFactory<LegacyQuayContext>>()
            .CreateDbContextAsync(TestContext.Current.CancellationToken);
        // Seeded by the first host a test starts; a second one in the same test shares the database and its rows.
        if (await legacy.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken))
        {
            legacy.AddRange(
                new LegacyBerth { Id = 1, Name = "Budapest", TenantId = 7 },
                new LegacyBerth { Id = 2, Name = "Gyor", TenantId = 7 },
                new LegacyBerth { Id = 3, Name = "Szeged", TenantId = 8 },
                new LegacyCrane { Pier = "North", Slot = "3", TenantId = 7 });
            await legacy.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        return host;
    }

    /// <summary>An app's own catalog: it says the sentence in Hungarian, and nothing else.</summary>
    private sealed class HungarianRequired : Rask.Core.Globalization.IRaskStringSource
    {
        public string? Get(Rask.Core.Globalization.RaskString key, string cultureTag) =>
            key == Rask.Core.Globalization.RaskString.ValidationRequired && cultureTag.StartsWith("hu", StringComparison.Ordinal)
                ? "Kötelező kitölteni."
                : null;
    }

    /// <summary>Counts the "is there already such a row" questions the store is asked.</summary>
    private sealed class StoreQuestions : DbCommandInterceptor
    {
        private int _count;

        /// <summary>The rows asked one by one (<c>SELECT EXISTS</c>): a field's check, a dry run's possible collision.</summary>
        public int Count => Volatile.Read(ref _count);

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("SELECT EXISTS", StringComparison.Ordinal))
            {
                Interlocked.Increment(ref _count);
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    [GeneratedRegex("data-rask-on-input=\"([^\"]+)\"")]
    private static partial Regex InputHandler();

    [GeneratedRegex("data-rask-on-change=\"([^\"]+)\"")]
    private static partial Regex ChangeHandler();
}
