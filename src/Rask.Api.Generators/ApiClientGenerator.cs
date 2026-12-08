using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Rask.Generators.Shared;

namespace Rask.Api.Generators;

/// <summary>
///     Emits a typed client per API controller, so a call site carries no URL string.
/// </summary>
/// <remarks>
///     <para>
///         The server declaration is the source of truth: an ordinary <c>[ApiController]</c> is read for
///         its routes, verbs, parameters and response types, and the client is generated from that. There
///         is no second declaration to keep in step, which is the whole point — a route renamed on the
///         server breaks the call site at compile time instead of at 404 time.
///     </para>
///     <para>
///         Reflection-free throughout: the JSON codecs come from <see cref="WireCodecEmitter" />, the same
///         one Rask.Cqrs' wire uses, so a shape means the same thing on either.
///     </para>
/// </remarks>
[Generator(LanguageNames.CSharp)]
public sealed class ApiClientGenerator : IIncrementalGenerator
{
    internal const string BakedProperty = "build_property.RaskApiClientBaked";

    private const string MvcNamespace = "Microsoft.AspNetCore.Mvc";

    internal static readonly DiagnosticDescriptor NoWireEncoding = new(
        "RASK067",
        "Endpoint shape has no wire encoding",
        "Endpoint '{0}' cannot be called from a generated client: {1}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "A parameter or response type of this endpoint cannot be encoded on the wire, so no "
                     + "typed client method can call it. The message names the offending shape and says what "
                     + "is wrong with it, walking the type the same way — and in the same vocabulary — as "
                     + "RASK053 does for a CQRS message.",
        helpLinkUri: DiagnosticHelp.Link("RASK067"));

    private static readonly DiagnosticDescriptor EndpointSkipped = new(
        "RASK068",
        "Endpoint has no generated client method",
        "Endpoint '{0}' gets no typed client method: {1}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "The endpoint works over plain HTTP; it simply gets no typed caller, because something "
                     + "about it cannot be expressed as a method signature — a catch-all route segment that "
                     + "no single parameter can fill, a route token no parameter supplies, or a second "
                     + "request body where a request has one. This is a warning rather than an error because "
                     + "one unusual endpoint should not break a build, and it is reported rather than skipped "
                     + "silently because a method simply missing from the client reads as a broken generator.",
        helpLinkUri: DiagnosticHelp.Link("RASK068"));

    private static readonly DiagnosticDescriptor DuplicateClientMethod = new(
        "RASK069",
        "Two endpoints claim one client method",
        "Endpoints '{0}' and '{1}' both generate '{2}'. Rename one action, or give one an explicit name.",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Two actions on the same controller produce the same client method name — an overload "
                     + "the generator cannot tell apart, and a CS0111 inside generated code if it were "
                     + "emitted. The client method takes the action's own name, so naming the actions for "
                     + "what they do fixes the client and usually reads better on the server too.",
        helpLinkUri: DiagnosticHelp.Link("RASK069"));

    private static readonly DiagnosticDescriptor OneOfSeveralRoutes = new(
        "RASK125",
        "Action's client calls the first of its routes",
        "Endpoint '{0}' answers several [Route]s; its client method calls the first, '{1}', and not {2}",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A verb attribute with no template of its own takes the action's [Route], and ASP.NET serves the "
                     + "action at every [Route] it carries. A client method calls one URL, so it calls the first one "
                     + "declared; the others still work over plain HTTP. Give the verb attribute the template you want "
                     + "the client to call, or keep one [Route] on the action.",
        helpLinkUri: DiagnosticHelp.Link("RASK125"));

    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        // The bake flag is read through its own provider so it stays out of the compilation cache key,
        // the same shape CqrsCodecGenerator uses for RaskCqrsCodec.
        var baked = context.AnalyzerConfigOptionsProvider.Select((options, _) =>
            options.GlobalOptions.TryGetValue(BakedProperty, out var value)
            && value.Equals("true", StringComparison.OrdinalIgnoreCase));

