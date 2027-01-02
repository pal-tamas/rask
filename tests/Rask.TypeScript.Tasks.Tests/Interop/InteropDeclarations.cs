using System.Globalization;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.TypeScript.Tasks.Tests.Interop;

/// <summary>
///     Writes the TypeScript side of .NET's JS interop from its C# side: every <c>[JSExport]</c> method and every
///     <c>[JSImport]</c> declaration under <c>src/</c>, as <see cref="DeclarationsPath" /> (the shapes) and
///     <see cref="ConformancePath" /> (each module held to what .NET imports from it).
/// </summary>
/// <remarks>
///     <para>
///         Read from the source, not by reflection: both attributes stand under <c>#if RASK_BROWSER</c>, so the
///         assembly a test loads has neither. The files are parsed with that symbol defined, which is also what keeps
///         the non-browser stubs in their <c>#else</c> branches out.
///     </para>
///     <para>
///         A C# type this does not know is an error naming it, never a guess: an <c>any</c> in the output would let
///         exactly the drift through that the output exists to stop.
///     </para>
/// </remarks>
internal static class InteropDeclarations
{
    /// <summary>The generated ambient declarations, from the repository root.</summary>
    internal const string DeclarationsPath = "src/Rask.Wasm/Resources/rask-interop.generated.d.ts";

    /// <summary>The generated check that each module implements its imports, from the repository root.</summary>
    internal const string ConformancePath = "src/Rask.Wasm/Resources/rask-interop.generated.ts";

    /// <summary>The source each module .NET imports from is bundled from; null for one that is not a module.</summary>
    /// <remarks>
    ///     A module named in C# and missing here fails the generation: a new module is a decision about where its
    ///     functions are written, which a default would only hide.
    /// </remarks>
    internal static readonly IReadOnlyDictionary<string, string?> ModuleSources = new Dictionary<string, string?>(StringComparer.Ordinal)
    {
        ["rask"] = "src/Rask.Wasm/Resources/rask.wasm.ts",
        ["rask-devtools"] = "src/Rask.DevTools/Resources/rask-devtools-wasm.ts",
        ["rask.offthread"] = "src/Rask.Wasm/Resources/rask-offthread.ts",
        // The object rask-worker.ts hands setModuleImports, which `satisfies RaskWorkerModuleImports` where it is built.
        ["rask-worker"] = null,
    };

    private const string Regenerate =
        "// Written by tests/Rask.TypeScript.Tasks.Tests/Interop/InteropDeclarations.cs; InteropDeclarationTests fails while\n"
        + "// this file differs from what C# says, and prints the file it expected. To rewrite it:\n"
        + "//     RASK_UPDATE_GOLDEN=1 dotnet test tests/Rask.TypeScript.Tasks.Tests --filter FullyQualifiedName~InteropDeclarationTests\n";

    private const string DeclarationsHeader =
        "// GENERATED from the [JSExport] and [JSImport] declarations in src/**/*.cs. Do not edit.\n"
        + "//\n"
        + "// The browser end of .NET's JS interop, stated once, in C#: each [JSExport] method is a member TypeScript may call,\n"
        + "// each [JSImport] a function a module has to export. rask-interop.generated.ts holds every module to its imports, and\n"
        + "// the runtime type-check compiles both, so a method renamed or retyped on either side fails CI instead of a browser.\n"
        + "//\n"
        + Regenerate;

    private const string ConformanceHeader =
        "// GENERATED from the [JSImport] declarations in src/**/*.cs. Do not edit.\n"
        + "//\n"
        + "// Holds each module .NET imports from to the functions rask-interop.generated.d.ts says it imports: a module that\n"
        + "// stops exporting one, or declares parameters the .NET marshaller does not pass, fails the runtime type-check. Nothing\n"
        + "// imports this file and no bundle contains it; it exists to be compiled. Module \"rask-worker\" is not a module but\n"
        + "// the object rask-worker.ts hands setModuleImports, which `satisfies RaskWorkerModuleImports` there. A function of the\n"
        + "// browser's own, imported from no module, is held to being one: a name the browser does not have fails here.\n"
        + "//\n"
        + Regenerate;

    // .NET's IMemoryView over a Span<byte> (dotnet.d.ts), which no C# declaration spells out.
    private const string MemoryView =
        "/** A `[JSMarshalAs<JSType.MemoryView>] Span<byte>` as JavaScript receives it: a view over .NET memory, valid only during the call. */\n"
        + "interface RaskMemoryView {\n"
        + "    set(source: Uint8Array, targetOffset?: number): void;\n"
        + "    copyTo(target: Uint8Array, sourceOffset?: number): void;\n"
        + "    slice(start?: number, end?: number): Uint8Array;\n"
        + "    readonly length: number;\n"
        + "    readonly byteLength: number;\n"
        + "    dispose(): void;\n"
        + "    readonly isDisposed: boolean;\n"
        + "}\n";

