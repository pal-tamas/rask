namespace Rask.Generators;

// Builds the help-link URI an IDE opens when you click a Rask diagnostic id (RASKxxx). Points at
// the per-diagnostic anchor in the docs, so every error/warning links straight to its cause + fix.
/// <summary>
///     The strictest check of your code, with one line in a file. A new project has it: a mistake the compiler can see stops the build,
///     in the app and in its tests.
/// </summary>
/// <remarks>
///     <para>
///         The line stands in <c>Directory.Build.props</c>, beside the solution, so it holds for every project. An app that has never been
///         checked begins with <c>warnings</c>, which lists the same things and stops nothing.
///     </para>
///     <list type="table">
///         <listheader><term>It checks</term><description>Which means</description></listheader>
///         <item><term>what may be <c>null</c></term><description>a value that may be missing is asked for before it is used</description></item>
///         <item><term>the .NET analyzers</term><description>at the level <c>latest-recommended</c></description></item>
///         <item><term>the style in <c>.editorconfig</c></term><description>an unused <c>using</c> too</description></item>
///         <item><term>the names of tests</term><description>a sentence: <c>An_empty_order_is_refused</c></description></item>
///         <item><term>the rules of Rask</term><description>every <see href="https://rask.sh/docs/guides/diagnostics/">RASK</see> warning; those that are otherwise a hint are warnings here</description></item>
///     </list>
///     <para>
///         A known weakness in a package you use stays a warning, so that a build does not fail overnight. One project may be left out with
///         <c>false</c> in its own project file.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Writing it in a project file. There it comes too late for the unused <c>using</c>s, and the tests are without it.
///     </para>
/// </remarks>
/// <example>
///     <code lang="xml">
/// &lt;Project&gt;
///   &lt;PropertyGroup&gt;
///     &lt;RaskStrict&gt;errors&lt;/RaskStrict&gt;
///   &lt;/PropertyGroup&gt;
/// &lt;/Project&gt;
///     </code>
/// </example>
/// <page address="code-analysis" title="Strict mode" group="Advanced" order="5" steps="none" search="Warnings as errors for a C# app, with one line" />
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