        // Where a minimal API's client lands: the project's root namespace, as RoutesGenerator's Routes class does —
        // the assembly name only stands in, made a namespace (`my-app` is not one).
        var rootNamespace = context.AnalyzerConfigOptionsProvider.Select(static (options, _) =>
            options.GlobalOptions.TryGetValue("build_property.RootNamespace", out var root) && !string.IsNullOrWhiteSpace(root)
                ? root.Trim()
                : null);

        // Every class with a base list, not only the ones carrying [ApiController] themselves: the attribute is
        // inherited, so a controller deriving from an [ApiController] base — or in an assembly marked
        // [assembly: ApiController] — is one too, and ASP.NET serves it (IsApiController below decides).
        //
        // Each controller is described INSIDE its transform, into values (ApiEndpoint, ApiDiagnostic): no symbol,
        // location or compilation crosses into the pipeline, so an edit elsewhere re-describes nothing and the
        // output step is served from the cache. The transform's own compilation is what lets a Rask.Data entity's
        // generated model, invisible to this generator, be encoded from the entity (GeneratedModelShape).
        var controllers = context.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => node is ClassDeclarationSyntax { BaseList.Types.Count: > 0 },
                static (ctx, ct) => DescribeController(ctx, ct))
            .Where(static model => model is not null)
            .Select(static (model, _) => model!)
            .WithTrackingName(ControllersStep)
            .Collect();

        var apis = ApiClassesOf(context);

        // The assembly name only, not the compilation: it stands in for the root namespace.
        var assemblyName = context.CompilationProvider.Select(static (c, _) => c.AssemblyName ?? string.Empty);

        context.RegisterSourceOutput(
            controllers.Combine(apis).Combine(assemblyName).Combine(baked).Combine(rootNamespace),
            static (spc, input) =>
            {
                var ((((described, declared), assembly), isBaked), root) = input;

                // The browser companion compiles the client that was baked out of the server assembly.
                // If this generator also emitted one there, every client type would be declared twice
                // (CS0101).
                if (isBaked)
                {
                    return;
                }

                Emit(spc, described, declared, assembly, root);
            });
    }

    // Every Api class: a class with a base list deriving from Rask.Api.Api, described into values inside the transform
    // for the same reason a controller is.
    private static IncrementalValueProvider<ImmutableArray<ApiClassModel>> ApiClassesOf(
        IncrementalGeneratorInitializationContext context) =>
        context.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => node is ClassDeclarationSyntax { BaseList.Types.Count: > 0 },
                static (ctx, ct) => ctx.SemanticModel.GetDeclaredSymbol(ctx.Node, ct) is INamedTypeSymbol type
                    ? ApiClasses.Describe(type, ctx.SemanticModel.Compilation, ct)
                    : null)
            .Where(static model => model is not null)
            .Select(static (model, _) => model!)
            .WithTrackingName(ApisStep)
            .Collect();

    // `/api/things/{id}` → `/api/things/{}`: two routes differing only in a token's name are one address.
    private static string WithoutTokenNames(string route)
    {
        var text = new System.Text.StringBuilder(route.Length);
        var inToken = false;
        foreach (var c in route)
        {
            if (c == '{')
            {
                inToken = true;
                text.Append(c);
            }
            else if (c == '}')
            {
                inToken = false;
                text.Append(c);
            }
            else if (!inToken)
            {
                text.Append(c);
            }
        }

        return text.ToString();
    }

    internal const string ControllersStep = "RaskApiControllers";

    internal const string ApisStep = "RaskApiClasses";

    /// <summary>What one controller declaration contributes: its endpoints and what describing them reported.</summary>
    private sealed record ControllerModel(string Key, EquatableArray<ApiEndpoint> Endpoints, EquatableArray<ApiDiagnostic> Diagnostics);

    private static ControllerModel? DescribeController(GeneratorSyntaxContext ctx, System.Threading.CancellationToken ct)
    {
        if (ctx.SemanticModel.GetDeclaredSymbol(ctx.Node, ct) is not INamedTypeSymbol type || !IsApiController(type))
        {
            return null;
        }

        var report = new ApiReport();
        var endpoints = Describe(report, type, ctx.SemanticModel.Compilation).ToList();
        return new ControllerModel(
            type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            new EquatableArray<ApiEndpoint>(endpoints),
            report.Diagnostics);
    }

    private static void Emit(
        SourceProductionContext spc,
        ImmutableArray<ControllerModel> controllers,
        ImmutableArray<ApiClassModel> declared,
        string assembly,
        string? rootNamespace)
    {
        var assemblyName = rootNamespace
                           ?? (CSharpNames.Namespace(assembly) is { Length: > 0 } fromAssembly
                               ? fromAssembly
                               : "RaskGeneratedClients");
        var endpoints = new List<ApiEndpoint>();

        // A partial controller is reached once per declaration with a base list, and describes the same each time.
        var described = new HashSet<string>(StringComparer.Ordinal);
        foreach (var controller in controllers)
        {
            if (!described.Add(controller.Key))
            {
                continue;
            }

            Report(spc, controller.Diagnostics);
            endpoints.AddRange(controller.Endpoints);
        }

        var apis = Apis(spc, declared);
        if (apis.Count > 0)
        {
            spc.AddSource("__RaskApis.g.cs", ApiServerEmitter.Emit(apis, OpenApiEmitter.Emit(apis, assemblyName)));
            endpoints.AddRange(apis.Select(api => ClientOf(api, assemblyName)));
        }

        if (endpoints.Count == 0)
        {
            return;
        }

        // A duplicate would otherwise be a confusing CS0111 inside generated code. Reported here, where
        // the message can name both actions.
        var seen = new Dictionary<string, ApiEndpoint>(StringComparer.Ordinal);
        var emitted = new List<ApiEndpoint>();

        foreach (var endpoint in endpoints)
        {
            var key = endpoint.ClientNamespace + "." + endpoint.ClientName + "." + endpoint.MethodName;

            if (seen.TryGetValue(key, out var existing))
            {
                spc.ReportDiagnostic(Diagnostic.Create(
                    DuplicateClientMethod, Location.None, existing.DeclaredBy, endpoint.DeclaredBy, key));
                continue;
            }

            seen.Add(key, endpoint);
            emitted.Add(endpoint);
        }

        spc.AddSource("__RaskApiClients.g.cs", Build(emitted));
    }

    // The valid Api classes, their diagnostics reported, and two answering one address reported (RASK283) rather
    // than emitted into an ambiguous match.
    private static List<ApiClassModel> Apis(SourceProductionContext spc, ImmutableArray<ApiClassModel> declared)
    {
        var apis = new List<ApiClassModel>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var addresses = new Dictionary<string, ApiClassModel>(StringComparer.OrdinalIgnoreCase);
        foreach (var api in declared)
        {
            // A partial class is reached once per declaration with a base list.
            if (!seen.Add(api.Key))
            {
                continue;
            }

            Report(spc, api.Diagnostics);
            if (!api.Valid)
            {
                continue;
            }

            var address = api.Verb + " " + WithoutTokenNames(RouteTemplate.Bareize(api.Route)).ToUpperInvariant();
            if (addresses.TryGetValue(address, out var first))
            {
                spc.ReportDiagnostic(Diagnostic.Create(
                    ApiClasses.SameAddress, api.At?.ToLocation() ?? Location.None, first.Name, api.Name, api.Verb, api.Route));
                continue;
            }

            addresses.Add(address, api);
            apis.Add(api);
        }

        return apis;
    }

    // An Api class's client method: named after the class, its properties as parameters in their order, on the app's
    // one ApiClient.
    private static ApiEndpoint ClientOf(ApiClassModel api, string clientNamespace) =>
        new(
            api.Verb,
            api.Route,
            "ApiClient",
            clientNamespace,
            api.Name,
            new EquatableArray<ApiParameter>(api.Inputs.Select(input => new ApiParameter(
                Identifiers.CamelCase(input.Property),
                input.WireName,
                input.Type,
                input.Binding,
                input.Fqn,
                input.Optional,
                "default"))),
            api.Result,
            api.ResultFqn,
            api.Name,
            QueryInBody: string.Equals(api.Operation, "Query", StringComparison.Ordinal),
            TextResult: api.AnswersText);

    private static void Report(SourceProductionContext spc, EquatableArray<ApiDiagnostic> diagnostics)
    {
        foreach (var diagnostic in diagnostics)
        {
            spc.ReportDiagnostic(diagnostic.ToDiagnostic());
        }
    }

    // A concrete ControllerBase that is an API controller: [ApiController] on it, on a base class (the attribute is
    // inherited), or on its assembly. An abstract base is never served, so it gets no client of its own.
    private static bool IsApiController(INamedTypeSymbol type)
    {
        if (type.IsAbstract || type.IsStatic || !DerivesFromControllerBase(type))
        {
            return false;
        }

        for (var current = type; current is not null; current = current.BaseType)
        {
            if (current.GetAttributes().Any(IsApiControllerAttribute))
            {
                return true;
            }
        }

        return type.ContainingAssembly.GetAttributes().Any(IsApiControllerAttribute);
    }

    private static bool IsApiControllerAttribute(AttributeData attribute) =>
        string.Equals(attribute.AttributeClass?.Name, "ApiControllerAttribute", StringComparison.Ordinal)
        && string.Equals(attribute.AttributeClass?.ContainingNamespace?.ToDisplayString(), MvcNamespace, StringComparison.Ordinal);

    private static bool DerivesFromControllerBase(INamedTypeSymbol type)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (string.Equals(current.Name, "ControllerBase", StringComparison.Ordinal) &&
                string.Equals(current.ContainingNamespace?.ToDisplayString(), MvcNamespace, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static IEnumerable<ApiEndpoint> Describe(
        ApiReport spc,
        INamedTypeSymbol controller,
        Compilation compilation)
    {
        var prefix = RouteTemplate.OfController(controller);
        var clientName = ClientNameOf(controller);
        var clientNamespace = controller.ContainingNamespace.IsGlobalNamespace
            ? "RaskGeneratedClients"
            : controller.ContainingNamespace.ToDisplayString();

        foreach (var member in Actions(controller))
        {
            if (member.MethodKind != MethodKind.Ordinary ||
                member.DeclaredAccessibility != Accessibility.Public ||
                member.IsStatic ||
                HasAttribute(member, "NonActionAttribute"))
            {
                continue;
            }

            if (RouteTemplate.RoutesChosenAmong(member) is { Count: > 1 } routes)
            {
                spc.Add(
                    OneOfSeveralRoutes,
                    At(member),
                    controller.Name + "." + member.Name,
                    routes[0],
                    string.Join(", ", routes.Skip(1).Select(static r => "'" + r + "'")));
            }

            foreach (var (verb, template) in RouteTemplate.OfAction(member))
            {
                var endpoint = Build(
                    spc, controller, member, prefix, template, verb, clientName, clientNamespace, compilation);

                if (endpoint is not null)
                {
                    yield return endpoint;
                }
            }
        }
    }

    // The controller's own public methods and the ones it inherits from base controllers, as ASP.NET serves them:
    // an override or a `new` method stands for the base's, and ControllerBase's own members are no actions.
    private static IEnumerable<IMethodSymbol> Actions(INamedTypeSymbol controller)
    {
        var hidden = new HashSet<string>(StringComparer.Ordinal);
        for (var current = controller; current is not null && !IsFrameworkController(current); current = current.BaseType)
        {
            foreach (var method in current.GetMembers().OfType<IMethodSymbol>())
            {
                var signature = method.Name + "(" + string.Join(",", method.Parameters.Select(static p => p.Type.ToDisplayString())) + ")";
                if (hidden.Add(signature))
                {
                    yield return method;
                }
            }
        }
    }

    private static bool IsFrameworkController(INamedTypeSymbol type) =>
        type.Name is "ControllerBase" or "Controller"
        && string.Equals(type.ContainingNamespace?.ToDisplayString(), MvcNamespace, StringComparison.Ordinal);

    private static ApiEndpoint? Build(
        ApiReport spc,
        INamedTypeSymbol controller,
        IMethodSymbol action,
        string prefix,
        string template,
        string verb,
        string clientName,
        string clientNamespace,
        Compilation compilation)
    {
        var declaredBy = controller.Name + "." + action.Name;
        var route = RouteTemplate.Combine(prefix, template, controller, action);

        return Compose(
            spc, action, route, verb, clientName, clientNamespace, action.Name, declaredBy, At(action), compilation);
    }

    private static string Build(IReadOnlyList<ApiEndpoint> endpoints) =>
        ClientEmitter.Emit(endpoints);

    /// <summary>
    ///     Turns a handler and a resolved route into a client method, or reports why it cannot.
    /// </summary>
    /// <remarks>
    ///     Shared by both front doors on purpose. A controller action and a minimal API lambda bind their
    ///     parameters by nearly the same rules, and two copies of that logic would drift — with the drift
    ///     showing up as a wrong URL rather than as a build error.
    /// </remarks>
    private static ApiEndpoint? Compose(
        ApiReport spc,
        IMethodSymbol action,
        string route,
        string verb,
        string clientName,
        string clientNamespace,
        string methodName,
        string declaredBy,
        Location site,
        Compilation compilation)
    {
        if (route.Contains("{*"))
        {
            spc.Add(
                EndpointSkipped, site, declaredBy,
                "its route has a catch-all segment, which a typed client cannot fill from a parameter — name the segments, or call it by hand");
            return null;
        }

        if (RouteTemplate.UnresolvedToken(route) is { } unresolved)
        {
            spc.Add(
                EndpointSkipped, site, declaredBy,
                $"its route contains '{unresolved}', which this generator does not substitute. The client "
                + "would call a URL with that text in it and 404. Write the segment literally");
            return null;
        }

        var tokens = RouteTemplate.Tokens(route);

        if (!TryResult(spc, action, declaredBy, compilation, out var resultType, out var resultFqn))
        {
            return null;
        }

        if (!TryParameters(spc, action, tokens, site, declaredBy, compilation, out var parameters))
        {
            return null;
        }

        // A route token no parameter fills would be substituted with nothing, producing a URL that
        // silently addresses the wrong resource.
        var unfilled = tokens.FirstOrDefault(token => !parameters.Any(p => p.Binding == ApiBinding.Route &&
            string.Equals(p.WireName, token, StringComparison.OrdinalIgnoreCase)));
        if (unfilled is not null)
        {
            spc.Add(
                EndpointSkipped, site, declaredBy,
                $"its route names '{{{unfilled}}}' but no parameter supplies it — add a parameter named '{unfilled}'");
            return null;
        }

        return new ApiEndpoint(
            verb, route, clientName, clientNamespace, methodName, new EquatableArray<ApiParameter>(parameters), resultType, resultFqn, declaredBy);
    }

    // The client method's parameters, in the action's own order — or false, with the reason reported.
    private static bool TryParameters(
        ApiReport spc,
        IMethodSymbol action,
        IReadOnlyList<string> tokens,
        Location site,
        string declaredBy,
        Compilation compilation,
        out List<ApiParameter> parameters)
    {
        parameters = new List<ApiParameter>();
        var bodySeen = false;

        foreach (var parameter in action.Parameters.Where(p => !IsInfrastructure(p)))
        {
            var shape = WireShape.Classify(parameter.Type, allowFile: false, compilation: compilation);

            if (shape.Kind == WireKind.Unsupported)
            {
                // An interface, an abstract type or an open generic is exactly the shape of an injected
                // service, so an unattributed one is skipped rather than reported: [FromServices] is
                // optional on a controller action, and demanding it would reject correct code.
                if (BindingAttribute(parameter) is null)
                {
                    continue;
                }

                spc.Add(
                    NoWireEncoding, At(parameter), declaredBy,
                    $"parameter '{parameter.Name}' {shape.Reason}");
                return false;
            }

            var binding = BindingOf(parameter, shape, tokens, ref bodySeen);

            if (binding is null)
            {
                spc.Add(
                    EndpointSkipped, site, declaredBy,
                    $"parameter '{parameter.Name}' would be a second request body, and a request has one — combine the bodies into one type");
                return false;
            }

            if (Unsendable(parameter, binding.Value, shape) is { } reason)
            {
                spc.Add(EndpointSkipped, site, declaredBy, reason);
                return false;
            }

            parameters.Add(new ApiParameter(
                parameter.Name,
                WireNameOf(parameter),
                shape,
                binding.Value,
                GeneratedModelShape.DisplayName(parameter.Type, Fqn, compilation),
                parameter.HasExplicitDefaultValue,
                DefaultLiteral(parameter)));
        }

        return true;
    }

    // Why a client cannot send this parameter where it binds, or null when it can. Refused HERE, where it can be
    // reported: the emitter throwing fails the whole generator with CS8785 and leaves the compilation with no clients
    // at all. One unsupported parameter must cost one endpoint, not all of them.
    private static string? Unsendable(IParameterSymbol parameter, ApiBinding binding, WireType shape)
    {
        // The emitter has no way to attach a header to the request.
        if (binding == ApiBinding.Header)
        {
            return $"parameter '{parameter.Name}' binds from a request header, which a generated client "
                   + "cannot send. Pass it as a route or query value, or set it for every call with "
                   + "ApiClientOptions.ConfigureRequest";
        }

        // [FromQuery] on a record binds its PROPERTIES from the query in ASP.NET; the client has one value per key
        // and would send the record's ToString() under the parameter's name, which binds nothing.
        if (binding == ApiBinding.Query && !IsSimple(shape))
        {
            return $"parameter '{parameter.Name}' binds a complex type from the query string, which a generated "
                   + "client cannot spell out. Take its members as separate [FromQuery] parameters, or send it as the body";
        }

        return null;
    }

    private static bool TryResult(
        ApiReport spc,
        IMethodSymbol action,
        string declaredBy,
        Compilation compilation,
        out WireType? shape,
        out string? fqn)
    {
        shape = null;
        fqn = null;

        var returned = Unwrap(action.ReturnType);

        // void / Task: the endpoint answers nothing, and the client method returns Task.
        if (returned is null)
        {
            return true;
        }

        // TypedResults — Ok<T>, Results<Ok<T>, NotFound>, NoContent — carry the response type in the
        // signature, which is the whole reason they exist. Reading them is what keeps the idiomatic
        // minimal API style from being reported as untyped.
        if (TryTypedResult(returned, out var body))
        {
            if (body is null)
            {
                return true;
            }

            returned = body;
        }
        else if (IsUntypedResult(returned))
        {
            var declared = ProducesResponseType(action);

            if (declared is null)
            {
                spc.Add(
                    EndpointSkipped, At(action), declaredBy,
                    $"it returns '{returned.ToDisplayString()}', so its response type is not known at compile time — "
                    + "return T, Task<T> or ActionResult<T>, or declare [ProducesResponseType(typeof(T), 200)]");
                return false;
            }

            returned = declared;
        }

        var classified = WireShape.Classify(returned, allowFile: false, compilation: compilation);

        if (classified.Kind == WireKind.Unsupported)
        {
            spc.Add(
                NoWireEncoding, At(action), declaredBy,
                $"its response type '{returned.ToDisplayString()}' {classified.Reason}");
            return false;
        }

        shape = classified;
        fqn = GeneratedModelShape.DisplayName(returned, Fqn, compilation);
        return true;
    }

    // Task<T> / ValueTask<T> / ActionResult<T> peel away in any combination; null means "answers nothing".
    private static ITypeSymbol? Unwrap(ITypeSymbol type)
    {
        while (true)
        {
            if (type.SpecialType == SpecialType.System_Void)
            {
                return null;
            }

            if (type is not INamedTypeSymbol named)
            {
                return type;
            }

            if (named.TypeArguments.Length == 0)
            {
                return named.Name is "Task" or "ValueTask" ? null : named;
            }

            if (named.Name is "Task" or "ValueTask" or "ActionResult")
            {
                type = named.TypeArguments[0];
                continue;
            }

            return named;
        }
    }

    /// <summary>
    ///     Reads a <c>Microsoft.AspNetCore.Http.HttpResults</c> type: true when it is one, with
    ///     <paramref name="body" /> set to what it answers with, or null when it answers with nothing.
    /// </summary>
    /// <remarks>
    ///     <c>Results&lt;Ok&lt;Post&gt;, NotFound&gt;</c> is the shape an author reaches for when they
    ///     want both a typed body and a real 404, so the first alternative carrying a body wins and the
    ///     empty ones are ignored. Without this, the entire <c>TypedResults</c> style — the one Microsoft
    ///     recommends for minimal APIs — would report as having no statically known response type.
    /// </remarks>
    private static bool TryTypedResult(ITypeSymbol type, out ITypeSymbol? body)
    {
        body = null;

        if (!string.Equals(type.ContainingNamespace?.ToDisplayString(), "Microsoft.AspNetCore.Http.HttpResults", StringComparison.Ordinal) ||
            type is not INamedTypeSymbol named)
        {
            return false;
        }

        if (string.Equals(named.Name, "Results", StringComparison.Ordinal) && named.TypeArguments.Length > 0)
        {
            var recognised = false;

            foreach (var alternative in named.TypeArguments)
            {
                if (!TryTypedResult(alternative, out var candidate))
                {
                    continue;
                }

                recognised = true;

                if (candidate is not null && body is null)
                {
                    body = candidate;
                }
            }

            return recognised;
        }

        // The carriers that hold a value. Anything else in the namespace — NotFound, NoContent,
        // BadRequest, Unauthorized — is recognised as answering with nothing.
        if (named.TypeArguments.Length == 1 &&
            named.Name is "Ok" or "Created" or "CreatedAtRoute" or "Accepted" or "AcceptedAtRoute"
                or "JsonHttpResult" or "Conflict" or "BadRequest" or "NotFound" or "UnprocessableEntity")
        {
            body = named.TypeArguments[0];
        }

        return true;
    }

    private static bool IsUntypedResult(ITypeSymbol type) =>
        type.Name is "IActionResult" or "ActionResult" or "IResult"
        && type.ContainingNamespace?.ToDisplayString() is MvcNamespace or "Microsoft.AspNetCore.Http";

    private static ITypeSymbol? ProducesResponseType(IMethodSymbol action)
    {
        foreach (var attribute in action.GetAttributes())
        {
            if (!string.Equals(attribute.AttributeClass?.Name, "ProducesResponseTypeAttribute", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var argument in attribute.ConstructorArguments)
            {
                if (argument.Kind == TypedConstantKind.Type && argument.Value is ITypeSymbol type)
                {
                    return type;
                }
            }
        }

        return null;
    }

    // Everything ASP.NET fills in from the request context rather than from the caller. Matched by name
    // so this generator needs no reference to ASP.NET.
    private static bool IsInfrastructure(IParameterSymbol parameter)
    {
        if (HasAttribute(parameter, "FromServicesAttribute") ||
            HasAttribute(parameter, "FromKeyedServicesAttribute"))
        {
            return true;
        }

        return parameter.Type.Name switch
        {
            "HttpContext" or "HttpRequest" or "HttpResponse" or "CancellationToken" or "ClaimsPrincipal"
                or "IFormFile" or "IFormFileCollection" or "IFormCollection" or "Stream" or "PipeReader" => true,
            _ => false,
        };
    }

    private static ApiBinding? BindingOf(
        IParameterSymbol parameter,
        WireType shape,
        IReadOnlyList<string> tokens,
        ref bool bodySeen)
    {
        switch (BindingAttribute(parameter))
        {
            case "FromRouteAttribute":
                return ApiBinding.Route;
            case "FromQueryAttribute":
                return ApiBinding.Query;
            case "FromHeaderAttribute":
                return ApiBinding.Header;
            case "FromBodyAttribute" when bodySeen:
                return null;
            case "FromBodyAttribute":
                bodySeen = true;
                return ApiBinding.Body;
        }

        // The [ApiController] inference rules, in ASP.NET's own order: a name matching a route token
        // binds from the route, a simple type from the query, and the one complex type left is the body.
        if (tokens.Any(t => string.Equals(t, parameter.Name, StringComparison.OrdinalIgnoreCase)))
        {
            return ApiBinding.Route;
        }

        if (IsSimple(shape))
        {
            return ApiBinding.Query;
        }

        if (bodySeen)
        {
            return null;
        }

        bodySeen = true;
        return ApiBinding.Body;
    }

    private static bool IsSimple(WireType shape) => shape.Kind switch
    {
        WireKind.Scalar or WireKind.Enum => true,
        WireKind.Nullable => shape.Inner is null || IsSimple(shape.Inner),
        WireKind.Sequence => shape.Inner is not null && IsSimple(shape.Inner),
        _ => false,
    };

    private static string? BindingAttribute(IParameterSymbol parameter)
    {
        foreach (var attributeClass in parameter.GetAttributes().Select(attribute => attribute.AttributeClass))
        {
            var name = attributeClass?.Name;

            if (name is "FromRouteAttribute" or "FromQueryAttribute" or "FromBodyAttribute"
                or "FromHeaderAttribute" &&
                string.Equals(attributeClass?.ContainingNamespace?.ToDisplayString(), MvcNamespace, StringComparison.Ordinal))
            {
                return name;
            }
        }

        return null;
    }

    private static string WireNameOf(IParameterSymbol parameter)
    {
        foreach (var attribute in parameter.GetAttributes())
        {
            if (attribute.AttributeClass?.Name is not ("FromRouteAttribute" or "FromQueryAttribute"
                or "FromHeaderAttribute"))
            {
                continue;
            }

            foreach (var named in attribute.NamedArguments)
            {
                if (string.Equals(named.Key, "Name", StringComparison.Ordinal) && named.Value.Value is string name && name.Length > 0)
                {
                    return name;
                }
            }
        }

        return parameter.Name;
    }

    private static bool HasAttribute(ISymbol symbol, string attributeName) =>
        symbol.GetAttributes().Any(attribute =>
            string.Equals(attribute.AttributeClass?.Name, attributeName, StringComparison.Ordinal));

    // The action's own default, as a C# literal. Emitting `default` instead would make the client send a
    // zero or a null whenever the caller omits the argument, quietly replacing the server's default with
    // a different value that type-checks on both sides.
    private static string DefaultLiteral(IParameterSymbol parameter)
    {
        if (!parameter.HasExplicitDefaultValue)
        {
            return "default";
        }

        return parameter.ExplicitDefaultValue switch
        {
            null => "default",
            bool flag => flag ? "true" : "false",
            string text => Microsoft.CodeAnalysis.CSharp.SymbolDisplay.FormatLiteral(text, quote: true),
            char character => Microsoft.CodeAnalysis.CSharp.SymbolDisplay.FormatLiteral(character, quote: true),
            // Cast to the declared type so an enum member, a byte or a long keeps its type rather than
            // arriving as an int the compiler then refuses.
            var value => "(" + parameter.Type.ToDisplayString(Fqn) + ")("
                + Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) + ")",
        };
    }

    private static string ClientNameOf(INamedTypeSymbol controller) =>
        controller.Name.EndsWith("Controller", StringComparison.Ordinal) && controller.Name.Length > 10
            ? controller.Name.Substring(0, controller.Name.Length - "Controller".Length) + "Client"
            : controller.Name + "Client";

    private static Location At(ISymbol symbol) =>
        symbol.Locations.FirstOrDefault() ?? Microsoft.CodeAnalysis.Location.None;

    private static readonly SymbolDisplayFormat Fqn = SymbolDisplayFormat.FullyQualifiedFormat
        .WithMiscellaneousOptions(
            SymbolDisplayMiscellaneousOptions.UseSpecialTypes
            | SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);
}
