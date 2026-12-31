using System.Reflection;
using System.Reflection.Metadata;
using System.Security.Cryptography;
using Rask.Core;

namespace Rask.Testing;

/// <summary>What a test project pressed and asked for, left where another project of the same run finds it, and what the apps its browser tests started did.</summary>
/// <remarks>
///     Kept in the temp folder by the app's sources: the hashes its symbols hold of each file. A Debug and a Release build of one version are one, and a record of
///     another version is not found.
/// </remarks>
internal sealed class PressedRecords
{
    private static readonly Lock Saving = new();
    private static int _saved;

    public HashSet<string> Drawn { get; } = new(StringComparer.Ordinal);

    public HashSet<string> Ran { get; } = new(StringComparer.Ordinal);

    public HashSet<string> Asked { get; } = new(StringComparer.Ordinal);

    /// <summary>What this process did, and the apps it started.</summary>
    internal static PressedRecords OfThisRun()
    {
        var all = new PressedRecords();
        var record = HandlerRecord.Active!;
        all.Drawn.UnionWith(record.Drawn.Select(HandlerRecord.KeyOf));
        all.Ran.UnionWith(record.HasRun.Select(HandlerRecord.KeyOf));
        all.Asked.UnionWith(record.WereAsked);
        foreach (var host in HandlerRecord.Hosts.Where(File.Exists))
        {
            all.Read(host);
        }

        return all;
    }

    /// <summary>Takes in what the test project <paramref name="project" /> left of this version of <paramref name="app" />.</summary>
    /// <exception cref="InvalidOperationException">It left none.</exception>
    internal void Add(Assembly app, string project)
    {
        var file = FileOf(app, project);
        if (!File.Exists(file))
        {
            throw new InvalidOperationException(
                $"Pressed.Never was asked to count what {project} pressed, and {project} left no record of this version of {app.GetName().Name}. Run {project} first, on "
                + "the same machine and over the same sources; a Debug and a Release build are one.");
        }

        Read(file);
    }

    /// <summary>Leaves this project's record, when anything has come to it since the last time.</summary>
    internal static void Save()
    {
        if (HandlerRecord.Active is not { } record || AppUnderTest.Assembly is not { } app || ProjectName() is not { } project)
        {
            return;
        }

        lock (Saving)
        {
            var held = record.Drawn.Count + record.HasRun.Count + record.WereAsked.Count;
            if (held == _saved && HandlerRecord.Hosts.IsEmpty)
            {
                return;
            }

            _saved = held;
            var all = OfThisRun();
            var file = FileOf(app, project);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllLines(
                file, [.. all.Drawn.Select(static key => "drawn\t" + key), .. all.Ran.Select(static key => "ran\t" + key), .. all.Asked.Select(static key => "asked\t" + key)]);
        }
    }

    /// <summary>The test project this process runs, by its deps file.</summary>
    internal static string? ProjectName() =>
        (AppContext.GetData("APP_CONTEXT_DEPS_FILES") as string)?.Split(';', StringSplitOptions.RemoveEmptyEntries) is [var first, ..]
            ? Path.GetFileName(first).Replace(".deps.json", "", StringComparison.OrdinalIgnoreCase)
            : null;

    internal static string FileOf(Assembly app, string project) => Path.Combine(HandlerRecord.Folder, app.GetName().Name + "-" + VersionOf(app), project + ".txt");

    private static string VersionOf(Assembly app)
    {
        using var symbols = AssemblySymbols.Open(app);
        if (symbols?.Reader is not { } reader)
        {
            return app.ManifestModule.ModuleVersionId.ToString("N");
        }

        // Of the files that hold code, and without what the build writes itself. A coverage run rewrites the symbols of the app it measures, and
        // leaves out a file of enums or interfaces alone; what a configuration changes stands under obj.
        var sources = WithCode(reader).Select(reader.GetDocument)
            .Where(document => !reader.GetString(document.Name).Replace('\\', '/').Contains("/obj/", StringComparison.Ordinal))
            .Select(document => Convert.ToHexString(reader.GetBlobBytes(document.Hash)))
            .Order(StringComparer.Ordinal);
        return Convert.ToHexString(SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(string.Concat(sources))))[..16];
    }

    private static HashSet<DocumentHandle> WithCode(MetadataReader reader)
    {
        HashSet<DocumentHandle> files = [];
        foreach (var method in reader.MethodDebugInformation.Select(reader.GetMethodDebugInformation).Where(static method => !method.SequencePointsBlob.IsNil))
        {
            // A method written across files names each at its own place.
            files.UnionWith(method.Document.IsNil ? method.GetSequencePoints().Select(static point => point.Document) : [method.Document]);
        }

        return files;
    }

    // The app may be writing still: what is there is read, a last line cut short left out.
    private void Read(string file)
    {
        using var reader = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
        var text = reader.ReadToEnd();
        foreach (var line in text[..(text.LastIndexOf('\n') + 1)].Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.TrimEnd('\r').Split('\t') is [var what, var which])
            {
                (what switch { "drawn" => Drawn, "ran" => Ran, _ => Asked }).Add(which);
            }
        }
    }
}
