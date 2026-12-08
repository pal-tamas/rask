using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Rask.Generators.Shared;

namespace Rask.Api.Generators;

/// <summary>Reads an <c>Api</c> class — its route, its one operation, its input properties — into an <see cref="ApiClassModel" />.</summary>
internal static class ApiClasses
{
    internal static readonly DiagnosticDescriptor OneOperation = new(
        "RASK268",
        "An Api class declares exactly one operation",
        "'{0}' must declare exactly one public operation — Query(), Create(), Update() or Delete() — with no parameters but an optional CancellationToken; {1}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "An Api class is one HTTP operation: Query answers GET (and QUERY), Create POST, Update PUT, Delete DELETE. "
                     + "Its inputs are its properties, so the operation takes none. Several operations on one address are "
                     + "several Api classes.",
        helpLinkUri: DiagnosticHelp.Link("RASK268"));

    internal static readonly DiagnosticDescriptor ApiRoute = new(
        "RASK269",
        "An Api class needs a route with an api segment",
        "'{0}' needs [Route(\"…\")] with an 'api' segment — /api/… for the app's own page, /external/api/… for callers outside the app; {1}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Who may call an API is decided by its address: a path with an 'api' segment is an API, one under /external/ "
                     + "answers anyone its [Authorize] lets in, and every other answers only the app's own page. An address "
                     + "without the segment would be served as a page and checked as one.",
        helpLinkUri: DiagnosticHelp.Link("RASK269"));

    internal static readonly DiagnosticDescriptor OutsideUnauthorized = new(
        "RASK270",
        "An external API says nothing about who may call it",
        "'{0}' answers callers outside the app at '{1}' but has no [Authorize] — add it, or [AllowAnonymous] to open it on purpose",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "An API under /external/, or one marked [External], is reached by anyone who can reach the host. Without [Authorize] every one of them may "
                     + "call it; [AllowAnonymous] says that is meant.",
        helpLinkUri: DiagnosticHelp.Link("RASK270"));

    internal static readonly DiagnosticDescriptor SameAddress = new(
        "RASK271",
        "Two APIs answer the same address",
        "'{0}' and '{1}' both answer {2} {3}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Routing could not choose between them, and every call would fail with an ambiguous match. Give one of them "
                     + "another route, or make them one Api class.",
        helpLinkUri: DiagnosticHelp.Link("RASK271"));

    internal static readonly DiagnosticDescriptor UnboundInput = new(
        "RASK272",
        "An Api input cannot be bound",
        "'{0}.{1}' {2}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Each settable property is an input: a route token's from the address, a [QueryParam] from the query string, "
                     + "any other from the JSON body. Query and Delete take no body, and a value read from the address must be "
                     + "a string, an enum or a type with TryParse.",
        helpLinkUri: DiagnosticHelp.Link("RASK272"));

    private static readonly string[] Operations = ["Query", "Create", "Update", "Delete"];

