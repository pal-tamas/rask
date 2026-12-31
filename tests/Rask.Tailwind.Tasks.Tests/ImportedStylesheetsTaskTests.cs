using Microsoft.Build.Utilities;

namespace Rask.Tailwind.Tasks.Tests;

/// <summary>A stylesheet the app's own one imports is a part of it, and no component of its name is asked for (RASK015).</summary>
public sealed class ImportedStylesheetsTaskTests : IDisposable
{
    private readonly string _project = Directory.CreateTempSubdirectory("rask-imports-").FullName;

    public void Dispose() => Directory.Delete(_project, recursive: true);

    [Fact]
    public void What_the_apps_sheet_imports_at_any_depth_is_told_and_nothing_else()
    {
        Write("Styles/app.css", """
            @import "tailwindcss";
            @import "../Features/Print/print.css" layer(utilities);
            @import url('./base.css');
            /* @import "../Features/Old/old.css"; */
            @import "https://fonts.example/inter.css";
            """);
        Write("Styles/base.css", "@import './deeper.css';\n@import './app.css';");
        string[] files = ["Styles/base.css", "Styles/deeper.css", "Features/Print/print.css", "Features/Old/old.css", "Features/Cart/Cart.css"];
        foreach (var file in files)
        {
            if (!File.Exists(At(file)))
            {
                Write(file, ".x { color: red }");
            }
        }

        Assert.Equal(["Features/Print/print.css", "Styles/base.css", "Styles/deeper.css"], Imported(files));
    }

    // A component's own sheet stays its own, imported or not.
    [Fact]
    public void One_with_its_class_beside_it_stays_scoped()
    {
        Write("Styles/app.css", "@import \"../Features/Cart/Cart.css\";");
        Write("Features/Cart/Cart.css", "");
        Write("Features/Cart/Cart.cs", "");

        Assert.Empty(Imported(["Features/Cart/Cart.css"]));
    }

    private string[] Imported(string[] files)
    {
        var task = new ImportedStylesheetsTask { BuildEngine = new RecordingEngine(), Stylesheet = At("Styles/app.css"), Files = [.. files.Select(file => new TaskItem(At(file)))] };

        Assert.True(task.Execute());
        return [.. task.Imported.Select(item => Path.GetRelativePath(_project, item.ItemSpec).Replace('\\', '/')).Order(StringComparer.Ordinal)];
    }

    private string At(string file) => Path.Combine(_project, file);

    private void Write(string file, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(At(file))!);
        File.WriteAllText(At(file), text);
    }
}
