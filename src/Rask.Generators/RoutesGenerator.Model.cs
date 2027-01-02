using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Rask.Generators.Shared;
using static Rask.Generators.ComponentSymbols;

namespace Rask.Generators;

public sealed partial class RoutesGenerator
{
    private static Candidate? GetCandidate(GeneratorSyntaxContext ctx)
    {
        if (ctx.Node is not ClassDeclarationSyntax classDecl)
        {
            return null;
        }

        return ctx.SemanticModel.GetDeclaredSymbol(classDecl) is INamedTypeSymbol symbol
            ? GetCandidate(symbol, ctx.SemanticModel.Compilation)
            : null;
    }

    // From the symbol alone, so the TypeScript `Routes` (RoutesGenerator.TypeScript.cs) is built from
    // exactly the pages this class is.
    private static Candidate? GetCandidate(INamedTypeSymbol symbol, Compilation compilation)
    {
        if (symbol.TypeKind != TypeKind.Class
            || symbol.IsAbstract
            || symbol.IsGenericType
            || !InheritsFromComponent(symbol))
        {
            return null;
        }

        var (templates, templateLocations, firstRouteAttrLocation, hasNotFound, notFoundAttrLocation, parentTypeFqn) =
            ReadRouteAttributes(symbol);
        var strays = OverList(symbol, ref templates, ref parentTypeFqn);

        var ns = symbol.ContainingNamespace.IsGlobalNamespace
            ? string.Empty
            : symbol.ContainingNamespace.ToDisplayString();
        var properties = GetPageProperties(symbol, compilation);

        if (hasNotFound)
        {
            return new Candidate(
                ns,
                symbol.Name,
                symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                new EquatableArray<string>(new List<string> { NotFoundTemplate }),
                new EquatableArray<LocationInfo>(new List<LocationInfo> { new(notFoundAttrLocation) }),
                parentTypeFqn,
                new EquatableArray<RoutePropInfo>(properties),
                new LocationInfo(notFoundAttrLocation),
                true,
                templates.Count > 0);
        }

        if (templates.Count == 0)
        {
            return null;
        }

        return new Candidate(
            ns,
            symbol.Name,
            symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            new EquatableArray<string>(templates),
            new EquatableArray<LocationInfo>(templateLocations),
            parentTypeFqn,
            new EquatableArray<RoutePropInfo>(properties),
            new LocationInfo(firstRouteAttrLocation),
            IsNotFound: false,
            HasRouteAttr: true,
            IsPubliclyVisible: IsExternallyVisible(symbol),
            OverStray: strays,
            Writers: new EquatableArray<AddressWriter>(AddressWriters(symbol, properties)));
    }

    // Read off the setter as it is written: `Open = !value`, `(From, To) = (value.Start, value.End)`. What it writes through a method is not followed.
    private static List<AddressWriter> AddressWriters(INamedTypeSymbol page, List<RoutePropInfo> properties)
    {
        var address = new HashSet<string>(properties.Where(static p => p.HasQueryParam).Select(static p => p.Name), StringComparer.Ordinal);
        var writers = new List<AddressWriter>();
        foreach (var member in page.GetMembers().OfType<IPropertySymbol>().Where(p => !p.IsStatic && !p.IsIndexer && p.SetMethod is not null && !address.Contains(p.Name)))
        {
            var writes = member.SetMethod!.DeclaringSyntaxReferences
                .SelectMany(static setter => setter.GetSyntax().DescendantNodes().OfType<AssignmentExpressionSyntax>())
                .SelectMany(static assignment => assignment.Left is TupleExpressionSyntax tuple ? tuple.Arguments.Select(static a => a.Expression) : [assignment.Left])
                .Select(static target => target switch
                {
                    IdentifierNameSyntax name => name.Identifier.ValueText,
                    MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax } own => own.Name.Identifier.ValueText,
                    _ => "",
                })
                .Where(address.Contains)
                .Distinct(StringComparer.Ordinal)
                .ToList();
            if (writes.Count > 0)
            {
                writers.Add(new AddressWriter(member.Name, new EquatableArray<string>(writes)));
            }
        }

