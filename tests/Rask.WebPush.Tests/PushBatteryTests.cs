using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Rask.Data;
using Rask.Tests.Shared;

namespace Rask.WebPush.Tests;

public sealed class PushBatteryTests
{
    [Fact]
    public async Task A_browser_that_subscribes_twice_is_kept_once()
    {
        await using var harness = new PushHarness();

        await harness.Push.Subscribe(PushHarness.Browser("phone"), TestContext.Current.CancellationToken);
        await harness.Push.Subscribe(PushHarness.Browser("phone"), TestContext.Current.CancellationToken);

        Assert.Equal(1, harness.Rows());
    }

    [Fact]
    public async Task Expiries_either_side_of_the_autumn_hour_are_stored_as_the_utc_instants_they_are()
    {
        // In Budapest both read 02:30 on the wall: only their instants tell them apart.
        using var zone = AmbientClock.UseZone(TimeZoneInfo.FindSystemTimeZoneById("Europe/Budapest"));
        await using var harness = new PushHarness();
        var first = new DateTimeOffset(2026, 10, 25, 0, 30, 0, TimeSpan.Zero);
        var second = new DateTimeOffset(2026, 10, 25, 1, 30, 0, TimeSpan.Zero);
        await harness.Push.Subscribe(
            PushHarness.Browser("later") with { ExpirationTime = second.ToUnixTimeMilliseconds() }, TestContext.Current.CancellationToken);
        await harness.Push.Subscribe(
            PushHarness.Browser("earlier") with { ExpirationTime = first.ToUnixTimeMilliseconds() }, TestContext.Current.CancellationToken);

        await using var db = harness.Services.GetRequiredService<IDbContextFactory<PushDbContext>>().CreateDbContext();
        var rows = await db.Set<PushSubscriber>().OrderBy(s => s.ExpiresAt).ToListAsync(TestContext.Current.CancellationToken);

        Assert.Equal([first, second], rows.Select(s => s.ExpiresAt!.Utc));
        Assert.All(rows, s => Assert.Equal(new DateTime(2026, 10, 25, 2, 30, 0), s.ExpiresAt!.LocalIn(Clock.Zone)));
        var stored = await db.Database
            .SqlQueryRaw<string>("SELECT \"ExpiresAt\" AS \"Value\" FROM \"PushSubscriber\" ORDER BY \"ExpiresAt\"")
            .ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(["2026-10-25 00:30:00", "2026-10-25 01:30:00"], stored);
    }

    [Fact]
    public async Task A_subscription_belongs_to_the_user_who_was_signed_in()
    {
        await using var harness = new PushHarness();
        var ada = Guid.NewGuid();

        PushSubscriber row;
        using (Current.UseUser(ada))
        {
            row = await harness.Push.Subscribe(PushHarness.Browser("laptop"), TestContext.Current.CancellationToken);
        }

        Assert.Equal(ada, row.UserId);
    }

    [Fact]
    public async Task A_send_reaches_every_subscriber_and_counts_the_deliveries()
    {
        await using var harness = new PushHarness();
        await harness.Push.Subscribe(PushHarness.Browser("phone"), TestContext.Current.CancellationToken);
        await harness.Push.Subscribe(PushHarness.Browser("laptop"), TestContext.Current.CancellationToken);

        var delivered = await harness.Push.Send(WebPushMessage.Text("Order shipped"), TestContext.Current.CancellationToken);

        Assert.Equal(2, delivered);
        Assert.Equal(2, harness.Sender.Reached.Count);
    }

    [Fact]
    public async Task A_send_to_a_user_reaches_only_that_user_s_browsers()
    {
        await using var harness = new PushHarness();
        var ada = Guid.NewGuid();
        using (Current.UseUser(ada))
        {
            await harness.Push.Subscribe(PushHarness.Browser("ada-phone"), TestContext.Current.CancellationToken);
        }

        using (Current.UseUser(Guid.NewGuid()))
        {
            await harness.Push.Subscribe(PushHarness.Browser("someone-else"), TestContext.Current.CancellationToken);
        }

        var delivered = await harness.Push.Send(WebPushMessage.Text("Your order shipped"), TestContext.Current.CancellationToken).To(ada);

        Assert.Equal(1, delivered);
        Assert.Equal(["https://push.example/ada-phone"], harness.Sender.Reached);
    }

