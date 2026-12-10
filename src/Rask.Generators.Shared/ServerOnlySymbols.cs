using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace Rask.Generators.Shared;

/// <summary>What a symbol of an app is to the browser build: code it compiles, a service it reaches through a frozen call, or code that only runs on the server.</summary>
internal enum SymbolReach
{
    /// <summary>Compiles to the browser as written: a value, a record, a read face's row, a component.</summary>
    Browser,

    /// <summary>
    ///     An app service a component is handed (a class or interface of the app's own): the browser holds a stub, and a call on it is
    ///     frozen and runs on the server.
    /// </summary>
    Service,

    /// <summary>Only runs on the server: from a server-only assembly, or an app type that reaches one.</summary>
    ServerOnly,
}

/// <summary>
///     Which symbols of an app can only run on the server — the classification the browser build, the readiness rules and the
///     call-site freezing share (<c>docs/render-modes.md#server-only-code</c>).
/// </summary>
/// <remarks>
///     <para>
///         Three sources, in order: a type from one of <see cref="Assemblies" /> (EF Core, the ADO.NET drivers, the Office and
///         PDF libraries, sockets, processes, the server host); an app type that reaches one through its base type, an interface, an
///         instance field or property, or a constructor parameter — <c>TaDomain : DbContext</c>, a service
///         holding an <c>IDbContextFactory&lt;T&gt;</c> or a <c>TcpClient</c>; and, as <see cref="SymbolReach.Service" />, an
///         app service a component is handed. A method's signature or body does not count: an aggregate's
///         <c>Configure(EntityTypeBuilder&lt;T&gt;)</c> leaves it a browser type.
///     </para>
///     <para>One instance per compilation: it remembers what it decided, and is safe to ask from concurrent analyzer actions.</para>
/// </remarks>
internal sealed class ServerOnlySymbols(Compilation compilation)
{
    /// <summary>
    ///     The assemblies whose types only run on the server, by name: an entry ending in <c>*</c> covers every assembly
    ///     whose name starts with what precedes it, any other entry that one assembly alone. The list is data —
    ///     <c>docs/render-modes.md#server-only-code</c> prints it, and a change here changes that table.
    /// </summary>
    internal static readonly ImmutableArray<string> Assemblies = ImmutableArray.Create(
        "Microsoft.EntityFrameworkCore*",
        "Microsoft.Data.*",
        "System.Data.SqlClient",
        "Npgsql*",
        "ClosedXML*",
        "DocumentFormat.OpenXml*",
        "UglyToad.PdfPig*",
        "System.Net.Sockets",
        "System.IO.Ports",
        "System.Diagnostics.Process",
        "MailKit",
        "MimeKit",
        "Rask.Server",
        "Rask.Pdf",
        "Rask.Mail",
        "Rask.SqlServer",
        "Rask.Postgres",
        "Rask.SQLite",
        "Rask.SQLite.EntityFrameworkCore",
        "Rask.SQLite.Litestream",
        "Rask.SQLite.Snapshots");

    private const int MaxDepth = 6;

    private readonly Compilation _compilation = compilation;
    private readonly ConcurrentDictionary<ITypeSymbol, bool> _decided = new(SymbolEqualityComparer.Default);

    /// <summary>Whether <paramref name="assembly" /> is one of <see cref="Assemblies" />.</summary>
    internal static bool IsServerOnlyAssembly(IAssemblySymbol? assembly) =>
        assembly is not null && IsServerOnlyAssembly(assembly.Name);

