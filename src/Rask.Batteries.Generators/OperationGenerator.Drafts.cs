using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

// A draft of the app's own — `public static Task<Product> Create(ProductDraft d) => Create<Product>(d);`, `public void
// Update(ProductEdit e) => base.Update(e);` — mapped at compile time onto what the aggregate stores: each settable member
// onto the stored member of its name, straight-line generated code, no reflection. A `T?` for a required `T` is refused
// as required under the member at run time; a value object is made from its one value through its rules; a BelongsTo is
// given as the id it holds (`DepotId` or `Depot`); child rows as a list of the generated `{Child}Row`; links as the list
// of ids. What does not map is a compile error at the draft member (RASK352–RASK356).
public sealed partial class OperationGenerator
{
    // The members a draft never writes: the key, the tenant, the framework's columns.
    private static readonly HashSet<string> NeverDrafted = new(StringComparer.Ordinal)
    {
        "Id", "TenantId", "Version", "CreatedAt", "UpdatedAt", "ArchivedAt",
    };

    /// <summary>RASK352: A draft names a member the aggregate does not store.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial record ProductName(string Value) : Text(Value, MaxLength: 100);
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public ProductName Name { get; private set; }
    ///
    ///     public int Stock { get; private set; }
    ///
    ///     public static Task<Product> Create(ProductDraft d) => Create<Product>(d);
    /// }
    ///
    /// public sealed record ProductDraft(string Name, int Stock, string Colour);   // RASK352
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial record ProductName(string Value) : Text(Value, MaxLength: 100);
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public ProductName Name { get; private set; }
    ///
    ///     public int Stock { get; private set; }
    ///
    ///     public static Task<Product> Create(ProductDraft d) => Create<Product>(d);
    /// }
    ///
    /// public sealed record ProductDraft(string Name, int Stock);
    ///     ]]></code>
    /// </example>
    internal static readonly DiagnosticDescriptor Rask352 = new(
        "RASK352",
        "A draft names a member the aggregate does not store",
        "'{0}.{1}' hands its write a draft whose member '{2}' names nothing {0} stores — rename it to a stored member, or take it off the draft",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Create<X>(draft) and base.Update(draft) write each member of the draft onto the stored member of the same "
                     + "name, in code the generator writes. A draft member that names no stored member would be dropped "
                     + "silently, so it is refused at compile time.",
        helpLinkUri: DiagnosticHelp.Link("RASK352"));

    /// <summary>RASK353: A draft member's type does not map onto the stored member.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial record ProductName(string Value) : Text(Value, MaxLength: 100);
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public ProductName Name { get; private set; }
    ///
    ///     public int Stock { get; private set; }
    ///
    ///     public static Task<Product> Create(ProductDraft d) => Create<Product>(d);
    /// }
    ///
    /// public sealed record ProductDraft(string Name, string Stock);   // RASK353
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial record ProductName(string Value) : Text(Value, MaxLength: 100);
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public ProductName Name { get; private set; }
    ///
    ///     public int Stock { get; private set; }
    ///
    ///     public static Task<Product> Create(ProductDraft d) => Create<Product>(d);
    /// }
    ///
    /// public sealed record ProductDraft(string Name, int Stock);
    ///     ]]></code>
    /// </example>
    internal static readonly DiagnosticDescriptor Rask353 = new(
        "RASK353",
        "A draft member's type does not map onto the stored member",
        "'{0}.{1}' hands its write a draft that cannot be mapped: {2}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "A draft member maps when its type is the stored member's, or its nullable twin (a null refused as "
                     + "required at run time), a value object's one value (made through its rules), the id a BelongsTo "
                     + "holds, a list of the generated {Child}Row for children, or a list of ids for links. Anything else "
                     + "has no mapping the generator can write.",
        helpLinkUri: DiagnosticHelp.Link("RASK353"));

