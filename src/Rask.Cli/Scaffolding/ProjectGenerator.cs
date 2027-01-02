namespace Rask.Cli.Scaffolding;

/// <summary>
/// Generates a whole project directly (the CLI is the scaffolding authority — no <c>dotnet new</c> /
/// Rask.Templates). Each template is hand-ported here: files are emitted with the placeholder namespace
/// <c>Company.RaskServer</c> and a final pass rewrites it (and the csproj filename) to the app name, so the
/// content reads exactly like the source template. Flag conditionals (<c>--auth</c>/<c>--pwa</c>/<c>--cqrs</c>/
/// <c>--docker</c>) are generation logic, not <c>#if</c> markers. Package references are pinned to the
/// version the caller passes (the CLI's own version).
/// </summary>
/// <remarks>
/// One template per partial file — <c>.Server.cs</c>, <c>.Wasm.cs</c>.
/// This remark is the map a reader uses to find the emitter for a template, so it has to name files that exist.
/// <para>
/// Every template is a SINGLE project. A server app moves to WebAssembly by itself (transparent WASM), so
/// there is no template with a hand-written browser half.
/// </para>
/// </remarks>
internal static partial class ProjectGenerator;
