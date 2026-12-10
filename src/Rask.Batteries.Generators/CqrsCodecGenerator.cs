using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

/// <summary>
///     Emits the reflection-free wire codecs that let a message cross a process boundary, and registers
///     each one as a <c>RemoteContract</c>.
/// </summary>
/// <remarks>
///     <para>
///         It runs only for a compilation that references a <b>transport</b> — an assembly carrying
///         <c>[RaskCqrsTransport]</c>. Rask ships none; a third-party transport carries it. That gate is the whole reason existing code is unaffected: an app
///         using Rask.Cqrs purely in-process generates nothing, so the shape rules this generator
///         enforces (RASK053) never apply to its messages. The one exception is an <c>[OffThread]</c> query or
///         command, which crosses to the app's own Web Worker: it gets a codec either way, and what would keep it
///         from running there is RASK123.
///     </para>
///     <para>
///         Contracts are collected from the compilation itself and from any referenced assembly that
///         references Rask.Cqrs — in a hosted app, that is the shared contracts library both halves
///         compile against. Messages marked <c>[LocalOnly]</c>, directly or through an interface they
///         implement, are excluded: that is how <c>IJob</c> keeps a whole family
///         of always-in-process messages out of the wire vocabulary.
///     </para>
/// </remarks>
[Generator(LanguageNames.CSharp)]
public sealed class CqrsCodecGenerator : IIncrementalGenerator
{
    private const string CqrsNamespace = "Rask.Cqrs";
    private const string CqrsAssembly = "Rask.Cqrs";
    private const string WireNamespace = "Rask.Wire";

    private static readonly DiagnosticDescriptor Rask053 = new(
        "RASK053",
        "Remote message has no wire encoding",
        "Message '{0}' cannot be sent to a remote handler: {1}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        description: "A message reaches a handler in another process by being encoded, and the encoder is generated "
                     + "at compile time rather than discovered by reflection — so a shape it cannot express has to be "
                     + "reported now rather than failing on the wire. Supported: the primitive types, string, Guid, "
                     + "the date/time types, Uri, enums, byte[], nullable versions of those, arrays and lists of them, "
                     + "string-keyed dictionaries, and records or classes composed of the same. A message that is never "
                     + "sent anywhere — a job payload, an event only this process handles, a command only another handler publishes — "
                     + "should say so with [LocalOnly], which exempts it entirely.",
        helpLinkUri: DiagnosticHelp.Link("RASK053"));

    private static readonly DiagnosticDescriptor Rask346 = new(
        WireShape.SecretId,
        "A secret cannot travel on a wire",
        "Message '{0}' cannot be sent to a remote handler: {1}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        description: "A Secret<T> is stored encrypted and never read back, a Password is input that is checked and hashed "
                     + "where it arrives, and a stored hash never leaves the server: none of them may be put on the wire a page's "
                     + "call carries, in a message or in an aggregate's data face, however deep. Keep it out of the message and "
                     + "take it where the person signs in or changes it.",
        helpLinkUri: DiagnosticHelp.Link("RASK346"));

    private static readonly DiagnosticDescriptor Rask347 = new(
        "RASK347",
        "An aggregate's data face leaves a member off",
        "Message '{0}' carries an aggregate whose data face leaves off {1}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        true,
        description: "An aggregate in a message or a result travels as its data face: what it stores, in the shapes the wire "
                     + "can carry. A member of a type with no wire encoding is left off the face, and this says which and why, "
                     + "so a page is not missing a field unnoticed. Secrets, hashes, computed members and navigations are left "
                     + "off by design and are not reported. Give the member a supported type, or accept that the page never "
                     + "has it.",
        helpLinkUri: DiagnosticHelp.Link("RASK347"));

    internal static readonly DiagnosticDescriptor Rask101 = new(
        "RASK101",
        "Authorization attribute is not read",
        "'{0}' on '{1}' is ignored: {2}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        description: "Who may send a message is read off its handler at compile time, by name: [Authorize] and "
                     + "[AllowAnonymous] on the handler class or a base class, and on an event record. "
                     + "An attribute that derives from AuthorizeAttribute or implements IAuthorizeData sets its roles "
                     + "and policy in code no generator can run, and one on the Handle method is never looked at — "
                     + "either would leave the handler open while reading as protected.",
        helpLinkUri: DiagnosticHelp.Link("RASK101"));

    internal static readonly DiagnosticDescriptor Rask123 = new(
        "RASK123",
        "[OffThread] message cannot run in a Web Worker",
        "'{0}' is [OffThread], so its handler runs in a Web Worker beside the page, but {1}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        description: "In a browser app an [OffThread] query or command crosses to a Web Worker that runs a second .NET "
                     + "runtime with the app's handlers and nothing of the page: no DOM, no IJSRuntime, no ElementRef, no "
                     + "Rask.Ui service. The message and its result cross as the generated wire encoding, so both need one, "
                     + "and the handler may ask only for what the worker has. Pass the handler what it needs in the message, "
                     + "and do the page's part with the result.",
        helpLinkUri: DiagnosticHelp.Link("RASK123"));

