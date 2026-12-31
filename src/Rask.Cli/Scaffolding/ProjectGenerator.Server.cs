using System.Text;

namespace Rask.Cli.Scaffolding;

// The server template: an ASP.NET live-server Rask app.
internal static partial class ProjectGenerator
{
    /// <summary>Generates the <c>server</c> template into <paramref name="targetDirectory"/>.</summary>
    public static ScaffoldResult GenerateServer(
        string targetDirectory,
        string name,
        ServerBatteries batteries,
        string version)
    {
        ArgumentNullException.ThrowIfNull(batteries);

        // Apply the flags' implications once, up front, so the template's conditions are evaluated
        // against the resolved set. See ServerBatteries.Normalized.
        batteries = batteries.Normalized();

        var files = TemplateMaterializer.Files(
            targetDirectory, "server", name, batteries, version,
            vsCode: VsCodeSetup.Host);

        files = WithProgramCs(
            files, targetDirectory, ConfiguredProgramCs($"using {name}.Features.Shared;\n\n", batteries.Data, "app.Run<App>();"));

        return new ScaffoldResult(files, ServerNextSteps(name, batteries))
        {
            Packages = ServerPackages(batteries),
        };
    }

    // The committed Program.cs is the default app — every battery on, one line. The database turned off is a line in
    // it rather than a missing package, so the file is rewritten when there is one to say; text is null otherwise.
    private static IReadOnlyList<ScaffoldFile> WithProgramCs(IReadOnlyList<ScaffoldFile> files, string targetDirectory, string? text)
    {
        if (text is null)
        {
            return files;
        }

        var program = Path.Combine(targetDirectory, "Program.cs");
        return [.. files.Select(f => string.Equals(f.Path, program, StringComparison.Ordinal) ? f with { Content = text } : f)];
    }

    // Null when the database is on: the committed file is then the file, because every other battery is always on. `prefix`
    // is what precedes the app (a using, or nothing), and `run` the line that starts it. The database is the one battery
    // with an off-switch (--no-data), and it takes every table-backed one with it.
    private static string? ConfiguredProgramCs(string prefix, bool data, string run)
    {
        if (data)
        {
            return null;
        }

        return $$"""
            {{prefix}}var app = RaskApp.Create(args);

            // Every other battery is on, and every setting lives in appsettings.json under "Rask" (https://rask.sh/docs/guides/configuration/).
            app.Configure(c => c.Data.Off());

            {{run}}

            """;
    }

    // The package list, in the same order the csproj emits them, so `rask new`'s summary matches the file.
    // Rask.Server carries every battery; the database turned off is a line in Program.cs, never a missing reference.
    // Rask.DevTools is named directly because its build/ hooks are what keep it out of a Release publish.
    // Rask.Testing and Rask.Testing.Data are the test project's, listed so the summary names every package the scaffold pins.
    private static List<string> ServerPackages(ServerBatteries batteries) =>
        batteries.Tests
            ? ["Rask.Server", "Rask.Ui", "Rask.DevTools", "Rask.Testing", "Rask.Testing.Data"]
            : ["Rask.Server", "Rask.Ui", "Rask.DevTools"];

    private static string ServerNextSteps(string name, ServerBatteries batteries)
    {
        var steps = new StringBuilder();
        steps.Append("Created ").Append(name).Append(" (Rask server app).\n\nNext steps:\n");
        steps.Append("  cd ").Append(name).Append('\n');
        steps.Append("  rask dev            # run with hot reload (or: dotnet run)\n");
        AppendTestStep(steps, batteries.Tests);
        if (batteries.Docker)
        {
            steps.Append("  docker build -t ").Append(name.ToLowerInvariant()).Append(" .   # then: docker run -p 8080:8080 …\n");
        }

        // The server's Web Push is always on, so its keys were minted with every scaffold.
        AppendBatteryNextSteps(steps, batteries, push: true);

        return steps.ToString();
    }

    /// <summary>The <c>dotnet test</c> line, when the scaffold has a test project to run.</summary>
    private static void AppendTestStep(StringBuilder steps, bool tests)
    {
        if (tests)
        {
            steps.Append("  dotnet test         # run the tests — the first one already passes\n");
        }
    }