        return writers;
    }

    // A page that opens over a list — `[Route("/companies/create"), Over<CompaniesPage>]` — sits under the list, its
    // templates the part after the list's (`create`), so the router's chain holds the list and then it, and its Routes.X()
    // writes the whole address. Answers the first template that does not start with the list's, or null.
    private static string? OverList(INamedTypeSymbol symbol, ref List<string> templates, ref string? parentTypeFqn)
    {
        var over = symbol.GetAttributes().FirstOrDefault(static a =>
            a.AttributeClass is { IsGenericType: true } c
            && string.Equals(c.OriginalDefinition.ToDisplayString(), OverAttrFullName, StringComparison.Ordinal));
        if (over?.AttributeClass?.TypeArguments.FirstOrDefault() is not INamedTypeSymbol list)
        {
            return null;
        }

        parentTypeFqn = list.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var listTemplate = ReadRouteAttributes(list).Templates.FirstOrDefault()?.Trim('/') ?? "";
        var relative = new List<string>(templates.Count);
        string? stray = null;
        foreach (var template in templates)
        {
            var own = template.Trim('/');
            if (listTemplate.Length == 0)
            {
                relative.Add(own);
            }
            else if (own.StartsWith(listTemplate + "/", StringComparison.OrdinalIgnoreCase))
            {
                relative.Add(own.Substring(listTemplate.Length + 1));
            }
            else
            {
                stray ??= template;
                relative.Add(own);
            }
        }

        templates = relative;
        return stray is null ? null : stray + "|" + "/" + listTemplate + "|" + list.Name;
    }

    // What a page's [Route], [NotFound] and [ParentRoute] attributes say about it.
    private static (List<string> Templates, List<LocationInfo> TemplateLocations, Location? FirstRoute, bool HasNotFound,
        Location? NotFound, string? ParentFqn)
        ReadRouteAttributes(INamedTypeSymbol symbol)
    {
        var templates = new List<string>();
        var templateLocations = new List<LocationInfo>();
        Location? firstRouteAttrLocation = null;
        Location? notFoundAttrLocation = null;
        string? parentTypeFqn = null;
        var hasNotFound = false;

        foreach (var attr in symbol.GetAttributes())
        {
            var name = attr.AttributeClass?.ToDisplayString();
            if (string.Equals(name, RouteAttrFullName, StringComparison.Ordinal))
            {
                if (attr.ConstructorArguments.Length > 0 && attr.ConstructorArguments[0].Value is string t)
                {
                    templates.Add(t);
                    templateLocations.Add(new LocationInfo(attr.ApplicationSyntaxReference?.GetSyntax().GetLocation()));
                }

                firstRouteAttrLocation ??= attr.ApplicationSyntaxReference?.GetSyntax().GetLocation();
            }
            else if (string.Equals(name, NotFoundAttrFullName, StringComparison.Ordinal))
            {
                hasNotFound = true;
                notFoundAttrLocation = attr.ApplicationSyntaxReference?.GetSyntax().GetLocation();
            }
            else if (string.Equals(name, ParentRouteAttrFullName, StringComparison.Ordinal)
                     && attr.ConstructorArguments.Length > 0
                     && attr.ConstructorArguments[0].Value is INamedTypeSymbol p)
            {
                parentTypeFqn = p.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            }
        }

        return (templates, templateLocations, firstRouteAttrLocation, hasNotFound, notFoundAttrLocation, parentTypeFqn);
    }

    // Normalize a route template to the shape the runtime router matches on (mirrors
    // Rask.Core.Routing.RoutePattern, which can't be referenced from this netstandard2.0 generator):
    // trim surrounding slashes, lowercase literal segments (literals match OrdinalIgnoreCase), and
    // collapse each parameter to a positional placeholder — the router ignores the parameter's name and
    // its `:constraint`, and distinguishes only required vs optional vs catch-all. Two templates that
    // normalize equal match the same set of URLs.
    private static string NormalizeTemplate(string template)
    {
        var raw = template.Trim('/');
        if (raw.Length == 0)
        {
            return string.Empty;
        }

        var parts = raw.Split('/');
        for (var i = 0; i < parts.Length; i++)
        {
            var p = parts[i];
            if (p.Length >= 2 && p[0] == '{' && p[p.Length - 1] == '}')
            {
                var inner = p.Substring(1, p.Length - 2);
                if (inner.StartsWith("**", StringComparison.Ordinal)
                    || (inner.Length > 0 && inner[0] == '*'))
                {
                    parts[i] = "{**}"; // catch-all — name ignored
                }
                else
                {
                    parts[i] = inner.Length > 0 && inner[inner.Length - 1] == '?' ? "{?}" : "{}";
                }
            }
            else
            {
                parts[i] = p.ToLowerInvariant(); // literal — matched case-insensitively
            }
        }

        return string.Join("/", parts);
    }

    private static List<RoutePropInfo> GetPageProperties(INamedTypeSymbol symbol, Compilation compilation)
    {
        var result = new List<RoutePropInfo>();
        foreach (var member in symbol.GetMembers())
        {
            if (member is not IPropertySymbol prop
                || prop.IsStatic || prop.IsIndexer || prop.IsImplicitlyDeclared
                || prop.DeclaredAccessibility != Accessibility.Public
                || prop.SetMethod is not { DeclaredAccessibility: Accessibility.Public })
            {
                continue;
            }

            result.Add(ToRouteProp(prop, compilation));
        }

        return result;
    }

    private static RoutePropInfo ToRouteProp(IPropertySymbol prop, Compilation compilation)
    {
        var (hasQueryParam, queryParamName, hasRouteParam, routeParamName, redundantNameAt) = ReadParamAttributes(prop);

        var isNullable = prop.Type.NullableAnnotation == NullableAnnotation.Annotated
                         || (prop.Type.IsValueType && prop.Type.OriginalDefinition.SpecialType ==
                             SpecialType.System_Nullable_T);

        var underlyingTypeName = GetUnderlyingTypeName(prop.Type);

        // Through GeneratedModelShape: a Rask.Data entity's generated model is an unresolved error type to
        // this generator, and its bare display name would not bind from the generated routes file.
        var typeFqn = Shared.GeneratedModelShape.DisplayName(
            prop.Type,
            SymbolDisplayFormat.FullyQualifiedFormat
                .WithMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier
                                          | SymbolDisplayMiscellaneousOptions.UseSpecialTypes),
            compilation);

        // A [QueryParam] list (`IReadOnlyList<string> Drivers`) is its key repeated with brackets, each element
        // read as a single value is; a path segment is never a list.
        var isParsable = IsBindableType(prop.Type);
        var listElement = isParsable || hasRouteParam ? null : QueryListElement(prop.Type);
        var isList = listElement is not null;
        isParsable |= isList;

        var underlyingSymbol = listElement ?? GetUnderlying(prop.Type);
        var underlyingTypeFqn = Shared.GeneratedModelShape.DisplayName(
            underlyingSymbol, SymbolDisplayFormat.FullyQualifiedFormat, compilation);

        // Register every parsable type that is NOT a compiler primitive with TypedParserRegistry so
        // a full-AOT (no MakeGenericMethod) build can bind it. SpecialType.None deliberately covers
        // more than user types — Guid, the date/time types, Int128/UInt128/Half and System.Version
        // are all non-special IParsable structs. Testing SpecialType (not the namespace) is what
        // keeps a System-namespace type like Version, which is NOT in the registry's primitive
        // seed, from silently falling through the gap. Re-registering a type the registry already
        // seeds is an idempotent no-op, and registrations are deduped by FQN at emit time.
        // An enum is read by its member's name (RouteValueParser), never through IParsable: nothing to register.
        var isEnum = underlyingSymbol.TypeKind == TypeKind.Enum;
        var isDateRange = IsDateRange(underlyingSymbol);
        var needsAotRegistration = isParsable && !isEnum && !isDateRange && underlyingSymbol.SpecialType == SpecialType.None;

        var loc = prop.Locations.FirstOrDefault();

        return new RoutePropInfo(
            prop.Name,
            typeFqn,
            underlyingTypeName,
            isNullable,
            hasQueryParam,
            queryParamName,
            hasRouteParam,
            routeParamName,
            isParsable,
            underlyingTypeFqn,
            needsAotRegistration,
            new LocationInfo(loc),
            isList,
            isEnum,
            redundantNameAt,
            isDateRange);
    }

    // Rask's DateRange, or a range an app derives from it: a query value written `2026-11-01/2026-11-30`.
    private static bool IsDateRange(ITypeSymbol type)
    {
        for (var at = type as INamedTypeSymbol; at is not null; at = at.BaseType)
        {
            if (at is { Name: "DateRange", ContainingType: null }
                && string.Equals(at.ContainingNamespace?.ToDisplayString(), "Rask.Values", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    // A property's [QueryParam] / [RouteParam], each with the explicit name it gives, if any — and where a name that only
    // repeats the property's own (RASK242) is written.
    private static (bool HasQuery, string? QueryName, bool HasRoute, string? RouteName, LocationInfo RedundantNameAt)
        ReadParamAttributes(IPropertySymbol prop)
    {
        string? queryParamName = null;
        var hasQueryParam = false;
        string? routeParamName = null;
        var hasRouteParam = false;
        var redundantNameAt = default(LocationInfo);
        foreach (var attr in prop.GetAttributes())
        {
            var attrName = attr.AttributeClass?.ToDisplayString();
            if (string.Equals(attrName, QueryParamAttrFullName, StringComparison.Ordinal))
            {
                hasQueryParam = true;
                if (attr.ConstructorArguments.Length > 0 && attr.ConstructorArguments[0].Value is string qn)
                {
                    queryParamName = qn;
                    if (string.Equals(qn, QueryKeys.Camel(prop.Name), StringComparison.OrdinalIgnoreCase))
                    {
                        redundantNameAt = new LocationInfo(attr.ApplicationSyntaxReference?.GetSyntax().GetLocation());
                    }
                }
            }
            else if (string.Equals(attrName, RouteParamAttrFullName, StringComparison.Ordinal))
            {
                hasRouteParam = true;
                if (attr.ConstructorArguments.Length > 0 && attr.ConstructorArguments[0].Value is string rn)
                {
                    routeParamName = rn;
                    if (string.Equals(rn, prop.Name, StringComparison.OrdinalIgnoreCase))
                    {
                        redundantNameAt = new LocationInfo(attr.ApplicationSyntaxReference?.GetSyntax().GetLocation());
                    }
                }
            }
        }

        return (hasQueryParam, queryParamName, hasRouteParam, routeParamName, redundantNameAt);
    }

    private static OrphanCandidate? GetOrphanCandidate(GeneratorSyntaxContext ctx)
    {
        if (ctx.Node is not ClassDeclarationSyntax classDecl
            || ctx.SemanticModel.GetDeclaredSymbol(classDecl) is not INamedTypeSymbol symbol)
        {
            return null;
        }

        var classAttrs = symbol.GetAttributes();
        if (classAttrs.Any(a => string.Equals(a.AttributeClass?.ToDisplayString(), SkipFactoryAttrFullName, StringComparison.Ordinal)))
        {
            return null;
        }

        var inheritsComponent = InheritsFromComponent(symbol);

        // A class is a route target if it carries [Route].
        var isRouteTarget = classAttrs.Any(a => string.Equals(a.AttributeClass?.ToDisplayString(), RouteAttrFullName, StringComparison.Ordinal));

        string? reason = null;
        if (!inheritsComponent)
        {
            reason = "class does not inherit from Component";
        }
        else if (symbol.IsAbstract)
        {
            reason = "class is abstract";
        }
        else if (!isRouteTarget)
        {
            reason = "class has no [Route]";
        }

        if (reason is null)
        {
            return null;
        }

        var props = OrphanProps(symbol);
        if (props.Count == 0)
        {
            return null;
        }

        return new OrphanCandidate(
            symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            reason,
            new EquatableArray<OrphanProp>(props));
    }

    // Every [RouteParam] / [QueryParam] on a class that cannot bind them.
    private static List<OrphanProp> OrphanProps(INamedTypeSymbol symbol)
    {
        var props = new List<OrphanProp>();
        foreach (var member in symbol.GetMembers())
        {
            if (member is not IPropertySymbol prop || prop.IsStatic || prop.IsIndexer || prop.IsImplicitlyDeclared)
            {
                continue;
            }

            foreach (var attr in prop.GetAttributes())
            {
                var name = attr.AttributeClass?.ToDisplayString();
                if (!string.Equals(name, RouteParamAttrFullName, StringComparison.Ordinal) && !string.Equals(name, QueryParamAttrFullName, StringComparison.Ordinal))
                {
                    continue;
                }

                var loc = attr.ApplicationSyntaxReference?.GetSyntax().GetLocation()
                          ?? prop.Locations.FirstOrDefault();
                props.Add(new OrphanProp(prop.Name, string.Equals(name, RouteParamAttrFullName, StringComparison.Ordinal), new LocationInfo(loc)));
            }
        }

        return props;
    }

    // Unwraps Nullable<T> to T (leaves every other type unchanged) — the single source of truth for
    // "what type actually gets parsed", shared by the display-name, bindability and AOT-registration
    // paths so they can never disagree about the underlying type.
    private static ITypeSymbol GetUnderlying(ITypeSymbol type)
    {
        if (type.IsValueType && type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T &&
            type is INamedTypeSymbol named && named.TypeArguments.Length == 1)
        {
            return named.TypeArguments[0];
        }

        return type;
    }

    private static string GetUnderlyingTypeName(ITypeSymbol type) =>
        GetUnderlying(type).ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat
            .WithMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.UseSpecialTypes));

    // The element of a list a [QueryParam] can bind — T[], IReadOnlyList<T>, IReadOnlyCollection<T> or
    // IEnumerable<T> of a non-nullable bindable T — or null. Matches QueryList.ElementOf at run time.
    private static ITypeSymbol? QueryListElement(ITypeSymbol type)
    {
        ITypeSymbol? element = null;
        if (type is IArrayTypeSymbol { Rank: 1 } array)
        {
            element = array.ElementType;
        }
        else if (type is INamedTypeSymbol { IsGenericType: true, TypeArguments.Length: 1 } named
                 && named.OriginalDefinition.SpecialType is SpecialType.System_Collections_Generic_IReadOnlyList_T
                     or SpecialType.System_Collections_Generic_IReadOnlyCollection_T
                     or SpecialType.System_Collections_Generic_IEnumerable_T)
        {
            element = named.TypeArguments[0];
        }

        if (element is null || element.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T)
        {
            return null;
        }

        return IsBindableType(element) ? element : null;
    }

    private static bool IsBindableType(ITypeSymbol type)
    {
        var underlying = GetUnderlying(type);

        // A typed id declared here gets its IParsable from TypedIdGenerator, whose output this generator cannot see. An
        // enum is read by its member's name.
        if (underlying.SpecialType == SpecialType.System_String || underlying.TypeKind == TypeKind.Enum
            || TypedIdShape.Of(underlying) != TypedIdValue.None || IsDateRange(underlying))
        {
            return true;
        }

        foreach (var iface in underlying.AllInterfaces)
        {
            var def = iface.OriginalDefinition;
            if (!string.Equals(def.MetadataName, "IParsable`1", StringComparison.Ordinal))
            {
                continue;
            }

            if (!string.Equals(def.ContainingNamespace?.ToDisplayString(), "System", StringComparison.Ordinal))
            {
                continue;
            }

            if (iface.TypeArguments.Length == 1
                && SymbolEqualityComparer.Default.Equals(iface.TypeArguments[0], underlying))
            {
                return true;
            }
        }

        return false;
    }
}
