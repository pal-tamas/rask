using Rask.Cli.Commands;
using Rask.Cli.Scaffolding;

namespace Rask.Cli.Tests;

/// <summary>
/// What the scaffolded project gets for its database. SQLite is the only one Rask wires, and RaskApp wires it
/// — Litestream, snapshots, the restore-on-startup call — so what is left here is the settings the scaffold
/// chooses and the Dockerfile's data volume.
/// </summary>
public sealed class SqliteScaffoldTests
{
    private const string Root = "/proj/App";
    private const string Version = "9.9.9";

    private static Dictionary<string, string> Generate(params string[] flags) =>
        ProjectGenerator.GenerateServer(Root, "App", BatterySelection.BatteriesOf(flags), Version).Files
            .ToDictionary(
                f => Path.GetRelativePath(Root, f.Path).Replace('\\', '/'),
                f => f.Content,
                StringComparer.Ordinal);

    [Fact]
    public void Data_chooses_strict_tables_in_appsettings()
    {
        var files = Generate("data");

        // STRICT is on for a new app: it costs nothing at creation time and is awkward to adopt once
        // there is data, so the scaffold is the one moment to choose it. It is a setting, so it is chosen in
        // appsettings.json; RaskApp wires SQLite itself.
        Assert.Contains("\"StrictTables\": true", files["appsettings.json"], StringComparison.Ordinal);
        Assert.DoesNotContain("c.Data.Off()", files["Program.cs"], StringComparison.Ordinal);
    }

    [Fact]
    public void The_dockerfile_says_where_the_database_is()
    {
        var files = Generate("data", "docker");

        Assert.Contains("ENV Rask__ConnectionStrings__App=\"Data Source=/data/app.db\"", files["Dockerfile"], StringComparison.Ordinal);
    }

    [Fact]
    public void The_dockerfile_keeps_the_data_volume_for_an_app_without_data_yet()
    {
        // `rask deploy` mounts the volume for every app, so adding --data later must not require
        // regenerating the Dockerfile.
        var dockerfile = Generate("docker")["Dockerfile"];

        Assert.Contains("mkdir -p /data", dockerfile, StringComparison.Ordinal);
        Assert.DoesNotContain("litestream", dockerfile, StringComparison.OrdinalIgnoreCase);
    }

    // /app is not the app's to write to, and a relative folder would be under it.
    [Fact]
    public void The_dockerfile_keeps_the_mails_of_an_app_without_a_mail_server_beside_its_databases()
    {
        var dockerfile = Generate("data", "docker")["Dockerfile"];

        Assert.Contains("ENV Rask__Mail__PickupDirectory=/data/mail-pickup", dockerfile, StringComparison.Ordinal);
    }

    [Fact]
    public void The_next_steps_name_the_database_file_the_migration_lands_in()
    {
        var next = ProjectGenerator.GenerateServer(Root, "App", BatterySelection.BatteriesOf(["data"]), Version).Notes;

        Assert.NotNull(next);
        Assert.Contains("rask db add <Name>", next, StringComparison.Ordinal);
        Assert.Contains("app.db", next, StringComparison.Ordinal);
        // The app applies its migrations when it starts, so there is no second command to run.
        Assert.DoesNotContain("rask db update", next, StringComparison.Ordinal);
        // Not the FIRST migration any more — `rask new` creates and applies that itself.
        Assert.DoesNotContain("rask db add Init", next, StringComparison.Ordinal);
    }

    [Fact]
    public void The_next_steps_key_the_first_entity_by_a_typed_id_over_a_guid()
    {
        var next = ProjectGenerator.GenerateServer(Root, "App", BatterySelection.BatteriesOf(["data"]), Version).Notes;

        Assert.NotNull(next);
        Assert.DoesNotContain("record struct ProductId", next, StringComparison.Ordinal);
        Assert.Contains("public Moment CreatedAt { get; }", next, StringComparison.Ordinal);
        // Rask gives the id where the row is built (RASK239): the entity writes no `Id = ProductId.Create()` of its own.
        Assert.DoesNotContain("ProductId.Create()", next, StringComparison.Ordinal);
        Assert.Contains("Rask gives the row where it is built", next, StringComparison.Ordinal);
    }
}
