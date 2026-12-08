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
            if (current.Name == "Api" && current.ContainingNamespace?.ToDisplayString() == "Rask.Api")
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
        var at = SymbolLocation.From(type);
        var site = At(type);
        var name = type.Name;
        var fqn = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var valid = true;

        // The operation: one of the four, public, instance, nothing but a CancellationToken.
        var candidates = type.GetMembers().OfType<IMethodSymbol>()
            .Where(m => m.MethodKind == MethodKind.Ordinary && !m.IsStatic && Operations.Contains(m.Name))
            .ToList();
        var operations = candidates
            .Where(m => m.DeclaredAccessibility == Accessibility.Public
                        && (m.Parameters.Length == 0 || (m.Parameters.Length == 1 && IsToken(m.Parameters[0].Type))))
            .ToList();

        IMethodSymbol? operation = null;
        if (operations.Count == 1 && candidates.Count == 1)
        {
            operation = operations[0];
        }
        else
        {
            var says = candidates.Count == 0
                ? "it declares none"
                : operations.Count == candidates.Count
                    ? "it declares " + string.Join(", ", candidates.Select(m => m.Name + "()"))
                    : "'" + candidates.First(m => !operations.Contains(m)).Name + "' is not public or takes parameters";
            report.Add(OneOperation, site, name, says);
            valid = false;
        }

        // The route.
        var route = RouteOf(type);
        if (route is null)
        {
            report.Add(ApiRoute, site, name, "it has none");
            valid = false;
            route = "/";
        }
        else if (!route.Split('/').Any(s => string.Equals(s, "api", StringComparison.OrdinalIgnoreCase)))
        {
            report.Add(ApiRoute, site, name, "'" + route + "' has none");
            valid = false;
        }

        // Outside by address, or by the one explicit exception: [External] on the class.
        var outside = route.StartsWith("/external/", StringComparison.OrdinalIgnoreCase)
                      || type.GetAttributes().Any(static a => a.AttributeClass is { Name: "ExternalAttribute", ContainingNamespace: { Name: "Api", ContainingNamespace: { Name: "Rask", ContainingNamespace.IsGlobalNamespace: true } } });
        var authorized = SaysWhoMayCall(type);
        if (outside && !authorized)
        {
            report.Add(OutsideUnauthorized, site, name, route);
        }

        var verb = operation?.Name switch
        {
            "Create" => "POST",
            "Update" => "PUT",
            "Delete" => "DELETE",
            _ => "GET",
        };

        // The answer.
        WireType? result = null;
        string? resultFqn = null;
        var awaits = false;
        if (operation is not null)
        {
            var (returned, isAwaited) = Unwrap(operation.ReturnType);
            awaits = isAwaited;
            if (returned is not null)
            {
                var shape = WireShape.Classify(returned, allowFile: false, compilation: compilation);
                if (shape.Kind == WireKind.Unsupported)
                {
                    report.Add(ApiClientGenerator.NoWireEncoding, At(operation), name,
                        $"its answer '{returned.ToDisplayString()}' {shape.Reason}");
                    valid = false;
                }
                else
                {
                    result = shape;
                    resultFqn = GeneratedModelShape.DisplayName(returned, Fqn, compilation);
                }
            }
        }

        // The inputs.
        var tokens = RouteTemplate.Tokens(route);
        var inputs = new List<ApiInputModel>();
        var takesBody = operation?.Name is "Create" or "Update";
        foreach (var property in InputProperties(type))
        {
            var input = Input(report, name, property, tokens, takesBody, compilation);
            if (input is null)
            {
                valid = false;
                continue;
            }

            inputs.Add(input);
        }

        foreach (var token in tokens.Where(t => !inputs.Any(i => i.Binding == ApiBinding.Route
                                                                 && string.Equals(i.WireName, t, StringComparison.OrdinalIgnoreCase))))
        {
            report.Add(UnboundInput, site, name, "{" + token + "}",
                "is a route token no settable property is named after — add a property '" + char.ToUpperInvariant(token[0]) + token.Substring(1) + "'");
            valid = false;
        }

        return new ApiClassModel(
            fqn,
            name,
            fqn,
            operation?.Name ?? "Query",
            verb,
            route,
            outside,
            authorized,
            awaits,
            operation is { Parameters.Length: 1 },
            result,
            resultFqn,
            new EquatableArray<ApiInputModel>(inputs),
            at,
            report.Diagnostics)
        {
            Valid = valid,
        };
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

        ApiBinding binding;
        string wire;
        if (token is not null)
        {
            binding = ApiBinding.Route;
            wire = token;
            optional = false;
        }
        else if (queryKey is not null)
        {
            binding = ApiBinding.Query;
            wire = queryKey;
        }
        else if (takesBody)
        {
            binding = ApiBinding.Member;
            wire = WireShape.WireName(property);
        }
        else
        {
            report.Add(UnboundInput, At(property), api, property.Name,
                "would come from the body, and a Query or Delete has none — mark it [QueryParam], or name a route token after it");
            return null;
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

    // Every public settable instance property, the class's own and its bases' up to Api.
    private static IEnumerable<IPropertySymbol> InputProperties(INamedTypeSymbol type)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var current = type; current is not null && !(current.Name == "Api" && current.ContainingNamespace?.ToDisplayString() == "Rask.Api"); current = current.BaseType)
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
            if (cls?.Name != "RouteAttribute"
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
            if (attribute.AttributeClass?.Name == "QueryParamAttribute")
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
            && named.ContainingNamespace?.ToDisplayString() == "System.Threading.Tasks")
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
                               && m.Parameters[1].Type.Name == "IFormatProvider"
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
        type.Name == "CancellationToken" && type.ContainingNamespace?.ToDisplayString() == "System.Threading";

    private static Location At(ISymbol symbol) => symbol.Locations.FirstOrDefault() ?? Location.None;

    internal static readonly SymbolDisplayFormat Fqn = SymbolDisplayFormat.FullyQualifiedFormat
        .WithMiscellaneousOptions(
            SymbolDisplayMiscellaneousOptions.UseSpecialTypes
            | SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);
}