    internal static bool IsApi(INamedTypeSymbol type)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (IsApiBase(current))
            {
                return true;
            }
        }

        return false;
    }

    internal static ApiClassModel? Describe(INamedTypeSymbol type, Compilation compilation, CancellationToken ct)
    {
        if (type.IsAbstract || type.IsStatic || !IsApi(type))
        {
            return null;
        }

        ct.ThrowIfCancellationRequested();
        var report = new ApiReport();
        var name = type.Name;
        var fqn = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

        var operation = OperationOf(type, report);
        var route = RouteChecked(type, report, out var routed);
        var external = IsExternal(type, route);
        var authorized = SaysWhoMayCall(type);
        if (external && !authorized)
        {
            report.Add(OutsideUnauthorized, At(type), name, route);
        }

        var answered = Answer(operation, report, name, compilation, out var result, out var resultFqn, out var awaits);
        var inputs = Inputs(type, report, operation, route, compilation, out var bound);

        return new ApiClassModel(
            fqn,
            name,
            fqn,
            operation?.Name ?? "Query",
            VerbOf(operation),
            route,
            external,
            authorized,
            awaits,
            operation is { Parameters.Length: 1 },
            result,
            resultFqn,
            new EquatableArray<ApiInputModel>(inputs),
            SymbolLocation.From(type),
            report.Diagnostics)
        {
            Valid = operation is not null && routed && answered && bound,
        };
    }

    // The operation: one of the four, public, instance, nothing but a CancellationToken.
    private static IMethodSymbol? OperationOf(INamedTypeSymbol type, ApiReport report)
    {
        var candidates = type.GetMembers().OfType<IMethodSymbol>()
            .Where(m => m.MethodKind == MethodKind.Ordinary && !m.IsStatic && Operations.Contains(m.Name, StringComparer.Ordinal))
            .ToList();
        var operations = candidates
            .Where(m => m.DeclaredAccessibility == Accessibility.Public
                        && (m.Parameters.Length == 0 || (m.Parameters.Length == 1 && IsToken(m.Parameters[0].Type))))
            .ToList();

        if (operations.Count == 1 && candidates.Count == 1)
        {
            return operations[0];
        }

        string says;
        if (candidates.Count == 0)
        {
            says = "it declares none";
        }
        else if (operations.Count == candidates.Count)
        {
            says = "it declares " + string.Join(", ", candidates.Select(m => m.Name + "()"));
        }
        else
        {
            says = "'" + candidates.First(m => !operations.Contains(m)).Name + "' is not public or takes parameters";
        }

        report.Add(OneOperation, At(type), type.Name, says);
        return null;
    }

    // The route, which must have an `api` segment.
    private static string RouteChecked(INamedTypeSymbol type, ApiReport report, out bool routed)
    {
        var route = RouteOf(type);
        if (route is null)
        {
            report.Add(ApiRoute, At(type), type.Name, "it has none");
            routed = false;
            return "/";
        }

        routed = route.Split('/').Any(s => string.Equals(s, "api", StringComparison.OrdinalIgnoreCase));
        if (!routed)
        {
            report.Add(ApiRoute, At(type), type.Name, "'" + route + "' has none");
        }

        return route;
    }

    // Outside by address, or by the one explicit exception: [External] on the class.
    private static bool IsExternal(INamedTypeSymbol type, string route) =>
        route.StartsWith("/external/", StringComparison.OrdinalIgnoreCase)
        || type.GetAttributes().Any(static a => a.AttributeClass is
        {
            Name: "ExternalAttribute",
            ContainingNamespace: { Name: "Api", ContainingNamespace: { Name: "Rask", ContainingNamespace.IsGlobalNamespace: true } },
        });

    private static string VerbOf(IMethodSymbol? operation) => operation?.Name switch
    {
        "Create" => "POST",
        "Update" => "PUT",
        "Delete" => "DELETE",
        _ => "GET",
    };

    // The answer: what the operation returns, unwrapped from Task/ValueTask. False when it cannot be written.
    private static bool Answer(
        IMethodSymbol? operation,
        ApiReport report,
        string name,
        Compilation compilation,
        out WireType? result,
        out string? resultFqn,
        out bool awaits)
    {
        result = null;
        resultFqn = null;
        awaits = false;
        if (operation is null)
        {
            return true;
        }

        var (returned, isAwaited) = Unwrap(operation.ReturnType);
        awaits = isAwaited;
        if (returned is null)
        {
            return true;
        }

        var shape = WireShape.Classify(returned, allowFile: false, compilation: compilation);
        if (shape.Kind == WireKind.Unsupported)
        {
            report.Add(ApiClientGenerator.NoWireEncoding, At(operation), name,
                $"its answer '{returned.ToDisplayString()}' {shape.Reason}");
            return false;
        }

        result = shape;
        resultFqn = GeneratedModelShape.DisplayName(returned, Fqn, compilation);
        return true;
    }

    // The inputs, and every route token one of them fills. False when one comes from nowhere.
    private static List<ApiInputModel> Inputs(
        INamedTypeSymbol type,
        ApiReport report,
        IMethodSymbol? operation,
        string route,
        Compilation compilation,
        out bool bound)
    {
        bound = true;
        var tokens = RouteTemplate.Tokens(route);
        var inputs = new List<ApiInputModel>();
        var takesBody = operation?.Name is "Create" or "Update";
        foreach (var property in InputProperties(type))
        {
            if (Input(report, type.Name, property, tokens, takesBody, compilation) is { } input)
            {
                inputs.Add(input);
            }
            else
            {
                bound = false;
            }
        }

        foreach (var token in tokens.Where(t => !inputs.Any(i => i.Binding == ApiBinding.Route
                                                                 && string.Equals(i.WireName, t, StringComparison.OrdinalIgnoreCase))))
        {
            report.Add(UnboundInput, At(type), type.Name, "{" + token + "}",
                "is a route token no settable property is named after — add a property '" + char.ToUpperInvariant(token[0]) + token.Substring(1) + "'");
            bound = false;
        }

        return inputs;
    }

    private static ApiInputModel? Input(
        ApiReport report,
        string api,
        IPropertySymbol property,
        IReadOnlyList<string> tokens,
        bool takesBody,
        Compilation compilation)
    {
        var shape = WireShape.Classify(property.Type, allowFile: false, compilation: compilation);
        var fqn = GeneratedModelShape.DisplayName(property.Type, Fqn, compilation);
        var optional = WireShape.IsNullable(property.Type) && !property.IsRequired;
        var token = tokens.FirstOrDefault(t => string.Equals(t, property.Name, StringComparison.OrdinalIgnoreCase));
        var queryKey = QueryKey(property);

        if (BindingOf(property, token, queryKey, takesBody) is not { } from)
        {
            report.Add(UnboundInput, At(property), api, property.Name,
                "would come from the body, and a Query or Delete has none — mark it [QueryParam], or name a route token after it");
            return null;
        }

        var (binding, wire) = from;
        if (binding == ApiBinding.Route)
        {
            optional = false;
        }

        if (shape.Kind == WireKind.Unsupported)
        {
            report.Add(ApiClientGenerator.NoWireEncoding, At(property), api, $"property '{property.Name}' {shape.Reason}");
            return null;
        }

        if (binding == ApiBinding.Member)
        {
            return new ApiInputModel(property.Name, wire, binding, fqn, shape, null, null, false, optional);
        }

        // From the address: a string, an enum, or a type with TryParse — one value, or (from the query) a list of them.
        var (element, many) = AddressElement(property.Type);
        if (many && binding == ApiBinding.Route)
        {
            report.Add(UnboundInput, At(property), api, property.Name, "is a list, and a route token holds one value — make it a [QueryParam]");
            return null;
        }

        var parse = ParseOf(element);
        if (parse is null)
        {
            report.Add(UnboundInput, At(property), api, property.Name,
                $"cannot be read from the address: '{element.ToDisplayString()}' is not a string, an enum or a type with a static TryParse");
            return null;
        }

        return new ApiInputModel(
            property.Name, wire, binding, fqn, shape, element.ToDisplayString(Fqn), parse, many, optional || many);
    }

    // Where an input comes from: the route token named after it, its [QueryParam] key, or (Create/Update) the body.
    private static (ApiBinding Binding, string Wire)? BindingOf(IPropertySymbol property, string? token, string? queryKey, bool takesBody)
    {
        if (token is not null)
        {
            return (ApiBinding.Route, token);
        }

        if (queryKey is not null)
        {
            return (ApiBinding.Query, queryKey);
        }

        return takesBody ? (ApiBinding.Member, WireShape.WireName(property)) : null;
    }

    private static bool IsApiBase(INamedTypeSymbol type) =>
        string.Equals(type.Name, "Api", StringComparison.Ordinal)
        && string.Equals(type.ContainingNamespace?.ToDisplayString(), "Rask.Api", StringComparison.Ordinal);

    // Every public settable instance property, the class's own and its bases' up to Api.
    private static IEnumerable<IPropertySymbol> InputProperties(INamedTypeSymbol type)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var current = type; current is not null && !IsApiBase(current); current = current.BaseType)
        {
            foreach (var property in current.GetMembers().OfType<IPropertySymbol>())
            {
                if (property.IsStatic || property.IsIndexer || property.DeclaredAccessibility != Accessibility.Public
                    || property.SetMethod is not { DeclaredAccessibility: Accessibility.Public } || !seen.Add(property.Name))
                {
                    continue;
                }

                yield return property;
            }
        }
    }

    private static string? RouteOf(INamedTypeSymbol type)
    {
        foreach (var attribute in type.GetAttributes())
        {
            var cls = attribute.AttributeClass;
            if (cls is null
                || !string.Equals(cls.Name, "RouteAttribute", StringComparison.Ordinal)
                || cls.ContainingNamespace?.ToDisplayString() is not ("Rask.Core.Routing" or "Microsoft.AspNetCore.Mvc")
                || attribute.ConstructorArguments.Length == 0
                || attribute.ConstructorArguments[0].Value is not string template)
            {
                continue;
            }

            return "/" + template.Trim().TrimStart('/');
        }

        return null;
    }

    private static string? QueryKey(IPropertySymbol property)
    {
        foreach (var attribute in property.GetAttributes())
        {
            if (string.Equals(attribute.AttributeClass?.Name, "QueryParamAttribute", StringComparison.Ordinal))
            {
                return attribute.ConstructorArguments.Length > 0 && attribute.ConstructorArguments[0].Value is string { Length: > 0 } key
                    ? key
                    : Identifiers.CamelCase(property.Name);
            }
        }

        return null;
    }

    // [Authorize] or [AllowAnonymous], on the class or a base: the API says who may call it.
    private static bool SaysWhoMayCall(INamedTypeSymbol type)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (current.GetAttributes().Any(a => a.AttributeClass?.Name is "AuthorizeAttribute" or "AllowAnonymousAttribute"))
            {
                return true;
            }
        }

        return false;
    }

    // Task<T> / ValueTask<T> → T awaited; Task / ValueTask → nothing, awaited; void → nothing; T → T.
    private static (ITypeSymbol? Returned, bool Awaited) Unwrap(ITypeSymbol type)
    {
        if (type.SpecialType == SpecialType.System_Void)
        {
            return (null, false);
        }

        if (type is INamedTypeSymbol named && named.Name is "Task" or "ValueTask"
            && string.Equals(named.ContainingNamespace?.ToDisplayString(), "System.Threading.Tasks", StringComparison.Ordinal))
        {
            return (named.TypeArguments.Length == 1 ? named.TypeArguments[0] : null, true);
        }

        return (type, false);
    }

    private static (ITypeSymbol Element, bool Many) AddressElement(ITypeSymbol type)
    {
        if (type is IArrayTypeSymbol array)
        {
            return (array.ElementType, true);
        }

        if (type is INamedTypeSymbol { IsGenericType: true, TypeArguments.Length: 1 } named
            && type.SpecialType != SpecialType.System_String
            && named.OriginalDefinition.SpecialType != SpecialType.System_Nullable_T
            && named.Name is "List" or "IReadOnlyList" or "IList" or "IEnumerable" or "ICollection" or "IReadOnlyCollection")
        {
            return (named.TypeArguments[0], true);
        }

        return (type, false);
    }

    // The condition parsing the text __t into __v (declared by the caller as the element type), or null when it cannot.
    private static string? ParseOf(ITypeSymbol element)
    {
        var type = element is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
            ? nullable.TypeArguments[0]
            : element;
        var fqn = type.ToDisplayString(Fqn).TrimEnd('?');

        if (type.SpecialType == SpecialType.System_String)
        {
            return "(__v = __t) is not null";
        }

        if (type.TypeKind == TypeKind.Enum)
        {
            return $"global::System.Enum.TryParse<{fqn}>(__t, true, out var __e) && (__v = __e) is var _";
        }

        var tryParses = type.GetMembers("TryParse").OfType<IMethodSymbol>().Where(m => m.IsStatic && m.DeclaredAccessibility == Accessibility.Public).ToList();
        if (tryParses.Any(m => m.Parameters.Length == 3
                               && m.Parameters[0].Type.SpecialType == SpecialType.System_String
                               && string.Equals(m.Parameters[1].Type.Name, "IFormatProvider", StringComparison.Ordinal)
                               && m.Parameters[2].RefKind == RefKind.Out))
        {
            return $"{fqn}.TryParse(__t, global::System.Globalization.CultureInfo.InvariantCulture, out var __p) && (__v = __p) is var _";
        }

        if (tryParses.Any(m => m.Parameters.Length == 2
                               && m.Parameters[0].Type.SpecialType == SpecialType.System_String
                               && m.Parameters[1].RefKind == RefKind.Out))
        {
            return $"{fqn}.TryParse(__t, out var __p) && (__v = __p) is var _";
        }

        return null;
    }

    private static bool IsToken(ITypeSymbol type) =>
        string.Equals(type.Name, "CancellationToken", StringComparison.Ordinal) && string.Equals(type.ContainingNamespace?.ToDisplayString(), "System.Threading", StringComparison.Ordinal);

    private static Location At(ISymbol symbol) => symbol.Locations.FirstOrDefault() ?? Location.None;

    internal static readonly SymbolDisplayFormat Fqn = SymbolDisplayFormat.FullyQualifiedFormat
        .WithMiscellaneousOptions(
            SymbolDisplayMiscellaneousOptions.UseSpecialTypes
            | SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);
}
