using Microsoft.Build.Utilities;

namespace Rask.Tailwind.Tasks.Tests;

/// <summary>A class written in a library beside the app is in the app's stylesheet after the next build: the files its <c>@source</c> names are the step's inputs.</summary>
public sealed class StylesheetSourcesTaskTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("rask-sources-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void What_the_stylesheet_names_outside_the_project_is_told()
    {
        Write("Shop/Styles/app.css", """
            @import "tailwindcss" source("../../Words");
            @import "../../Kit/kit.css";
            @source "../../Shop.Components";
            @source "../../Shared/**/*.{cs,razor}";
            @source "..";
            @source inline("underline");
            /* @source "../../Old"; */
            """);
        string[] named = ["Kit/kit.css", "Shared/A/Row.razor", "Shop.Components/Card.cs", "Shop.Components/Deep/Price.cs", "Words/said.txt"];
        string[] others =
        [
            "Shop/Page.cs", // the project's own globs have it
            "Shop.Components/obj/Made.cs", "Shop.Components/bin/Made.cs", "Shop.Components/node_modules/a/index.js",
            "Shop.Components/picture.png", "Old/Gone.cs", "Elsewhere/No.cs",
        ];
        foreach (var file in named.Concat(others))
        {
            Write(file, "");
        }

        Assert.Equal(named, Sources());
    }

    [Fact]
    public void A_sheet_it_imports_names_its_own_from_where_it_stands()
    {
        Write("Shop/Styles/app.css", "@import \"../../Kit/kit.css\";");
        Write("Kit/kit.css", "@source \"./parts\";");
        Write("Kit/parts/Card.cs", "");

        Assert.Equal(["Kit/kit.css", "Kit/parts/Card.cs"], Sources());
    }

    [Fact]
    public void A_folder_that_is_not_there_is_no_error()
    {
        Write("Shop/Styles/app.css", "@source \"../../Nowhere\";");

        Assert.Empty(Sources());
    }

    private string At(string file) => Path.Combine(_root, file);

    private void Write(string file, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(At(file))!);
        File.WriteAllText(At(file), text);
    }

    private IEnumerable<string> Sources()
    {
        var task = new StylesheetSourcesTask { BuildEngine = new RecordingEngine(), Stylesheet = At("Shop/Styles/app.css"), ProjectDirectory = At("Shop") };
        Assert.True(task.Execute());
        return task.Sources.Select(source => Path.GetRelativePath(_root, source.ItemSpec).Replace('\\', '/'));
    }
}