    [Fact]
    public async Task A_subscription_the_push_service_says_is_gone_is_never_sent_to_again()
    {
        await using var harness = new PushHarness();
        await harness.Push.Subscribe(PushHarness.Browser("phone"), TestContext.Current.CancellationToken);
        await harness.Push.Subscribe(PushHarness.Browser("uninstalled"), TestContext.Current.CancellationToken);
        harness.Sender.Gone.Add("https://push.example/uninstalled");

        var first = await harness.Push.Send(WebPushMessage.Text("Hello"), TestContext.Current.CancellationToken);
        harness.Sender.Gone.Clear();
        var second = await harness.Push.Send(WebPushMessage.Text("Again"), TestContext.Current.CancellationToken);

        Assert.Equal((1, 1), (first, second));
        Assert.Equal(["https://push.example/phone", "https://push.example/phone"], harness.Sender.Reached);
        Assert.Equal(1, harness.Refused());
    }

    [Fact]
    public async Task Without_a_VAPID_pair_a_send_reaches_nobody_and_answers_zero()
    {
        await using var harness = new PushHarness(stubSender: false);
        await harness.Push.Subscribe(PushHarness.Browser("phone"), TestContext.Current.CancellationToken);

        var delivered = await harness.Push.Send(WebPushMessage.Text("Hello"), TestContext.Current.CancellationToken);

        Assert.Equal(0, delivered);
        Assert.Equal(1, harness.Rows());
    }

    [Fact]
    public async Task The_facade_reaches_the_battery_of_the_work_in_progress()
    {
        await using var harness = new PushHarness();
        await harness.Push.Subscribe(PushHarness.Browser("phone"), TestContext.Current.CancellationToken);

        int delivered;
        using (Ambient.Enter(harness.Services))
        {
            delivered = await Push.Send(WebPushMessage.Text("Order shipped", "#1042 is on its way", "/orders/1042"), TestContext.Current.CancellationToken);
        }

        Assert.Equal(1, delivered);
    }

    [Fact]
    public async Task Sending_to_one_browser_without_a_key_pair_names_the_settings_to_set()
    {
        await using var harness = new PushHarness(stubSender: false);
        await harness.Push.Subscribe(PushHarness.Browser("phone"), TestContext.Current.CancellationToken);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await harness.Push.Send(PushHarness.Browser("phone"), WebPushMessage.Text("Hello"), TestContext.Current.CancellationToken));

        Assert.Contains("Rask:Push:VapidKeys:PublicKey", error.Message, StringComparison.Ordinal);
        Assert.Contains("Rask:Push:Subject", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_fake_records_a_send_and_answers_in_sentences()
    {
        var ada = Guid.NewGuid();
        using var push = Push.Fake();

        await Push.Send(WebPushMessage.Text("Order shipped", "#1042 is on its way"), TestContext.Current.CancellationToken).To(ada);

        push.Sent().To(ada).WithTitle("Order shipped").Saying("#1042").Once();
        push.Sent().ToEveryone().None();
    }

    [Fact]
    public async Task A_context_without_the_subscriber_table_fails_the_boot_naming_the_line_to_add()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddRaskWebPush<UnmappedContext>();
        services.AddDbContextFactory<UnmappedContext>(o => o.UseSqlite("Data Source=:memory:"));
        await using var provider = services.BuildServiceProvider();
        var check = provider.GetServices<Microsoft.Extensions.Hosting.IHostedService>().OfType<PushModelCheck<UnmappedContext>>().Single();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => check.StartAsync(CancellationToken.None));

