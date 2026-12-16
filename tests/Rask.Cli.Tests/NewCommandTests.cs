using System.Text.Json;
using Rask.Cli.Commands;
using Rask.Cli.Scaffolding;

namespace Rask.Cli.Tests;

public sealed class NewCommandTests
{
    private const string WorkingDirectory = "/proj";

    /// <summary>
    /// A released CLI pins generated projects to itself. A dev/CI build stamps a MinVer prerelease that was
    /// never published, so it walks back to the release it came after — MinVer names a prerelease for the
    /// version it is heading towards, bumping the patch, so 0.19.1-alpha.N came after 0.19.0.
    ///
    /// <para>This was a hardcoded "0.17.0" that silently rotted two minor versions behind the repo. Derived,
    /// it can't.</para>
    /// </summary>
    [Theory]
    [InlineData("0.17.0", "0.17.0")]                 // a published stable pins exactly
    [InlineData("1.2.3", "1.2.3")]
    [InlineData("0.18.0-alpha.0.5", "0.17.0")]       // dev build after v0.17.0
    [InlineData("0.19.1-alpha.0.5+abc123", "0.19.0")] // ...and after v0.19.0
    [InlineData("2.0.4-beta.1", "2.0.3")]
    [InlineData("0.0.0", "0.0.0")]                   // the no-version sentinel: nothing to derive from
    [InlineData("", "")]
    [InlineData("0.20.0-alpha.0.1", "0.19.0")]       // a minor bump: .0 of the previous minor was published
    [InlineData("1.0.0-alpha.1", "1.0.0-alpha.1")]   // nothing published under this major to walk back to
    public void The_package_version_walks_a_prerelease_back_to_its_release(string cliVersion, string expected) =>
        Assert.Equal(expected, NewCommand.ResolvePackageVersion(cliVersion));

