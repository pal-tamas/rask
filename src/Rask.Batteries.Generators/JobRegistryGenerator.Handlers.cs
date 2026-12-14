using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

// The job handlers: one JobRegistry.Handler<TJob, THandler>() per IJobHandler<TJob> (or <TJob, TResult>), in a
// per-assembly class whose RefreshAll() the hot-reload coordinator re-runs. One handler per job (RASK028); a handler the
// generated file cannot name or build is skipped with RASK029 — the same descriptors the request dispatch table reports.
public sealed partial class JobRegistryGenerator
{
    /// <summary>The class the handlers are registered from; <c>RaskHotReload.RefreshTargetTypeNames</c> names it.</summary>
    internal const string HandlersClass = "__RaskJobHandlers";

    private const string JobsNamespace = "Rask.Jobs";

    private static void RegisterHandlers(IncrementalGeneratorInitializationContext context)
    {
        var handlers = context.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => node is TypeDeclarationSyntax t && t.BaseList is { Types.Count: > 0 } &&
                                    !t.Modifiers.Any(static m => m.IsKind(SyntaxKind.AbstractKeyword)),
                static (ctx, ct) => FindHandlers(ctx, ct))
            .Where(static c => c is not null)
            .Select(static (c, _) => c!);

        context.RegisterSourceOutput(handlers.Collect(), static (spc, all) => EmitHandlers(spc, all));
    }

    private static HandlerCandidate? FindHandlers(GeneratorSyntaxContext ctx, CancellationToken ct)
    {
        if (ctx.Node is not TypeDeclarationSyntax declaration ||
            ctx.SemanticModel.GetDeclaredSymbol(declaration, ct) is not INamedTypeSymbol symbol ||
            symbol.IsAbstract || symbol.TypeKind != TypeKind.Class)
        {
            return null;
        }

        var compilation = ctx.SemanticModel.Compilation;

        // Rask.Jobs registers its own jobs itself: a class generated into it would collide, through InternalsVisibleTo, with
        // the one each of its friends generates (CS0436).
        if (compilation.GetTypeByMetadataName("Rask.Jobs.IJobHandler`1") is { } declared &&
            SymbolEqualityComparer.Default.Equals(declared.ContainingAssembly, compilation.Assembly))
        {
            return null;
        }

        var models = new List<JobHandlerModel>();
        foreach (var iface in symbol.AllInterfaces)
        {
            if (Model(symbol, iface, compilation) is { } model)
            {
                models.Add(model);
            }
        }

        return models.Count == 0
            ? null
            : new HandlerCandidate(
                new EquatableArray<JobHandlerModel>([.. models]),
                new EquatableArray<UnreadAuthorization>([.. CqrsDispatchGenerator.UnreadAuthorizationOf(symbol, ct)
                    .Select(static u => new UnreadAuthorization(u.Attribute, u.On, u.Why, SymbolLocation.From(u.Where)))]));
    }

    private static JobHandlerModel? Model(INamedTypeSymbol symbol, INamedTypeSymbol iface, Compilation compilation)
    {
        if (!string.Equals(iface.ContainingNamespace?.ToDisplayString(), JobsNamespace, StringComparison.Ordinal) ||
            iface.MetadataName is not ("IJobHandler`1" or "IJobHandler`2"))
        {
            return null;
        }

        var args = iface.TypeArguments;
        var registerability = CqrsDispatchGenerator.DescribeRegisterability(symbol, args);
        var authorization = CqrsDispatchGenerator.DeclaredAuthorization(symbol);
        return new JobHandlerModel(
            CqrsDispatchGenerator.Fqn(symbol, compilation),
            CqrsDispatchGenerator.Fqn(args[0], compilation),
            args.Length == 2 ? CqrsDispatchGenerator.Fqn(args[1], compilation) : null,
            registerability?.Problem,
            registerability?.Remedy,
            authorization is { } declared ? new EquatableArray<string>(declared.RoleSets) : null,
            authorization is { } asked ? new EquatableArray<string>(asked.Policies) : null,
            SymbolLocation.From(symbol));
    }

    private static void EmitHandlers(SourceProductionContext spc, IReadOnlyList<HandlerCandidate> candidates)
    {
        // RASK101 once per finding: a partial handler is a candidate per declaration.
        foreach (var unread in candidates.SelectMany(static c => c.Unread).Distinct())
        {
            spc.ReportDiagnostic(Diagnostic.Create(
                CqrsCodecGenerator.Rask101, unread.Location?.ToLocation(), unread.Attribute, unread.On, unread.Why));
        }

        // Deduped by (handler, job): a handler split across partial declarations that each carry a base list is visited once
        // per partial, and must not count as a second handler (RASK028) nor register twice.
        var models = candidates.SelectMany(static c => c.Handlers)
            .GroupBy(static m => (m.HandlerFqn, m.JobFqn))
            .Select(static g => g.First())
            .ToList();
        if (models.Count == 0)
        {
            return;
        }

        var registerable = new List<JobHandlerModel>();
        foreach (var model in models)
        {
            if (model.Problem is { } problem)
            {
                spc.ReportDiagnostic(Diagnostic.Create(
                    CqrsDispatchGenerator.Rask029, model.Location?.ToLocation(), model.HandlerFqn, problem, model.Remedy));
                continue;
            }

            registerable.Add(model);
        }

        var unique = new List<JobHandlerModel>();
        foreach (var group in registerable.GroupBy(static m => m.JobFqn, StringComparer.Ordinal).OrderBy(static g => g.Key, StringComparer.Ordinal))
        {
            var members = group.OrderBy(static m => m.HandlerFqn, StringComparer.Ordinal).ToList();
            if (members.Count > 1)
            {
                foreach (var member in members)
                {
                    spc.ReportDiagnostic(Diagnostic.Create(CqrsDispatchGenerator.Rask028, member.Location?.ToLocation(), member.JobFqn));
                }
            }

            unique.Add(members[0]);
        }

        if (unique.Count > 0)
        {
            spc.AddSource(HandlersClass + ".g.cs", SourceText.From(Handlers(unique), Encoding.UTF8));
        }
    }

    private static string Handlers(List<JobHandlerModel> handlers)
    {
        var sb = new StringBuilder();
        sb.AppendLine("// <auto-generated />");
        sb.AppendLine("#nullable enable");
        sb.AppendLine("#pragma warning disable CS0618");
        sb.AppendLine("namespace Rask.Jobs.Generated");
        sb.AppendLine("{");
        sb.Append("    internal static class ").AppendLine(HandlersClass);
        sb.AppendLine("    {");

        // Init() only bootstraps; RefreshAll() holds the registrations, so the hot-reload coordinator re-runs them after a
        // metadata update. Each handler's constructor is kept under the trimmer: its scope builds it.
        foreach (var handler in handlers)
        {
            sb.Append("        [global::System.Diagnostics.CodeAnalysis.DynamicDependency(")
                .Append("global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicConstructors, typeof(")
                .Append(handler.HandlerFqn).AppendLine("))]");
        }

        sb.AppendLine("        [global::System.Runtime.CompilerServices.ModuleInitializer]");
        sb.AppendLine("        internal static void Init() => RefreshAll();");
        sb.AppendLine();
        sb.AppendLine("        internal static void RefreshAll()");
        sb.AppendLine("        {");

        // Before the handlers, so a job is never on the board ahead of who may see it. Always, so a hot reload that deletes
        // the last [Authorize] takes it away.
        sb.Append("            global::Rask.Jobs.JobRegistry.ReplaceAuthorization(typeof(").Append(HandlersClass)
            .AppendLine("), new (global::System.Type, global::Rask.Cqrs.RequestAuthorization)[]");
        sb.AppendLine("            {");
        foreach (var handler in handlers.Where(static h => h.RoleSets is not null))
        {
            sb.Append("                (typeof(").Append(handler.JobFqn).Append("), new global::Rask.Cqrs.RequestAuthorization(")
                .Append(Literals(handler.RoleSets!.Value)).Append(", ").Append(Literals(handler.Policies!.Value)).AppendLine(")),");
        }

        sb.AppendLine("            });");
        sb.AppendLine();

        // One Replace keyed on this class, not a run of upserts: a deleted handler leaves the table.
        sb.Append("            global::Rask.Jobs.JobRegistry.Replace(typeof(").Append(HandlersClass)
            .AppendLine("), new global::Rask.Jobs.JobRegistration[]");
        sb.AppendLine("            {");
        foreach (var handler in handlers)
        {
            sb.Append("                global::Rask.Jobs.JobRegistry.Handler<").Append(handler.JobFqn).Append(", ");
            if (handler.ResultFqn is { } result)
            {
                sb.Append(result).Append(", ");
            }

            sb.Append(handler.HandlerFqn).AppendLine(">(),");
        }

        sb.AppendLine("            });");
        sb.AppendLine("        }");
        sb.AppendLine("    }");
        sb.AppendLine("}");
        return sb.ToString();
    }

    private static string Literals(EquatableArray<string> values) =>
        "new string[] { " + string.Join(", ", values.Select(static v => SymbolDisplay.FormatLiteral(v, quote: true))) + " }";

    private sealed record JobHandlerModel(
        string HandlerFqn,
        string JobFqn,
        string? ResultFqn,
        string? Problem,
        string? Remedy,
        EquatableArray<string>? RoleSets,
        EquatableArray<string>? Policies,
        SymbolLocation? Location);

    private sealed record UnreadAuthorization(string Attribute, string On, string Why, SymbolLocation? Location);

    private sealed record HandlerCandidate(EquatableArray<JobHandlerModel> Handlers, EquatableArray<UnreadAuthorization> Unread);
}
