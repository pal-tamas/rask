using System;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     <c>await Dispatcher.Publish(e)</c>, <c>IDispatcher events</c>, <c>services.AddRaskCqrs()</c> — a name Rask.Cqrs had,
///     which its events took into Rask.Core under a new one: <c>Events</c>, <c>IEvents</c>, <c>AddRaskEvents</c>.
/// </summary>
/// <remarks>
///     Matched by name once it binds to nothing, so a type or a member of the app's own of the same name is left alone. The
///     compiler's own error beside it (CS0103, CS0246, CS1061) is what the renamed-API quick-fix answers, Fix all included.
///     A <c>Dispatcher.Query</c> or <c>.Send</c> is <see cref="DispatchCallShape" />'s.
/// </remarks>
internal sealed class RenamedEventNameShape : IRetiredCqrsShape
{
    /// <summary>This shape's <see cref="IRetiredCqrsShape.Name" />.</summary>
    internal const string ShapeName = "RenamedEventName";

    // The old name and the one it has now, as the renamed-API quick-fix's table has them.
    private static readonly Dictionary<string, string> Renamed = new(StringComparer.Ordinal)
    {
        ["Dispatcher"] = "Events",
        ["IDispatcher"] = "IEvents",
        ["CqrsRegistry"] = "EventRegistry",
        ["CqrsOptions"] = "EventOptions",
        ["CqrsServiceCollectionExtensions"] = "RaskEventsServiceCollectionExtensions",
        ["AddRaskCqrs"] = "AddRaskEvents",
    };

    public string Name => ShapeName;

    /// <summary>The name <paramref name="old" /> has now, or null when it was not renamed.</summary>
    internal static string? NowOf(string old) => Renamed.TryGetValue(old, out var now) ? now : null;

    public SyntaxKind Kind => SyntaxKind.IdentifierName;

    public (Location Location, string Message)? Match(SyntaxNodeAnalysisContext context)
    {
        var name = (IdentifierNameSyntax)context.Node;
        var old = name.Identifier.ValueText;
        if (!Renamed.TryGetValue(old, out var now) ||
            IsRetiredDispatch(name) ||
            UnderCqrs(name) ||
            !Unbound(context.SemanticModel, name, context.CancellationToken))
        {
            return null;
        }

        return (name.GetLocation(),
            $"'{old}' is '{now}' now: Rask.Cqrs is retired and its events are Rask's own — write {Example(old, now)}");
    }

    // `Dispatcher.Query(…)` and `Dispatcher.Send(…)`: the call itself is retired, and DispatchCallShape says so.
    private static bool IsRetiredDispatch(IdentifierNameSyntax name) =>
        name.Parent is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Query" or "Send" } access &&
        access.Expression == name;

    // `Rask.Cqrs.IDispatcher`: CqrsNamespaceShape names the whole new name there.
    private static bool UnderCqrs(IdentifierNameSyntax name)
    {
        var left = name.Parent switch
        {
            QualifiedNameSyntax qualified when qualified.Right == name => qualified.Left.ToString(),
            MemberAccessExpressionSyntax access when access.Name == name => access.Expression.ToString(),
            _ => null,
        };
        return left is not null && left.Replace(" ", string.Empty).EndsWith("Rask.Cqrs", StringComparison.Ordinal);
    }

    private static bool Unbound(SemanticModel model, IdentifierNameSyntax name, System.Threading.CancellationToken ct)
    {
        var symbol = model.GetSymbolInfo(name, ct);
        return symbol.Symbol is null && symbol.CandidateSymbols.IsEmpty;
    }

    private static string Example(string old, string now) => old switch
    {
        "Dispatcher" => "Events.Publish(e)",
        "AddRaskCqrs" => "services.AddRaskEvents()",
        _ => $"'{now}'",
    };
}
