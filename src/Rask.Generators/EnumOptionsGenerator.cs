using System;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Rask.Generators.Shared;

namespace Rask.Generators;

/// <summary>
///     Writes the options of every enum whose members say how they are shown — <c>[Display(Name = "Kérelmező")]</c> —
///     and registers them with <c>Rask.Core.Forms.EnumOptions</c> as the assembly loads, so
///     <c>Ui.Select.Bind(() =&gt; f.Kind)</c> with no <c>.Choices(…)</c> offers those words without reading an attribute
///     by reflection.
/// </summary>
/// <remarks>
///     <para>
///         A member's words are its <c>[Display(Name = …)]</c>, else its name in words. The order is
///         <c>[Display(Order = …)]</c>'s, a member without one counted as 10000 (as ASP.NET's scaffolding does), and the
///         declared order among equals.
///     </para>
///     <para>
///         Only an enum a file of its own assembly can name — none nested private or protected — and only where the
///         compilation references Rask.Core. An enum none of whose members carries <c>[Display]</c> is left out, and one
///         with a name read from a <c>ResourceType</c>, which is not written in source: Rask.Core reads both as it offers them.
///     </para>
/// </remarks>
[Generator(LanguageNames.CSharp)]
public sealed class EnumOptionsGenerator : IIncrementalGenerator
{
    private const string Registry = "Rask.Core.Forms.EnumOptions";
    private const string Display = "System.ComponentModel.DataAnnotations.DisplayAttribute";
    private const int Unordered = 10000;

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var enums = context.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => node is EnumDeclarationSyntax declaration && declaration.Members.Any(static m => m.AttributeLists.Count > 0),
                static (ctx, ct) => ctx.SemanticModel.GetDeclaredSymbol((EnumDeclarationSyntax)ctx.Node, ct) is { } symbol &&
                                    ctx.SemanticModel.Compilation.GetTypeByMetadataName(Registry) is not null
                    ? Describe(symbol, ct)
                    : null)
            .Where(static e => e is not null)
            .Select(static (e, _) => e!);

        context.RegisterSourceOutput(enums, static (spc, shown) =>
            spc.AddSource(shown.HintName, SourceText.From(Render(shown), Encoding.UTF8)));
    }

    // The enum's members in the order they are offered, each with its words; null when none says how it is shown, or
    // when a file of the assembly cannot name the enum.
    private static ShownEnum? Describe(INamedTypeSymbol symbol, CancellationToken cancellationToken)
    {
        if (!Reachable(symbol))
        {
            return null;
        }

        var members = symbol.GetMembers().OfType<IFieldSymbol>().Where(static f => f.HasConstantValue)
            .Select(static (field, index) => Member(field, index)).ToList();
        cancellationToken.ThrowIfCancellationRequested();
        if (!members.Any(static m => m.Shown) || members.Any(static m => m.FromResources))
        {
            return null;
        }

        var type = symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        return new ShownEnum(
            type.Substring("global::".Length) + ".EnumOptions.g.cs",
            type,
            new EquatableArray<ShownMember>(members.OrderBy(static m => m.Order).ThenBy(static m => m.Index).Select(static m => m.Option)));
    }

    // One member: what it is shown as, where it stands, and whether its [Display] says so.
    private static (ShownMember Option, int Order, int Index, bool Shown, bool FromResources) Member(IFieldSymbol field, int index)
    {
        var display = field.GetAttributes().FirstOrDefault(static a => string.Equals(a.AttributeClass?.ToDisplayString(), Display, StringComparison.Ordinal));
        if (display is null)
        {
            return (new ShownMember(Escaped(field.Name), NameWords.Of(field.Name), null), Unordered, index, false, false);
        }

        var named = display.NamedArguments.ToDictionary(static a => a.Key, static a => a.Value.Value, StringComparer.Ordinal);
        var label = named.TryGetValue("Name", out var name) && name is string { Length: > 0 } text ? text : NameWords.Of(field.Name);
        var order = named.TryGetValue("Order", out var given) && given is int number ? number : Unordered;
        var description = named.TryGetValue("Description", out var said) ? said as string : null;
        return (new ShownMember(Escaped(field.Name), label, description), order, index, true, named.ContainsKey("ResourceType"));
    }

    // A member named as a keyword (`@class`) is written with its @.
    private static string Escaped(string name) =>
        SyntaxFacts.GetKeywordKind(name) == SyntaxKind.None && SyntaxFacts.GetContextualKeywordKind(name) == SyntaxKind.None ? name : "@" + name;

    // A file of the same assembly names it: no type around it is private, protected or generic.
    private static bool Reachable(INamedTypeSymbol symbol)
    {
        for (ISymbol? type = symbol; type is INamedTypeSymbol named; type = named.ContainingType)
        {
            if (named.IsGenericType ||
                named.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Internal or Accessibility.ProtectedOrInternal))
            {
                return false;
            }
        }

        return true;
    }

    private static string Render(ShownEnum shown)
    {
        var s = new StringBuilder();
        s.AppendLine("// <auto-generated/>");
        s.AppendLine("#nullable enable");
        s.AppendLine();
        s.AppendLine("file static class __RaskEnumOptions");
        s.AppendLine("{");
        s.AppendLine("    [global::System.Runtime.CompilerServices.ModuleInitializer]");
        s.AppendLine("    internal static void Register() =>");
        s.Append("        global::Rask.Core.Forms.EnumOptions.Register(typeof(").Append(shown.TypeName).AppendLine("),");
        s.AppendLine("        [");
        foreach (var member in shown.Members)
        {
            s.Append("            new global::Rask.Core.Forms.FieldOption(").Append(shown.TypeName).Append('.').Append(member.Name)
                .Append(", ").Append(CodeText.Literal(member.Label)).Append(member.Description is { } text ? ", " + CodeText.Literal(text) : "").AppendLine("),");
        }

        s.AppendLine("        ]);");
        s.AppendLine("}");
        return s.ToString();
    }

    private sealed record ShownMember(string Name, string Label, string? Description);

    private sealed record ShownEnum(string HintName, string TypeName, EquatableArray<ShownMember> Members);
}