    /// <summary>RASK354: A create draft leaves out a required stored member.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial record ProductName(string Value) : Text(Value, MaxLength: 100);
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public ProductName Name { get; private set; }
    ///
    ///     public int Stock { get; private set; }
    ///
    ///     public static Task<Product> Create(ProductDraft d) => Create<Product>(d);
    /// }
    ///
    /// public sealed record ProductDraft(string Name);   // RASK354: Stock is left out
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial record ProductName(string Value) : Text(Value, MaxLength: 100);
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public ProductName Name { get; private set; }
    ///
    ///     public int Stock { get; private set; }
    ///
    ///     public static Task<Product> Create(ProductDraft d) => Create<Product>(d);
    /// }
    ///
    /// public sealed record ProductDraft(string Name, int Stock);
    ///     ]]></code>
    /// </example>
    internal static readonly DiagnosticDescriptor Rask354 = new(
        "RASK354",
        "A create draft leaves out a required stored member",
        "'{0}.{1}' creates a {0} from a draft that has no '{2}', which {0} may not be without and gives no value of its own — "
        + "add it to the draft, or start the property at a value",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Create<X>(draft) builds the whole aggregate from the draft. A stored member that cannot be null, "
                     + "starts at no value of its own and is not on the draft would be left at the type's nothing, so the draft "
                     + "must carry it. A property's initializer is such a value; null!, default and an empty text are not. An "
                     + "update draft may leave members out: they are kept as stored.",
        helpLinkUri: DiagnosticHelp.Link("RASK354"));

    /// <summary>RASK355: A draft's static type is unknown, so no mapping can be generated.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial record ProductName(string Value) : Text(Value, MaxLength: 100);
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public ProductName Name { get; private set; }
    ///
    ///     public static Task<Product> Create(object d) => Create<Product>(d);   // RASK355
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial record ProductName(string Value) : Text(Value, MaxLength: 100);
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public ProductName Name { get; private set; }
    ///
    ///     public static Task<Product> Create(ProductDraft d) => Create<Product>(d);
    /// }
    ///
    /// public sealed record ProductDraft(string Name);
    ///     ]]></code>
    /// </example>
    internal static readonly DiagnosticDescriptor Rask355 = new(
        "RASK355",
        "A draft's static type is unknown, so no mapping can be generated",
        "'{0}.{1}' hands its write a draft typed '{2}', which names no members — type the draft as the request or a type of the app's own",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "The mapping from a draft onto the aggregate is generated at compile time from the draft's members, so "
                     + "the draft's static type must be a class, record or struct: object, an interface or a type "
                     + "parameter names none.",
        helpLinkUri: DiagnosticHelp.Link("RASK355"));

    /// <summary>RASK356: A draft names something a draft never writes.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial record ProductName(string Value) : Text(Value, MaxLength: 100);
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public ProductName Name { get; private set; }
    ///
    ///     public int Stock { get; private set; }
    ///
    ///     public bool InStock => Stock > 0;
    ///
    ///     public static Task<Product> Create(ProductDraft d) => Create<Product>(d);
    /// }
    ///
    /// public sealed record ProductDraft(string Name, int Stock, bool InStock);   // RASK356
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial record ProductName(string Value) : Text(Value, MaxLength: 100);
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public ProductName Name { get; private set; }
    ///
    ///     public int Stock { get; private set; }
    ///
    ///     public bool InStock => Stock > 0;
    ///
    ///     public static Task<Product> Create(ProductDraft d) => Create<Product>(d);
    /// }
    ///
    /// public sealed record ProductDraft(string Name, int Stock);
    ///     ]]></code>
    /// </example>
    internal static readonly DiagnosticDescriptor Rask356 = new(
        "RASK356",
        "A draft names something a draft never writes",
        "'{0}.{1}' hands its write a draft whose member '{2}' is never written from a draft: the key, the tenant, a framework "
        + "column, a secret or a computed property — take it off the draft",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "A draft writes what a person enters. The Id (outside a create whose key the caller gives), TenantId, "
                     + "Version, CreatedAt, UpdatedAt, ArchivedAt, a Secret or a Hashed value and a computed property are "
                     + "Rask's or the aggregate's own, so a draft that names one is refused rather than ignored.",
        helpLinkUri: DiagnosticHelp.Link("RASK356"));

    // The descriptor of each problem id the generator reports.
    private static DiagnosticDescriptor ProblemDescriptor(string id) => id switch
    {
        "RASK214" => Rask214,
        "RASK352" => Rask352,
        "RASK353" => Rask353,
        "RASK354" => Rask354,
        "RASK355" => Rask355,
        "RASK356" => Rask356,
        _ => Rask171,
    };

