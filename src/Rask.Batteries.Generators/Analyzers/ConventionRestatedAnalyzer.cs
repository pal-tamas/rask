using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;
using Rask.Generators.Shared;
using static Rask.Batteries.Generators.Analyzers.ConfigureCalls;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK192 — a line of an entity's configuration that says what Rask's conventions (or EF Core's) already say: a
///     <c>ToTable("fuelings")</c>, <c>HasColumnName("pistol_id")</c>, <c>HasDatabaseName("ix_fuelings_pistol_id")</c>,
///     <c>HasName("pk_fuelings")</c>, <c>HasConstraintName("fk_fuelings_pistol_id")</c>, <c>[Table("fuelings")]</c> or
///     <c>[Column("pistol_id")]</c> that names it exactly as Rask would — and an <c>OnDelete</c>, <c>HasMaxLength</c>,
///     <c>HasPrecision</c>, <c>IsRequired()</c>, <c>HasKey(x =&gt; x.Id)</c>, <c>ValueGeneratedNever()</c>,
///     <c>IsConcurrencyToken()</c> or <c>HasConversion</c> equal to the default, a <c>HasIndex(x =&gt; x.TenantId)</c> on a
///     tenant's aggregate and a <c>HasIndex(x =&gt; x.Vehicle)</c> over a <c>BelongsTo</c>, which Rask indexes itself
///     (<c>ConventionRestatedAnalyzer.Defaults.cs</c>). Deleting it changes nothing.
/// </summary>
/// <remarks>
///     <para>
///         A suggestion, faded as unneeded, with a quick fix (and Fix all) that deletes it. Every name is compared with
///         <see cref="StoreNames" /> — the source Rask.Data names the model by — and only where the analyzer can be sure
///         of what Rask names it: an entity's own table (not a hierarchy's derived type, not an owned type), and a
///         constraint over the entity's own columns. A project that states its own rule — <c>c.TableNames(t =&gt; t.Class)</c>,
///         <c>c.ColumnNames(n =&gt; n.CamelCase)</c> — is held to that rule (<see cref="NamingRule" />): a table or column
///         named as the rule names it is reported, and no constraint name is, since those follow the app's tables and
///         columns (or its <c>ConstraintNames</c>). A rule this cannot read names nothing; one that changes the delete rule
///         (<c>DeleteBehavior(…)</c>) in a way this cannot read gets no <c>OnDelete</c> report.
///     </para>
///     <para>
///         The one rule for every default Rask has: a <see cref="Restated" /> kind each, so the next default this reports
///         (an <c>OnDelete</c> equal to Rask's, a <c>HasMaxLength</c> equal to the value object's) is one more kind and one
///         more check, under the same id and the same fix.
///     </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed partial class ConventionRestatedAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The diagnostic's id.</summary>
    public const string Id = "RASK192";

    private const string EfCore = "Microsoft.EntityFrameworkCore";
    private const string Schema = "System.ComponentModel.DataAnnotations.Schema";

    /// <summary>RASK192: The configuration says what Rask's conventions already say.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// using Microsoft.EntityFrameworkCore;
    /// using Microsoft.EntityFrameworkCore.Metadata.Builders;
    ///
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    ///     public static void Configure(EntityTypeBuilder<Order> b) => b.ToTable("orders");   // RASK192
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class Order : Aggregate<OrderId>
    /// {
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rule = new(
        Id,
        "The configuration says what Rask's conventions already say",
        "'{0}' says what Rask does anyway: {1} — delete it",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "Rask names every table, column and constraint itself — delivery_notes, pistol_id, "
                     + "ix_fuelings_pistol_id — and gives every column its value object's length, every key its generation, "
                     + "every child its cascade. A line in Configure, or a [Table]/[Column], that says exactly that "
                     + "is a line to keep in step with nothing: delete it, and the model is the same.",
        helpLinkUri: DiagnosticHelp.Link(Id),
        customTags: WellKnownDiagnosticTags.Unnecessary);

    /// <summary>What a reported line restates.</summary>
    private enum Restated
    {
        Table,
        Column,
        Key,
        Index,
        ForeignKey,
        DeleteBehavior,
        Facet,
        Required,
        PrimaryKey,
        KeyGeneration,
        ConcurrencyToken,
        Conversion,
        TenantIndex,
        ReferenceIndex,
    }

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(start =>
        {
            // The app's own names where it states them (c.ColumnNames(n => n.CamelCase)), Rask's where it does not.
            var names = NamingRule.Of(start.Compilation, start.CancellationToken);
            var deletes = DeleteRule.Of(start.Compilation, start.CancellationToken);

            start.RegisterOperationAction(c => AnalyzeCall(c, names, deletes), OperationKind.Invocation);
            start.RegisterSymbolAction(c => AnalyzeAttributes(c, names), SymbolKind.NamedType, SymbolKind.Property);
        });
    }

    private static void AnalyzeCall(OperationAnalysisContext context, NamingRule names, DeleteRule? deletes)
    {
        var call = (IInvocationOperation)context.Operation;
        var method = call.TargetMethod.ReducedFrom ?? call.TargetMethod;
        if (method.ContainingNamespace?.ToDisplayString() is not { } space || !(Is(space, EfCore) || space.StartsWith(EfCore + ".", StringComparison.Ordinal)) ||
            call.Syntax is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access } syntax)
        {
            return;
        }

        var found = Named(call, method.Name, names) ?? Defaulted(call, method.Name, deletes);
        if (found is { } restated)
        {
            var span = TextSpan.FromBounds(access.OperatorToken.SpanStart, syntax.Span.End);
            var shown = syntax.SyntaxTree.GetText(context.CancellationToken).ToString(TextSpan.FromBounds(access.Name.SpanStart, syntax.Span.End));
            context.ReportDiagnostic(Diagnostic.Create(
                Rule, Location.Create(syntax.SyntaxTree, span), Properties(restated.Kind), shown, restated.Message));
        }
    }

    // A name stated exactly as the model's rule gives it: Rask's own, or the app's TableNames / ColumnNames.
    private static Finding? Named(IInvocationOperation call, string method, NamingRule names)
    {
        if (Stated(call) is not { } stated)
        {
            return null;
        }

        var expected = method switch
        {
            "ToTable" => Table(call, names),
            "HasColumnName" => Column(call, names),
            "HasDatabaseName" when names.RasksOwn => Index(call),
            "HasName" when names.RasksOwn => Key(call),
            "HasConstraintName" when names.RasksOwn => ForeignKey(call),
            _ => null,
        };

        return expected is { } rasks && string.Equals(rasks.Name, stated, StringComparison.Ordinal)
            ? new Finding(rasks.Kind, Said(rasks, names))
            : null;
    }

    private static void AnalyzeAttributes(SymbolAnalysisContext context, NamingRule names)
    {
        var (entity, expected) = context.Symbol switch
        {
            INamedTypeSymbol type when IsRootEntity(type) => (type, names.Table(type.Name)),
            IPropertySymbol { ContainingType: { } type } property when AggregateShape.IsEntity(type) => (type, names.Column([ColumnOf(property)])),
            _ => (null, null),
        };

        if (entity is null || expected is null)
        {
            return;
        }

        var wanted = context.Symbol is INamedTypeSymbol ? "TableAttribute" : "ColumnAttribute";
        foreach (var attribute in context.Symbol.GetAttributes())
        {
            if (attribute.AttributeClass is { } type && Is(type.Name, wanted) && Is(type.ContainingNamespace?.ToDisplayString(), Schema) &&
                attribute.NamedArguments.IsEmpty &&
                attribute.ConstructorArguments.Length == 1 && attribute.ConstructorArguments[0].Value is string stated &&
                string.Equals(stated, expected, StringComparison.Ordinal) &&
                attribute.ApplicationSyntaxReference?.GetSyntax(context.CancellationToken) is AttributeSyntax syntax)
            {
                var kind = context.Symbol is INamedTypeSymbol ? Restated.Table : Restated.Column;
                context.ReportDiagnostic(Diagnostic.Create(
                    Rule, syntax.GetLocation(), Properties(kind), $"[{wanted.Substring(0, wanted.Length - "Attribute".Length)}(\"{stated}\")]",
                    Said(new Expected(kind, expected), names)));
            }
        }
    }

    private static ImmutableDictionary<string, string?> Properties(Restated kind) =>
        ImmutableDictionary<string, string?>.Empty.Add("Restated", kind.ToString());

    private static string Said(Expected expected, NamingRule names) => expected.Kind switch
    {
        Restated.Table => names.SaidOfTables,
        Restated.Column => names.SaidOfColumns,
        Restated.Key => "pk_ and its table",
        Restated.Index => "ix_ (uq_ when unique), its table and its columns",
        _ => "fk_, its table and its columns",
    };

    // The one name the call states: a constant, its only argument.
    private static string? Stated(IInvocationOperation call) =>
        call.TargetMethod.Parameters.Length == ReceiverCount(call) + 1
        && Argument(call, 0) is { ConstantValue: { HasValue: true, Value: string stated } }
            ? stated
            : null;

    private static Expected? Table(IInvocationOperation call, NamingRule names) =>
        Builder(Receiver(call)) is { } entity && IsRootEntity(entity) && names.Table(entity.Name) is { } table
            ? new Expected(Restated.Table, table)
            : null;

    private static Expected? Column(IInvocationOperation call, NamingRule names)
    {
        if (Down(Receiver(call), "Property") is not { } property || PathOf(property) is not { } path || names.Column(path) is not { } column)
        {
            return null;
        }

        return new Expected(Restated.Column, column);
    }

    // The name a property's column is named from: a BelongsTo's is its key's, Vehicle → VehicleId.
    private static string ColumnOf(IPropertySymbol property) =>
        BelongsToShape.Is(property) ? BelongsToShape.KeyName(property) : property.Name;

    private static Expected? Index(IInvocationOperation call)
    {
        var unique = false;
        var receiver = Receiver(call);
        while (receiver is IInvocationOperation step && !Is(step.TargetMethod.Name, "HasIndex"))
        {
            unique |= Is(step.TargetMethod.Name, "IsUnique") && !(Argument(step, 0)?.ConstantValue is { HasValue: true, Value: false });
            receiver = Receiver(step);
        }

        if (receiver is not IInvocationOperation index || Builder(Receiver(index)) is not { } entity || !IsEntityOwnTable(entity) ||
            Members(index, entity) is not { } columns || TableOf(call, entity) is not { } table)
        {
            return null;
        }

        var prefix = unique ? StoreNames.Unique : StoreNames.Index;
        return new Expected(Restated.Index, StoreNames.Constraint(prefix, table, columns));
    }

    private static Expected? Key(IInvocationOperation call)
    {
        if (Receiver(call) is not IInvocationOperation key || Builder(Receiver(key)) is not { } entity || !IsEntityOwnTable(entity) ||
            TableOf(call, entity) is not { } table)
        {
            return null;
        }

        return key.TargetMethod.Name switch
        {
            "HasKey" => new Expected(Restated.Key, StoreNames.Constraint(StoreNames.PrimaryKey, table, [])),
            "HasAlternateKey" when Members(key, entity) is { } columns => new Expected(Restated.Key, StoreNames.Constraint(StoreNames.Unique, table, columns)),
            _ => null,
        };
    }

    private static Expected? ForeignKey(IInvocationOperation call)
    {
        if (Down(Receiver(call), "HasForeignKey") is not { } foreignKey)
        {
            return null;
        }

        // The table holding the key is the one this Configure is about: the dependent's own.
        var root = Root(foreignKey);
        var dependent = foreignKey.TargetMethod.IsGenericMethod
            ? foreignKey.TargetMethod.TypeArguments[0]
            : (Receiver(foreignKey)?.Type as INamedTypeSymbol)?.TypeArguments.LastOrDefault();
        return root is { } entity && SymbolEqualityComparer.Default.Equals(entity, dependent) && IsEntityOwnTable(entity) &&
               Members(foreignKey, entity) is { } columns && TableOf(call, entity) is { } table
            ? new Expected(Restated.ForeignKey, StoreNames.Constraint(StoreNames.ForeignKey, table, columns))
            : null;
    }

    // The call named `name` this chain was made on: `b.Property(x => x.A).HasMaxLength(9)` for HasColumnName.
    private static IInvocationOperation? Down(IOperation? receiver, string name)
    {
        while (receiver is IInvocationOperation step)
        {
            if (Is(step.TargetMethod.Name, name))
            {
                return step;
            }

            receiver = Receiver(step);
        }

        return null;
    }

    // The entity of the EntityTypeBuilder<T> a chain starts at.
    private static INamedTypeSymbol? Root(IInvocationOperation call)
    {
        IOperation? receiver = call;
        while (receiver is IInvocationOperation step)
        {
            receiver = Receiver(step);
        }

        return Builder(receiver);
    }

    // The property's path: its name, after the value objects (ComplexProperty) holding it. Null inside an owned type, a
    // JSON column, or anything this cannot follow.
    private static List<string>? PathOf(IInvocationOperation property)
    {
        if (MemberOf(property, 0) is not { } name)
        {
            return null;
        }

        var receiver = Receiver(property);
        if (Builder(receiver) is { } entity)
        {
            if (!AggregateShape.IsEntity(entity))
            {
                return null;
            }

            return Find(entity, name) is { } held ? [ColumnOf(held)] : [name];
        }

        // A value object's member: `b.ComplexProperty(x => x.Km).Property(k => k.Start)`, or the same inside its lambda.
        var complex = receiver as IInvocationOperation ?? Holder(receiver);
        if (complex is null || !Is(complex.TargetMethod.Name, "ComplexProperty") || PathOf(complex) is not { } outer)
        {
            return null;
        }

        outer.Add(name);
        return outer;
    }

    // `k` in `b.ComplexProperty(x => x.Km, k => k.Property(…))`: the ComplexProperty call whose lambda it is.
    private static IInvocationOperation? Holder(IOperation? receiver)
    {
        if (receiver is not IParameterReferenceOperation parameter)
        {
            return null;
        }

        IOperation? walk = parameter;
        while (walk is not null && walk is not IAnonymousFunctionOperation)
        {
            walk = walk.Parent;
        }

        var lambda = walk as IAnonymousFunctionOperation;
        if (lambda is null || !SymbolEqualityComparer.Default.Equals(lambda.Symbol.Parameters.FirstOrDefault(), parameter.Parameter))
        {
            return null;
        }

        walk = lambda.Parent;
        while (walk is not null && walk is not IInvocationOperation)
        {
            walk = walk.Parent;
        }

        return walk as IInvocationOperation;
    }

    // The member a call names in its argument: `x => x.A`, or "A".
    private static string? MemberOf(IInvocationOperation call, int ordinal) =>
        Unwrapped(Argument(call, ordinal)) switch
        {
            { ConstantValue: { HasValue: true, Value: string name } } => name,
            var lambda when Returned(Lambda(lambda)) is { } body =>
                Unwrapped(body) is IPropertyReferenceOperation { Instance: IParameterReferenceOperation } member ? member.Property.Name : null,
            _ => null,
        };

    // The columns an index, key or foreign key names, as Rask names each: `x => x.A`, `x => new { x.A, x.B }`, "A", "B".
    private static List<string>? Members(IInvocationOperation call, INamedTypeSymbol entity)
    {
        var names = new List<string>();
        var argument = Unwrapped(Argument(call, 0));
        if (Returned(Lambda(argument)) is { } body)
        {
            var returned = Unwrapped(body);
            var members = returned is IAnonymousObjectCreationOperation anonymous
                ? anonymous.Initializers.Select(static i => i is ISimpleAssignmentOperation a ? Unwrapped(a.Value) : null)
                : [returned];
            foreach (var member in members)
            {
                if (member is not IPropertyReferenceOperation { Instance: IParameterReferenceOperation } reference || HoldsSeveral(reference.Property.Type))
                {
                    return null;
                }

                names.Add(reference.Property.Name);
            }
        }
        else if (argument is IArrayCreationOperation { Initializer: { } strings })
        {
            foreach (var element in strings.ElementValues)
            {
                if (element.ConstantValue is not { HasValue: true, Value: string name } ||
                    (entity.GetMembers(name).OfType<IPropertySymbol>().FirstOrDefault() is { } property && HoldsSeveral(property.Type)))
                {
                    return null;
                }

                names.Add(name);
            }
        }
        else
        {
            return null;
        }

        return names.Count == 0 ? null : [.. names.Select(static n => StoreNames.Column([n]))];
    }

    // The table Rask gives the entity, or the literal ToTable names in the same method; null when it is named otherwise.
    private static string? TableOf(IInvocationOperation call, INamedTypeSymbol entity)
    {
        var body = call.Syntax.Ancestors().FirstOrDefault(static n => n is BaseMethodDeclarationSyntax or LocalFunctionStatementSyntax);
        var model = call.SemanticModel;
        if (body is null || model is null)
        {
            return StoreNames.Table(entity.Name);
        }

        foreach (var toTable in body.DescendantNodes().OfType<InvocationExpressionSyntax>()
                     .Where(static i => i.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "ToTable" }))
        {
            if (model.GetOperation(toTable) is IInvocationOperation table && SymbolEqualityComparer.Default.Equals(Builder(Receiver(table)), entity))
            {
                return Stated(table);
            }
        }

        return StoreNames.Table(entity.Name);
    }

    // A Rask entity with a table of its own: not a type in its base's table (Rask's own Entity/Aggregate bases aside),
    // not generic.
    private static bool IsRootEntity(INamedTypeSymbol type) =>
        AggregateShape.IsEntity(type) && !type.IsGenericType && type.BaseType is { } baseType &&
        (!AggregateShape.IsEntity(baseType) || Is(baseType.ContainingNamespace?.ToDisplayString(), "Rask.Data"));

    private static bool IsEntityOwnTable(INamedTypeSymbol type) => IsRootEntity(type);

    private static bool Is(string? text, string expected) => string.Equals(text, expected, StringComparison.Ordinal);

    private sealed record Expected(Restated Kind, string Name);

    // A line found restating a default: what it restates, and how the message says it.
    private sealed record Finding(Restated Kind, string Message);
}