    private static readonly CSharpParseOptions Browser = CSharpParseOptions.Default
        .WithLanguageVersion(LanguageVersion.Preview)
        .WithPreprocessorSymbols("RASK_BROWSER");

    /// <summary>Every <c>[JSExport]</c> and <c>[JSImport]</c> under <c>src/</c>, in path order, then source order.</summary>
    internal static InteropSurface Read(string root)
    {
        var sources = RepoFiles.EnumerateSourceFiles(Path.Combine(root, "src"))
            .Where(file => file.EndsWith(".cs", StringComparison.Ordinal))
            .Select(file => (File: file, Relative: Path.GetRelativePath(root, file).Replace('\\', '/')))
            .OrderBy(source => source.Relative, StringComparer.Ordinal)
            .Select(source => (source.Relative, Text: File.ReadAllText(source.File)))
            .Where(source => source.Text.Contains("JSExport", StringComparison.Ordinal)
                             || source.Text.Contains("JSImport", StringComparison.Ordinal));

        var exports = new List<InteropExport>();
        var imports = new List<InteropImport>();
        var browser = new List<string>();
        foreach (var (relative, text) in sources)
        {
            var found = Parse(relative, text);
            exports.AddRange(found.Exports);
            imports.AddRange(found.Imports);
            browser.AddRange(found.BrowserFunctions);
        }

        return new InteropSurface(exports, imports, browser);
    }

    /// <summary>The <c>[JSExport]</c> and <c>[JSImport]</c> methods of one C# file, as the browser build compiles it.</summary>
    /// <param name="relative">The file's path from the repository root, <c>src/&lt;Assembly&gt;/…</c>.</param>
    /// <param name="text">The file's source.</param>
    internal static InteropSurface Parse(string relative, string text)
    {
        var methods = CSharpSyntaxTree.ParseText(text, Browser, relative).GetRoot()
            .DescendantNodes().OfType<MethodDeclarationSyntax>().ToList();

        var exports = methods.Where(m => AttributeNamed(m, "JSExport") is not null)
            .Select(m => ExportOf(m, relative)).ToList();
        var imported = methods.Where(m => AttributeNamed(m, "JSImport") is not null)
            .ToLookup(m => BrowserFunctionOf(m, AttributeNamed(m, "JSImport")!, relative));
        return new InteropSurface(
            exports,
            [.. imported[null].Select(m => ImportOf(m, AttributeNamed(m, "JSImport")!, relative))],
            [.. imported.Select(g => g.Key).OfType<string>()]);
    }

