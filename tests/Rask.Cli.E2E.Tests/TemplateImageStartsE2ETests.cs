using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;
using Rask.Cli.Scaffolding;
using Rask.TestSupport;

namespace Rask.Cli.E2E.Tests;

/// <summary>
///     Does the image the scaffold's Dockerfile builds start? A bare <c>rask new</c> app is built from this commit's
///     packages by its own Dockerfile and run until its health check answers — and what it runs was compiled ahead of time
///     for the image's own processor: code for another one is left aside without a word, and the app starts as slowly as
///     with none.
/// </summary>
public sealed class TemplateImageStartsE2ETests
{
    private const string Name = "ImageStarts";

    // What the PE header of a precompiled Linux assembly names its processor: the machine, xor'ed with Linux's own number.
    private const int Linux = 0x7B79;

    [Fact]
    public async Task A_scaffolded_app_starts_from_its_own_image_compiled_for_its_processor()
    {
        Assert.SkipUnless(CliBuildE2E.Enabled, CliBuildE2E.SkipReason);
        var machine = await DockerMachine();
        var (feed, version) = await CliBuildE2E.LocalFeed.Value;
        var id = Guid.NewGuid().ToString("N")[..8];
        var temp = Path.Combine(Path.GetTempPath(), "rask-image-starts", id);
        var (tag, container) = ($"rask-image-starts:{id}", $"rask-image-starts-{id}");
        try
        {
            var project = Path.Combine(temp, Name);
            Scaffold(project, feed, version, id);
            await AddMigration(project, feed, temp);
            CliBuildE2E.WriteNuGetConfig(new SystemFileSystem(), project, "/feed");
            await Docker("build", "-t", tag, project);

            // Nothing given: the databases are in the container, where the app may write, and gone with it.
            await Docker("run", "-d", "--name", container, "-p", "127.0.0.1::8080", tag);
            await WaitUntilHealthy(container);
            await HasItsDatabases(container);
            await SendsAMailToAFile(container);

            // A volume: the next container finds the database of the one before, migrated already.
            await Docker("run", "-d", "--name", container + "-1", "-v", $"{container}:/data", "-p", "127.0.0.1::8080", tag);
            await WaitUntilHealthy(container + "-1");
            var made = await MadeAt(container + "-1");
            await Docker("rm", "-f", container + "-1");
            await Docker("run", "-d", "--name", container + "-2", "-v", $"{container}:/data", "-p", "127.0.0.1::8080", tag);
            await WaitUntilHealthy(container + "-2");
            await HasItsDatabases(container + "-2");
            Assert.Equal(made, await MadeAt(container + "-2"));

            // Told no place for its database, it says which key names it and ends.
            var (exit, said) = await DeployE2E.RunAsync("docker", ["run", "--rm", "-e", "Rask__ConnectionStrings__App=", tag],
                cancellationToken: TestContext.Current.CancellationToken);
            Assert.NotEqual(0, exit);
            Assert.Contains("Set Rask:ConnectionStrings:App", said, StringComparison.Ordinal);

            foreach (var assembly in (string[])[$"{Name}.dll", "Rask.Core.dll", "Rask.Server.dll"])
            {
                var copy = Path.Combine(temp, assembly);
                await Docker("cp", $"{container}:/app/{assembly}", copy);
                Assert.Equal((assembly, true, machine), Precompiled(assembly, copy));
            }
        }
        finally
        {
            await Remove(container, tag);
            CliBuildE2E.TryDeleteDirectory(temp);
        }
    }

    private static async Task Remove(string container, string tag)
    {
        await DeployE2E.RunAsync("docker", ["rm", "-f", container, container + "-1", container + "-2"]);
        await DeployE2E.RunAsync("docker", ["volume", "rm", "-f", container]);
        await DeployE2E.RunAsync("docker", ["image", "rm", "-f", tag]);
    }