    // `private static Product __Draft0(ProductDraft __d)` (a create) or `private static void __Drafted0(Product __made,
    // ProductEdit __d)` (an update): the draft's members read into locals named as the inputs, each made what the input
    // takes, every refusal collected; then the aggregate built or written. Null, with the problems recorded, when the draft
    // does not map; else the draft's type.
    private static string? AppendDraftMapping(DraftWriting writing, Opener opener, string method)
    {
        var problems = writing.Problems;
        var update = opener.Update;
        var inputs = update ? writing.Builder.Inputs : writing.Given;
        var operation = opener.Method.Name;
        if (opener.Draft is not INamedTypeSymbol draft || draft.SpecialType == SpecialType.System_Object ||
            draft.TypeKind is TypeKind.Interface or TypeKind.Error or TypeKind.Delegate)
        {
            problems.Add(new OperationProblem(Rask355.Id, operation, opener.Draft?.ToDisplayString() ?? "object", SymbolLocation.From(opener.Call.GetLocation())));
            return null;
        }

        var found = problems.Count;
        var locals = LocalsOf(writing.Symbol, opener, draft, inputs, problems);
        if (!update)
        {
            foreach (var missing in inputs.Where(i => i.Value is { Optional: false, Stated: false } && !locals.ContainsKey(i)))
            {
                problems.Add(new OperationProblem(Rask354.Id, operation, Capitalised(missing.Value.Name), SymbolLocation.From(opener.Call.GetLocation())));
            }
        }

        if (problems.Count > found)
        {
            return null;
        }

        AppendMapping(writing, draft, method, update, inputs.Where(locals.ContainsKey).Select(i => (i, locals[i])).ToList());
        return draft.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
    }

    // What each draft member gives the input it maps to, every one that does not map recorded as its RASK35x.
    private static Dictionary<DefaultInput, string> LocalsOf(
        INamedTypeSymbol aggregate, Opener opener, INamedTypeSymbol draft, List<DefaultInput> inputs, List<OperationProblem> problems)
    {
        var operation = opener.Method.Name;
        var locals = new Dictionary<DefaultInput, string>();
        foreach (var member in DraftMembers(draft))
        {
            var where = SymbolLocation.From(member) ?? SymbolLocation.From(opener.Call.GetLocation());
            if (inputs.Find(i => Names(i, member.Name)) is not { } input)
            {
                var never = NeverDrafted.Contains(member.Name) ||
                            aggregate.GetMembers(member.Name).OfType<IPropertySymbol>().Any();
                problems.Add(new OperationProblem(never ? Rask356.Id : Rask352.Id, operation, member.Name, where));
            }
            else if (DraftValue(member, input) is { } value)
            {
                locals[input] = value;
            }
            else
            {
                problems.Add(new OperationProblem(Rask353.Id, operation, Unmapped(member, input, aggregate), where));
            }
        }

        return locals;
    }

    // The mapping method itself: the draft read into locals named as the inputs, the refusals thrown at once, then built or
    // written — only what the draft names, so a member it leaves out keeps its initializer on a create, the stored value on an update.
    private static void AppendMapping(
        DraftWriting writing, INamedTypeSymbol draft, string method, bool update, List<(DefaultInput Input, string Value)> given)
    {
        var s = writing.Members;
        var fqn = writing.Fqn;
        var draftType = draft.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        s.AppendLine();
        s.Append(update ? "    internal static void " : "    internal static " + fqn + " ").Append(method).Append('(')
            .Append(update ? fqn + " " + Fresh + ", " : "").Append(draftType).AppendLine(" __d)");
        s.AppendLine("    {");
        s.Append("        var __failures = new ").Append(FailureListFqn).AppendLine("();");
        foreach (var (input, value) in given)
        {
            s.Append("        ").Append(input.Value.Declared).Append(' ').Append(Identifier(input.Value.Name)).Append(" = ").Append(value).AppendLine(";");
        }

        s.AppendLine("        if (__failures.Count > 0)");
        s.AppendLine("        {");
        s.AppendLine("            throw global::Rask.Data.GeneratedOperations.Refused(__failures);");
        s.AppendLine("        }");
        s.AppendLine();
        if (update)
        {
            foreach (var (input, _) in given)
            {
                s.Append("        ").AppendLine(input.OnUpdate);
            }
        }
        else
        {
            AppendBuilt(s, writing.Builder, given.Select(static g => g.Input), told: false);
        }

        s.AppendLine("    }");
    }

    // Why a draft member does not map. Children come only as rows of the generated row type: a row type of the app's own is
    // not mapped (a deliberate limit of the first version), and the message names the one to use.
    private static string Unmapped(IPropertySymbol member, DefaultInput input, INamedTypeSymbol aggregate)
    {
        var said = "its member '" + member.Name + "' is " + member.Type.ToDisplayString() + ", which does not map onto " + aggregate.Name + "." +
                   Capitalised(input.Value.Name);
        if (input.Value.Rows is not { } rows)
        {
            return said;
        }

        var spec = rows.Spec.Replace("global::", "");
        var row = spec.Substring(spec.LastIndexOf('.') + 1);
        return said + " — a draft takes children as rows of the generated " + row + ": declare it 'IEnumerable<" + row + ">? " + member.Name +
               "' (rows of a type of the app's own are not mapped)";
    }

