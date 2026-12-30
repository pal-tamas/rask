namespace Rask.Generators.Shared;

// Builds the help-link URI an IDE opens when you click a Rask diagnostic id (RASKxxx). Points at
// the per-diagnostic anchor in the docs, so every error/warning links straight to its cause + fix.
// Mirrors DiagnosticHelp in Rask.Generators; the generator assemblies each get their own copy because
// they ship as independent analyzers.
/// <summary>
///     What the compiler says about code that uses Rask wrongly: one section for each id, with the code that is reported and the code
///     that is right.
/// </summary>
/// <remarks>
///     <para>
///         An <c>Error</c> stops the build and a <c>Warning</c> is a real problem that does not; an <c>Info</c> and a <c>Hidden</c> show
///         in the editor alone. In a project with <see href="https://rask.sh/docs/guides/code-analysis/">strict mode</see> a warning stops
///         the build too.
///     </para>
///     <para>These come from the build itself, with a text that says what to do:</para>
///     <list type="table">
///         <listheader><term>Code</term><description>What to do</description></listheader>
///         <item><term><c>RASKLANG001</c></term><description>take <c>&lt;LangVersion&gt;</c> out of the project: Rask needs C# 15</description></item>
///         <item><term><c>RASKSPA006</c></term><description>give each WebAssembly app a host of its own</description></item>
///         <item><term><c>RASKSPA008</c>, <c>RASKSPA009</c></term><description>give the WebAssembly app exactly one <c>&lt;TargetFramework&gt;</c></description></item>
///     </list>
///     <diagnostics />
/// </remarks>
/// <page address="diagnostics" title="Diagnostics" group="Advanced" order="90" search="RASK errors and warnings, with the right code" description="Every RASK diagnostic of the compiler: what it means, the C# code that is reported and the code that is right. Errors, warnings and the editor's quick fixes." />
internal static class DiagnosticHelp
{
    // The single category every RASKxxx descriptor reports under.
    //
    // There used to be two, split by which kind of thing produced the diagnostic: the incremental
    // generators used "Rask.Generators" and the analyzers used "Usage". That is an implementation
    // detail of this repo, and it leaked all the way out to the consumer — a category is what an
    // .editorconfig rule or an IDE's "group by category" keys on, so any attempt to treat the family
    // as a family (`dotnet_analyzer_diagnostic.category-Rask.severity = …`) silently caught half of
    // it (#609). One family, one category.
    public const string Category = "Rask";

    // A page's sections are lowercase: "## RASKxxx" is "#raskxxx".
    public static string Link(string id) => $"{DocsSite.Guides}diagnostics/#{id.ToLowerInvariant()}";
}
