using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Live;

namespace Rask.Core.Components;

/// <summary>
///     The app's own stylesheet. <c>dotnet build</c> makes it with Tailwind CSS from <c>Styles/app.css</c> and the classes your C#
///     names; there is nothing to install and nothing to configure.
/// </summary>
/// <remarks>
///     <para>
///         Every project has it. The build looks for class names in your code and writes those it finds, so a class put together from
///         pieces is not found: write <c>warm ? "text-red-600" : "text-blue-600"</c>, not <c>$"text-{color}-600"</c>.
///     </para>
///     <para>Your own CSS and your own colours go into <c>Styles/app.css</c>, under the line that brings Tailwind and the kit:</para>
///     <code lang="css">
/// @import "./vendor/rask-ui.css";
///
/// @theme {
///   --color-brand: #0f766e;
/// }
///
/// .receipt { @apply font-mono text-sm; }
///     </code>
///     <para>
///         The style of one component alone is a <c>.css</c> file beside it, with the component's name. A page links the sheet by itself.
///         An app that writes its whole head itself names this component in its <c>HeadAssets</c>.
///     </para>
///     <para><b>In the project file</b></para>
///     <list type="table">
///         <listheader><term>Property</term><description>For</description></listheader>
///         <item><term><c>RaskTailwindVersion</c></term><description>another version of Tailwind than the one this Rask was made with</description></item>
///         <item><term><c>RaskTailwindOffline</c></term><description>a build without a network: what is missing stops it, and it says where to put the file</description></item>
///         <item><term><c>RaskTailwindPath</c></term><description>a Tailwind program of your own, where there is none to fetch for the machine</description></item>
///         <item><term><c>RaskTailwindReleaseBaseUrl</c></term><description>a mirror to fetch it from; it is checked all the same</description></item>
///         <item><term><c>RaskTailwindInput</c>, <c>RaskTailwindOutput</c></term><description>other files than <c>Styles/app.css</c> and <c>wwwroot/css/app.css</c></description></item>
///     </list>
///     <para>Keep <c>~/.rask</c> between the runs of a build server and the program is fetched once.</para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Editing <c>wwwroot/css/app.css</c>, or committing it. The next build writes it anew: change <c>Styles/app.css</c>.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// public sealed partial class PriceTag : Component
/// {
///     public bool Sale { get; set; }
///
///     protected override Component? Render() =>
///         Span.Class("rounded-full px-3 py-1 text-sm font-medium", Sale ? "bg-red-600 text-white" : "bg-slate-100")["12.50"];
/// }
///     ]]></code>
/// </example>
/// <page address="tailwind" description="Tailwind CSS in every project, compiled by dotnet build from the classes your C# names: your own colours and rules, build properties, builds without a network." title="Styles with Tailwind" group="Frontend" order="19" steps="none" search="Tailwind CSS in a .NET app without Node or npm" />
public sealed partial class AppStylesheet : Component
{
    /// <inheritdoc />
    protected override Component? Render() =>
        LiveRenderContext.Current?.Services?.GetService<IAppStylesheetSource>() is { } sheet
            ? Of(sheet.Path, sheet.Hash)
            : null;

    // The link itself, for this entry and for the document the host starts every page with (RootErrorBoundary).
    internal static Component Of(string path, string? hash) =>
        Link.Rel("stylesheet").Href(LiveOptions.PathBase + "/" + path + (hash is null ? "" : "?v=" + hash));
}