    internal static readonly DiagnosticDescriptor Rask124 = new(
        "RASK124",
        "An event's handlers disagree on who may publish it",
        "Event '{0}' is handled by {1}, which ask different things of a remote publisher; a publish runs every one of them, so the caller is held to all of their [Authorize] and may publish anonymously only when every handler is [AllowAnonymous]",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        true,
        description: "Who may publish an event over the wire is read off its handlers, and a publish runs every handler the "
                     + "event has. So the endpoint asks for what each of them asks — every policy, every roles set — and "
                     + "lets an anonymous caller in only when all of them are [AllowAnonymous]. Handlers that disagree "
                     + "usually mean one of them was written for a different caller than the others; give them the same "
                     + "attributes, or split the event.",
        helpLinkUri: DiagnosticHelp.Link("RASK124"));

    internal const string NotReadable =
        "authorization is read at compile time, and only [Authorize] and [AllowAnonymous] themselves can be seen — "
        + "write [Authorize(...)] directly";

    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        // Off only when the build says so: Rask.Server sets it from whether the project builds a browser client
        // (Client/), because it references the server transport for Serve() and a server-rendered app — whose
        // messages never leave the process — should neither pay for the codec nor meet RASK053. A project that
        // does not come through Rask.Server never sets it, and keeps the codec as before.
        var codecOff = context.AnalyzerConfigOptionsProvider.Select(static (options, _) =>
            options.GlobalOptions.TryGetValue("build_property.RaskCqrsCodec", out var value)
            && value.Equals("false", System.StringComparison.OrdinalIgnoreCase));