    // The members a draft hands on: its public settable or init properties, positional record parameters among them —
    // never a computed getter.
    private static IEnumerable<IPropertySymbol> DraftMembers(INamedTypeSymbol draft)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var type = draft; type is not null && type.SpecialType != SpecialType.System_Object; type = type.BaseType)
        {
            foreach (var property in type.GetMembers().OfType<IPropertySymbol>().Where(p =>
                         p is { IsStatic: false, IsIndexer: false, DeclaredAccessibility: Accessibility.Public, GetMethod: not null, SetMethod: not null } &&
                         seen.Add(p.Name)))
            {
                yield return property;
            }
        }
    }

    // Whether the draft member `name` is what the input takes: its own name, or for a BelongsTo also the id's (`DepotId`).
    private static bool Names(DefaultInput input, string name)
    {
        var own = Capitalised(input.Value.Name);
        if (string.Equals(own, name, StringComparison.Ordinal))
        {
            return true;
        }

        return input.Value.Annotated is IPropertySymbol property && BelongsToShape.TargetOf(property.Type) is not null &&
               string.Equals(own + "Id", name, StringComparison.Ordinal);
    }

    // What the input is given from the draft member, made through the rules it asks; null when the types do not map.
    private static string? DraftValue(IPropertySymbol member, DefaultInput input)
    {
        var read = "__d." + member.Name;
        var name = SymbolDisplay.FormatLiteral(Capitalised(input.Value.Name), quote: true);
        var given = member.Type;

        // Children as rows of the generated row type, links as the ids they name: handed on as they are.
        if (input.Value.Rows is { } rows)
        {
            return ElementOf(given) is { } element && SameName(element, rows.Spec) ? read : null;
        }

        if (input.Value.Ids is { } ids)
        {
            return ElementOf(given) is { } element && SameName(element, ids.Element) ? read : null;
        }

        var wanted = input.Value.Type;
        var bareWanted = Unannotated(wanted);
        var bareGiven = Unannotated(given);
        var givenOptional = given.NullableAnnotation == NullableAnnotation.Annotated ||
                            given.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;
        if (SymbolEqualityComparer.Default.Equals(bareWanted, bareGiven))
        {
            return !givenOptional || input.Value.Optional ? read : RequiredOf(read, name);
        }

        // A value object of one value made from that value, through its rules: a refusal is told under the member.
        if (bareWanted is INamedTypeSymbol valueObject && OneValueOf(valueObject) is { } one &&
            SymbolEqualityComparer.Default.Equals(Unannotated(one), bareGiven))
        {
            var make = valueObject.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) + ".Create(__given, " + name + ")";
            var none = input.Value.Optional ? "null" : "throw " + Missing(name);
            return "global::Rask.Data.GeneratedOperations.Given(() => " + read + " is { } __given ? " + make + " : " + none + ", __failures)" +
                   (input.Value.Optional ? "" : "!");
        }

        return null;
    }

    // `T?` for a `T` that may not be null: a null refused as required under the member.
    private static string RequiredOf(string read, string name) =>
        "global::Rask.Data.GeneratedOperations.Given(() => " + read + " is { } __given ? __given : throw " + Missing(name) + ", __failures)!";

    // The type without its nullability: `int?` → `int`, `string?` → `string`.
    private static ITypeSymbol Unannotated(ITypeSymbol type) =>
        type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
            ? nullable.TypeArguments[0]
            : type.WithNullableAnnotation(NullableAnnotation.NotAnnotated);

    // The element of a list a draft holds: `IEnumerable<WheelRow>`, `List<WheelRow>`, `WheelRow[]`.
    private static ITypeSymbol? ElementOf(ITypeSymbol type) =>
        type switch
        {
            IArrayTypeSymbol array => array.ElementType,
            INamedTypeSymbol named => ElementOf(named),
            _ => null,
        };

    // The same type by name — the generated row type is still missing while the generator runs, so it is matched by name.
    private static bool SameName(ITypeSymbol type, string fullyQualified)
    {
        var bare = Unannotated(type);
        var display = bare.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        return string.Equals(display, fullyQualified, StringComparison.Ordinal) ||
               (bare.TypeKind == TypeKind.Error && fullyQualified.EndsWith("." + bare.Name, StringComparison.Ordinal));
    }
}
