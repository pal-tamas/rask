using System.Security.Claims;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Rask.Server.Forms;

namespace Rask.Server.Tests.Forms;

/// <summary>The sealed field of a form that is posted without the runtime. Every input is somebody else's, so nearly all of it is refusals.</summary>
public sealed class FormStampsTests : IDisposable
{
    private static readonly FormStamp Stamp = new(Guid.NewGuid(), "/invoices/42/edit?tab=rows", new UInt128(7, 9), new UInt128(3, 4), "north", 0xFEED_FACE_CAFE_BEEF);

    private readonly string _keys = Path.Combine(Path.GetTempPath(), "rask-stamps-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            Directory.Delete(_keys, recursive: true);
        }
        catch (DirectoryNotFoundException)
        {
            // Nothing was sealed.
        }
    }

    // Two of these over one key ring are two processes: the host that drew the page, and another that is handed the post.
    private FormStamps Host(TimeSpan? lifetime = null) => new(
        new ServiceCollection().AddDataProtection().PersistKeysToFileSystem(Directory.CreateDirectory(_keys)).SetApplicationName("stamps").Services
            .BuildServiceProvider().GetRequiredService<IDataProtectionProvider>(),
        lifetime ?? TimeSpan.FromHours(1));

    private static ClaimsPrincipal Nobody => new(new ClaimsIdentity());

    private static ClaimsPrincipal Somebody(string id) => new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id)], "test"));

    // Signed in, and nothing says as whom.
    private static ClaimsPrincipal Nameless => new(new ClaimsIdentity([new Claim(ClaimTypes.Role, "admin")], "test"));

    [Theory]
    [InlineData("north")]
    [InlineData("")]
    [InlineData(null)]
    public void It_opens_on_another_host_as_it_was_sealed(string? tenant)
    {
        var stamp = Stamp with { Tenant = tenant };

        var field = Host().Seal(stamp, Somebody("ada"));

        Assert.True(Host().TryOpen(field, Somebody("ada"), out var opened, out var refusal));
        Assert.Equal(stamp, opened);
        Assert.Equal(StampRefusal.None, refusal);
    }

    public static TheoryData<string, string> TwoReaders => new()
    {
        { "nobody", "ada" }, // drawn before signing in, posted after it
        { "ada", "nobody" }, // and the other way round
        { "ada", "grace" },
        { "nobody", "nameless" },
        { "ada", "nameless" },
    };

    [Theory]
    [MemberData(nameof(TwoReaders))]
    public void What_was_issued_to_one_reader_does_not_open_for_another(string drawnFor, string postedBy)
    {
        var field = Host().Seal(Stamp, Reader(drawnFor));

        Assert.False(Host().TryOpen(field, Reader(postedBy), out var opened, out var refusal));
        Assert.Null(opened);
        Assert.Equal(StampRefusal.AnotherReader, refusal);
    }

    [Fact]
    public void The_rows_of_an_answering_page_come_through_as_many_as_one_may_hold()
    {
        var rows = Enumerable.Range(0, FormStamp.MostRows).ToDictionary(static i => ulong.MaxValue - (ulong)i, static i => i);

        var field = Host().Seal(Stamp with { Rows = rows }, Nobody);

        Assert.True(Host().TryOpen(field, Nobody, out var opened, out _));
        Assert.Equal(rows, opened.Rows);
    }

    [Fact]
    public void One_that_is_too_old_does_not_open()
    {
        var field = Host(TimeSpan.FromMilliseconds(-1)).Seal(Stamp, Nobody);

        Assert.False(Host().TryOpen(field, Nobody, out _, out var refusal));
        Assert.Equal(StampRefusal.Unreadable, refusal);
    }

    [Fact]
    public void A_resume_record_is_no_stamp()
    {
        var provider = new ServiceCollection().AddDataProtection().PersistKeysToFileSystem(Directory.CreateDirectory(_keys)).SetApplicationName("stamps").Services
            .BuildServiceProvider().GetRequiredService<IDataProtectionProvider>();
        var record = new SessionHandoffProtector(provider, TimeSpan.FromHours(1)).ProtectFirstPage("session", "/", Nobody, new Dictionary<string, byte[]>(StringComparer.Ordinal));

        Assert.False(Host().TryOpen(record, Nobody, out _, out var refusal));
        Assert.Equal(StampRefusal.Unreadable, refusal);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("not a stamp", true)]
    [InlineData("AAAA", true)]
    public void What_is_no_stamp_is_refused_without_a_word(string? field, bool isThere)
    {
        Assert.False(Host().TryOpen(field, Nobody, out _, out var refusal));
        Assert.Equal(isThere ? StampRefusal.Unreadable : StampRefusal.Missing, refusal);
    }

    [Fact]
    public void One_changed_by_a_single_character_or_far_too_long_is_refused()
    {
        var field = Host().Seal(Stamp, Nobody);
        var changed = field[..40] + (field[40] == 'A' ? 'B' : 'A') + field[41..];

        Assert.False(Host().TryOpen(changed, Nobody, out _, out _));
        Assert.False(Host().TryOpen(new string('A', FormStamps.MaxChars + 1), Nobody, out _, out _));
    }

    private static ClaimsPrincipal Reader(string who) => who switch { "nobody" => Nobody, "nameless" => Nameless, _ => Somebody(who) };
}