    // Both files, in /data and nowhere else, and no complaint about them in what the app logged.
    private static async Task HasItsDatabases(string container)
    {
        var files = await Docker("exec", container, "sh", "-c", "ls /data /app");
        var (_, log) = await DeployE2E.RunAsync("docker", ["logs", container]);

        Assert.Equal(["app.db", "logs.db"], files.Split('\n').Select(static f => f.Trim()).Where(static f => f.EndsWith(".db", StringComparison.Ordinal)).Order());
        Assert.DoesNotContain("SQLite Error", log, StringComparison.Ordinal);
        Assert.DoesNotContain("/app/app.db", files, StringComparison.Ordinal);
    }

    // With no mail server set a mail is a file, beside the databases: the app may write nowhere under /app.
    private static async Task SendsAMailToAFile(string container)
    {
        using var http = new HttpClient();
        using var sent = await http.PostAsync(new Uri($"http://{await AddressOf(container)}/send-a-mail"), null, TestContext.Current.CancellationToken);
        Assert.True(sent.IsSuccessStatusCode, $"The mail was not taken: {sent.StatusCode}");

        await WaitFor.True(
            async () => (await Docker("exec", container, "sh", "-c", "ls /data/mail-pickup 2>/dev/null || true")).Contains(".eml", StringComparison.Ordinal),
            "the mail to be a file in /data/mail-pickup");
    }

    private static async Task<string> AddressOf(string container) => (await Docker("port", container, "8080/tcp")).Split('\n')[0].Trim();

    // When the database file was made: another one in its place is a later one.
    private static async Task<string> MadeAt(string container) => (await Docker("exec", container, "stat", "-c", "%i %W", "/data/app.db")).Trim();

    // The first migration, as `rask db add` has dotnet-ef write it, from this commit's packages.
    private static async Task AddMigration(string project, string feed, string temp)
    {
        CliBuildE2E.WriteNuGetConfig(new SystemFileSystem(), project, feed);
        var pins = await File.ReadAllTextAsync(Path.Combine(CliBuildE2E.FindRepoRoot(), "Directory.Packages.props"), TestContext.Current.CancellationToken);
        var version = Regex.Match(pins, "Include=\"Microsoft\\.EntityFrameworkCore\" Version=\"([^\"]+)\"").Groups[1].Value;
        var tools = Path.Combine(temp, "tools");
        await Dotnet("tool", "install", "dotnet-ef", "--version", version, "--tool-path", tools);
        await Dotnet("restore", Path.Combine(project, $"{Name}.csproj"));
        var (exit, output) = await DeployE2E.RunAsync(
            Path.Combine(tools, "dotnet-ef"), ["migrations", "add", "Initial", "--project", Path.Combine(project, $"{Name}.csproj")]);
        if (exit != 0)
        {
            // It says only that the build failed.
            var (_, built) = await DeployE2E.RunAsync("dotnet", ["build", Path.Combine(project, $"{Name}.csproj"), "--nologo", "-v", "q"]);
            Assert.Fail($"dotnet-ef failed.\n{Tail(output)}\n{Tail(built)}");
        }

        Assert.NotEmpty(Directory.EnumerateFiles(Path.Combine(project, "Migrations"), "*_Initial.cs"));
    }

    private static async Task Dotnet(params string[] arguments)
    {
        var (exit, output) = await DeployE2E.RunAsync("dotnet", arguments);
        Assert.True(exit == 0, $"dotnet {arguments[0]} {arguments[1]} failed.\n{Tail(output)}");
    }

    private static (string Assembly, bool IsPrecompiled, int Machine) Precompiled(string assembly, string path)
    {
        using var reader = new PEReader(File.OpenRead(path));
        var headers = reader.PEHeaders;
        return (assembly, headers.CorHeader!.ManagedNativeHeaderDirectory.Size > 0, (ushort)headers.CoffHeader.Machine ^ Linux);
    }