        Assert.Contains("modelBuilder.AddRaskWebPush();", error.Message, StringComparison.Ordinal);
    }

    // MDN's PushSubscriptionJSON — what subscription.toJSON() answers, keys nested — and the flat record shape.
    [Theory]
    [InlineData("""{"endpoint":"https://push.example/browser","expirationTime":null,"keys":{"p256dh":"BNcRdreALRFXTkOOUHK1EtK2wtaz5Ry4YfYCA_0QTpQtUbVlUls0VJXg7A8u-Ts1XbjhazAkj7I99e8QcYP7DkM","auth":"tBHItJI5svbpez7KI4CCXg"}}""")]
    [InlineData("""{"endpoint":"https://push.example/browser","p256dh":"BNcRdreALRFXTkOOUHK1EtK2wtaz5Ry4YfYCA_0QTpQtUbVlUls0VJXg7A8u-Ts1XbjhazAkj7I99e8QcYP7DkM","auth":"tBHItJI5svbpez7KI4CCXg"}""")]
    public async Task A_browser_subscribes_through_the_endpoint_and_is_kept(string body)
    {
        await using var database = new InMemorySqlite();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddRaskWebPush<PushDbContext>();
        builder.Services.AddDbContextFactory<PushDbContext>(o => o.UseSqlite(database.ConnectionString));
        await using var app = builder.Build();
        app.MapRaskPush();
        await app.StartAsync(TestContext.Current.CancellationToken);
        await using (var db = await app.Services.GetRequiredService<IDbContextFactory<PushDbContext>>().CreateDbContextAsync(TestContext.Current.CancellationToken))
        {
            await db.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
        }

        using var http = app.GetTestClient();
        using var content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
        var subscribed = await http.PostAsync("/_rask/push/subscribe", content, TestContext.Current.CancellationToken);
        var key = await http.GetFromJsonAsync<Dictionary<string, string>>("/_rask/push/key", cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NoContent, subscribed.StatusCode);
        Assert.Equal("", key!["publicKey"]);
        await using (var db = await app.Services.GetRequiredService<IDbContextFactory<PushDbContext>>().CreateDbContextAsync(TestContext.Current.CancellationToken))
        {
            Assert.Equal("https://push.example/browser", (await db.Set<PushSubscriber>().SingleAsync(cancellationToken: TestContext.Current.CancellationToken)).Endpoint);
        }

        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("http://push.example/browser", "BNcRdreALRFXTkOOUHK1EtK2wtaz5Ry4YfYCA_0QTpQtUbVlUls0VJXg7A8u-Ts1XbjhazAkj7I99e8QcYP7DkM", "tBHItJI5svbpez7KI4CCXg")]
    [InlineData("https://push.example/browser", "!", "tBHItJI5svbpez7KI4CCXg")]
    [InlineData("https://push.example/browser", "BNcRdreALRFXTkOOUHK1EtK2wtaz5Ry4YfYCA_0QTpQtUbVlUls0VJXg7A8u-Ts1XbjhazAkj7I99e8QcYP7DkM", "c2hvcnQ")]
    public async Task A_subscription_no_push_could_ever_reach_is_refused_and_not_stored(string endpoint, string p256dh, string auth)
    {
        await using var harness = new PushHarness();

        await Assert.ThrowsAsync<ArgumentException>(() => harness.Push.Subscribe(new PushSubscription(endpoint, p256dh, auth), TestContext.Current.CancellationToken));

        Assert.Equal(0, harness.Rows());
    }

    [Fact]
    public async Task A_malformed_subscription_already_stored_is_removed_and_does_not_stop_the_others()
    {
        await using var harness = new PushHarness();
        await using (var db = await harness.Services.GetRequiredService<IDbContextFactory<PushDbContext>>().CreateDbContextAsync(TestContext.Current.CancellationToken))
        {
            db.Add(PushSubscriber.For(new PushSubscription("http://x", "!", "!"), null, DateTime.UtcNow));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await harness.Push.Subscribe(PushHarness.Browser("phone"), TestContext.Current.CancellationToken);

        var delivered = await harness.Push.Send(WebPushMessage.Text("Order shipped"), TestContext.Current.CancellationToken);

        Assert.Equal(1, delivered);
        Assert.Equal(["https://push.example/phone"], harness.Sender.Reached);
        Assert.Equal(1, harness.Rows());
    }

    [Fact]
    public async Task The_subscribe_endpoint_answers_400_to_a_subscription_with_a_malformed_key()
    {
        await using var database = new InMemorySqlite();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddRaskWebPush<PushDbContext>();
        builder.Services.AddDbContextFactory<PushDbContext>(o => o.UseSqlite(database.ConnectionString));
        await using var app = builder.Build();
        app.MapRaskPush();
        await app.StartAsync(TestContext.Current.CancellationToken);
        using var http = app.GetTestClient();

        var subscribed = await http.PostAsJsonAsync("/_rask/push/subscribe", new { endpoint = "https://push.example/x", p256dh = "!", auth = "!" }, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, subscribed.StatusCode);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    public sealed class UnmappedContext(DbContextOptions<UnmappedContext> options) : DbContext(options);
}