    /// <summary>
    ///     The next-steps paragraphs that depend only on the batteries, not on the template: the first
    ///     entity, and Web Push's keys.
    /// </summary>
    /// <remarks>
    ///     Kept apart from the template's own steps because they are about the batteries: no scaffolded
    ///     csproj carries a <c>UserSecretsId</c>, so a push paragraph must never print
    ///     <c>dotnet user-secrets set</c> lines.
    /// </remarks>
    private static void AppendBatteryNextSteps(StringBuilder steps, ServerBatteries batteries, bool push)
    {
        // Nothing about whether migrations ran: this text is written before `rask new` restores, builds and
        // migrates, so it cannot know. It used to say "The first migration is already applied to app.db" here,
        // which a failed restore then contradicted two lines later (#1083). NewCommand says it only once the
        // migration has actually been created, and prints the manual step when it was skipped or failed.
        if (batteries.Data)
        {
            // Keyed by a typed id over a Guid, the default https://rask.sh/docs/guides/domain/ recommends: the id is the row's from the
            // first line (Rask gives it where the entity is built, a version-7 Guid), so an event raised in a factory never carries 0 (RASK145).
            // Nothing declares ProductId: naming it as the key is enough, and Rask generates it.
            steps.Append("\nFor your first entity, declare a class deriving from Aggregate<TId> — no DbSet, no\n");
            steps.Append("configuration class, no registration, no id type: name one, and Rask generates it as a\n");
            steps.Append("typed id over a Guid, which Rask gives the row where it is built (time-ordered, version 7), before\n");
            steps.Append("the row is ever saved:\n");
            steps.Append("\n  public sealed partial class Product : Aggregate<ProductId>\n");
            steps.Append("  {\n");
            steps.Append("      public Moment CreatedAt { get; }\n");
            steps.Append("      public string Name { get; private set; } = \"\";\n");
            steps.Append('\n');
            steps.Append("      public static Task<Product> Create(CreateRequest r) => Create<Product>(r);\n");
            steps.Append("      public void Update(UpdateRequest r) => base.Update(r);\n");
            steps.Append("      public new void Delete() => base.Delete();\n");
            steps.Append("  }\n");
            steps.Append("\nThen `rask db add <Name>`; the app applies the migration to app.db when it starts. Read it off\n");
            steps.Append("its generated read face — Product.Where(...) — and write it through the entries its three\n");
            steps.Append("one-liners open — Product.Create(new() { Name = name }), Product.Update(id, version, request),\n");
            steps.Append("Product.Delete(id, version) — or a form over a request: Ui.Form.Model(Model)\n");
            steps.Append(".OnSubmit(r => Product.Create(r))[r => …], Model a Product.CreateRequest of the page.\n");
        }

        if (push)
        {
            // It used to say "Web Push needs a VAPID key pair, generate one and save it to user-secrets",
            // and then printed two `dotnet user-secrets set` lines that could not work: no scaffolded
            // csproj carries a UserSecretsId, so both failed with "Could not find the global property
            // 'UserSecretsId'" — the first thing a reader met after `rask new` was an error. The keys are
            // minted here now (WebPushAssembly), so this reports what happened instead of assigning work.
            steps.Append("\nWeb Push needs a VAPID key pair, so one was generated for this app and written to\n");
            steps.Append("appsettings.Development.json. It is gitignored: the private key signs every push you\n");
            steps.Append("send, so it never belongs in the repository. Nothing else to do to push locally.\n");
            steps.Append("\nDeployed, both keys come from the environment — give production a pair of its own:\n");
            steps.Append("  rask deploy --env \"Rask:Push:VapidKeys:PublicKey=<public>\" \\\n");
            steps.Append("              --env \"Rask:Push:VapidKeys:PrivateKey=<private>\"\n");
            steps.Append("  (VapidKeys.Generate() returns a fresh pair. Replacing a pair unsubscribes\n");
            steps.Append("   everyone already subscribed to the old one.)\n");
        }
    }
}