    // The app and its Dockerfile as `rask new` writes them. The feed stands in the image where a URL would, and the
    // packages of this commit in a cache of their own: another run's have the same version and other bytes.
    private static void Scaffold(string project, string feed, string version, string id)
    {
        var fs = new SystemFileSystem();
        foreach (var file in ProjectGenerator.GenerateServer(project, Name, new ServerBatteries { Data = true, Docker = true }, version).Files)
        {
            fs.CreateDirectory(Path.GetDirectoryName(file.Path)!);
            fs.WriteAllText(file.Path, file.Content);
        }

        // One mail to send, by a request.
        var program = Path.Combine(project, "Program.cs");
        var written = File.ReadAllText(program);
        Assert.Contains("RaskApp.Create(args).Run<App>();", written, StringComparison.Ordinal);
        File.WriteAllText(program, written.Replace(
            "RaskApp.Create(args).Run<App>();",
            "RaskApp.Create(args).MapEndpoints(e => e.MapPost(\"/send-a-mail\", async () => await Mail.To(\"ada@example.com\").Send(new Greeting()))).Run<App>();",
            StringComparison.Ordinal));
        File.WriteAllText(Path.Combine(project, "Features", "Shared", "Greeting.cs"), $$"""
            using Rask.Core;

            namespace {{Name}}.Features.Shared;

            public sealed partial class Greeting : Mail
            {
                protected override string Subject => "Hello";

                protected override Component Body() => P["Hello."];
            }
            """);

        CliBuildE2E.WriteNuGetConfig(fs, project, "/feed");
        Directory.CreateDirectory(Path.Combine(project, "feed"));
        foreach (var package in Directory.EnumerateFiles(feed, "*.nupkg"))
        {
            File.Copy(package, Path.Combine(project, "feed", Path.GetFileName(package)));
        }

        var dockerfile = Path.Combine(project, "Dockerfile");
        var steps = File.ReadAllText(dockerfile);
        Assert.Contains("WORKDIR /src\n", steps, StringComparison.Ordinal);
        File.WriteAllText(dockerfile, steps
            .Replace("WORKDIR /src\n", "WORKDIR /src\nCOPY feed /feed/\n", StringComparison.Ordinal)
            .Replace("id=rask-nuget,", $"id=rask-nuget-{id},", StringComparison.Ordinal));
    }

    private static async Task WaitUntilHealthy(string container)
    {
        var address = await AddressOf(container);
        using var http = new HttpClient();
        await WaitFor.True(
            async () =>
            {
                var state = (await Docker("inspect", "-f", "{{.State.Running}}", container)).Trim();
                if (state != "true")
                {
                    var (_, log) = await DeployE2E.RunAsync("docker", ["logs", container]);
                    Assert.Fail("The app ended as it started.\n" + Tail(log));
                }

                try
                {
                    using var answer = await http.GetAsync(new Uri($"http://{address}/health"), TestContext.Current.CancellationToken);
                    return answer.IsSuccessStatusCode;
                }
                catch (HttpRequestException)
                {
                    return false;
                }
            },
            "the scaffolded app's health check to answer");
    }

    private static async Task<int> DockerMachine()
    {
        var (exit, output) = await DeployE2E.RunAsync("docker", ["version", "--format", "{{.Server.Arch}}"]);
        var inCi = string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase);
        Assert.SkipWhen(exit != 0 && !inCi, $"No usable Docker daemon here, so no scaffolded image was started: {output.Trim()}");
        Assert.True(exit == 0, $"CI has no usable Docker daemon for the scaffolded image: {output}");
        return (int)(output.Trim() == "arm64" ? Machine.Arm64 : Machine.Amd64);
    }

    private static async Task<string> Docker(params string[] arguments)
    {
        var (exit, output) = await DeployE2E.RunAsync("docker", arguments);
        Assert.True(exit == 0, $"docker {arguments[0]} failed.\n{Tail(output)}");
        return output;
    }

    private static string Tail(string output) => string.Join('\n', output.Split('\n').TakeLast(40));
}
