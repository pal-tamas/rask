using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Rask.Core.Diagnostics.DevTools;
using Rask.DevTools.Probe;

namespace Rask.DevTools;

/// <summary>
///     A panel in the page you are working on. It shows what page and app say to each other, which components the page is made of, which
///     were drawn and why, how long it took, and what went wrong.
/// </summary>
/// <remarks>
///     <para><img src="img/devtools/pill.webp" alt="A page with the Rask button in its bottom-left corner" /></para>
///     <para>
///         A new project has it: run it with <c>rask dev</c> and press the button in the corner, or Ctrl+Shift+D. It is there in a Debug
///         build in Development, for a browser on the same machine, and in nothing you publish. For another machine set
///         <c>RASK_DEVTOOLS_ALLOW_REMOTE=1</c> in the app's environment.
///     </para>
///     <list type="table">
///         <listheader><term>Tab</term><description>Look here when</description></listheader>
///         <item><term>Wire</term><description>a click seems to do too much or nothing: every message, its size, and the time since the last</description></item>
///         <item><term>Tree</term><description>you want to know what a component was given. <b>Pick</b> finds the one you point at</description></item>
///         <item><term>Renders</term><description>the page draws more than it should: how often each component was drawn, and why</description></item>
///         <item><term>Perf</term><description>something is slow: the handler, the drawing, or the browser</description></item>
///         <item><term>Errors</term><description>something failed: the exception, its component, and a warning of Rask</description></item>
///     </list>
///     <para><img src="img/devtools/tree.webp" alt="The Tree tab: the components of the page, with the properties of the one selected" /></para>
///     <para>
///         In Renders, <c>props</c> means a property changed, <c>state</c> that a handler ran, <c>children</c> or <c>context</c> that it
///         follows its parent. <b>Flash on the page</b> frames each component as it is drawn: a frame in which nothing changed is work you
///         can save.
///     </para>
///     <para><img src="img/devtools/renders.webp" alt="The Renders tab: how often each component was drawn, and why" /></para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Sharing the screen with a secret in a property called <c>Code</c>. A property is hidden by its name (<c>Password</c>,
///         <c>Token</c>, <c>Secret</c>) or its type; put <c>[PersonalData]</c> on any other.
///     </para>
/// </remarks>
/// <page address="devtools" description="Inspect a running C# web app from inside the page: messages, the component tree with its properties, what was drawn and why, timings and errors." title="DevTools" group="Advanced" order="7" steps="none" search="In-page devtools for C# web apps" />
internal sealed partial class DevToolsBootstrap : IRaskDevToolsBootstrap
{
    public void Attach(IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        // The host face first: a face that installs the probe before the container exists registers it as an instance,
        // which the registrations below then leave alone.
        AttachHost(services);
        services.TryAddSingleton(DevToolsRegistration.Instance);
        // What the runtime reports to, and where it lands — one of each per container. Registered on every attach, but
        // installed into the process-wide hook only where the devtools switch on, which is the host's decision.
        services.TryAddSingleton<DevToolsFeeds>();
        services.TryAddSingleton<DevToolsProbe>();
    }

    /// <summary>
    ///     What only one host face adds. Implemented in a file compiled for that target framework alone
    ///     (<c>DevToolsBootstrap.Server.cs</c>); a face with nothing to add has no implementation, and the
    ///     compiler removes the call.
    /// </summary>
    static partial void AttachHost(IServiceCollection services);
}