    /// <summary>The ambient declarations: the memory view, each exporting class, each assembly's tree, each module.</summary>
    internal static string Declarations(InteropSurface surface)
    {
        var ts = new StringBuilder(DeclarationsHeader).Append('\n').Append(MemoryView);

        foreach (var assembly in surface.Exports.GroupBy(e => e.Assembly, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var classes = assembly.GroupBy(e => e.Namespace + "." + e.Class, StringComparer.Ordinal)
                .OrderBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => g.ToList())
                .ToList();
            foreach (var members in classes)
            {
                AppendClass(ts.Append('\n'), members);
            }

            AppendAssembly(ts.Append('\n'), assembly.Key, classes.ConvertAll(members => members[0]));
        }

        foreach (var module in surface.Imports.GroupBy(i => i.Module, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            AppendModule(ts.Append('\n'), module.Key, [.. module]);
        }

        return ts.ToString();
    }

    /// <summary>The check that each module implements its imports, compiled by the runtime type-check.</summary>
    internal static string Conformance(InteropSurface surface)
    {
        var modules = surface.Imports.Select(i => i.Module).Distinct(StringComparer.Ordinal)
            .OrderBy(m => m, StringComparer.Ordinal)
            .Select(m => (Name: m, Source: SourceOf(m)))
            .Where(m => m.Source is not null)
            .ToList();

        var ts = new StringBuilder(ConformanceHeader).Append('\n');
        foreach (var (name, source) in modules)
        {
            ts.Append("import type * as ").Append(Camel(name)).Append(" from \"").Append(ImportPath(source!)).Append("\";\n");
        }

        ts.Append('\n').Append("type Implements<TImports, TModule extends TImports> = TModule;\n").Append('\n');
        foreach (var (name, _) in modules)
        {
            ts.Append("export type ").Append(Pascal(name)).Append("Module = Implements<")
                .Append(Pascal(name)).Append("ModuleImports, typeof ").Append(Camel(name)).Append(">;\n");
        }

        if (surface.BrowserFunctions.Count > 0)
        {
            ts.Append('\n').Append("type Functions<TFunctions extends ((...args: never[]) => unknown)[]> = TFunctions;\n").Append('\n')
                .Append("export type BrowserFunctions = Functions<[\n");
            foreach (var name in surface.BrowserFunctions.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
            {
                ts.Append("    typeof ").Append(name).Append(",\n");
            }

            ts.Append("]>;\n");
        }

        return ts.ToString();
    }

    private static void AppendClass(StringBuilder ts, List<InteropExport> members)
    {
        var first = members[0];
        ts.Append("/** `[JSExport]` on `").Append(first.Namespace).Append('.').Append(first.Class).Append("` — ")
            .Append(Files(members.Select(m => m.File))).Append(". */\n")
            .Append("interface ").Append(InterfaceOf(first)).Append(" {\n");
        foreach (var member in members)
        {
            ts.Append("    ").Append(member.Member).Append('\n');
        }

        ts.Append("}\n");
    }

    private static void AppendAssembly(StringBuilder ts, string assembly, List<InteropExport> classes)
    {
        ts.Append("/** What `getAssemblyExports(\"").Append(assembly)
            .Append("\")` resolves to: the assembly's `[JSExport]` classes, by namespace. */\n")
            .Append("interface ").Append(assembly.Replace(".", "", StringComparison.Ordinal)).Append("AssemblyExports {\n");
        AppendNamespace(ts, classes, 0, 1);
        ts.Append("}\n");
    }

    // One level of the namespace tree: the namespaces below it, then the classes in it.
    private static void AppendNamespace(StringBuilder ts, List<InteropExport> classes, int depth, int indent)
    {
        var pad = new string(' ', indent * 4);
        var below = classes.Where(c => Segments(c).Length > depth)
            .GroupBy(c => Segments(c)[depth], StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.Ordinal);
        foreach (var child in below)
        {
            ts.Append(pad).Append(child.Key).Append(": {\n");
            AppendNamespace(ts, [.. child], depth + 1, indent + 1);
            ts.Append(pad).Append("};\n");
        }

        foreach (var type in classes.Where(c => Segments(c).Length == depth).OrderBy(c => c.Class, StringComparer.Ordinal))
        {
            ts.Append(pad).Append(type.Class).Append(": ").Append(InterfaceOf(type)).Append(";\n");
        }
    }

    private static void AppendModule(StringBuilder ts, string module, List<InteropImport> members)
    {
        ts.Append("/** `[JSImport]` from module \"").Append(module).Append("\" — ")
            .Append(Files(members.Select(m => m.File))).Append(". */\n")
            .Append("interface ").Append(Pascal(module)).Append("ModuleImports {\n");
        foreach (var member in members)
        {
            ts.Append("    ").Append(member.Member).Append('\n');
        }

        ts.Append("}\n");
    }

    private static InteropExport ExportOf(MethodDeclarationSyntax method, string relative)
    {
        if (method.Parent is not TypeDeclarationSyntax type || type.Parent is TypeDeclarationSyntax)
        {
            throw new InvalidOperationException(
                $"{relative}: [JSExport] {method.Identifier.ValueText} is not on a top-level class, which is all getAssemblyExports reaches.");
        }

        var ns = string.Join('.', method.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Reverse().Select(n => n.Name.ToString()));
        var member = method.Identifier.ValueText + "(" + Parameters(method, relative) + "): " + Returned(method, relative) + ";";
        return new InteropExport(AssemblyOf(relative), ns, type.Identifier.ValueText, relative, member);
    }

    // The function of the browser's own a [JSImport] without a module names, `globalThis.fetch`; null for any other import.
    private static string? BrowserFunctionOf(MethodDeclarationSyntax method, AttributeSyntax attribute, string relative) =>
        attribute.ArgumentList?.Arguments is [var only] && Constant(only.Expression, method, relative) is var name
                                                        && name.StartsWith("globalThis.", StringComparison.Ordinal) ? name : null;

    private static InteropImport ImportOf(MethodDeclarationSyntax method, AttributeSyntax attribute, string relative)
    {
        var arguments = attribute.ArgumentList?.Arguments ?? default;
        if (arguments.Count != 2)
        {
            throw new InvalidOperationException(
                $"{relative}: [JSImport] on {method.Identifier.ValueText} names no module, and no function of the browser's own (globalThis.…).");
        }

        var name = Constant(arguments[0].Expression, method, relative);
        var module = Constant(arguments[1].Expression, method, relative);
        var member = name + ": (" + Parameters(method, relative) + ") => " + Returned(method, relative) + ";";
        return new InteropImport(module, relative, member);
    }

    // A string literal, or the const string field of the method's own class that it names (`ModuleName`).
    private static string Constant(ExpressionSyntax expression, MethodDeclarationSyntax method, string relative)
    {
        if (expression is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression))
        {
            return literal.Token.ValueText;
        }

        var field = expression is IdentifierNameSyntax identifier
            ? method.Parent?.ChildNodes().OfType<FieldDeclarationSyntax>()
                .Where(f => f.Modifiers.Any(SyntaxKind.ConstKeyword))
                .SelectMany(f => f.Declaration.Variables)
                .FirstOrDefault(v => v.Identifier.ValueText == identifier.Identifier.ValueText)
            : null;
        return field?.Initializer?.Value is LiteralExpressionSyntax value && value.IsKind(SyntaxKind.StringLiteralExpression)
            ? value.Token.ValueText
            : throw new InvalidOperationException(
                $"{relative}: [JSImport] on {method.Identifier.ValueText} names '{expression.ToString()}', which is neither a string literal nor a const string of its class.");
    }

    private static string Parameters(MethodDeclarationSyntax method, string relative) =>
        string.Join(", ", method.ParameterList.Parameters.Select(p =>
            ParameterName(p.Identifier.ValueText) + ": " + TsType(p.Type!, MarshalAs(p.AttributeLists), method, relative)));

    private static string Returned(MethodDeclarationSyntax method, string relative) =>
        TsType(method.ReturnType, MarshalAs(method.AttributeLists.Where(l => l.Target?.Identifier.ValueText == "return")), method, relative);

    // The JSType a [JSMarshalAs<…>] names, without its `JSType.` qualifiers: "MemoryView", "Promise<Any>".
    private static string? MarshalAs(IEnumerable<AttributeListSyntax> lists) =>
        lists.SelectMany(l => l.Attributes)
            .Select(a => a.Name)
            .OfType<GenericNameSyntax>()
            .Where(g => g.Identifier.ValueText == "JSMarshalAs")
            .Select(g => g.TypeArgumentList.Arguments[0].ToString().Replace("JSType.", "", StringComparison.Ordinal))
            .FirstOrDefault();

    private static string TsType(TypeSyntax type, string? marshal, MethodDeclarationSyntax method, string relative)
    {
        var spelled = type.NormalizeWhitespace().ToString();
        return marshal switch
        {
            "MemoryView" when spelled == "Span<byte>" => "RaskMemoryView",
            "Promise<Any>" when type is GenericNameSyntax { Identifier.ValueText: "Task" } => "Promise<unknown>",
            null => Plain(type) ?? throw Unmapped(spelled, null, method, relative),
            _ when marshal.StartsWith("Function", StringComparison.Ordinal) => Plain(type) ?? throw Unmapped(spelled, marshal, method, relative),
            _ => throw Unmapped(spelled, marshal, method, relative),
        };
    }

    // What JavaScript holds for a C# type the marshaller converts without being told how; null when it is not one.
    private static string? Plain(TypeSyntax type) => type switch
    {
        NullableTypeSyntax nullable => OrNull(Plain(nullable.ElementType)),
        ArrayTypeSyntax { ElementType: PredefinedTypeSyntax { Keyword.ValueText: "byte" } } => "Uint8Array",
        ArrayTypeSyntax array => ArrayOf(Plain(array.ElementType)),
        PredefinedTypeSyntax predefined => Predefined(predefined.Keyword.ValueText),
        IdentifierNameSyntax { Identifier.ValueText: "Task" } => "Promise<void>",
        IdentifierNameSyntax { Identifier.ValueText: "JSObject" } => "object",
        IdentifierNameSyntax { Identifier.ValueText: "Action" } => "() => void",
        GenericNameSyntax { Identifier.ValueText: "Task", TypeArgumentList.Arguments: [var result] } =>
            Plain(result) is { } value ? "Promise<" + value + ">" : null,
        GenericNameSyntax { Identifier.ValueText: "Action" } action => Callback(action),
        _ => null,
    };

    // `unknown` already holds null.
    private static string? OrNull(string? element) => element is null or "unknown" ? element : element + " | null";

    private static string? ArrayOf(string? element) => element switch
    {
        null => null,
        _ when element.Contains(' ') => "(" + element + ")[]",
        _ => element + "[]",
    };

    private static string? Predefined(string keyword) => keyword switch
    {
        "string" => "string",
        "bool" => "boolean",
        "byte" or "short" or "int" or "float" or "double" => "number",
        "void" => "void",
        "object" => "unknown",
        _ => null,
    };

    private static string? Callback(GenericNameSyntax action)
    {
        var parameters = action.TypeArgumentList.Arguments.Select(Plain).ToList();
        return parameters.Contains(null)
            ? null
            : "(" + string.Join(", ", parameters.Select((p, i) => "arg" + i.ToString(CultureInfo.InvariantCulture) + ": " + p)) + ") => void";
    }

    private static InvalidOperationException Unmapped(string type, string? marshal, MethodDeclarationSyntax method, string relative) =>
        new($"{relative}: {method.Identifier.ValueText} crosses to JavaScript as '{type}'"
            + (marshal is null ? "" : $" marshalled as JSType.{marshal}")
            + ", which InteropDeclarations does not know how JavaScript holds. Teach it (Plain / Type) rather than declaring it unknown.");

    // A strict-mode reserved word cannot name a parameter in TypeScript, though C# allows one as @name.
    private static string ParameterName(string name) => Reserved.Contains(name) ? name + "_" : name;

    private static readonly HashSet<string> Reserved = new(StringComparer.Ordinal)
    {
        "break", "case", "catch", "class", "const", "continue", "debugger", "default", "delete", "do", "else", "enum", "eval",
        "export", "extends", "false", "finally", "for", "function", "if", "implements", "import", "in", "instanceof",
        "interface", "let", "new", "null", "package", "private", "protected", "public", "return", "static", "super",
        "switch", "this", "throw", "true", "try", "typeof", "var", "void", "while", "with", "yield",
    };

    private static AttributeSyntax? AttributeNamed(MethodDeclarationSyntax method, string name) =>
        method.AttributeLists.SelectMany(l => l.Attributes).FirstOrDefault(a => NameOf(a.Name) is var n && (n == name || n == name + "Attribute"));

    private static string NameOf(NameSyntax name) => name switch
    {
        QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
        AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText,
        SimpleNameSyntax simple => simple.Identifier.ValueText,
        _ => name.ToString(),
    };

    private static string? SourceOf(string module) =>
        ModuleSources.TryGetValue(module, out var source)
            ? source
            : throw new InvalidOperationException(
                $"C# imports from module \"{module}\", which InteropDeclarations.ModuleSources does not place: add the source it is bundled from, or null if it is not a module.");

    private static string ImportPath(string source)
    {
        var path = Path.GetRelativePath(Path.GetDirectoryName(ConformancePath)!, source).Replace('\\', '/');
        path = path[..^".ts".Length] + ".js";
        return path.StartsWith('.') ? path : "./" + path;
    }

    // src/<Assembly>/… — every project's folder is named after the assembly it builds.
    private static string AssemblyOf(string relative) => relative.Split('/')[1];

    private static string[] Segments(InteropExport export) => export.Namespace.Split('.');

    private static string InterfaceOf(InteropExport export) =>
        export.Namespace.Replace(".", "", StringComparison.Ordinal) + export.Class + "Exports";

    private static string Files(IEnumerable<string> files) => string.Join(", ", files.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));

    // "rask.offthread" → "RaskOffthread".
    private static string Pascal(string module) =>
        string.Concat(module.Split(['.', '-', '_'], StringSplitOptions.RemoveEmptyEntries)
            .Select(part => char.ToUpperInvariant(part[0]) + part[1..]));

    private static string Camel(string module)
    {
        var pascal = Pascal(module);
        return char.ToLowerInvariant(pascal[0]) + pascal[1..];
    }
}

/// <summary>The interop .NET declares: what JavaScript may call, and what it has to provide.</summary>
internal sealed record InteropSurface(IReadOnlyList<InteropExport> Exports, IReadOnlyList<InteropImport> Imports, IReadOnlyList<string> BrowserFunctions);

/// <summary>One <c>[JSExport]</c> method, as the member line of its class's interface.</summary>
internal sealed record InteropExport(string Assembly, string Namespace, string Class, string File, string Member);

/// <summary>One <c>[JSImport]</c> method, as the member line of its module's interface.</summary>
internal sealed record InteropImport(string Module, string File, string Member);