    /// <summary>Whether an assembly of this name is one of <see cref="Assemblies" />.</summary>
    internal static bool IsServerOnlyAssembly(string name)
    {
        foreach (var entry in Assemblies)
        {
            var matches = entry.EndsWith("*", StringComparison.Ordinal)
                ? name.StartsWith(entry.Substring(0, entry.Length - 1), StringComparison.Ordinal)
                : string.Equals(name, entry, StringComparison.Ordinal);
            if (matches)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     <c>Microsoft.EntityFrameworkCore.DbContext</c> or a type deriving from it, or <c>IDbContextFactory&lt;T&gt;</c> (or a
    ///     type implementing it): what a component is never handed.
    /// </summary>
    internal static bool IsDbContext(ITypeSymbol? type)
    {
        if (type is not INamedTypeSymbol named)
        {
            return false;
        }

        if (IsDbContextFactory(named) || named.AllInterfaces.Any(IsDbContextFactory))
        {
            return true;
        }

        for (var current = named; current is not null; current = current.BaseType)
        {
            if (current is { Name: "DbContext", Arity: 0 } && IsIn(current, "Microsoft.EntityFrameworkCore"))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary><c>System.IServiceProvider</c>, <c>IServiceScopeFactory</c>, <c>IServiceScope</c> or <c>IKeyedServiceProvider</c>: the container itself.</summary>
    internal static bool IsServiceProvider(ITypeSymbol? type) =>
        type is INamedTypeSymbol named &&
        ((named.Name is "IServiceProvider" && IsIn(named, "System")) ||
         (named.Name is "IServiceScopeFactory" or "IServiceScope" or "IKeyedServiceProvider" && IsIn(named, "Microsoft.Extensions.DependencyInjection")));

    /// <summary>What <paramref name="type" /> is to the browser build.</summary>
    internal SymbolReach Classify(ITypeSymbol? type)
    {
        if (IsServerOnly(type))
        {
            return SymbolReach.ServerOnly;
        }

        return IsAppService(type) ? SymbolReach.Service : SymbolReach.Browser;
    }

    /// <summary>
    ///     Whether <paramref name="type" /> only runs on the server: a type of a server-only assembly, a generic or array over
    ///     one, or a type of the app that reaches one.
    /// </summary>
    internal bool IsServerOnly(ITypeSymbol? type) =>
        type is not null && Reaches(type, new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default), 0);

    /// <summary>
    ///     An app service: a class or interface declared in this compilation that is not a record, a value type, a component, an
    ///     aggregate or an entity — what a component is handed in its constructor to do its work.
    /// </summary>
    internal bool IsAppService(ITypeSymbol? type) =>
        type is INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Interface, IsRecord: false, IsStatic: false } named &&
        SymbolEqualityComparer.Default.Equals(named.ContainingAssembly, _compilation.Assembly) &&
        !IsComponent(named) && !AggregateShape.IsEntity(named) && !IsDelegateOrAttribute(named);

    private bool Reaches(ITypeSymbol type, HashSet<ITypeSymbol> seen, int depth)
    {
        if (_decided.TryGetValue(type, out var known))
        {
            return known;
        }

        if (depth > MaxDepth || !seen.Add(type))
        {
            return false;
        }

        var reaches = type switch
        {
            IArrayTypeSymbol array => Reaches(array.ElementType, seen, depth + 1),
            IPointerTypeSymbol or ITypeParameterSymbol or IDynamicTypeSymbol => false,
            INamedTypeSymbol named => ReachesNamed(named, seen, depth),
            _ => false,
        };

        // Only a whole answer is remembered: one cut short by a cycle or the depth said "no" for this walk alone.
        if (reaches || depth == 0)
        {
            _decided.TryAdd(type, reaches);
        }

        return reaches;
    }

    private bool ReachesNamed(INamedTypeSymbol type, HashSet<ITypeSymbol> seen, int depth)
    {
        if (IsServerOnlyAssembly(type.OriginalDefinition.ContainingAssembly))
        {
            return true;
        }

        if (type.TypeArguments.Any(argument => Reaches(argument, seen, depth + 1)))
        {
            return true;
        }

        // A component compiles to the browser whatever it is handed: what it is handed is what the rules ask about.
        if (!SymbolEqualityComparer.Default.Equals(type.OriginalDefinition.ContainingAssembly, _compilation.Assembly) || IsComponent(type))
        {
            return false;
        }

        return Holds(type).Any(held => Reaches(held, seen, depth + 1));
    }

    // What an app type is made of: its base type, its interfaces, its instance fields and properties, and the parameters of its
    // constructors.
    private static IEnumerable<ITypeSymbol> Holds(INamedTypeSymbol type)
    {
        if (type.BaseType is { SpecialType: not SpecialType.System_Object } baseType)
        {
            yield return baseType;
        }

        foreach (var contract in type.Interfaces)
        {
            yield return contract;
        }

        foreach (var member in type.GetMembers())
        {
            switch (member)
            {
                case IFieldSymbol { IsStatic: false, IsConst: false } field:
                    yield return field.Type;
                    break;
                case IPropertySymbol { IsStatic: false, IsIndexer: false } property:
                    yield return property.Type;
                    break;
                case IMethodSymbol { MethodKind: MethodKind.Constructor, IsStatic: false } constructor:
                    foreach (var parameter in constructor.Parameters)
                    {
                        yield return parameter.Type;
                    }

                    break;
            }
        }
    }

    private static bool IsComponent(INamedTypeSymbol type)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (current is { Name: "Component", Arity: 0 } && IsIn(current, "Rask.Core"))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsDelegateOrAttribute(INamedTypeSymbol type)
    {
        if (type.TypeKind == TypeKind.Delegate)
        {
            return true;
        }

        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (current is { Name: "Attribute" or "Exception" } && IsIn(current, "System"))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsDbContextFactory(INamedTypeSymbol type) =>
        type is { Name: "IDbContextFactory", Arity: 1 } && IsIn(type, "Microsoft.EntityFrameworkCore");

    private static bool IsIn(ISymbol symbol, string ns) =>
        string.Equals(symbol.ContainingNamespace?.ToDisplayString(), ns, StringComparison.Ordinal);
}
