using Rask.Cli.Commands;

namespace Rask.Cli.Tests;

/// <summary>
///     <c>rask doctor --render &lt;mode&gt;</c>: the app built once with <c>-p:RaskRender=&lt;mode&gt;</c>, and every readiness
///     finding of that build listed as a row.
/// </summary>
public class DoctorRenderTests
{
    private const string ProjectDir = "/proj";

    private const string Built = """
        /proj/Features/Printers/PrintersPage.cs(20,40): error RASK331: 'contexts' hands this component a IDbContextFactory<TrackerDomain> — read through the read face [/proj/Tracker.csproj]
        /proj/Features/Printers/PrintersPage.cs(20,40): error RASK331: 'contexts' hands this component a IDbContextFactory<TrackerDomain> — read through the read face [/proj/Tracker.csproj]
        /proj/Features/Printers/PrintersPage.Admin.cs(62,17): error RASK335: The lambda runs on the server and takes 'answered' (Func<string, bool>) along [/proj/Tracker.csproj]
        /proj/Features/Printers/PrinterNotices.cs(69,40): error RASK260: 'board.SilenceOf(printer.Key)' reads data while 'Render' renders [/proj/Tracker.csproj]
        /proj/Program.cs(3,1): error CS0103: The name 'x' does not exist in the current context [/proj/Tracker.csproj]
        """;

    private static (StringConsole Console, FakeProcessRunner Process, DoctorCommand Command) Build(string buildOutput, int buildExit)
    {
        var console = new StringConsole();
        var fs = new FakeFileSystem();
        fs.Seed($"{ProjectDir}/Tracker.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\"></Project>");
        var process = new FakeProcessRunner
        {
            CaptureByExecutable = (executable, arguments) => executable == "dotnet" && arguments.FirstOrDefault() == "build"
                ? new ProcessResult(buildExit, buildOutput, string.Empty)
                : new ProcessResult(0, "11.0.100", string.Empty),
        };
        return (console, process, new DoctorCommand(console, fs, process, ProjectDir));
    }

    [Fact]
    public async Task Every_readiness_finding_of_the_build_in_that_mode_is_a_failing_row_once()
    {
        var (console, process, command) = Build(Built, buildExit: 1);

        var exit = await command.ExecuteAsync(["--render", "auto"], CancellationToken.None);

        Assert.Equal(1, exit);
        var build = Assert.Single(process.Invocations, static i => i.Arguments.FirstOrDefault() == "build");
        Assert.Contains("-p:RaskRender=auto", build.Arguments);
        Assert.Equal(ProjectDir, build.WorkingDirectory);
        var text = console.OutText;
        Assert.Contains("Features/Printers/PrintersPage.cs:20", text, StringComparison.Ordinal);
        Assert.Contains("PrintersPage.Admin.cs:62", text, StringComparison.Ordinal);
        Assert.Contains("PrinterNotices.cs:69", text, StringComparison.Ordinal);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(text, "PrintersPage.cs:20"));
        Assert.DoesNotContain("CS0103", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_build_with_no_finding_says_the_app_is_ready_for_the_mode()
    {
        var (console, _, command) = Build(string.Empty, buildExit: 0);

        var exit = await command.ExecuteAsync(["--render", "wasm"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Contains("nothing keeps a page from running under <RaskRender>wasm</RaskRender>", console.OutText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_build_that_fails_for_another_reason_is_a_warning_naming_the_first_error()
    {
        var (console, _, command) = Build("/proj/Program.cs(3,1): error CS0103: The name 'x' does not exist [/proj/Tracker.csproj]", buildExit: 1);

        var exit = await command.ExecuteAsync(["--render", "wasm"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Contains("the build failed before the readiness rules could be read", console.OutText, StringComparison.Ordinal);
        Assert.Contains("CS0103", console.OutText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_mode_that_is_not_one_of_the_four_is_refused()
    {
        var (_, process, command) = Build(string.Empty, buildExit: 0);

        var exit = await command.ExecuteAsync(["--render", "static"], CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, exit);
        Assert.DoesNotContain(process.Invocations, static i => i.Arguments.FirstOrDefault() == "build");
    }

    [Fact]
    public async Task Outside_a_project_the_render_row_is_skipped_and_nothing_is_built()
    {
        var console = new StringConsole();
        var process = new FakeProcessRunner { CaptureResult = new ProcessResult(0, "11.0.100", string.Empty) };
        var command = new DoctorCommand(console, new FakeFileSystem(), process, ProjectDir);

        var exit = await command.ExecuteAsync(["--render", "auto"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Contains("render auto", console.OutText, StringComparison.Ordinal);
        Assert.DoesNotContain(process.Invocations, static i => i.Arguments.FirstOrDefault() == "build");
    }

    [Fact]
    public async Task A_build_that_cannot_start_is_a_failing_row()
    {
        var console = new StringConsole();
        var fs = new FakeFileSystem();
        fs.Seed($"{ProjectDir}/Tracker.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\"></Project>");
        var process = new FakeProcessRunner
        {
            CaptureByExecutable = (executable, arguments) => arguments.FirstOrDefault() == "build"
                ? throw new System.ComponentModel.Win32Exception("no dotnet")
                : new ProcessResult(0, "11.0.100", string.Empty),
        };
        var command = new DoctorCommand(console, fs, process, ProjectDir);

        var exit = await command.ExecuteAsync(["--render", "wasm"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Contains("dotnet build could not start", console.OutText, StringComparison.Ordinal);
    }

    [Fact]
    public void A_finding_is_read_from_a_windows_path_an_info_line_and_a_line_with_no_project_suffix()
    {
        var output = string.Join(
            "\r\n",
            @"C:\src\Tracker\Pages\A.cs(1,2,1,9): info RASK332: 'Current.Service<PrinterTalk>()' resolves [C:\src\Tracker\Tracker.csproj]",
            "/proj/B.cs(7,3): warning RASK336: '_rows' (IShippingRows) cannot be carried",
            "/proj/C.cs(9,1): error RASK999: not a readiness rule",
            "not a diagnostic line at all");

        var findings = RenderReadiness.Findings(output, "/proj");

        Assert.Equal(["RASK332", "RASK336"], findings.Select(static f => f.Id));
        Assert.Equal("B.cs:7", findings[1].Where);
        Assert.Equal("'_rows' (IShippingRows) cannot be carried", findings[1].Message);
        Assert.EndsWith("A.cs:1", findings[0].Where, StringComparison.Ordinal);
    }
}
