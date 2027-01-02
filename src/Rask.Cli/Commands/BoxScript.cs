using System.Text;

namespace Rask.Cli.Commands;

/// <summary>
/// A bash script the CLI ships (<c>src/Rask.Cli/Rehearsal/*.sh</c>, embedded) run as root on the box over ssh, its settings
/// prepended as single-quoted assignments: <c>sudo bash -c '&lt;settings + script&gt;' &lt;name&gt; &lt;args&gt;</c>. One ssh
/// round trip a step, nothing copied to the box, nothing left there.
/// </summary>
internal static class BoxScript
{
    /// <summary>
    /// What one argument may hold on Linux (MAX_ARG_STRLEN, 128 KiB), less a margin: the script travels as one
    /// <c>bash -c</c> argument, and past this the box's kernel refuses it.
    /// </summary>
    internal const int MaxLength = 120 * 1024;

    /// <summary>The embedded script <paramref name="name"/> (<c>rehearse.sh</c>).</summary>
    internal static string Load(string name)
    {
        using var stream = typeof(BoxScript).Assembly.GetManifestResourceStream("RaskBox/" + name)
            ?? throw new InvalidOperationException($"The CLI was built without its box script {name}.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    /// <summary>The settings as bash assignments (a string, or an array for a list), then the script.</summary>
    internal static string Render(string script, IReadOnlyList<KeyValuePair<string, object>> settings)
    {
        var text = new StringBuilder("#!/usr/bin/env bash\n");
        foreach (var (name, value) in settings)
        {
            text.Append(name).Append('=');
            if (value is IEnumerable<string> list)
            {
                text.Append('(').AppendJoin(' ', list.Select(HostBootstrap.ShellQuote)).Append(')');
            }
            else
            {
                text.Append(HostBootstrap.ShellQuote(Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty));
            }

            text.Append('\n');
        }

        return text.Append(script).ToString();
    }

    /// <summary>
    /// The ssh arguments that run <paramref name="rendered"/> as root on the box with <paramref name="arguments"/> — every
    /// argument one the caller validated as a plain token (a copy's name, a migration id), quoted all the same.
    /// </summary>
    internal static IReadOnlyList<string> SshArguments(SshTarget target, string rendered, string name, IEnumerable<string> arguments) =>
    [
        .. target.ConnectionArguments(),
        "sudo bash -c " + HostBootstrap.ShellQuote(rendered) + " " + name + string.Concat(arguments.Select(a => " " + HostBootstrap.ShellQuote(a))),
    ];
}
