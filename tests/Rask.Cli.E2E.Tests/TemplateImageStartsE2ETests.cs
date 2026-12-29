using System.Reflection.PortableExecutable;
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
            Scaffold(Path.Combine(temp, Name), feed, version, id);

            await Docker("build", "-t", tag, Path.Combine(temp, Name));
            await Docker("run", "-d", "--name", container, "-p", "127.0.0.1::8080", tag);

            await WaitUntilHealthy(container);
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
        await DeployE2E.RunAsync("docker", ["rm", "-f", container]);
        await DeployE2E.RunAsync("docker", ["image", "rm", "-f", tag]);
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
        var address = (await Docker("port", container, "8080/tcp")).Split('\n')[0].Trim();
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
