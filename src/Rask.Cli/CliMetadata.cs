using System.Reflection;

namespace Rask.Cli;

/// <summary>
///     One line installs everything Rask needs: the .NET SDK, when there is none, the <c>rask</c> tool, and what it works with. It
///     all goes into your home folder, without <c>sudo</c>.
/// </summary>
/// <remarks>
///     <para>
///         Open a new terminal afterwards, so that it finds <c>rask</c>. An SDK you have is used and left as it is. Docker is not installed;
///         you need it for the first <see href="https://rask.sh/docs/guides/deployment/">deploy</see>.
///     </para>
///     <para>To see each step without taking it, or to leave one out:</para>
///     <code lang="bash">
/// curl -sSL https://rask.sh/rask.sh | sh -s -- --dry-run
/// curl -sSL https://rask.sh/rask.sh | sh -s -- --no-wasm-tools
///     </code>
///     <list type="table">
///         <listheader><term>Option</term><description>Effect</description></listheader>
///         <item><term><c>--no-wasm-tools</c></term><description>without the workload for apps that run in the browser</description></item>
///         <item><term><c>--no-sdk</c>, <c>--no-ef</c></term><description>without the SDK, without <c>dotnet-ef</c></description></item>
///         <item><term><c>--no-path</c></term><description>leaves your shell's profile alone and prints the line for it</description></item>
///         <item><term><c>--version &lt;v&gt;</c>, <c>--prerelease</c></term><description>another version</description></item>
///         <item><term><c>--dry-run</c></term><description>prints every step and does none</description></item>
///     </list>
///     <para><b>By hand</b></para>
///     <code lang="bash">
/// dotnet tool install -g Rask.Cli
/// dotnet tool install -g dotnet-ef
/// dotnet workload install wasm-tools
/// rask doctor
///     </code>
///     <para><b>A newer version, or none</b></para>
///     <para>
///         The same line again brings the tool up to date. To remove it, run <c>dotnet tool uninstall -g Rask.Cli</c> and delete the lines
///         between <c># >>> rask installer >>></c> and <c># &lt;&lt;&lt; rask installer &lt;&lt;&lt;</c> from your shell's profile.
///     </para>
///     <para><b>When it does not work</b></para>
///     <list type="table">
///         <listheader><term>You see</term><description>Do</description></listheader>
///         <item><term><c>rask: command not found</c></term><description>open a new terminal</description></item>
///         <item><term><c>You must install .NET to run this application</c></term><description><c>export DOTNET_ROOT="$HOME/.dotnet"</c>, or the folder your SDK is in</description></item>
///         <item><term><c>could not install the wasm-tools workload</c></term><description><c>sudo dotnet workload install wasm-tools</c>: your SDK belongs to the whole machine</description></item>
///     </list>
///     <para><b>The common mistake</b></para>
///     <para>
///         Installing it again because a command is missing. <c>rask doctor</c> says what is not there, and how to get it.
///     </para>
/// </remarks>
/// <example>
///     <code lang="bash">
/// curl -sSL https://rask.sh/rask.sh | sh
///     </code>
///     <para>On Windows, in PowerShell:</para>
///     <code lang="powershell">
/// irm https://rask.sh/rask.ps1 | iex
///     </code>
/// </example>
/// <page address="installation" description="Install Rask with one line on macOS, Linux or Windows: the .NET SDK, the rask tool, dotnet-ef and the WebAssembly workload, in your home folder." title="Installing Rask" group="Start here" order="2" steps="none" search="Install the CLI and the .NET SDK with one command" />
internal static class CliMetadata
{
    public static string Version { get; } = ResolveVersion();

    /// <summary>Whether this very version was published with its packages: the nightly's pack says so of a prerelease.</summary>
    internal static bool IsPublished { get; } = typeof(CliMetadata).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Any(static said => string.Equals(said.Key, "RaskPublished", StringComparison.Ordinal) && string.Equals(said.Value, "true", StringComparison.Ordinal));

    private static string ResolveVersion()
    {
        var informational = typeof(CliMetadata).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;

        if (string.IsNullOrEmpty(informational))
        {
            return typeof(CliMetadata).Assembly.GetName().Version?.ToString() ?? "0.0.0";
        }

        // MinVer appends "+<commit-sha>" build metadata; trim it for a clean display version.
        var plus = informational.IndexOf('+', StringComparison.Ordinal);
        return plus >= 0 ? informational[..plus] : informational;
    }
}