        // Deliberately driven straight off the compilation rather than through a cached model: the
        // discovery walk reaches into referenced assemblies, and the symbols it produces must not be
        // held across an incremental-pipeline boundary. Everything is done inside the output callback,
        // so nothing outlives the compilation it came from.
        context.RegisterSourceOutput(
            context.CompilationProvider.Combine(codecOff),
            static (spc, pair) =>
            {
                if (!pair.Right)
                {
                    Execute(spc, pair.Left);
                }
            });
    }

    private static void Execute(SourceProductionContext spc, Compilation compilation)
    {
        // An [OffThread] message crosses to the app's own Web Worker, which needs its codec whether or not the app
        // talks to a server. Without a transport, it is the only kind of message that gets one.
        var transport = ReferencesTransport(compilation);
        var handlers = DiscoverHandlers(compilation);

        var contracts = new List<ContractModel>();
        foreach (var message in DiscoverMessages(compilation))
        {
            if (spc.CancellationToken.IsCancellationRequested)
            {
                return;
            }

            var offThread = IsOffThread(message.Type, message.Kind);
            if (!transport && !offThread)
            {
                continue;
            }

            if (message.Kind is RemoteKind.Event)
            {
                ReportUnreadAuthorization(spc, message.Type, compilation);
            }

            var model = Describe(message.Type, message.Kind, message.ResultType, compilation);
            if (model.Problem is null)
            {
                ApplyAuthorization(spc, model, message.Type, message.Kind, handlers, compilation);
            }

            if (model.Problem is { } problem)
            {
                spc.ReportDiagnostic(Diagnostic.Create(
                    ProblemDescriptor(model.ProblemId, offThread),
                    message.Type.Locations.FirstOrDefault(l => l.IsInSource),
                    message.Type.ToDisplayString(),
                    offThread ? "it has no wire encoding: " + problem : problem));
                continue;
            }

            ReportDropped(spc, message.Type, model);

            if (offThread)
            {
                ReportPageServices(spc, message.Type, handlers, compilation);
            }

            contracts.Add(model);
        }

        if (contracts.Count == 0)
        {
            return;
        }

        spc.AddSource("__RaskCqrsCodecs.g.cs", SourceText.From(Build(contracts, RequiredSentence(compilation)), Encoding.UTF8));
    }

    // RASK347: each member a data face in the message leaves off, and why.
    private static void ReportDropped(SourceProductionContext spc, INamedTypeSymbol message, ContractModel model)
    {
        foreach (var dropped in model.Dropped)
        {
            spc.ReportDiagnostic(Diagnostic.Create(
                Rask347, message.Locations.FirstOrDefault(l => l.IsInSource), message.ToDisplayString(), dropped));
        }
    }

    // A secret on the wire is its own error whichever kind of message carries it; any other shape is RASK123 for a message
    // sent to the app's own worker and RASK053 for one sent to a server.
    private static DiagnosticDescriptor ProblemDescriptor(string? id, bool offThread)
    {
        if (string.Equals(id, WireShape.SecretId, System.StringComparison.Ordinal))
        {
            return Rask346;
        }

        return offThread ? Rask123 : Rask053;
    }

    private static void ApplyAuthorization(
        SourceProductionContext spc,
        ContractModel model,
        INamedTypeSymbol type,
        RemoteKind kind,
        Dictionary<string, List<INamedTypeSymbol>> handlers,
        Compilation compilation)
    {
        var own = handlers.TryGetValue(type.ToDisplayString(), out var found) ? found : [];
        model.HasLocalHandler = own.Count > 0;
        var authorization = Combined(own);
        if (kind is RemoteKind.Event && authorization.Disagree)
        {
            ReportDisagreement(spc, type, own, compilation);
        }

        model.Policies = authorization.Policies;
        model.RoleSets = authorization.RoleSets;
        model.AllowAnonymous = authorization.AllowAnonymous;
        model.RequiresAuthentication = authorization.Authorize;
    }

    // An event has as many handlers as want it, and a publish runs them all — so the publisher is held to every one's
    // [Authorize], and is let in anonymously only when each of them says so. Keeping one handler's attributes (the last
    // one found) let an [AllowAnonymous] handler open an event whose other handler asked for a role. A query or a
    // command has one handler, which this reads exactly as before.
    private static (List<string> Policies, List<string> RoleSets, bool AllowAnonymous, bool Authorize, bool Disagree) Combined(
        List<INamedTypeSymbol> handlers)
    {
        var each = handlers.Select(static h => Authorization(h)).ToList();
        var anonymous = each.Count > 0 && each.TrueForAll(static a => a.AllowAnonymous);
        var holding = anonymous ? each : each.FindAll(static a => !a.AllowAnonymous);

        var policies = holding.SelectMany(static a => a.Policies).Distinct(StringComparer.Ordinal).ToList();
        var roleSets = holding.SelectMany(static a => a.RoleSets).Distinct(StringComparer.Ordinal).ToList();
        var authorize = holding.Exists(static a => a.Authorize);
        var disagree = each.Select(static a => AskedOf(a.Policies, a.RoleSets, a.AllowAnonymous, a.Authorize))
            .Distinct(StringComparer.Ordinal)
            .Skip(1)
            .Any();
        return (policies, roleSets, anonymous, authorize, disagree);
    }

    // What one handler asks of a caller, as a comparable key: the order its attributes are written in says nothing.
    private static string AskedOf(List<string> policies, List<string> roleSets, bool anonymous, bool authorize) =>
        anonymous
            ? "anonymous"
            : $"{authorize}|{string.Join("\n", policies.OrderBy(static p => p, StringComparer.Ordinal))}"
              + $"|{string.Join("\n", roleSets.OrderBy(static r => r, StringComparer.Ordinal))}";

    // RASK124, where the event is written — or, for an event from a referenced project, at a handler written here. One
    // whose event and handlers all live elsewhere was reported when that project built.
    private static void ReportDisagreement(
        SourceProductionContext spc, INamedTypeSymbol @event, List<INamedTypeSymbol> handlers, Compilation compilation)
    {
        var location = InCompilation(@event.Locations.FirstOrDefault(), compilation)
                       ?? handlers.Select(h => InCompilation(h.Locations.FirstOrDefault(), compilation)).FirstOrDefault(static l => l is not null);
        if (location is null)
        {
            return;
        }

        spc.ReportDiagnostic(Diagnostic.Create(
            Rask124,
            location,
            @event.ToDisplayString(),
            string.Join(", ", handlers.Select(static h => "'" + h.Name + "'"))));
    }

    // RASK101 for a record: its handler, if it has one, is reported where it is declared (CqrsDispatchGenerator).
    private static void ReportUnreadAuthorization(SourceProductionContext spc, INamedTypeSymbol record, Compilation compilation)
    {
        foreach (var (attribute, on) in UnreadAuthorization(record))
        {
            var written = attribute.ApplicationSyntaxReference?.GetSyntax(spc.CancellationToken).GetLocation();
            spc.ReportDiagnostic(Diagnostic.Create(
                Rask101,
                InCompilation(written, compilation) ?? InCompilation(record.Locations.FirstOrDefault(), compilation),
                attribute.AttributeClass!.Name,
                on.Name,
                NotReadable));
        }
    }

    // A record from a referenced project is written in a tree this compilation does not hold, and a diagnostic
    // may not point into one.
    private static Location? InCompilation(Location? location, Compilation compilation) =>
        location?.SourceTree is { } tree && compilation.ContainsSyntaxTree(tree) ? location : null;

    // [OffThread] on a query or a command. On an event it means nothing — an event is published where it happened —
    // and so earns it no codec of its own.
    private static bool IsOffThread(INamedTypeSymbol type, RemoteKind kind) =>
        kind is RemoteKind.Query or RemoteKind.VoidCommand or RemoteKind.ResultCommand
        && type.GetAttributes().Any(static a =>
            a.AttributeClass?.Name is "OffThreadAttribute" &&
            a.AttributeClass.ContainingNamespace?.ToDisplayString() is CqrsNamespace);

    // The worker builds the handler from a container with nothing of the page in it, so a constructor that asks for a
    // page service would fail there at the first message — reported here instead, where the handler is written.
    private static void ReportPageServices(
        SourceProductionContext spc,
        INamedTypeSymbol message,
        Dictionary<string, List<INamedTypeSymbol>> handlers,
        Compilation compilation)
    {
        if (handlers.TryGetValue(message.ToDisplayString(), out var own))
        {
            foreach (var handler in own)
            {
                ReportPageServices(spc, message, handler, compilation);
            }
        }
    }

    private static void ReportPageServices(
        SourceProductionContext spc, INamedTypeSymbol message, INamedTypeSymbol handler, Compilation compilation)
    {
        foreach (var parameter in handler.InstanceConstructors.SelectMany(static c => c.Parameters))
        {
            if (PageOnly(parameter.Type) is not { } service)
            {
                continue;
            }

            spc.ReportDiagnostic(Diagnostic.Create(
                Rask123,
                InCompilation(parameter.Locations.FirstOrDefault(), compilation)
                ?? InCompilation(handler.Locations.FirstOrDefault(), compilation)
                ?? InCompilation(message.Locations.FirstOrDefault(), compilation),
                message.ToDisplayString(),
                $"its handler '{handler.Name}' asks for '{service}', which exists only on the page — pass what the "
                + "handler needs in the message, and do the page's part with its result"));
        }
    }

    // What only the page has: the JavaScript bridge, a rendered element, and the UI kit's services.
    private static string? PageOnly(ITypeSymbol type)
    {
        var named = type as INamedTypeSymbol;
        var ns = type.ContainingNamespace?.ToDisplayString();
        var assembly = type.ContainingAssembly?.Name;
        var pageOnly = ns is "Microsoft.JSInterop"
                       || (named?.OriginalDefinition.Name is "ElementRef" && ns is "Rask.Core" or "Rask")
                       || assembly is "Rask.Ui";
        return pageOnly ? type.ToDisplayString() : null;
    }

    // A transport is what makes wire encoding meaningful. Without one, generating codecs would impose
    // the contract shape rules on an app that never sends anything anywhere.
    private static bool ReferencesTransport(Compilation compilation) =>
        compilation.SourceModule.ReferencedAssemblySymbols
            .SelectMany(static reference => reference.GetAttributes())
            .Any(static attribute =>
                attribute.AttributeClass?.Name is "RaskCqrsTransportAttribute" &&
                attribute.AttributeClass.ContainingNamespace?.ToDisplayString() is CqrsNamespace);

    private static IEnumerable<(INamedTypeSymbol Type, RemoteKind Kind, ITypeSymbol? ResultType)> DiscoverMessages(
        Compilation compilation)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var assembly in MessageAssemblies(compilation))
        {
            foreach (var type in SymbolWalk.AllTypes(assembly.GlobalNamespace))
            {
                if (type.TypeKind != TypeKind.Class && type.TypeKind != TypeKind.Struct)
                {
                    continue;
                }

                if (type.IsAbstract || type.IsGenericType || type.IsRecord && type.TypeKind == TypeKind.Struct)
                {
                    continue;
                }

                if (IsLocalOnly(type))
                {
                    continue;
                }

                var kind = RemoteKindOf(type, out var resultType);
                if (kind is null)
                {
                    continue;
                }

                // A type visible through two references — a project reference and its own assembly, say —
                // must contribute one contract, not two.
                if (!seen.Add(type.ToDisplayString()))
                {
                    continue;
                }

                yield return (type, kind.Value, resultType);
            }
        }
    }

    // Maps a message type to the handlers that handle it here, so the endpoint can read their [Authorize] without
    // knowing a handler's type at runtime. An event has as many as want it, so every one is kept. Only the
    // compilation being built is scanned plus the assemblies it shares a message vocabulary with — which is where
    // handlers live.
    private static Dictionary<string, List<INamedTypeSymbol>> DiscoverHandlers(Compilation compilation)
    {
        var map = new Dictionary<string, List<INamedTypeSymbol>>(StringComparer.Ordinal);

        foreach (var assembly in MessageAssemblies(compilation))
        {
            foreach (var type in SymbolWalk.AllTypes(assembly.GlobalNamespace))
            {
                // A component that handles an event is a page's listener, not the event's handler.
                if (type.IsAbstract || type.TypeKind != TypeKind.Class || CqrsDispatchGenerator.IsComponent(type))
                {
                    continue;
                }

                foreach (var iface in type.AllInterfaces)
                {
                    if (iface.ContainingNamespace?.ToDisplayString() is not CqrsNamespace || !iface.IsGenericType)
                    {
                        continue;
                    }

                    var handles = iface.MetadataName is "IQueryHandler`2" or "ICommandHandler`1"
                        or "ICommandHandler`2" or "IEventHandler`1";

                    if (handles && iface.TypeArguments.Length > 0)
                    {
                        var message = iface.TypeArguments[0].ToDisplayString();
                        if (!map.TryGetValue(message, out var list))
                        {
                            map[message] = list = [];
                        }

                        // A type seen through two references contributes once.
                        var name = type.ToDisplayString();
                        if (!list.Exists(h => string.Equals(h.ToDisplayString(), name, StringComparison.Ordinal)))
                        {
                            list.Add(type);
                        }
                    }
                }
            }
        }

        return map;
    }

    // Matched by name so this generator needs no reference to ASP.NET. Roles is read as well as Policy
    // because dropping it silently would leave an author believing [Authorize(Roles = "admin")] was
    // enforced when nothing checked it.
    //
    // EVERY attribute is kept, the type's own and its base types': ASP.NET requires all of them to pass, and
    // a page does (RouteAuthorizationGuard). Keeping only the last one checked [Authorize(Policy = "billing")]
    // and quietly dropped the [Authorize(Policy = "members")] above it (#1178).
    internal static (List<string> Policies, List<string> RoleSets, bool AllowAnonymous, bool Authorize) Authorization(
        INamedTypeSymbol? handler)
    {
        var policies = new List<string>();
        var roleSets = new List<string>();
        var anonymous = false;
        var authorize = false;

        foreach (var attribute in DeclaredAndInherited(handler))
        {
            switch (attribute.AttributeClass?.Name)
            {
                case "AllowAnonymousAttribute":
                    anonymous = true;
                    break;

                case "AuthorizeAttribute":
                    authorize = true;
                    if (attribute.ConstructorArguments.Length == 1 &&
                        attribute.ConstructorArguments[0].Value is string { Length: > 0 } positional)
                    {
                        policies.Add(positional);
                    }

                    foreach (var named in attribute.NamedArguments)
                    {
                        if (named.Key is "Policy" && named.Value.Value is string { Length: > 0 } p)
                        {
                            policies.Add(p);
                        }
                        else if (named.Key is "Roles" && named.Value.Value is string { Length: > 0 } r)
                        {
                            roleSets.Add(r);
                        }
                    }

                    break;
            }
        }

        return (policies, roleSets, anonymous, authorize);
    }

    private static IEnumerable<AttributeData> DeclaredAndInherited(INamedTypeSymbol? type)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            foreach (var attribute in current.GetAttributes())
            {
                yield return attribute;
            }
        }
    }

    // What Authorization() walks straight past: an attribute that is not [Authorize] itself but derives from it, or
    // implements IAuthorizeData. Its roles are set in a constructor, which nothing here can run (RASK101). A
    // derived [AllowAnonymous] is left alone — ignoring that one fails closed.
    internal static IEnumerable<(AttributeData Attribute, INamedTypeSymbol On)> UnreadAuthorization(INamedTypeSymbol? type)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            foreach (var attribute in current.GetAttributes().Where(static a => IsUnreadAuthorization(a.AttributeClass)))
            {
                yield return (attribute, current);
            }
        }
    }

    internal static bool IsReadAuthorization(INamedTypeSymbol? attribute) =>
        attribute?.Name is "AuthorizeAttribute" or "AllowAnonymousAttribute";

    internal static bool IsUnreadAuthorization(INamedTypeSymbol? attribute)
    {
        if (attribute is null || IsReadAuthorization(attribute))
        {
            return false;
        }

        for (var current = attribute.BaseType; current is not null; current = current.BaseType)
        {
            if (current.Name is "AuthorizeAttribute")
            {
                return true;
            }
        }

        return attribute.AllInterfaces.Any(static i => i.Name is "IAuthorizeData");
    }

    // A policy or role name is whatever the author typed, so it is written as a literal rather than
    // between two quotes: a name holding a quote or a backslash would otherwise end the string early.
    private static string Literals(List<string> values) =>
        "[" + string.Join(", ", values.Select(v => Microsoft.CodeAnalysis.CSharp.SymbolDisplay.FormatLiteral(v, quote: true))) + "]";

    // The compilation itself, plus every referenced assembly that references Rask.Cqrs. Only those can
    // declare a message or a handler, so this skips the BCL and every unrelated package without walking
    // a single namespace of them.
    private static List<IAssemblySymbol> MessageAssemblies(Compilation compilation)
    {
        var assemblies = new List<IAssemblySymbol> { compilation.Assembly };
        assemblies.AddRange(compilation.SourceModule.ReferencedAssemblySymbols
            .Where(reference => reference.Modules.Any(m => m.ReferencedAssemblies.Any(a => a.Name is CqrsAssembly))));
        return assemblies;
    }

    // [LocalOnly] on the message, or on any interface it implements. The interface form is what lets one
    // line in Rask.Jobs keep every job payload in-process.
    private static bool IsLocalOnly(INamedTypeSymbol type)
    {
        if (HasLocalOnly(type) || type.AllInterfaces.Any(HasLocalOnly))
        {
            return true;
        }

        return false;
    }

    private static bool HasLocalOnly(ISymbol symbol) =>
        symbol.GetAttributes().Any(a =>
            a.AttributeClass?.Name is "LocalOnlyAttribute" &&
            a.AttributeClass.ContainingNamespace?.ToDisplayString() is CqrsNamespace);

    private static RemoteKind? RemoteKindOf(INamedTypeSymbol type, out ITypeSymbol? resultType)
    {
        resultType = null;
        RemoteKind? kind = null;

        foreach (var @interface in type.AllInterfaces)
        {
            if (@interface.ContainingNamespace?.ToDisplayString() is not CqrsNamespace)
            {
                continue;
            }

            switch (@interface.MetadataName)
            {
                case "IQuery`1":
                    resultType = @interface.TypeArguments[0];
                    return RemoteKind.Query;

                case "ICommand`1":
                    resultType = @interface.TypeArguments[0];
                    return RemoteKind.ResultCommand;

                // Keep looking: ICommand<T> also implies nothing about ICommand, but a type may implement
                // both IEvent and ICommand, and the more specific shape should win.
                case "ICommand":
                    kind ??= RemoteKind.VoidCommand;
                    break;

                case "IEvent":
                    kind ??= RemoteKind.Event;
                    break;
            }
        }

        return kind;
    }

    private static ContractModel Describe(
        INamedTypeSymbol type,
        RemoteKind kind,
        ITypeSymbol? resultType,
        Compilation compilation)
    {
        // The compilation lets a Rask.Data entity's generated model — which this generator cannot see — be
        // encoded from the entity rather than rejected as a type with no way to build it.
        var message = WireShape.Classify(type, allowFile: true, compilation: compilation, unwrapValues: true);
        if (message.Kind == WireKind.Unsupported)
        {
            return ContractModel.Failed(message.Reason!, message.DiagnosticId);
        }

        var returnsFile = resultType is not null && IsFileDownload(resultType);
        WireType? result = null;
        if (resultType is not null && !returnsFile)
        {
            result = WireShape.Classify(resultType, allowFile: false, compilation: compilation, unwrapValues: true);
            if (result.Kind == WireKind.Unsupported)
            {
                return ContractModel.Failed(
                    $"its result type '{resultType.ToDisplayString()}' {result.Reason}", result.DiagnosticId);
            }
        }

        // A password comes in with a call and goes nowhere else: a result or an event that holds one is refused.
        var outward = kind is RemoteKind.Event ? message : result;
        if (outward is { ContainsPassword: true })
        {
            var what = kind is RemoteKind.Event ? $"its event '{type.Name}'" : $"its result type '{resultType!.ToDisplayString()}'";
            return ContractModel.Failed($"{what} {WireShape.OutwardPasswordReason}", WireShape.SecretId);
        }

        return new ContractModel
        {
            Dropped = message.AllDropped.Concat(result?.AllDropped ?? []).Distinct(System.StringComparer.Ordinal).ToList(),
            Type = type,
            Kind = kind,
            Message = message,
            Result = result,
            ResultFqn = (returnsFile, resultType) switch
            {
                (true, _) => "global::Rask.Wire.FileDownload",
                (_, null) => "global::Rask.Cqrs.Unit",
                (_, { } answer) => GeneratedModelShape.DisplayName(answer, SymbolDisplayFormat.FullyQualifiedFormat, compilation),
            },
            ReturnsFile = returnsFile,
            CarriesFiles = message.ContainsFile,
            WireName = type.ToDisplayString(),
        };
    }

    // FileDownload lives in Rask.Wire, not Rask.Cqrs: it is a wire carrier. Matched by name and namespace
    // rather than by symbol identity so this generator keeps no reference to either package.
    private static bool IsFileDownload(ITypeSymbol type) =>
        type.Name is "FileDownload" && type.ContainingNamespace?.ToDisplayString() is WireNamespace;

    // The sentence a missing required member is refused with: the one a form's required field says (Rask.Rules, from the
    // app's catalog), else the value objects' own (Rask.Data, worded by the same catalog once the app wires it), else
    // the English both of them fall back to.
    private static string RequiredSentence(Compilation compilation)
    {
        if (compilation.GetTypeByMetadataName("Rask.Rules") is { DeclaredAccessibility: Accessibility.Public })
        {
            return "global::Rask.Rules.Required";
        }

        return compilation.GetTypeByMetadataName("Rask.Values.GeneratedValueRules") is { DeclaredAccessibility: Accessibility.Public }
            ? "global::Rask.Values.GeneratedValueRules.Required()[0]"
            : WireCodecEmitter.EnglishRequired;
    }

    private static string Build(List<ContractModel> contracts, string required)
    {
        var emitter = new WireCodecEmitter(checksValues: true, required);
        var registrations = new List<(string Field, string Declaration)>();

        foreach (var contract in contracts.OrderBy(c => c.WireName, System.StringComparer.Ordinal))
        {
            var messageId = emitter.Ensure(contract.Message);
            var resultId = contract.Result is null ? null : emitter.Ensure(contract.Result);

            var field = "C" + registrations.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
            registrations.Add((field, Registration(contract, field, messageId, resultId)));
        }

        var sb = new StringBuilder();
        sb.AppendLine("// <auto-generated />");
        sb.AppendLine("#nullable disable");
        sb.AppendLine();
        // Emitted ONLY when something actually carries a file. The adapter names Rask.Core, and most
        // compilations that reference a transport never send one - emitting it unconditionally would make
        // Rask.Core a hard requirement of remote CQRS for apps that have no use for it.
        if (contracts.Any(c => c.CarriesFiles))
        {
            AppendUploadedFileAdapter(sb);
        }

        sb.AppendLine("internal static class __RaskCqrsCodecs");
        sb.AppendLine("{");
        sb.AppendLine("    // Results never carry files, so their codecs are handed a list that can be shared and");
        sb.AppendLine("    // never written to.");
        sb.AppendLine("    private static readonly global::Rask.Wire.RemoteFile[] NoFiles = new global::Rask.Wire.RemoteFile[0];");
        sb.AppendLine();
        sb.Append(emitter.Methods);

        sb.AppendLine("    // Every field a client sent that its value object refused, in one answer the server endpoint turns into a 422.");
        sb.AppendLine($"    private static global::System.Exception Refused({Refusals} refusals) =>");
        sb.AppendLine("        refusals.Refusal();");
        sb.AppendLine();
        AppendServiceLookups(sb);

        foreach (var (_, declaration) in registrations)
        {
            sb.Append(declaration);
        }

        sb.AppendLine("    [global::System.Runtime.CompilerServices.ModuleInitializer]");
        sb.AppendLine("    internal static void Initialize()");
        sb.AppendLine("    {");
        sb.AppendLine("        global::Rask.Cqrs.RemoteContractRegistry.Replace(");
        sb.AppendLine("            typeof(__RaskCqrsCodecs),");
        sb.AppendLine("            new global::Rask.Cqrs.RemoteContract[]");
        sb.AppendLine("            {");
        foreach (var (field, _) in registrations)
        {
            sb.AppendLine($"                {field},");
        }

        sb.AppendLine("            });");
        sb.AppendLine("    }");
        sb.AppendLine("}");
        return sb.ToString();
    }

    private static string Registration(ContractModel contract, string field, string messageId, string? resultId)
    {
        var entry = new StringBuilder();
        entry.AppendLine($"    private static readonly global::Rask.Cqrs.RemoteContract {field} =");
        entry.AppendLine("        new global::Rask.Cqrs.RemoteContract");
        entry.AppendLine("        {");
        entry.AppendLine($"            MessageType = typeof({contract.Message.Fqn}),");
        entry.AppendLine($"            Name = \"{contract.WireName}\",");
        entry.AppendLine($"            Kind = global::Rask.Cqrs.RemoteMessageKind.{contract.Kind},");
        entry.AppendLine($"            ResultType = typeof({contract.ResultFqn}),");
        entry.AppendLine(
            $"            WriteMessage = static (writer, message, files) => W{messageId}(writer, "
            + $"({contract.Message.Fqn})message, files),");
        // A message is read by whoever it was sent to: the server, from a client it cannot trust, so its value objects
        // are checked and every refusal answered at once. An event the server pushes to a browser is loaded instead,
        // as a result is: what the server holds is read as it holds it.
        entry.AppendLine($"            ReadMessage = static (ref {Reader} reader, {FileListRead} files) =>");
        entry.AppendLine("            {");
        entry.AppendLine($"                var __refusals = new {Refusals}();");
        entry.AppendLine($"                var __message = R{messageId}(ref reader, files, \"{contract.WireName}\", __refusals);");
        entry.AppendLine("                return __refusals.Count == 0 ? __message : throw Refused(__refusals);");
        entry.AppendLine("            },");
        if (contract.Kind == RemoteKind.Event)
        {
            entry.AppendLine(
                $"            LoadMessage = static (ref {Reader} reader) => "
                + $"R{messageId}(ref reader, NoFiles, \"{contract.WireName}\", null),");
        }

        if (resultId is not null)
        {
            entry.AppendLine(
                $"            WriteResult = static (writer, result) => W{resultId}(writer, "
                + $"({contract.Result!.Fqn})result, NoFiles),");
            entry.AppendLine(
                $"            ReadResult = static (ref {Reader} reader) => "
                + $"R{resultId}(ref reader, NoFiles, \"result\", null),");
        }

        AppendAuthorization(entry, contract);

        entry.AppendLine($"            CarriesFiles = {(contract.CarriesFiles ? "true" : "false")},");
        entry.AppendLine($"            ReturnsFile = {(contract.ReturnsFile ? "true" : "false")},");
        AppendInvokers(entry, contract, field);

        entry.AppendLine("        };");
        entry.AppendLine();
        return entry.ToString();
    }

    private static void AppendAuthorization(StringBuilder entry, ContractModel contract)
    {
        if (contract.Policies.Count > 0)
        {
            entry.AppendLine($"            Policies = {Literals(contract.Policies)},");
        }

        if (contract.RoleSets.Count > 0)
        {
            entry.AppendLine($"            RoleSets = {Literals(contract.RoleSets)},");
        }

        if (contract.AllowAnonymous)
        {
            entry.AppendLine("            AllowAnonymous = true,");
        }

        if (contract.RequiresAuthentication)
        {
            entry.AppendLine("            RequiresAuthentication = true,");
        }
    }

    private static void AppendInvokers(StringBuilder entry, ContractModel contract, string field)
    {
        // The server's mirror of the invoker below: it runs the message against its local handler and
        // boxes the result, so an endpoint holding the message only as `object` can serialize what
        // comes back. Cast to the message interface rather than the concrete type — a type that
        // implements both ICommand and ICommand<T> would otherwise make the call ambiguous.
        var local = contract.Kind switch
        {
            RemoteKind.Query =>
                $"(object)await Dispatcher(provider).Query((global::Rask.Cqrs.IQuery<{contract.ResultFqn}>)message, cancellationToken)",
            RemoteKind.ResultCommand =>
                $"(object)await Dispatcher(provider).Send((global::Rask.Cqrs.ICommand<{contract.ResultFqn}>)message, cancellationToken)",
            RemoteKind.VoidCommand =>
                "await Dispatcher(provider).Send((global::Rask.Cqrs.ICommand)message, cancellationToken); return null",
            _ =>
                $"await Dispatcher(provider).Publish(({contract.Message.Fqn})message, cancellationToken); return null",
        };

        // Emitted only where a handler actually exists, so the endpoint can tell "I cannot serve this"
        // from "I can" without asking the registry - and answer 404 rather than letting the dispatcher
        // throw its no-handler exception into a 500.
        if (contract.HasLocalHandler)
        {
            entry.AppendLine(
                "            LocalInvoker = static async (provider, message, cancellationToken) => "
                + $"{{ {(contract.Kind is RemoteKind.VoidCommand or RemoteKind.Event ? local : "return " + local)}; }},");
        }

        // A request's invoker is emitted closed over the concrete result type, which is what lets a
        // client hand back a real Task<TResult> without MakeGenericType. Events need none:
        // IRemoteDispatch.PublishAsync is not generic, so a transport calls it directly.
        if (contract.Kind is not RemoteKind.Event)
        {
            var send = contract.Kind == RemoteKind.VoidCommand
                ? $"Remote(provider).Send({field}, message, cancellationToken)"
                : $"Remote(provider).Send<{contract.ResultFqn}>({field}, message, cancellationToken)";
            entry.AppendLine(
                $"            Invoker = static (provider, message, cancellationToken) => {send},");
        }
    }

    // The adapter that lets a MESSAGE speak in IRaskFile while the wire speaks in RemoteFile. It is
    // emitted into the consumer's compilation deliberately: that is the only assembly that sees both
    // Rask.Core and Rask.Cqrs, so putting it here keeps the mediator standalone and keeps the server
    // transport free of a Rask.Core reference. A handler therefore receives exactly what a component
    // would hand it in-process - the same type, on every host.
    private static void AppendUploadedFileAdapter(StringBuilder sb)
    {
        sb.AppendLine(
            "internal sealed class __RaskCqrsUploadedFile : global::Rask.Core.Forms.IRaskFile");
        sb.AppendLine("{");
        sb.AppendLine("    private readonly global::Rask.Wire.RemoteFile _wire;");
        sb.AppendLine();
        sb.AppendLine("    public __RaskCqrsUploadedFile(global::Rask.Wire.RemoteFile wire) { _wire = wire; }");
        sb.AppendLine();
        sb.AppendLine("    public string Name => _wire.Name;");
        sb.AppendLine();
        sb.AppendLine("    public long Size => _wire.Size;");
        sb.AppendLine();
        sb.AppendLine("    public string ContentType => _wire.ContentType;");
        sb.AppendLine();
        sb.AppendLine(
            "    public global::System.DateTimeOffset LastModified => "
            + "_wire.LastModified ?? global::System.DateTimeOffset.UnixEpoch;");
        sb.AppendLine();
        sb.AppendLine("    // The ceiling is honoured exactly as a browser-backed IRaskFile honours it, so a");
        sb.AppendLine("    // handler written against one behaves the same against the other. Size is unknown");
        sb.AppendLine("    // (-1) for a stream whose length the sender never declared, and an unknown size");
        sb.AppendLine("    // cannot be checked against a ceiling - the transport's own cap bounds it instead.");
        sb.AppendLine(
            "    public global::System.IO.Stream OpenReadStream("
            + "long maxAllowedSize = 512 * 1024, "
            + "global::System.Threading.CancellationToken cancellationToken = default)");
        sb.AppendLine("    {");
        sb.AppendLine("        if (_wire.Size >= 0 && _wire.Size > maxAllowedSize)");
        sb.AppendLine("        {");
        sb.AppendLine(
            "            throw new global::System.IO.IOException($\"File '{_wire.Name}' is {_wire.Size} bytes, "
            + "exceeds maxAllowedSize of {maxAllowedSize}.\");");
        sb.AppendLine("        }");
        sb.AppendLine();
        sb.AppendLine("        return _wire.OpenReadStream(cancellationToken);");
        sb.AppendLine("    }");
        sb.AppendLine("}");
        sb.AppendLine();
    }

    private static void AppendServiceLookups(StringBuilder sb)
    {
        sb.AppendLine("    private static global::Rask.Cqrs.IDispatcher Dispatcher(global::System.IServiceProvider provider) =>");
        sb.AppendLine("        provider.GetService(typeof(global::Rask.Cqrs.IDispatcher)) as global::Rask.Cqrs.IDispatcher");
        sb.AppendLine("        ?? throw new global::System.InvalidOperationException(");
        sb.AppendLine("            \"Rask.Cqrs is not registered in this scope. Call AddRaskCqrs() during startup.\");");
        sb.AppendLine();
        sb.AppendLine("    // Resolved per dispatch rather than captured: a transport can be a scoped service,");
        sb.AppendLine("    // and a contract is a static that outlives every scope.");
        sb.AppendLine("    private static global::Rask.Cqrs.IRemoteDispatch Remote(global::System.IServiceProvider provider) =>");
        sb.AppendLine("        provider.GetService(typeof(global::Rask.Cqrs.IRemoteDispatch)) as global::Rask.Cqrs.IRemoteDispatch");
        sb.AppendLine("        ?? throw new global::System.InvalidOperationException(");
        sb.AppendLine("            \"This message has no handler in this process and no transport to send it through. \"");
        sb.AppendLine("            + \"Register a transport (IRemoteDispatch), or give the message a handler here.\");");
        sb.AppendLine();
    }

    private const string Reader = "global::System.Text.Json.Utf8JsonReader";
    private const string Refusals = "global::Rask.Wire.WireRefusals";
    private const string FileListRead = "global::System.Collections.Generic.IReadOnlyList<global::Rask.Wire.RemoteFile>";

    private enum RemoteKind
    {
        Query,
        VoidCommand,
        ResultCommand,
        Event,
    }

    private sealed class ContractModel
    {
        public INamedTypeSymbol Type { get; set; } = null!;

        public RemoteKind Kind { get; set; }

        public WireType Message { get; set; } = null!;

        public WireType? Result { get; set; }

        public string ResultFqn { get; set; } = string.Empty;

        public string WireName { get; set; } = string.Empty;

        public bool CarriesFiles { get; set; }

        public bool ReturnsFile { get; set; }

        public List<string> Policies { get; set; } = new();

        public List<string> RoleSets { get; set; } = new();

        public bool AllowAnonymous { get; set; }

        public bool RequiresAuthentication { get; set; }

        public bool HasLocalHandler { get; set; }

        public string? Problem { get; set; }

        public string? ProblemId { get; set; }

        public List<string> Dropped { get; set; } = [];

        public static ContractModel Failed(string problem, string? id = null) => new() { Problem = problem, ProblemId = id };
    }
}