    [Fact]
    public async Task Server_template_is_generated_directly_without_dotnet_new()
    {
        var (console, fs, runner, command) = Build();

        var exit = await command.ExecuteAsync(["MyApp", "--template", "server"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Empty(console.ErrorText);
        // Files are written directly under ./MyApp.
        Assert.True(fs.FileExists("/proj/MyApp/MyApp.csproj"));
        Assert.True(fs.FileExists("/proj/MyApp/Program.cs"));
        // It restores, and never shells to `dotnet new` / installs Rask.Templates.
        Assert.Contains(runner.Invocations, i => i.Arguments.Contains("restore"));
        Assert.DoesNotContain(runner.Invocations, i => i.Arguments.Contains("new"));
    }

    [Fact]
    public async Task A_bare_new_leaves_the_database_to_RaskApp()
    {
        var (console, fs, runner, command) = Build();

        var exit = await command.ExecuteAsync(["Blog"], CancellationToken.None);

        // RaskApp maps the app's entities and every battery's tables itself, so there is no context to write.
        Assert.Equal(0, exit);
        Assert.Empty(console.ErrorText);
        Assert.True(fs.FileExists("/proj/Blog/Blog.csproj"));
        Assert.False(fs.FileExists("/proj/Blog/Features/Shared/AppDbContext.cs"));
        Assert.True(fs.FileExists("/proj/Blog/Features/Shared/User.cs")); // the database is on
        Assert.Contains(runner.Invocations, i => i.Arguments.Contains("restore"));
    }

    [Fact]
    public async Task It_builds_the_project_before_creating_the_first_migration()
    {
        // Scaffolding that emits code which does not compile used to surface as an EF failure under a
        // line reading "Creating the first migration..." - the migration step is what first builds the
        // project, because dotnet-ef builds it to load the DbContext. That message names neither the file
        // nor the error. Building first says it plainly, and stops before EF runs against a project that
        // cannot load.
        var (console, fs, runner, command) = Build();

        var exit = await command.ExecuteAsync(["Blog"], CancellationToken.None);

        Assert.Equal(0, exit);

        var order = runner.Invocations.Select(i => i.Arguments.FirstOrDefault() ?? "").ToList();
        var restore = order.IndexOf("restore");
        var build = order.IndexOf("build");
        var ef = order.IndexOf("ef");

        Assert.True(build >= 0, $"expected a build; ran: {string.Join(" | ", order)}");
        Assert.True(restore < build, "restore has to come first - a build with no packages says nothing useful");
        Assert.True(ef < 0 || build < ef, "the build has to precede the migration, or EF reports the compile error");
    }

    [Fact]
    public async Task Skipping_the_restore_skips_the_build_with_it()
    {
        // Nothing to build against: --no-restore is the offline switch, and a build that fails for want
        // of packages would report a broken scaffold rather than an absent network.
        var (console, fs, runner, command) = Build();

        var exit = await command.ExecuteAsync(["Blog", "--no-restore"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.DoesNotContain(runner.Invocations, i => i.Arguments.Contains("build"));
    }

    [Fact]
    public async Task Turning_off_a_battery_the_template_never_had_is_a_usage_error()
    {
        var (console, _, runner, command) = Build();

        var exit = await command.ExecuteAsync(["Spa", "--template", "wasm", "--no-data"], CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, exit);
        Assert.Empty(runner.Invocations);
        Assert.Contains("nothing to change for: --no-data", console.ErrorText, StringComparison.Ordinal);
        // And it says what this template does have, so the next command line can be right.
        Assert.Contains("pwa", console.ErrorText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("wasm")]
    public async Task The_browser_template_scaffolds_its_stylesheet(string template)
    {
        var (_, fs, _, command) = Build();

        var exit = await command.ExecuteAsync(["Spa", "--template", template], CancellationToken.None);

        // It has to WRITE something — exit 0 alone is what the #838 bug already looked like, when both
        // generators collapsed styling to a bool and scaffolded plain CSS while reporting success.
        Assert.Equal(0, exit);

        const string stylesheet = "/proj/Spa/Styles/app.css";
        Assert.True(fs.FileExists(stylesheet), $"[{template}] scaffolded no {stylesheet}.");
    }

    // Both flags named a choice that no longer exists. Refused rather than ignored: a flag the CLI accepts
    // and then disregards is the most expensive kind to discover, and someone's muscle memory still has
    // these in it.
    [Theory]
    [InlineData("--tailwind", "Tailwind is built in")]
    [InlineData("--bootstrap", "Rask.Bootstrap has been removed")]
    public async Task The_styling_flags_are_refused_rather_than_ignored(string flag, string because)
    {
        var (console, _, runner, command) = Build();

        var exit = await command.ExecuteAsync(["Shop", flag], CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, exit);
        Assert.Empty(runner.Invocations);
        Assert.Contains(because, console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Wasm_template_is_generated_directly_without_dotnet_new()
    {
        var (console, fs, runner, command) = Build();

        var exit = await command.ExecuteAsync(["Spa", "--template", "wasm"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Empty(console.ErrorText);
        Assert.True(fs.FileExists("/proj/Spa/Spa.csproj"));
        Assert.True(fs.FileExists("/proj/Spa/wwwroot/index.html"));
        Assert.True(fs.FileExists("/proj/Spa/wwwroot/icon.svg")); // the PWA is on by default
        Assert.Contains(runner.Invocations, i => i.Arguments.Contains("restore"));
        Assert.DoesNotContain(runner.Invocations, i => i.Arguments.Contains("new"));
    }

    [Theory]
    [InlineData("my-app")]    // a dash isn't valid in a namespace
    [InlineData("9Lives")]    // can't start with a digit
    [InlineData("class")]     // a reserved keyword
    [InlineData("Foo.")]      // trailing dot → empty segment
    [InlineData("Foo..Bar")]  // empty middle segment
    public async Task Invalid_project_name_is_rejected_before_writing_anything(string name)
    {
        var (console, fs, runner, command) = Build();

        var exit = await command.ExecuteAsync([name], CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, exit);
        Assert.Empty(runner.Invocations); // never even restored
        Assert.Contains("isn't a valid project name", console.ErrorText, StringComparison.Ordinal);
        Assert.False(fs.FileExists($"/proj/{name}/{name}.csproj"));
    }

    [Theory]
    [InlineData("Shop")]
    [InlineData("Contoso.Shop")] // a dotted name is a valid multi-part namespace
    public async Task Valid_project_name_including_dotted_is_accepted(string name)
    {
        var (console, fs, _, command) = Build();

        var exit = await command.ExecuteAsync([name], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Empty(console.ErrorText);
        Assert.True(fs.FileExists($"/proj/{name}/{name}.csproj"));
    }

    [Fact]
    public async Task Server_generation_refuses_to_overwrite_an_existing_project()
    {
        var (console, fs, runner, command) = Build();
        fs.Seed("/proj/MyApp/MyApp.csproj", "<Project/>");

        var exit = await command.ExecuteAsync(["MyApp"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Contains("already exists", console.ErrorText, StringComparison.Ordinal);
        Assert.Empty(runner.Invocations);
    }

    [Fact]
    public async Task Missing_name_fails_without_running_dotnet()
    {
        var (console, _, runner, command) = Build();

        var exit = await command.ExecuteAsync([], CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, exit);
        Assert.Empty(runner.Invocations);
        Assert.Contains("name is required", console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unquoted_multi_word_name_is_refused_and_the_joined_name_suggested()
    {
        // `rask new My App` is the mistake this guards. Taking the first positional and dropping the rest
        // scaffolded a project called "My" and said nothing — silent, wrong, and only visible once the
        // files were on disk. Every sibling command already rejected a stray positional.
        var (console, fs, runner, command) = Build();

        var exit = await command.ExecuteAsync(["My", "App"], CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, exit);
        Assert.Empty(runner.Invocations);
        Assert.False(fs.FileExists("/proj/My/My.csproj"));
        Assert.Contains("takes one project name", console.ErrorText, StringComparison.Ordinal);
        Assert.Contains("did you mean 'MyApp'?", console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Two_different_names_are_refused_rather_than_one_silently_winning()
    {
        var (console, _, runner, command) = Build();

        var exit = await command.ExecuteAsync(["Pos", "--name", "Named"], CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, exit);
        Assert.Empty(runner.Invocations);
        Assert.Contains("Two different project names", console.ErrorText, StringComparison.Ordinal);

        // The same name twice is agreement, not a conflict.
        var (_, fs, _, ok) = Build();

        Assert.Equal(0, await ok.ExecuteAsync(["Shop", "--name", "Shop", "--no-restore", "--no-git"], CancellationToken.None));
        Assert.True(fs.FileExists("/proj/Shop/Shop.csproj"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task An_empty_output_is_refused_rather_than_scaffolding_into_the_current_directory(string output)
    {
        // An empty --output resolved to the working directory, so the project was written into wherever
        // the user was standing instead of a folder of its own — with no error and nothing to notice.
        var (console, fs, runner, command) = Build();

        var exit = await command.ExecuteAsync(["Shop", "--output", output], CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, exit);
        Assert.Empty(runner.Invocations);
        Assert.False(fs.FileExists("/proj/Shop.csproj"));
        Assert.Contains("--output needs a directory", console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_output_naming_an_existing_file_fails_before_any_work_starts()
    {
        // This used to get as far as printing "Creating …" before the first write threw, and the resulting
        // "The file '…' already exists." never said what the command wanted with it.
        var (console, fs, runner, command) = Build();
        fs.Seed("/proj/notadir", "i am a file");

        var exit = await command.ExecuteAsync(["Shop", "--output", "notadir"], CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, exit);
        Assert.Empty(runner.Invocations);
        Assert.DoesNotContain("Creating", console.OutText, StringComparison.Ordinal);
        Assert.Contains("is a file", console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unknown_template_fails()
    {
        var (console, _, runner, command) = Build();

        // Not a near-miss of a real template on purpose, so a template added later cannot turn this into a test of nothing.
        var exit = await command.ExecuteAsync(["MyApp", "--template", "cobol"], CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, exit);
        Assert.Empty(runner.Invocations);
        Assert.Contains("Option '--template' does not accept 'cobol'.", console.ErrorText, StringComparison.Ordinal);
        Assert.Contains("Choose one of: server, wasm.", console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unsupported_flag_for_template_fails_with_guidance()
    {
        var (console, _, runner, command) = Build();

        var exit = await command.ExecuteAsync(["MyApp", "--template", "wasm", "--no-data"], CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, exit);
        Assert.Empty(runner.Invocations);
        Assert.Contains("nothing to change for: --no-data", console.ErrorText, StringComparison.Ordinal);
        // localization is no longer listed, because it is no longer a flag (#854). Listing it here would
        // name something the user cannot then pass.
        Assert.Contains("It supports: docker, pwa, tests.", console.ErrorText, StringComparison.Ordinal);
    }

    /// <summary>
    /// The guard used to check only for the restore target, so scaffolding into a directory that already
    /// held a Program.cs or a Features/ tree overwrote it — silently, with no --force to consent to and
    /// nothing to undo it.
    /// </summary>
    [Fact]
    public async Task Scaffolding_over_existing_files_is_refused_without_force()
    {
        var (console, fs, runner, command) = Build();
        fs.Seed("/proj/MyApp/Program.cs", "// something the user wrote");

        var exit = await command.ExecuteAsync(["MyApp"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Contains("Program.cs", console.ErrorText, StringComparison.Ordinal);
        Assert.Contains("--force", console.ErrorText, StringComparison.Ordinal);
        Assert.Equal("// something the user wrote", fs.Files[Path.GetFullPath("/proj/MyApp/Program.cs")]);
        Assert.Empty(runner.Invocations);
    }

    [Fact]
    public async Task Force_scaffolds_over_them()
    {
        var (_, fs, _, command) = Build();
        fs.Seed("/proj/MyApp/Program.cs", "// something the user wrote");

        var exit = await command.ExecuteAsync(["MyApp", "--force"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.DoesNotContain("something the user wrote", fs.Files[Path.GetFullPath("/proj/MyApp/Program.cs")], StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failed_restore_is_reported_as_a_failure()
    {
        // The files are written and correct, but the project won't build — and `rask new && dotnet build`
        // would otherwise step straight past it.
        var (console, _, runner, command) = Build();
        runner.RunExitCode = 1;

        var exit = await command.ExecuteAsync(["MyApp"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Contains("restoring its packages failed", console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_restore_skips_it_and_succeeds()
    {
        var (console, _, runner, command) = Build();
        runner.RunExitCode = 1; // would fail if it ran

        var exit = await command.ExecuteAsync(["MyApp", "--no-restore", "--no-git"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Empty(runner.Invocations);
        Assert.Contains("Skipped restore", console.OutText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unknown_option_fails()
    {
        var (console, _, runner, command) = Build();

        var exit = await command.ExecuteAsync(["MyApp", "--frobnicate"], CancellationToken.None);

        // 2, not 1: "you typed something wrong" is a different outcome from "what you asked for failed",
        // and a script driving the CLI should be able to tell them apart.
        Assert.Equal(CliCommand.UsageExitCode, exit);
        Assert.Empty(runner.Invocations);
        Assert.Contains("--frobnicate", console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_name_on_a_terminal_walks_the_wizard_and_scaffolds()
    {
        var (console, fs, runner, command) = Build();

        // Typing/pressing flips the console to interactive. The whole flow is now two answers:
        //   name → project type (down = wasm)
        // and the scaffold starts. The styling question went when Tailwind became built in, the auth
        // question when an app with a database got accounts regardless, and the battery checklist when
        // batteries became simply included (#1103) — it arrived fully ticked, so it was a question whose
        // answer was "yes" every time. Dropping something is still `--no-<battery>` on the command line.
        console.Type("Spa")
            .Press(ConsoleKey.DownArrow, ConsoleKey.Enter);

        var exit = await command.ExecuteAsync([], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.True(fs.FileExists("/proj/Spa/Spa.csproj"));
        Assert.True(fs.FileExists("/proj/Spa/wwwroot/index.html")); // wasm template
        Assert.True(fs.FileExists("/proj/Spa/wwwroot/icon.svg"));   // every battery it supports, on
        Assert.True(fs.FileExists("/proj/Spa/Dockerfile"));
        Assert.Contains(runner.Invocations, i => i.Arguments.Contains("restore"));
    }

    /// <summary>
    /// The wizard's fastest path and a bare <c>rask new</c> produce the same project — which is now true by
    /// construction rather than by everyone pressing enter through a ticked checklist.
    /// </summary>
    [Fact]
    public async Task Accepting_the_wizards_defaults_keeps_every_battery()
    {
        var (console, fs, _, command) = Build();

        // name → project type (enter = server), and that is the whole wizard.
        console.Type("Shop")
            .Press(ConsoleKey.Enter);

        var exit = await command.ExecuteAsync(["--no-restore"], CancellationToken.None);

        Assert.Equal(0, exit);
        var program = fs.ReadAllText("/proj/Shop/Program.cs");
        Assert.DoesNotContain("var app =", program, StringComparison.Ordinal);
        Assert.True(fs.FileExists("/proj/Shop/Dockerfile"));
        Assert.False(fs.FileExists("/proj/Shop/Features/Auth/CredentialStore.cs"));
    }

    /// <summary>
    /// The gap-filling contract, on the new flag shape: a <c>--no-*</c> already on the command line is an
    /// answer to the battery question, so the checklist is skipped rather than asked over the top of it.
    /// </summary>
    [Fact]
    public async Task A_no_flag_on_the_command_line_skips_the_battery_question()
    {
        var (console, fs, _, command) = Build();

        // name → project type (enter = server) → styling (enter = plain). No battery question.
        console.Type("Shop")
            .Press(ConsoleKey.Enter)
            .Press(ConsoleKey.Enter)
            .Type("n");

        var exit = await command.ExecuteAsync(["--no-data", "--no-restore"], CancellationToken.None);

        Assert.Equal(0, exit);
        var program = fs.ReadAllText("/proj/Shop/Program.cs");
        Assert.Contains("app.Configure(c => c.Data.Off());", program, StringComparison.Ordinal);
    }

    /// <summary>The wizard asks nothing about styling, because there is nothing to ask.</summary>
    /// <remarks>
    ///     It used to be a three-answer question. Tailwind is built in now, so a question would have one
    ///     answer — and a prompt whose answer is fixed is a keystroke charged for nothing.
    /// </remarks>
    [Fact]
    public async Task The_wizard_does_not_ask_about_styling()
    {
        var (console, fs, _, command) = Build();

        // name → project type (enter = server, the default) → Dockerfile? no → batteries.
        console.Type("Spa")
            .Press(ConsoleKey.Enter)
            .Type("n")
            .Press(ConsoleKey.Enter);

        var exit = await command.ExecuteAsync([], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.True(fs.FileExists("/proj/Spa/Program.cs")); // server template
        Assert.DoesNotContain("Styling", console.OutText, StringComparison.Ordinal);

        // And the project is styled anyway — the question going away must not take the stylesheet with it.
        Assert.True(fs.FileExists("/proj/Spa/Styles/app.css"));
    }

    [Fact]
    public async Task Dry_run_prints_the_plan_and_writes_nothing()
    {
        var (console, fs, runner, command) = Build();

        var exit = await command.ExecuteAsync(["MyApp", "--template", "server", "--dry-run"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Contains("would write", console.OutText, StringComparison.Ordinal);
        Assert.Contains("MyApp.csproj", console.OutText, StringComparison.Ordinal);
        // Nothing is written and nothing is restored.
        Assert.False(fs.FileExists("/proj/MyApp/MyApp.csproj"));
        Assert.Empty(runner.Invocations);
    }

    [Fact]
    public async Task No_name_without_a_terminal_still_hard_errors()
    {
        var (console, _, runner, command) = Build();

        // StringConsole defaults to redirected stdin (non-interactive) — the wizard must not run.
        var exit = await command.ExecuteAsync([], CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, exit);
        Assert.Contains("name is required", console.ErrorText, StringComparison.Ordinal);
        Assert.Empty(runner.Invocations);
    }

    [Fact]
    public async Task Database_is_no_longer_an_option()
    {
        // SQLite is the only database Rask wires, so there is nothing to choose. An unrecognised option is
        // a usage error rather than something quietly ignored — a flag that appears to be honoured but
        // isn't would leave someone believing they had scaffolded a different database.
        var (console, _, runner, command) = Build();

        var exit = await command.ExecuteAsync(["MyApp", "--database", "postgres"], CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, exit);
        Assert.Empty(runner.Invocations);
        Assert.Contains("--database", console.ErrorText, StringComparison.Ordinal);
    }

    /// <summary>
    /// The headline of the whole design: a bare <c>rask new</c> is the full One Person Framework stack.
    /// </summary>
    [Fact]
    public async Task A_bare_new_wires_every_pillar()
    {
        var (_, fs, _, command) = Build();

        var exit = await command.ExecuteAsync(["MyApp", "--no-restore"], CancellationToken.None);

        Assert.Equal(0, exit);
        var program = fs.ReadAllText("/proj/MyApp/Program.cs");
        Assert.Contains("RaskApp.Create(args).Run<App>();", program, StringComparison.Ordinal);
        Assert.DoesNotContain("var app =", program, StringComparison.Ordinal);
        Assert.True(fs.FileExists("/proj/MyApp/Dockerfile"));
        Assert.True(fs.FileExists("/proj/MyApp/wwwroot/icon.svg"));

        // …and the browser rung is the one thing it does not decide for you.
        Assert.False(fs.FileExists("/proj/MyApp/Features/Auth/CredentialStore.cs"));
    }

    [Fact]
    public async Task A_default_scaffold_writes_no_off_switch()
    {
        var (_, fs, _, command) = Build();

        var exit = await command.ExecuteAsync(["MyApp", "--no-restore"], CancellationToken.None);

        Assert.Equal(0, exit);
        var program = fs.ReadAllText("/proj/MyApp/Program.cs");
        Assert.DoesNotContain(".Off()", program, StringComparison.Ordinal);
        Assert.Contains("RaskApp.Create(args).Run<App>();", program, StringComparison.Ordinal);
    }

    public static TheoryData<string, string> AlwaysOnFlags => new()
    {
        { "--no-mail", "Rask:Mail" },
        { "--no-cache", "Rask:Cache" },
        { "--no-storage", "Rask:Storage" },
        { "--no-push", "Rask:Push" },
        { "--no-snapshots", "Rask:Snapshots" },
        { "--no-logs", "Rask:Logs" },
        { "--no-ops", "Rask:Ops" },
        { "--no-cqrs", "Rask:Events" },
        { "--mail", "Rask:Mail" },
        { "--ops", "Rask:Ops" },
    };

    /// <summary>
    /// Every server battery is always on, and one whose external piece is not configured stays inert, so a flag that
    /// switched one is refused by name, with where to configure the battery instead.
    /// </summary>
    [Theory]
    [MemberData(nameof(AlwaysOnFlags))]
    public async Task A_flag_for_an_always_on_battery_says_it_is_gone(string flag, string section)
    {
        var (console, fs, runner, command) = Build();

        var exit = await command.ExecuteAsync(["MyApp", flag], CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, exit);
        Assert.Empty(runner.Invocations);
        Assert.Empty(fs.Files);
        Assert.Contains($"{flag} is gone: every server battery is always on", console.ErrorText, StringComparison.Ordinal);
        Assert.Contains("the dashboard's System page says so", console.ErrorText, StringComparison.Ordinal);
        Assert.Contains($"Configure it under {section} in appsettings.json", console.ErrorText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("server")]
    public async Task No_cqrs_is_gone_on_every_template_with_a_host(string template)
    {
        var (console, fs, _, command) = Build();

        var exit = await command.ExecuteAsync(["MyApp", "--template", template, "--no-cqrs"], CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, exit);
        Assert.Empty(fs.Files);
        Assert.Contains("--no-cqrs is gone", console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_pwa_is_gone_on_the_server_because_its_pwa_is_a_battery()
    {
        var (console, fs, runner, command) = Build();

        var exit = await command.ExecuteAsync(["MyApp", "--no-pwa"], CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, exit);
        Assert.Empty(runner.Invocations);
        Assert.Empty(fs.Files);
        Assert.Contains("--no-pwa is gone: every server battery is always on", console.ErrorText, StringComparison.Ordinal);
        Assert.Contains("Rask:Pwa", console.ErrorText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("wasm")]
    public async Task No_pwa_still_leaves_the_browser_apps_pwa_out_on_a_wasm_template(string template)
    {
        var (console, fs, _, command) = Build();

        var exit = await command.ExecuteAsync(["MyApp", "--template", template, "--no-pwa", "--no-restore"], CancellationToken.None);

        Assert.True(exit == 0, console.ErrorText);
        Assert.DoesNotContain(fs.Files.Keys, path => path.EndsWith("icon.svg", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Turning_the_database_off_takes_every_pillar_with_it()
    {
        var (_, fs, _, command) = Build();

        var exit = await command.ExecuteAsync(["MyApp", "--no-data", "--no-restore"], CancellationToken.None);

        Assert.Equal(0, exit);
        // One line: the tables the database carried go with it, so none of them is named.
        var program = fs.ReadAllText("/proj/MyApp/Program.cs");
        Assert.Contains("app.Configure(c => c.Data.Off());", program, StringComparison.Ordinal);
        Assert.False(fs.FileExists("/proj/MyApp/Features/Shared/User.cs"));

        // The log store keeps a database of its own, so it survives.
        Assert.DoesNotContain("c.Logs.Off()", program, StringComparison.Ordinal);
    }

    /// <summary>
    /// The positive battery flags were real in the last release and are all over the internet, so they get
    /// an answer that says what changed rather than the generic unknown-option suggestion.
    /// </summary>
    [Theory]
    [InlineData("--data", "--no-data")]
    [InlineData("--docker", "--no-docker")]
    public async Task A_retired_battery_flag_names_its_replacement(string retired, string replacement)
    {
        var (console, fs, runner, command) = Build();

        var exit = await command.ExecuteAsync(["MyApp", retired], CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, exit);
        Assert.Empty(runner.Invocations);
        Assert.False(fs.FileExists("/proj/MyApp/MyApp.csproj"));
        Assert.Contains("on by default", console.ErrorText, StringComparison.Ordinal);
        Assert.Contains(replacement, console.ErrorText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("--jobs")]
    [InlineData("--no-jobs")]
    public async Task A_jobs_flag_says_jobs_come_with_the_database(string flag)
    {
        var (console, fs, runner, command) = Build();

        var exit = await command.ExecuteAsync(["MyApp", flag], CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, exit);
        Assert.Empty(runner.Invocations);
        Assert.False(fs.FileExists("/proj/MyApp/MyApp.csproj"));
        Assert.Contains("come with the database", console.ErrorText, StringComparison.Ordinal);
        Assert.Contains("--no-data", console.ErrorText, StringComparison.Ordinal);
    }

    /// <summary>
    /// The app applies its migrations when it starts, but only ones that exist — so when <c>rask new</c> could not
    /// create the first one, it says so. Applying it is no longer a step: that is the app's job now.
    /// </summary>
    [Fact]
    public async Task Skipping_the_restore_says_the_first_migration_still_has_to_be_added()
    {
        var (console, _, _, command) = Build();

        var exit = await command.ExecuteAsync(["MyApp", "--no-restore"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Contains("rask db add Init", console.OutText, StringComparison.Ordinal);
        Assert.DoesNotContain("rask db update", console.OutText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("react")]
    [InlineData("vue")]
    [InlineData("angular")]
    public async Task A_javascript_front_end_is_not_a_template_rask_new_writes(string template)
    {
        var (console, fs, runner, command) = Build();

        var exit = await command.ExecuteAsync(["MyApp", "--template", template], CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, exit);
        Assert.Empty(runner.Invocations);
        Assert.Empty(fs.Files);
        Assert.Contains($"does not accept '{template}'", console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Islands_are_not_an_option_rask_new_takes()
    {
        var (console, fs, runner, command) = Build();

        var exit = await command.ExecuteAsync(["MyApp", "--islands", "react"], CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, exit);
        Assert.Empty(runner.Invocations);
        Assert.Empty(fs.Files);
        Assert.Contains("Unknown option '--islands'", console.ErrorText, StringComparison.Ordinal);
    }

    // #1083: the next-steps text is written before restore, build and migration run, and it used to announce the
    // first migration as applied — under a restore that had just failed and a migration that never ran.
    [Fact]
    public async Task A_failed_restore_does_not_claim_the_migration_was_applied()
    {
        var (console, _, runner, command) = Build();
        runner.RunHandler = args => args.Count > 0 && args[0] == "restore" ? 1 : 0;

        var exit = await command.ExecuteAsync(["MyApp"], CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.DoesNotContain("The first migration is in Migrations/", console.OutText, StringComparison.Ordinal);
    }

    // #1083: named before the restore, so NU1103 is not the first and only thing a reader sees.
    [Fact]
    public async Task A_pinned_package_the_feed_never_published_is_named_before_the_restore()
    {
        var console = new StringConsole();
        var runner = new FakeProcessRunner();
        var command = new NewCommand(console, new FakeFileSystem(), runner, WorkingDirectory)
        {
            Feed = new PackageFeed((id, _) => Task.FromResult<IReadOnlyCollection<string>?>(
                id == "Rask.DevTools" ? [] : null)),
        };

        await command.ExecuteAsync(["MyApp"], CancellationToken.None);

        Assert.Contains("Rask.DevTools", console.ErrorText, StringComparison.Ordinal);
        Assert.Contains("NU1103", console.ErrorText, StringComparison.Ordinal);
        Assert.DoesNotContain("Rask.Server", console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_created_migration_says_the_app_applies_it_when_it_starts()
    {
        var (console, _, _, command) = Build();

        var exit = await command.ExecuteAsync(["MyApp"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Contains(
            "The first migration is in Migrations/; the app applies it to app.db when it starts.",
            console.OutText,
            StringComparison.Ordinal);
    }

    // The app migrates itself on start, so `rask new` adds the first migration and leaves applying it to the first run.
    [Fact]
    public async Task The_first_migration_is_added_but_not_applied_by_the_command()
    {
        var (_, _, runner, command) = Build();

        var exit = await command.ExecuteAsync(["MyApp"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Contains(runner.Invocations, i => i.Arguments.Contains("ef") && i.Arguments.Contains("migrations"));
        Assert.DoesNotContain(runner.Invocations, i => i.Arguments.Contains("ef") && i.Arguments.Contains("database"));
    }

    /// <summary>
    ///     <c>--auth</c> is gone, and refused by name rather than quietly ignored.
    /// </summary>
    /// <remarks>
    ///     A flag the CLI accepts and then disregards is the most expensive kind to discover: the project
    ///     is scaffolded, looks right, and is missing the thing that was asked for. So this errors, and the
    ///     message names the line in Program.cs that replaces it.
    /// </remarks>
    [Fact]
    public async Task Auth_says_it_is_gone_and_points_at_what_replaced_it()
    {
        var (console, fs, runner, command) = Build();

        var exit = await command.ExecuteAsync(["MyApp", "--auth"], CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, exit);
        Assert.Empty(runner.Invocations);
        Assert.False(fs.FileExists("/proj/MyApp/MyApp.csproj"));

        Assert.Contains("--auth is gone", console.ErrorText, StringComparison.Ordinal);
        Assert.Contains("delete Features/Shared/User.cs", console.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task All_batteries_says_it_is_gone()
    {
        var (console, _, runner, command) = Build();

        var exit = await command.ExecuteAsync(["MyApp", "--all-batteries"], CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, exit);
        Assert.Empty(runner.Invocations);
        Assert.Contains("--all-batteries is gone", console.ErrorText, StringComparison.Ordinal);
        Assert.Contains("--no-data", console.ErrorText, StringComparison.Ordinal);
        Assert.DoesNotContain("--no-<battery>", console.ErrorText, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The language flags are gone (#854), and refused by name rather than quietly ignored.
    /// </summary>
    /// <remarks>
    ///     <c>--culture</c> took a VALUE, which is what makes ignoring it worse than usual: the tag would
    ///     be swallowed as a stray argument and the app scaffolded in English while the command line said
    ///     Hungarian. Nothing would report it. The message names <c>Rask:Cultures</c> in appsettings.json,
    ///     where every template lists its languages, because "where do I put my languages now" is the only
    ///     question a reader of this error has.
    /// </remarks>
    [Theory]
    [InlineData("--culture", "hu")]
    [InlineData("--culture=hu", null)]
    [InlineData("--no-localization", null)]
    [InlineData("--localization", null)]
    public async Task The_language_flags_are_refused_and_say_where_languages_live(string flag, string? value)
    {
        var (console, _, runner, command) = Build();
        string[] args = value is null ? ["MyApp", flag] : ["MyApp", flag, value];

        var exit = await command.ExecuteAsync(args, CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, exit);
        Assert.Empty(runner.Invocations);
        Assert.Contains("Rask:Cultures", console.ErrorText, StringComparison.Ordinal);
        Assert.Contains("appsettings.json", console.ErrorText, StringComparison.Ordinal);
        Assert.DoesNotContain("configureCulture", console.ErrorText, StringComparison.Ordinal);
    }

    /// <summary>
    /// The shape the removed template's bug actually took: <c>--template native</c> was accepted, fell
    /// through to the default arm, wrote an ASP.NET server project and exited 0. TemplateCatalogTests pins
    /// the catalog entry's absence; this pins the end-to-end refusal, which is what a user would have hit.
    /// </summary>
    [Theory]
    [InlineData("native")]
    public async Task The_removed_template_is_a_usage_error_and_scaffolds_nothing(string removed)
    {
        var (console, fs, _, command) = Build();

        var exit = await command.ExecuteAsync(["Field", "--template", removed], CancellationToken.None);

        Assert.Equal(2, exit);
        // It names the templates that do exist.
        Assert.Contains("server", console.ErrorText, StringComparison.Ordinal);
        Assert.Contains("wasm", console.ErrorText, StringComparison.Ordinal);
        // Nothing was written: the bug wrote a whole Server project before signing off.
        Assert.False(fs.FileExists("/proj/Field/Field.csproj"));
    }

    // The first migration builds the project to load the DbContext, and that build defaults to
    // RaskSpaBuild=true — a WebAssembly client publish behind a line that reads "Creating the first
    // migration…". MSBuild reads properties from the environment, so the overlay on the dotnet-ef child
    // is what turns it off without touching `rask db`'s argument surface.
    [Fact]
    public async Task The_first_migration_does_not_build_the_front_end()
    {
        var (_, _, runner, command) = Build();

        var exit = await command.ExecuteAsync(["Blog"], CancellationToken.None);

        Assert.Equal(0, exit);

        var ef = runner.Invocations
            .Where(i => i.Arguments.Contains("ef") && i.Arguments.Contains("migrations"))
            .ToList();
        Assert.NotEmpty(ef);

        foreach (var invocation in ef)
        {
            Assert.NotNull(invocation.Environment);
            Assert.Equal("false", invocation.Environment!["RaskSpaBuild"]);
        }
    }

    [Fact]
    public async Task The_web_push_key_file_is_written_as_a_secret_and_nothing_else_is()
    {
        // #1124: the file holds the private key that signs every push, so it reaches disk owner-only
        // instead of with the umask every other scaffolded file gets.
        var (_, fs, _, command) = Build();

        var exit = await command.ExecuteAsync(["MyApp", "--template", "server"], CancellationToken.None);

        Assert.Equal(0, exit);
        var secret = Assert.Single(fs.SecretFiles);
        Assert.EndsWith("/MyApp/" + WebPushAssembly.DevelopmentSettingsFile, secret.Replace('\\', '/'), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Dry_run_as_json_is_the_files_that_would_be_written_and_nothing_else()
    {
        var (console, fs, runner, command) = Build();

        var exit = await command.ExecuteAsync(["MyApp", "--dry-run", "--json"], CancellationToken.None);

        Assert.Equal(0, exit);
        using var document = JsonDocument.Parse(console.OutText);
        var root = document.RootElement;
        Assert.Equal("server", root.GetProperty("template").GetString());
        Assert.Equal("MyApp", root.GetProperty("name").GetString());
        Assert.Equal("MyApp", root.GetProperty("directory").GetString());
        Assert.Contains(Path.Combine("MyApp", "MyApp.csproj"), root.GetProperty("files").EnumerateArray().Select(f => f.GetString()));
        Assert.False(fs.FileExists("/proj/MyApp/MyApp.csproj"));
        Assert.Empty(runner.Invocations);
    }

    [Fact]
    public async Task Json_without_a_dry_run_is_refused_before_anything_is_written()
    {
        var (console, fs, runner, command) = Build();

        var exit = await command.ExecuteAsync(["MyApp", "--json"], CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, exit);
        Assert.Contains("--json only applies to `rask new --dry-run`.", console.ErrorText, StringComparison.Ordinal);
        Assert.Empty(console.OutText);
        Assert.False(fs.FileExists("/proj/MyApp/MyApp.csproj"));
        Assert.Empty(runner.Invocations);
    }

    [Fact]
    public async Task Time_zone_names_the_new_app_s_wall_clock_in_its_appsettings()
    {
        var (console, fs, _, command) = Build();

        var exit = await command.ExecuteAsync(["Shop", "--time-zone", "Europe/London"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Empty(console.ErrorText);
        var settings = fs.ReadAllText("/proj/Shop/appsettings.json");
        Assert.Contains("\"TimeZone\": \"Europe/London\"", settings, StringComparison.Ordinal);
        Assert.DoesNotContain("America/New_York", settings, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Time_zone_names_a_browser_app_s_wall_clock_in_the_settings_its_build_reads()
    {
        var (console, fs, _, command) = Build();

        var exit = await command.ExecuteAsync(["Pad", "--template", "wasm", "--time-zone", "Asia/Tokyo"], CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Empty(console.ErrorText);
        Assert.Contains("\"TimeZone\": \"Asia/Tokyo\"", fs.ReadAllText("/proj/Pad/wwwroot/appsettings.json"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Europe/Atlantis", "names no time zone this machine knows")]
    [InlineData("GMT Standard Time", "is a Windows zone id; name its IANA id instead, e.g. --time-zone Europe/London")]
    public async Task A_time_zone_the_app_could_not_run_on_is_refused_before_anything_is_written(string zone, string refusal)
    {
        var (console, fs, runner, command) = Build();

        var exit = await command.ExecuteAsync(["Shop", "--time-zone", zone], CancellationToken.None);

        Assert.Equal(CliCommand.UsageExitCode, exit);
        Assert.Contains(refusal, console.ErrorText, StringComparison.Ordinal);
        Assert.False(fs.FileExists("/proj/Shop/appsettings.json"));
        Assert.Empty(runner.Invocations);
    }

    private static (StringConsole Console, FakeFileSystem Fs, FakeProcessRunner Runner, NewCommand Command) Build()
    {
        var console = new StringConsole();
        var fs = new FakeFileSystem();
        var runner = new FakeProcessRunner();
        return (console, fs, runner, new NewCommand(console, fs, runner, WorkingDirectory));
    }
}
