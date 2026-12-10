using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

/// <summary>
/// Generates the read face of every mapped entity — <c>OrderRead</c> for <c>Order</c> — and the
/// <c>Order.Where(…)</c>, <c>Order.OrderBy(…)</c>, … that query it.
/// </summary>
/// <remarks>
/// <para>
/// The write model and the read model come from one declaration. An aggregate references another by id
/// only, so a write cannot cross a boundary by accident; the read face carries the navigations the write
/// model is not allowed to have, inferred from those same ids, and may join across as many aggregates as it
/// likes. Every mapped entity gets one, children included: reads have no borders, so a part is queryable on
/// its own even though it is only writable through its root.
/// </para>
/// <para>
/// This emits the CLR <em>shape</em>. The <em>mapping</em> is mirrored from the built write model at
/// runtime by <c>Rask.Data.ReadModelRegistry</c>, because an entity's own static <c>Configure</c> can ignore
/// a property, rename a column or add a conversion, and none of that is visible here.
/// </para>
/// </remarks>
[Generator]
public sealed partial class ReadModelGenerator : IIncrementalGenerator
{
    private const string Query = "global::Rask.Data.ModelQuery";
    private const string Registry = "global::Rask.Data.ReadModelRegistry";
    private const string Mapping = "global::Rask.Data.ReadEntityMapping";

    private const string Token = "global::System.Threading.CancellationToken cancellationToken = default";
    private const string Predicate = "global::System.Linq.Expressions.Expression<global::System.Func<{R}, bool>> predicate";

    private const string Selector = "global::System.Linq.Expressions.Expression<global::System.Func<{R}, {V}>> value";

    // A list page's operators: the order its address names, the filters it was given, a page of rows, a lookup.
    private static readonly (string Summary, string Signature, string Call)[] ListForwarders =
    [
        ("Orders the rows by <paramref name=\"keySelector\" /> in <paramref name=\"direction\" />.",
            "{Q} OrderBy<TKey>(global::System.Linq.Expressions.Expression<global::System.Func<{R}, TKey>> keySelector, global::Rask.SortDirection direction)",
            "OrderBy(keySelector, direction)"),
        ("Applies <paramref name=\"apply\" /> only when a text was given, handing it the text trimmed.",
            "{Q} When(string? value, global::System.Func<{Q}, string, {Q}> apply)", "When(value, apply)"),
        ("Applies <paramref name=\"apply\" /> only when <paramref name=\"value\" /> is not null.",
            "{Q} When<TValue>(TValue? value, global::System.Func<{Q}, TValue, {Q}> apply) where TValue : class", "When(value, apply)"),
        ("Applies <paramref name=\"apply\" /> only when <paramref name=\"value\" /> has a value.",
            "{Q} When<TValue>(TValue? value, global::System.Func<{Q}, TValue, {Q}> apply) where TValue : struct", "When(value, apply)"),
        ("Page <paramref name=\"number\" /> of the rows, <paramref name=\"size\" /> to a page, and how many there are in all.",
            "global::System.Threading.Tasks.Task<global::Rask.RowPage<{R}>> Paginate(int number, int size, " + Token + ")",
            "Paginate(number, size, cancellationToken)"),
        ("The rows whose <paramref name=\"when\" /> falls on the days from <paramref name=\"from\" /> to <paramref name=\"to\" />, both included, on the app's wall clock.",
            "{Q} FilterBetween<TWhen>(global::System.Linq.Expressions.Expression<global::System.Func<{R}, TWhen>> when, global::System.DateOnly? from, global::System.DateOnly? to)",
            "FilterBetween(when, from, to)"),
        ("The rows whose <paramref name=\"when\" /> falls from <paramref name=\"fromTime\" /> on <paramref name=\"from\" /> to the end of the minute <paramref name=\"toTime\" /> on <paramref name=\"to\" />, on the app's wall clock.",
            "{Q} FilterBetween<TWhen>(global::System.Linq.Expressions.Expression<global::System.Func<{R}, TWhen>> when, global::System.DateOnly? from, global::System.TimeOnly? fromTime, global::System.DateOnly? to, global::System.TimeOnly? toTime)",
            "FilterBetween(when, from, fromTime, to, toTime)"),
        ("The rows whose <paramref name=\"key\" /> is one of <paramref name=\"values\" />; no values filter nothing.",
            "{Q} FilterIn<TKey>(global::System.Linq.Expressions.Expression<global::System.Func<{R}, TKey>> key, global::System.Collections.Generic.IEnumerable<TKey>? values)",
            "FilterIn(key, values)"),
        ("The rows whose nullable <paramref name=\"key\" /> holds one of <paramref name=\"values\" />; no values filter nothing.",
            "{Q} FilterIn<TKey>(global::System.Linq.Expressions.Expression<global::System.Func<{R}, TKey?>> key, global::System.Collections.Generic.IEnumerable<TKey>? values) where TKey : struct",
            "FilterIn(key, values)"),
        ("Orders the rows by the column <paramref name=\"sort\" /> names, the way <paramref name=\"direction\" /> says; every member of <typeparamref name=\"TSort\" /> is given one.",
            "{Q} SortBy<TSort>(TSort sort, global::Rask.SortDirection direction, params (TSort Column, global::System.Linq.Expressions.Expression<global::System.Func<{R}, object?>> Key)[] columns) where TSort : struct, global::System.Enum",
            "SortBy(sort, direction, columns)"),
        SummedPage("decimal"),
        SummedPage("int"),
        SummedPage("long"),
        SummedPage("double"),
        ("The values <paramref name=\"key\" /> holds over the rows, each once; none is left out.",
            "global::System.Threading.Tasks.Task<global::System.Collections.Generic.IReadOnlySet<TKey>> Distinct<TKey>(global::System.Linq.Expressions.Expression<global::System.Func<{R}, TKey?>> key, " + Token + ") where TKey : struct",
            "Distinct(key, cancellationToken)"),
        ("The values <paramref name=\"key\" /> holds over the rows, each once; none is left out.",
            "global::System.Threading.Tasks.Task<global::System.Collections.Generic.IReadOnlySet<TKey>> Distinct<TKey>(global::System.Linq.Expressions.Expression<global::System.Func<{R}, TKey>> key, " + Token + ")",
            "Distinct(key, cancellationToken)"),
        ("The rows as a lookup of <paramref name=\"key\" /> to <paramref name=\"value\" />, reading those two columns alone.",
            "global::System.Threading.Tasks.Task<global::System.Collections.Generic.IReadOnlyDictionary<TKey, TValue>> ToDictionary<TKey, TValue>("
            + "global::System.Linq.Expressions.Expression<global::System.Func<{R}, TKey>> key, "
            + "global::System.Linq.Expressions.Expression<global::System.Func<{R}, TValue>> value, " + Token + ") where TKey : notnull",
            "ToDictionary(key, value, cancellationToken)"),
    ];

    // A list's totals, worked out in the database.
    private static readonly (string Summary, string Signature, string Call)[] TotalForwarders =
    [
        Total("The sum of <paramref name=\"value\" />; 0 for no rows.", "int", "Sum", "int?"),
        Total("The sum of <paramref name=\"value\" />; 0 for no rows.", "long", "Sum", "long?"),
        Total("The sum of <paramref name=\"value\" />; 0 for no rows.", "decimal", "Sum", "decimal?"),
        Total("The sum of <paramref name=\"value\" />; 0 for no rows.", "double", "Sum", "double?"),
        Total("The mean of <paramref name=\"value\" />; null for no rows.", "double?", "Average", "int?"),
        Total("The mean of <paramref name=\"value\" />; null for no rows.", "double?", "Average", "long?"),
        Total("The mean of <paramref name=\"value\" />; null for no rows.", "decimal?", "Average", "decimal?"),
        Total("The mean of <paramref name=\"value\" />; null for no rows.", "double?", "Average", "double?"),
        Total("The least <paramref name=\"value\" />; null for no rows.", "TValue?", "Min<TValue>", "TValue", " where TValue : struct"),
        Total("The least <paramref name=\"value\" />; null for no rows.", "TValue?", "Min<TValue>", "TValue?", " where TValue : struct"),
        Total("The greatest <paramref name=\"value\" />; null for no rows.", "TValue?", "Max<TValue>", "TValue", " where TValue : struct"),
        Total("The greatest <paramref name=\"value\" />; null for no rows.", "TValue?", "Max<TValue>", "TValue?", " where TValue : struct"),
    ];

    // Every opening operator of ModelQuery, reachable off the type itself: `Product.Where(…)`. ThenBy is not
    // here — it continues an order, so it only exists once a query does. A test holds this list to
    // ModelQuery's public surface, so an operator added there cannot be missing here.
    private static readonly (string Summary, string Signature, string Call)[] Forwarders =
    [
        ("Filters the rows.", "{Q} Where(" + Predicate + ")", "Where(predicate)"),
        ("The rows whose indexed text contains every word of <paramref name=\"text\" />, best match first.",
            "{Q} Search(string? text)", "Search(text)"),
        ("Orders the rows by <paramref name=\"keySelector\" />.",
            "{Q} OrderBy<TKey>(global::System.Linq.Expressions.Expression<global::System.Func<{R}, TKey>> keySelector)",
            "OrderBy(keySelector)"),
        ("Orders the rows by <paramref name=\"keySelector\" />, descending.",
            "{Q} OrderByDescending<TKey>(global::System.Linq.Expressions.Expression<global::System.Func<{R}, TKey>> keySelector)",
            "OrderByDescending(keySelector)"),
        ("Skips the first <paramref name=\"count\" /> rows.", "{Q} Skip(int count)", "Skip(count)"),
        ("Takes at most <paramref name=\"count\" /> rows.", "{Q} Take(int count)", "Take(count)"),
        ("Loads <paramref name=\"navigation\" /> with each row; <c>ThenInclude</c> right after loads one of its own.",
            "global::Rask.Data.ModelQuery<{R}, TProperty> Include<TProperty>(global::System.Linq.Expressions.Expression<global::System.Func<{R}, TProperty>> navigation)",
            "Include(navigation)"),
        ("Loads the navigation at <paramref name=\"navigationPropertyPath\" /> with each row.",
            "{Q} Include(string navigationPropertyPath)", "Include(navigationPropertyPath)"),
        ("The archived rows alone.", "{Q} Archived()", "Archived()"),
        ("The archived rows alone when <paramref name=\"only\" /> is true, the rows in use otherwise.", "{Q} Archived(bool only)", "Archived(only)"),
        ("The rows in use and the archived ones together.", "{Q} WithArchived()", "WithArchived()"),
        ("Reads every tenant's rows; <paramref name=\"reason\" /> says why.", "{Q} Across(string reason)", "Across(reason)"),
        ("Reads the rows under an update lock, held to the end of the <c>Db.Transaction</c> the read runs in.",
            "{Q} ForUpdate()", "ForUpdate()"),
        ("Loads included collections in separate queries.", "{Q} AsSplitQuery()", "AsSplitQuery()"),
        ("Projects each row through <paramref name=\"selector\" />.",
            "global::Rask.Data.Projection<{R}, TResult> Select<TResult>(global::System.Linq.Expressions.Expression<global::System.Func<{R}, TResult>> selector)",
            "Select(selector)"),
        ("The rows as an <see cref=\"global::System.Linq.IQueryable{T}\" />, for a grid or LINQ of your own.",
            "global::System.Linq.IQueryable<{R}> AsQueryable()", "AsQueryable()"),
        ("The first row; throws when there is none.", "global::System.Threading.Tasks.Task<{R}> First(" + Token + ")", "First(cancellationToken)"),
        ("The first matching row; throws when none matches.",
            "global::System.Threading.Tasks.Task<{R}> First(" + Predicate + ", " + Token + ")",
            "First(predicate, cancellationToken)"),
        ("The first row, or <c>null</c>.", "global::System.Threading.Tasks.Task<{R}?> FirstOrDefault(" + Token + ")",
            "FirstOrDefault(cancellationToken)"),
        ("The first matching row, or <c>null</c>.",
            "global::System.Threading.Tasks.Task<{R}?> FirstOrDefault(" + Predicate + ", " + Token + ")",
            "FirstOrDefault(predicate, cancellationToken)"),
        ("The only row; throws when there is none or more than one.",
            "global::System.Threading.Tasks.Task<{R}> Single(" + Token + ")", "Single(cancellationToken)"),
        ("The only matching row; throws when none or more than one matches.",
            "global::System.Threading.Tasks.Task<{R}> Single(" + Predicate + ", " + Token + ")",
            "Single(predicate, cancellationToken)"),
        ("The only row, or <c>null</c>; throws when there is more than one.",
            "global::System.Threading.Tasks.Task<{R}?> SingleOrDefault(" + Token + ")", "SingleOrDefault(cancellationToken)"),
        ("The only matching row, or <c>null</c>; throws when more than one matches.",
            "global::System.Threading.Tasks.Task<{R}?> SingleOrDefault(" + Predicate + ", " + Token + ")",
            "SingleOrDefault(predicate, cancellationToken)"),
        ("How many rows there are.", "global::System.Threading.Tasks.Task<int> Count(" + Token + ")", "Count(cancellationToken)"),
        ("How many rows match.", "global::System.Threading.Tasks.Task<int> Count(" + Predicate + ", " + Token + ")", "Count(predicate, cancellationToken)"),
        ("How many rows there are.", "global::System.Threading.Tasks.Task<long> LongCount(" + Token + ")", "LongCount(cancellationToken)"),
        ("Whether there is any row.", "global::System.Threading.Tasks.Task<bool> Any(" + Token + ")", "Any(cancellationToken)"),
        ("Whether any row matches.", "global::System.Threading.Tasks.Task<bool> Any(" + Predicate + ", " + Token + ")", "Any(predicate, cancellationToken)"),
        .. ListForwarders,
        .. TotalForwarders,
        ("Streams every row.", "global::System.Collections.Generic.IAsyncEnumerable<{R}> AsAsyncEnumerable(" + Token + ")",
            "AsAsyncEnumerable(cancellationToken)"),
        ("Runs <paramref name=\"query\" /> over the rows, in a context opened and disposed around it.",
            "global::System.Threading.Tasks.Task<TResult> Query<TResult>(global::System.Func<global::System.Linq.IQueryable<{R}>, global::System.Threading.CancellationToken, global::System.Threading.Tasks.Task<TResult>> query, " + Token + ")",
            "Query(query, cancellationToken)"),
    ];

    // `Task<RowPage<ProductRead, decimal>> Paginate(int number, int size, Expression<Func<ProductRead, decimal?>> sum, …)`.
    private static (string Summary, string Signature, string Call) SummedPage(string number) =>
        ("Page <paramref name=\"number\" /> of the rows, how many there are in all, and what <paramref name=\"sum\" /> adds up to over every page.",
            "global::System.Threading.Tasks.Task<global::Rask.RowPage<{R}, " + number + ">> Paginate(int number, int size, "
            + "global::System.Linq.Expressions.Expression<global::System.Func<{R}, " + number + "?>> sum, " + Token + ")",
            "Paginate(number, size, sum, cancellationToken)");

    // `Task<int> Sum(Expression<Func<ProductRead, int?>> value, CancellationToken cancellationToken = default) => ….Sum(value, cancellationToken)`.
    private static (string Summary, string Signature, string Call) Total(
        string summary, string result, string terminal, string value, string constraint = "")
    {
        var name = terminal.Split('<')[0];
        return (summary,
            "global::System.Threading.Tasks.Task<" + result + "> " + terminal + "(" + Selector.Replace("{V}", value) + ", " + Token + ")" + constraint,
            name + "(value, cancellationToken)");
    }

    private static readonly DiagnosticDescriptor Rask089 = new(
        "RASK089",
        "Id looks like a reference but no navigation was inferred",
        "'{0}.{1}' names the aggregate '{2}', but {3}, so no navigation appears on '{0}Read'; "
        + "rename the property, or give it the aggregate's own key type",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        true,
        description: "A read face's navigations are inferred from the aggregate's ids: a CustomerId whose "
                     + "type is Customer's key becomes a Customer navigation. An id that names an aggregate "
                     + "but cannot be matched to it produces no navigation at all, and without this warning "
                     + "the only symptom is a join the author expected and never got.",
        helpLinkUri: DiagnosticHelp.Link("RASK089"));

    private static readonly DiagnosticDescriptor Rask108 = new(
        "RASK108",
        "A collection of the rows that point at a read face has a name already taken",
        "{0} does not get '{1}': the name is already {2}. Rename the id ({4}.{5}) or the {3}.",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Warning,
        true,
        description: "Every navigation a read face infers from an id gives its target the rows that point there, named "
                     + "after the referencing type and the id's prefix: Distribution.FromFuelingId gives "
                     + "FuelingRead.DistributionsFrom. Of two ids that would both claim a name, the first keeps it and "
                     + "the other adds its own words. When the target already uses the name, or nothing tells the ids "
                     + "apart, the collection is left out rather than renamed by a guess.",
        helpLinkUri: DiagnosticHelp.Link("RASK108"));

    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var shapes = context.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => node is ClassDeclarationSyntax { BaseList.Types.Count: > 0 },
                static (ctx, token) => Describe(ctx, token))
            .Where(static shape => shape is not null)
            .Select(static (shape, _) => shape!);

        // A battery package (RaskReadFacesOnly) gets no picker members: they name Rask.Core's IChoiceSource, and
        // Rask.Storage must reference no Rask.Core (#1086), while no picker lists a battery's own rows.
        context.RegisterSourceOutput(
            shapes.Collect().Combine(ReadFacesOnly.Of(context)),
            static (spc, pair) => Emit(spc, pair.Left, choices: !pair.Right));

        RegisterTestQueryFilters(context, shapes);
    }

    private static ReadShape? Describe(GeneratorSyntaxContext ctx, CancellationToken token)
    {
        if (ctx.Node is not ClassDeclarationSyntax declaration ||
            ctx.SemanticModel.GetDeclaredSymbol(declaration, token) is not INamedTypeSymbol symbol ||
            !ReadModelShape.IsCandidate(symbol))
        {
            return null;
        }

        var compilation = ctx.SemanticModel.Compilation;
        return ReadModelShape.Describe(
                symbol,
                ConfiguredRelationships.Of(symbol, compilation, token),
                ConfiguredJson.Of(symbol, compilation, token),
                token) is { } shape
            ? shape with { HasOne = ConfiguredHasOne.Of(symbol), UniqueKeys = ConfiguredHasOne.UniqueKeysOf(symbol, compilation, token) }
            : null;
    }

    private static void Emit(SourceProductionContext context, ImmutableArray<ReadShape> candidates, bool choices)
    {
        if (candidates.IsDefaultOrEmpty)
        {
            return;
        }

        // Distinct because a partial class contributes one shape per declaration, and ordered so the
        // generated files are stable across builds.
        var shapes = candidates
            .Distinct()
            .OrderBy(static s => s.FullyQualifiedName, StringComparer.Ordinal)
            .ToList();

        // A column holding another entity's typed key stays that type, as the write model keeps it.
        var keyTypes = new HashSet<string>(shapes.Select(static s => s.IdTypeName), StringComparer.Ordinal);
        shapes = [.. shapes.Select(s => ReadModelShape.KeepKeysTyped(s, keyTypes))];

        var (aggregates, children) = ReferenceTargets(shapes);

        // A child's navigation back to its root is declared on the ROOT's shape, so the child's own face has
        // to be told about it before it can be emitted.
        // A child of TWO roots (a Chip under a Driver or a Vehicle) has a navigation back to each.
        var inverses = new Dictionary<string, List<(string RootReadType, string Name)>>(StringComparer.Ordinal);

        foreach (var shape in shapes)
        {
            foreach (var child in shape.Children)
            {
                if (!inverses.TryGetValue(child.ChildReadType, out var roots))
                {
                    inverses[child.ChildReadType] = roots = [];
                }

                if (!roots.Exists(r => string.Equals(r.Name, child.Inverse, StringComparison.Ordinal)))
                {
                    roots.Add((shape.FullyQualifiedName, child.Inverse));
                }
            }
        }

        var mappings = new List<(ReadShape Shape, List<ReadNavigation> Navigations)>();
        var configured = new ConfiguredReferences(shapes);

        foreach (var shape in shapes)
        {
            mappings.Add((shape, Resolve(context, shape, aggregates, children, inverses, configured)));
        }

        var reverses = Reverses(context, mappings, inverses);
        var hasOne = HasOneNavigations(context, mappings, inverses, reverses);

        foreach (var (shape, navigations) in mappings)
        {
            context.AddSource(
                HintName(shape),
                SourceText.From(EmitFace(shape, navigations, inverses, reverses, hasOne, choices), Encoding.UTF8));
        }

        context.AddSource("__RaskReadModelRegistry.g.cs", SourceText.From(EmitRegistry(mappings), Encoding.UTF8));
    }

    // An aggregate is the reference target first. A child of another aggregate is one too, on the READ side only —
    // a fueling's PistolId reaches the pistol under its pump — but only for a name no aggregate takes, so a
    // navigation an app already has never changes. The write side still holds nothing but the id.
    private static (Dictionary<string, ReadModelShape.ReadTarget> Aggregates, Dictionary<string, ReadModelShape.ReadTarget> Children)
        ReferenceTargets(List<ReadShape> shapes)
    {
        var aggregates = new Dictionary<string, ReadModelShape.ReadTarget>(StringComparer.Ordinal);
        var children = new Dictionary<string, ReadModelShape.ReadTarget>(StringComparer.Ordinal);

        foreach (var shape in shapes)
        {
            (shape.IsAggregate ? aggregates : children)[shape.SourceName] =
                new ReadModelShape.ReadTarget(shape.SourceName, shape.FullyQualifiedName, shape.IdTypeName, shape.SourceTypeName);
        }

        return (aggregates, children);
    }

    // The relationships Configure declares first, then every other {X}Id that resolves by its name, with the ones that
    // cannot reported rather than silently dropped. An id a relationship is configured on is never guessed at.
    private static List<ReadNavigation> Resolve(
        SourceProductionContext context,
        ReadShape shape,
        IReadOnlyDictionary<string, ReadModelShape.ReadTarget> aggregates,
        IReadOnlyDictionary<string, ReadModelShape.ReadTarget> children,
        Dictionary<string, List<(string RootReadType, string Name)>> inverses,
        ConfiguredReferences configured)
    {
        // A child holding an explicit OrderId is exactly this case — the relationship is already there, under that name.
        var taken = Taken(shape, inverses);
        var navigations = configured.Navigations(context, shape, taken);
        var keys = configured.ForeignKeysOf(shape);

        foreach (var reference in shape.References.Where(r => !keys.Contains(r.Property)))
        {
            var (navigation, problem) = Infer(reference, shape.SourceTypeName, aggregates, children);

            if (problem is not ReadModelShape.ReadReferenceProblem.None)
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    Rask089,
                    shape.Location?.ToLocation(),
                    shape.SourceName,
                    reference.Property,
                    reference.Target,
                    problem is ReadModelShape.ReadReferenceProblem.KeyTypeMismatch
                        ? $"'{reference.IdTypeName}' is not that entity's key type"
                        : "more than one entity's name ends there"));

                continue;
            }

            if (navigation is null || !taken.Add(navigation.Name))
            {
                continue;
            }

            navigations.Add(navigation);
        }

        return navigations;
    }

    // A name the face already uses: a column, the navigation back to the root, a collection.
    private static HashSet<string> Taken(
        ReadShape shape, Dictionary<string, List<(string RootReadType, string Name)>> inverses)
    {
        var taken = new HashSet<string>(shape.Members.Select(static m => m.Name), StringComparer.Ordinal);

        if (inverses.TryGetValue(shape.FullyQualifiedName, out var roots))
        {
            taken.UnionWith(roots.Select(static r => r.Name));
        }

        taken.UnionWith(shape.Children.Select(static c => c.Name));
        taken.UnionWith(shape.ValueCollections.Select(static c => c.Name));

        return taken;
    }

    // The rows of another entity that point at this one, one collection per navigation that points here:
    // Distribution.FromFuelingId gives FuelingRead.DistributionsFrom — the referencing type's plural, then whatever
    // the id says before the target's name. When several want one name, the first in source order keeps it and each
    // other one takes the name made of its own words (InverseNames). A name the target already uses, or one nothing
    // distinct can be made for, gets no collection and RASK108: the navigation it mirrors is still there.
    private static Dictionary<string, List<(string Name, string SourceReadType, string ForeignKey)>> Reverses(
        SourceProductionContext context,
        List<(ReadShape Shape, List<ReadNavigation> Navigations)> mappings,
        Dictionary<string, List<(string RootReadType, string Name)>> inverses)
    {
        var faces = mappings.ToDictionary(static m => m.Shape.FullyQualifiedName, StringComparer.Ordinal);
        var proposed = Proposals(mappings, faces);
        var reverses = new Dictionary<string, List<(string Name, string SourceReadType, string ForeignKey)>>(StringComparer.Ordinal);
        var settled = new InverseNames(proposed);

        foreach (var proposal in proposed)
        {
            var (source, foreignKey, target) = (proposal.Source, proposal.ForeignKey, proposal.Target);

            if (SettledName(context, proposal, settled, faces[target.FullyQualifiedName].Navigations, inverses) is not { } name)
            {
                continue;
            }

            var navigations = faces[source.FullyQualifiedName].Navigations;
            var index = navigations.FindIndex(n => string.Equals(n.ForeignKey, foreignKey, StringComparison.Ordinal));
            navigations[index] = navigations[index] with { Inverse = name };

            if (!reverses.TryGetValue(target.FullyQualifiedName, out var list))
            {
                reverses[target.FullyQualifiedName] = list = [];
            }

            list.Add((name, source.FullyQualifiedName, foreignKey));
        }

        return reverses;
    }

    // Each navigation's claim to a collection on its target: the convention's name, and the one of its own words.
    private static List<InverseNames.Proposal> Proposals(
        List<(ReadShape Shape, List<ReadNavigation> Navigations)> mappings,
        Dictionary<string, (ReadShape Shape, List<ReadNavigation> Navigations)> faces)
    {
        var proposed = new List<InverseNames.Proposal>();

        foreach (var (shape, navigations) in mappings)
        {
            foreach (var navigation in navigations)
            {
                var target = faces[navigation.TargetReadType].Shape;
                var plural = ModelRegistryGenerator.SetNameOf(shape.SourceName);

                proposed.Add(new InverseNames.Proposal(
                    shape,
                    navigation.ForeignKey,
                    target,
                    plural + Prefix(navigation.Name, target.SourceName),
                    plural + InverseNames.OwnWords(navigation.Name, navigation.ForeignKey, target.SourceName)));
            }
        }

        return proposed;
    }

    // The name a collection gets — the one it wants, or its own words when another keeps that — or null, and RASK108,
    // when the target already uses it or nothing distinct can be made.
    private static string? SettledName(
        SourceProductionContext context,
        InverseNames.Proposal proposal,
        InverseNames settled,
        List<ReadNavigation> targetNavigations,
        Dictionary<string, List<(string RootReadType, string Name)>> inverses)
    {
        var (source, foreignKey, target, name) = (proposal.Source, proposal.ForeignKey, proposal.Target, proposal.Name);

        if (Clash(target, targetNavigations, inverses, name) is { } clash)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                Rask108, source.Location?.ToLocation(), target.Name, name, clash.Taken, clash.Rename, source.SourceName, foreignKey));
            return null;
        }

        if (settled.Keeps(proposal))
        {
            return name;
        }

        if (settled.Distinct(proposal) is { } distinct && Clash(target, targetNavigations, inverses, distinct) is null)
        {
            return distinct;
        }

        var rival = settled.RivalOf(proposal);
        context.ReportDiagnostic(Diagnostic.Create(
            Rask108, source.Location?.ToLocation(), target.Name, name,
            $"the collection for {rival.Source.SourceName}.{rival.ForeignKey}", "other id", source.SourceName, foreignKey));
        return null;
    }

    // What the collection's name takes after the plural: the navigation's words before its target's name (FromFueling ->
    // From). A configured navigation need not end in its target's: one named by its id after the target's last word
    // (ForeignTaxProductCategory, to a ForeignTaxCategory) adds nothing, and one named after nothing of it (Auditor, to
    // a Payee) adds its whole name, so it never takes the plain plural from the id that does point by name.
    private static string Prefix(string navigation, string target)
    {
        if (navigation.EndsWith(target, StringComparison.Ordinal))
        {
            return navigation.Substring(0, navigation.Length - target.Length);
        }

        return navigation.EndsWith(ConfiguredReferences.LastWord(target), StringComparison.Ordinal) ? string.Empty : navigation;
    }

    // What the target's face already calls this name, and what to rename instead of the id — or null when it is free.
    private static (string Taken, string Rename)? Clash(
        ReadShape target,
        List<ReadNavigation> navigations,
        Dictionary<string, List<(string RootReadType, string Name)>> inverses,
        string name)
    {
        if (target.Members.Any(m => string.Equals(m.Name, name, StringComparison.Ordinal)))
        {
            return ($"a column of {target.SourceName}", "column");
        }

        if (navigations.Exists(n => string.Equals(n.Name, name, StringComparison.Ordinal)) ||
            (inverses.TryGetValue(target.FullyQualifiedName, out var roots) &&
             roots.Exists(r => string.Equals(r.Name, name, StringComparison.Ordinal))))
        {
            return ($"a navigation of {target.Name}", "navigation's id");
        }

        if (target.Children.Any(c => string.Equals(c.Name, name, StringComparison.Ordinal)) ||
            target.ValueCollections.Any(c => string.Equals(c.Name, name, StringComparison.Ordinal)))
        {
            return ($"a collection of {target.SourceName}", "collection");
        }

        return null;
    }

    // The id's type first: a typed id that is one entity's key points there, whatever the property is called — a
    // FromVirtualTankId of type VirtualTankId reaches the VirtualTank child, never the Tank aggregate its name ends in.
    // Then the name, exact before suffix and an aggregate before a child within each: a VirtualTankId string reaches the
    // VirtualTank child too. A name whose entity is keyed by another type does not settle it — the next rule may still
    // match — and is reported only when none does.
    private static (ReadNavigation? Navigation, ReadModelShape.ReadReferenceProblem Problem) Infer(
        ReadReference reference,
        string owner,
        IReadOnlyDictionary<string, ReadModelShape.ReadTarget> aggregates,
        IReadOnlyDictionary<string, ReadModelShape.ReadTarget> children)
    {
        if (ReadModelShape.TryResolveByType(reference, owner, aggregates, children, out var typed))
        {
            return (typed, ReadModelShape.ReadReferenceProblem.None);
        }

        var mismatch = ReadModelShape.ReadReferenceProblem.None;
        foreach (var exact in new[] { true, false })
        {
            foreach (var targets in new[] { aggregates, children })
            {
                if (!ReadModelShape.TryResolve(reference, owner, targets, exact, out var navigation, out var problem))
                {
                    continue;
                }

                if (problem is not ReadModelShape.ReadReferenceProblem.KeyTypeMismatch)
                {
                    return (navigation, problem);
                }

                mismatch = problem;
            }
        }

        return (null, mismatch);
    }

    private static string EmitFace(
        ReadShape shape,
        List<ReadNavigation> navigations,
        Dictionary<string, List<(string RootReadType, string Name)>> inverses,
        Dictionary<string, List<(string Name, string SourceReadType, string ForeignKey)>> reverses,
        Dictionary<string, List<HasOneNavigation>> hasOne,
        bool choices)
    {
        var s = new StringBuilder();
        s.AppendLine("// <auto-generated/>");
        s.AppendLine("#nullable enable");
        s.AppendLine();

        if (shape.Namespace.Length > 0)
        {
            s.Append("namespace ").Append(shape.Namespace).AppendLine(";");
            s.AppendLine();
        }

        s.Append("/// <summary>The read face of <see cref=\"").Append(shape.SourceTypeName)
            .AppendLine("\" />: its columns, and the navigations its ids imply.</summary>");
        s.AppendLine("/// <remarks>");
        s.AppendLine("/// Generated, and read-only by construction — no behaviour, and not in the write context, so");
        s.AppendLine("/// there is nothing here to change or save. Query it with <c>" + shape.SourceName + ".Where(…)</c>.");
        s.AppendLine("/// </remarks>");
        var named = choices && NamedById(shape);
        if (named)
        {
            // == with an id is no equality of two rows: the face keeps reference equality, and Equals with it.
            s.AppendLine("#pragma warning disable CS0660, CS0661");
        }

        var archives = shape.Archives && choices;
        s.Append(shape.Accessibility).Append(" sealed class ").Append(shape.Name)
            .AppendLine(archives ? " : global::Rask.Data.IReadModel, global::Rask.IArchivableRow" : " : global::Rask.Data.IReadModel");
        s.AppendLine("{");
        AppendFaceMembers(s, shape, navigations, inverses);
        if (archives)
        {
            AppendArchivableRow(s, shape);
        }

        if (named)
        {
            AppendIdComparison(s, shape);
        }

        if (reverses.TryGetValue(shape.FullyQualifiedName, out var pointing))
        {
            AppendReverses(s, pointing);
        }

        hasOne.TryGetValue(shape.FullyQualifiedName, out var ones);
        AppendHasOne(s, ones);

        s.AppendLine("}");
        if (named)
        {
            s.AppendLine("#pragma warning restore CS0660, CS0661");
        }

        s.AppendLine();
        AppendReadAccess(s, shape, choices);
        AppendFieldShapes(s, shape);
        AppendHasOnePaths(s, shape, ones);

        return s.ToString();
    }

    // Whether a navigation to this face compares with its id — `t.Provider == providerId` — which a query reads as the
    // reference's column: a face keyed by an Id of a value type. A key of a reference type is left out, as `== null`
    // would then name two operators.
    private static bool NamedById(ReadShape shape) =>
        shape.Members.Any(static m => string.Equals(m.Name, "Id", StringComparison.Ordinal) && !m.IsReferenceType);

    // `t.Provider == id`, the same words as the aggregate's `BelongsTo`: true for the row the id names. In a query it is
    // the reference's column compared with the id (ReadReferenceQueryRewrite); in memory, the loaded row's id.
    private static void AppendIdComparison(StringBuilder s, ReadShape shape)
    {
        var row = shape.Name + "? row";
        var id = shape.IdTypeName + " id";
        s.Append("    /// <summary>Whether <paramref name=\"row\" /> is the row <paramref name=\"id\" /> names: <c>t.")
            .Append(shape.SourceName).AppendLine(" == id</c> in a query compares the reference's own column.</summary>");
        s.Append("    public static bool operator ==(").Append(row).Append(", ").Append(id).AppendLine(") => row is not null && row.Id == id;");
        s.AppendLine();
        s.AppendLine("    /// <summary>Whether <paramref name=\"row\" /> is not the row <paramref name=\"id\" /> names.</summary>");
        s.Append("    public static bool operator !=(").Append(row).Append(", ").Append(id).AppendLine(") => !(row == id);");
        s.AppendLine();
        s.AppendLine("    /// <summary>Whether <paramref name=\"row\" /> is the row <paramref name=\"id\" /> names.</summary>");
        s.Append("    public static bool operator ==(").Append(id).Append(", ").Append(row).AppendLine(") => row == id;");
        s.AppendLine();
        s.AppendLine("    /// <summary>Whether <paramref name=\"row\" /> is not the row <paramref name=\"id\" /> names.</summary>");
        s.Append("    public static bool operator !=(").Append(id).Append(", ").Append(row).AppendLine(") => !(row == id);");
        s.AppendLine();
    }

    // The field shape of each member a list shows by more than its type — a value object's kind and scale, what its
    // property's attributes say — registered for the face, so `Ui.TableColumn.For<OrderRead>(o => o.Total)` reads it
    // without reflection.
    private static void AppendFieldShapes(StringBuilder s, ReadShape shape)
    {
        var shaped = shape.Members.Where(static m => m.Shape is not null).ToList();
        if (shaped.Count == 0)
        {
            return;
        }

        s.AppendLine();
        s.Append("file static class __").Append(shape.Name).AppendLine("Shapes");
        s.AppendLine("{");
        s.AppendLine("    [global::System.Runtime.CompilerServices.ModuleInitializer]");
        s.AppendLine("    internal static void Register() =>");
        s.Append("        global::Rask.Core.Forms.RaskValidation.RegisterFieldShapes(typeof(").Append(shape.FullyQualifiedName)
            .AppendLine("), ShapeOf);");
        s.AppendLine();
        s.AppendLine("    private static global::Rask.Core.Forms.FieldShape? ShapeOf(string property) =>");
        s.AppendLine("        property switch");
        s.AppendLine("        {");
        foreach (var member in shaped)
        {
            s.Append("            ").Append(CodeText.Literal(member.Name)).Append(" => ").Append(member.Shape).AppendLine(",");
        }

        s.AppendLine("            _ => null,");
        s.AppendLine("        };");
        if (FieldShapeHints.UseWithin(shaped.Select(static m => m.Shape!)))
        {
            FieldShapeHints.AppendWithin(s);
        }

        s.AppendLine("}");
    }

    private static void AppendFaceMembers(
        StringBuilder s,
        ReadShape shape,
        List<ReadNavigation> navigations,
        Dictionary<string, List<(string RootReadType, string Name)>> inverses)
    {
        foreach (var member in shape.Members)
        {
            s.Append("    /// <summary>The <c>").Append(member.ColumnName)
                .AppendLine(member.Whole ? "</c> value object, as the columns the write model maps it to.</summary>" : "</c> column.</summary>");
            if (member.Shown is { } shown)
            {
                s.Append("    ").AppendLine(shown);
            }

            s.Append("    public ").Append(member.TypeName).Append(member.Nullable ? "? " : " ")
                .Append(member.Name).Append(" { get; init; }")
                .AppendLine(member is { Nullable: false, IsReferenceType: true } ? " = null!;" : string.Empty);
            s.AppendLine();
        }

        foreach (var navigation in navigations)
        {
            s.Append("    /// <summary>Inferred from <see cref=\"").Append(navigation.ForeignKey)
                .AppendLine("\" />.</summary>");
            s.Append("    public ").Append(navigation.TargetReadType).Append(navigation.Nullable ? "? " : " ")
                .Append(navigation.Name).Append(" { get; init; }")
                .AppendLine(navigation.Nullable ? string.Empty : " = null!;");
            s.AppendLine();
        }

        if (inverses.TryGetValue(shape.FullyQualifiedName, out var roots))
        {
            // Under one root it is always there; under several, only the one the row belongs to is.
            var several = roots.Count > 1;

            foreach (var (rootReadType, name) in roots)
            {
                s.AppendLine(several
                    ? "    /// <summary>The aggregate this is part of, when it is part of this one.</summary>"
                    : "    /// <summary>The aggregate this is part of.</summary>");
                s.Append("    public ").Append(rootReadType).Append(several ? "? " : " ").Append(name)
                    .AppendLine(several ? " { get; init; }" : " { get; init; } = null!;");
                s.AppendLine();
            }
        }

        foreach (var child in shape.Children)
        {
            s.Append("    /// <summary>The <c>").Append(child.Name).AppendLine("</c> of this aggregate.</summary>");
            s.Append("    public global::System.Collections.Generic.List<").Append(child.ChildReadType)
                .Append("> ").Append(child.Name).AppendLine(" { get; init; } = [];");
            s.AppendLine();
        }

        foreach (var collection in shape.ValueCollections)
        {
            s.Append("    /// <summary>The <c>").Append(collection.Name).Append("</c> column")
                .AppendLine(collection.IsValueObject ? ", held as JSON.</summary>" : ".</summary>");
            s.Append("    public global::System.Collections.Generic.List<").Append(collection.ElementTypeName)
                .Append("> ").Append(collection.Name).AppendLine(" { get; init; } = [];");
            s.AppendLine();
        }
    }

    // What a list row's ⋯ menu asks of an archivable aggregate's row: the aggregate's own entries, at the version read.
    private static void AppendArchivableRow(StringBuilder s, ReadShape shape)
    {
        var version = shape.Versioned ? ", Version" : "";
        s.AppendLine("    bool global::Rask.IArchivableRow.MayArchive => global::Rask.Data.GeneratedArchiving.Admits(typeof(" + shape.SourceTypeName + "));");
        s.AppendLine();
        s.AppendLine("    bool global::Rask.IArchivableRow.IsArchived => ArchivedAt is not null;");
        s.AppendLine();
        s.AppendLine("    global::System.Threading.Tasks.Task global::Rask.IArchivableRow.Archive() => " + shape.SourceTypeName + ".Archive(Id" + version + ");");
        s.AppendLine();
        s.AppendLine("    global::System.Threading.Tasks.Task global::Rask.IArchivableRow.Restore() => " + shape.SourceTypeName + ".Restore(Id" + version + ");");
        s.AppendLine();
    }

    private static void AppendReverses(StringBuilder s, List<(string Name, string SourceReadType, string ForeignKey)> reverses)
    {
        foreach (var (name, source, foreignKey) in reverses)
        {
            s.Append("    /// <summary>The <see cref=\"").Append(source).Append("\" /> rows whose <c>").Append(foreignKey)
                .AppendLine("</c> is this one.</summary>");
            s.Append("    public global::System.Collections.Generic.IReadOnlyList<").Append(source).Append("> ").Append(name)
                .Append(" { get; init; } = new global::System.Collections.Generic.List<").Append(source).AppendLine(">();");
            s.AppendLine();
        }
    }

    private static void AppendReadAccess(StringBuilder s, ReadShape shape, bool choices)
    {
        s.Append("/// <summary>Queries <see cref=\"").Append(shape.SourceTypeName)
            .Append("\" /> through its read face, <see cref=\"").Append(shape.FullyQualifiedName).AppendLine("\" />.</summary>");
        // Every terminal ends in a defaulted CancellationToken, so Count() beside Count(predicate) trips
        // RS0026 by construction; .editorconfig turns it off for the same reason, but its [*.cs] never matches a
        // generated tree.
        s.AppendLine("#pragma warning disable RS0026");
        s.Append(shape.Accessibility).Append(" static class ").Append(shape.SourceName).AppendLine("ReadAccess");
        s.AppendLine("{");
        s.Append("    extension(").Append(shape.SourceTypeName).AppendLine(")");
        s.AppendLine("    {");

        var read = shape.FullyQualifiedName;
        var query = Query + "<" + read + ">";
        var open = "global::Rask.Data.GeneratedReadQuery.Of<" + read + ">()";

        s.AppendLine("        /// <summary>Every row, as a query that has not run yet: <c>await Product.All</c>.</summary>");
        s.Append("        public static ").Append(query).Append(" All => ").Append(open).AppendLine(";");
        s.AppendLine();

        foreach (var (summary, signature, call) in Forwarders)
        {
            // Archived() and WithArchived() only where there is an archive to read.
            if (!shape.Archivable && call.IndexOf("Archived(", StringComparison.Ordinal) >= 0)
            {
                continue;
            }

            s.Append("        /// <summary>").Append(summary).AppendLine("</summary>");
            s.Append("        public static ").Append(signature.Replace("{Q}", query).Replace("{R}", read))
                .Append(" =>").AppendLine();
            s.Append("            ").Append(open).Append('.').Append(call).AppendLine(";");
            s.AppendLine();
        }

        if (choices)
        {
            AppendById(s, shape, read, open);
            AppendChoices(s, shape, read, open);
        }

        s.AppendLine("    }");

        if (choices && shape.IsAggregate && HasId(shape))
        {
            AppendAggregateWalk(s, shape, query);
        }

        if (choices)
        {
            AppendStoreSentences(s, shape, read);
        }

        s.AppendLine("}");
    }

    // `await foreach (var x in X.Where(…))`: the aggregates the query of the read face matches, loaded whole a page at a
    // time, each to change and save on its own. A battery's read faces alone (RaskReadFacesOnly) get none: no write of
    // theirs is generated.
    private static void AppendAggregateWalk(StringBuilder s, ReadShape shape, string query)
    {
        var aggregate = shape.SourceTypeName;
        var pages = "global::Rask.Data.AggregatePages<" + aggregate + ">";
        var open = "global::Rask.Data.GeneratedAggregatePages.Of<" + aggregate + ", " + shape.FullyQualifiedName + ", " +
                   shape.IdTypeName + ">(query)";
        const string TokenType = "global::System.Threading.CancellationToken";

        s.AppendLine();
        s.Append("    extension(").Append(query).AppendLine(" query)");
        s.AppendLine("    {");
        s.Append("        /// <summary>Walks every <see cref=\"").Append(aggregate)
            .AppendLine("\" /> the query matches, loaded whole 500 to a page, each to change and save on its own: <c>await foreach (var x in X.Where(…))</c>.</summary>");
        s.Append("        public global::System.Collections.Generic.IAsyncEnumerator<").Append(aggregate).Append("> GetAsyncEnumerator(")
            .Append(TokenType).AppendLine(" cancellationToken = default) =>");
        s.Append("            ").Append(open).AppendLine(".GetAsyncEnumerator(cancellationToken);");
        s.AppendLine();
        s.AppendLine("        /// <summary>The same walk, stopped between two aggregates by <paramref name=\"cancellationToken\" />.</summary>");
        s.Append("        public global::System.Runtime.CompilerServices.ConfiguredCancelableAsyncEnumerable<").Append(aggregate)
            .Append("> WithCancellation(").Append(TokenType).AppendLine(" cancellationToken) =>");
        s.Append("            global::System.Threading.Tasks.TaskAsyncEnumerableExtensions.WithCancellation(").Append(open)
            .AppendLine(", cancellationToken);");
        s.AppendLine();
        s.AppendLine("        /// <summary>Runs <paramref name=\"each\" /> on every aggregate the query matches, one after the other, and saves each one after it.</summary>");
        s.Append("        public global::System.Threading.Tasks.Task ForEach(global::System.Action<").Append(aggregate).AppendLine("> each) =>");
        s.Append("            ").Append(open).AppendLine(".ForEach(each);");
        s.AppendLine();
        s.AppendLine("        /// <summary>Awaits <paramref name=\"each\" /> on every aggregate the query matches, one after the other, and saves each one after it.</summary>");
        s.Append("        public global::System.Threading.Tasks.Task ForEach(global::System.Func<").Append(aggregate)
            .AppendLine(", global::System.Threading.Tasks.Task> each) =>");
        s.Append("            ").Append(open).AppendLine(".ForEach(each);");
        s.AppendLine();
        s.AppendLine("        /// <summary>The same walk, <paramref name=\"size\" /> aggregates to a page instead of 500.</summary>");
        s.Append("        public ").Append(pages).AppendLine(" InPagesOf(int size) =>");
        s.Append("            ").Append(open).AppendLine(".InPagesOf(size);");
        s.AppendLine("    }");
    }

    // The store rules' sentences that name a row, typed by this face: IsUnique(taken => …) on an index of the entity,
    // refs.First of a WhenReferenced<Entity>(refs => …), and WhenMissing(id => …) on a reference to an aggregate. Each
    // forwards to Rask.Data's generic overload, whose type arguments a lambda's untyped parameter could not supply.
    private static void AppendStoreSentences(StringBuilder s, ReadShape shape, string read)
    {
        const string Builders = "global::Microsoft.EntityFrameworkCore.Metadata.Builders.";
        const string Messages = "global::Rask.Data.ViolationMessageBuilderExtensions.";
        var source = shape.SourceTypeName;
        var index = Builders + "IndexBuilder<" + source + ">";

        s.AppendLine();
        s.Append("    extension(").Append(index).AppendLine(" index)");
        s.AppendLine("    {");
        s.AppendLine("        /// <summary>Makes the index unique, and names the row a value collided with in what a violating save fails with.</summary>");
        s.Append("        public ").Append(index).Append(" IsUnique(global::System.Func<").Append(read).AppendLine(", string> message) =>");
        s.Append("            ").Append(Messages).Append("IsUnique<").Append(source).Append(", ").Append(read).AppendLine(">(index, message);");
        s.AppendLine("    }");
        s.AppendLine();
        s.Append("    extension(global::Rask.Data.ReferencingRows<").Append(source).AppendLine("> rows)");
        s.AppendLine("    {");
        s.AppendLine("        /// <summary>The first of the rows that still point at the deleted one, as its read face.</summary>");
        s.Append("        public ").Append(read).Append(" First => (").Append(read).AppendLine(")rows.FirstRow;");
        s.AppendLine("    }");
        AppendNoOverlap(s, source, read);

        if (!shape.IsAggregate || !HasId(shape))
        {
            return;
        }

        var id = shape.IdTypeName;
        var relationship = Builders + "ReferenceCollectionBuilder<" + source + ", TDependent>";
        var entity = Builders + "EntityTypeBuilder<" + source + ">";
        var sentence = "global::System.Func<" + id + ", string> message";

        s.AppendLine();
        s.Append("    extension<TDependent>(").Append(relationship).AppendLine(" relationship)");
        s.AppendLine("        where TDependent : class");
        s.AppendLine("    {");
        s.AppendLine("        /// <summary>Says what a reference set to no row of the tenant in flight is refused with, naming the id it holds.</summary>");
        s.Append("        public ").Append(relationship).Append(" WhenMissing(").Append(sentence).AppendLine(") =>");
        s.Append("            ").Append(Messages).Append("WhenMissing<").Append(source).Append(", TDependent, ").Append(id).AppendLine(">(relationship, message);");
        s.AppendLine("    }");
        s.AppendLine();
        s.Append("    extension(").Append(entity).AppendLine(" entity)");
        s.AppendLine("    {");
        s.AppendLine("        /// <summary>Says what a reference to this entity that names no row of the tenant in flight is refused with, naming the id it holds.</summary>");
        s.Append("        public ").Append(entity).Append(" WhenMissing(").Append(sentence).AppendLine(") =>");
        s.Append("            ").Append(Messages).Append("WhenMissing<").Append(source).Append(", ").Append(id).AppendLine(">(entity, message);");
        s.AppendLine("    }");
    }

    // NoOverlap(key, range, held => …) and NoOverlap(key, from, to, held => …) on the entity, `held` typed by this face.
    private static void AppendNoOverlap(StringBuilder s, string source, string read)
    {
        const string Rule = "global::Rask.Data.NoOverlapBuilder<";
        var entity = "global::Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<" + source + ">";
        var member = "global::System.Linq.Expressions.Expression<global::System.Func<" + source + ", object?>> ";
        var sentence = "global::System.Func<" + read + ", string> message";
        var call = "global::Rask.Data.NoOverlapBuilderExtensions.NoOverlap<" + source + ", " + read + ">(entity, ";

        s.AppendLine();
        s.Append("    extension(").Append(entity).AppendLine(" entity)");
        s.AppendLine("    {");
        s.AppendLine("        /// <summary>No two rows with the same key may overlap in the range; a refused row is told which row it overlaps.</summary>");
        s.Append("        public ").Append(Rule).Append(source).Append("> NoOverlap(").Append(member).Append("key, ").Append(member)
            .Append("range, ").Append(sentence).AppendLine(") =>");
        s.Append("            ").Append(call).AppendLine("key, range, message);");
        s.AppendLine();
        s.AppendLine("        /// <summary>No two rows with the same key may overlap between the two ends; a refused row is told which row it overlaps.</summary>");
        s.Append("        public ").Append(Rule).Append(source).Append("> NoOverlap(").Append(member).Append("key, ").Append(member)
            .Append("from, ").Append(member).Append("to, ").Append(sentence).AppendLine(") =>");
        s.Append("            ").Append(call).AppendLine("key, from, to, message);");
        s.AppendLine("    }");
    }

    // One row by the read face's own Id: `await Driver.Single(id)` throws NotFound naming the id, `SingleOrDefault(id)`
    // answers null — through the tenant in flight, and without an archived row, as every read is.
    private static void AppendById(StringBuilder s, ReadShape shape, string read, string open)
    {
        if (!HasId(shape))
        {
            return;
        }

        var id = shape.IdTypeName;
        var task = "global::System.Threading.Tasks.Task<" + read;
        s.AppendLine("        /// <summary>The row <paramref name=\"id\" /> names; throws <see cref=\"global::Rask.NotFound\" /> when there is none, or it is another tenant's.</summary>");
        s.Append("        public static ").Append(task).Append("> Single(").Append(id).Append(" id, ").Append(Token).AppendLine(") =>");
        s.Append("            global::Rask.Data.GeneratedReadQuery.Single<").Append(read).AppendLine(">(row => row.Id == id, id, cancellationToken);");
        s.AppendLine();
        s.AppendLine("        /// <summary>The row <paramref name=\"id\" /> names, or <c>null</c> when there is none, or it is another tenant's.</summary>");
        s.Append("        public static ").Append(task).Append("?> SingleOrDefault(").Append(id).Append(" id, ").Append(Token).AppendLine(") =>");
        s.Append("            ").Append(open).AppendLine(".SingleOrDefault(row => row.Id == id, cancellationToken);");
        s.AppendLine();
    }

    // A picker's rows (IChoiceSource), by the read face's own Id: an aggregate's, and a child's — read, as every read of
    // a child is, through its parent's tenant. Shown as a string, or as the text a value object holds.
    private static void AppendChoices(StringBuilder s, ReadShape shape, string read, string open)
    {
        if (!HasId(shape))
        {
            return;
        }

        AppendChoices(s, shape.IdTypeName, read, open, "string", "string?");
        AppendChoices(s, shape.IdTypeName, read, open, "global::Rask.Values.Text", "global::Rask.Values.Text?");
    }

    private static void AppendChoices(StringBuilder s, string id, string read, string open, string textType, string detailType)
    {
        var text = "global::System.Linq.Expressions.Expression<global::System.Func<" + read + ", " + textType + ">> text";
        var detail = "global::System.Linq.Expressions.Expression<global::System.Func<" + read + ", " + detailType + ">>? detail = null";
        var row = "global::Rask.ChoiceRow<" + id + ">";
        var source = open + ".Choices(static row => row.Id, text";

        s.AppendLine("        /// <summary>The rows as a picker's choices, each shown as <paramref name=\"text\" />: a page at a time for what was typed, and one by its id.</summary>");
        s.Append("        public static global::Rask.IChoiceSource<").Append(id).Append("> Choices(").Append(text).Append(", ").Append(detail).AppendLine(") =>");
        s.Append("            ").Append(source).AppendLine(", detail);");
        s.AppendLine();
        s.AppendLine("        /// <summary>The row <paramref name=\"id\" /> names, shown as <paramref name=\"text\" />; null for none, or for another tenant's.</summary>");
        s.Append("        public static global::System.Threading.Tasks.Task<").Append(row).Append("?> Choice(").Append(id).Append("? id, ").Append(text)
            .Append(", ").Append(detail).AppendLine(", global::System.Threading.CancellationToken cancellationToken = default) =>");
        s.Append("            id is { } chosen ? ").Append(source).Append(", detail).Find(chosen, cancellationToken) : global::System.Threading.Tasks.Task.FromResult<")
            .Append(row).AppendLine("?>(null);");
        s.AppendLine();
        s.AppendLine("        /// <summary>The page of rows whose <paramref name=\"text\" /> holds <paramref name=\"typed\" />, in the app's text order, how many there are, and the <paramref name=\"picked\" /> rows.</summary>");
        s.Append("        public static global::System.Threading.Tasks.Task<global::Rask.ChoiceRowPage<").Append(id).Append(">> ChoicePage(").Append(text)
            .Append(", string typed, int skip, int take, global::System.Collections.Generic.IReadOnlyCollection<").Append(id)
            .AppendLine(">? picked = null, global::System.Threading.CancellationToken cancellationToken = default) =>");
        s.Append("            ").Append(source).AppendLine(").Page(typed, skip, take, picked, cancellationToken);");
        s.AppendLine();
    }

    private static bool HasId(ReadShape shape) =>
        shape.Members.Any(static member => string.Equals(member.Name, "Id", StringComparison.Ordinal));

    private static string EmitRegistry(List<(ReadShape Shape, List<ReadNavigation> Navigations)> mappings)
    {
        var s = new StringBuilder();
        s.AppendLine("// <auto-generated/>");
        s.AppendLine("#nullable enable");
        s.AppendLine();
        s.AppendLine("namespace Rask.Data.Generated;");
        s.AppendLine();
        s.AppendLine("/// <summary>This assembly's contribution to the Rask read model.</summary>");
        s.AppendLine("file static class __RaskReadModelRegistry");
        s.AppendLine("{");
        s.AppendLine("    [global::System.Runtime.CompilerServices.ModuleInitializer]");
        s.AppendLine("    internal static void Initialize() =>");
        s.Append("        ").Append(Registry).AppendLine(".Replace(typeof(__RaskReadModelRegistry), Entities());");
        s.AppendLine();
        s.Append("    private static ").Append(Mapping).AppendLine("[] Entities() =>");
        s.AppendLine("    [");
        foreach (var (shape, navigations) in mappings)
        {
            AppendMapping(s, shape, navigations);
        }

        s.AppendLine("    ];");
        s.AppendLine("}");

        return s.ToString();
    }

    private static void AppendMapping(StringBuilder s, ReadShape shape, List<ReadNavigation> navigations)
    {
        s.Append("        new ").Append(Mapping).AppendLine("(");
        s.Append("            typeof(").Append(shape.FullyQualifiedName).AppendLine("),");
        s.Append("            typeof(").Append(shape.SourceTypeName).AppendLine("),");
        s.Append("            ").Append(shape.IsAggregate ? "true" : "false").AppendLine(",");
        s.Append("            ").Append(CodeText.Literal(shape.TableName)).AppendLine(",");

        s.AppendLine("            [");
        foreach (var member in shape.Members)
        {
            s.Append("                new global::Rask.Data.ReadColumnMapping(")
                .Append(CodeText.Literal(member.Name)).Append(", ")
                .Append(CodeText.Literal(member.Path)).Append(", ")
                .Append(CodeText.Literal(member.ColumnName))
                .Append(member.Whole ? ", whole: true" : string.Empty).AppendLine("),");
        }

        s.AppendLine("            ],");

        s.AppendLine("            [");
        foreach (var navigation in navigations)
        {
            s.Append("                new global::Rask.Data.ReadReferenceMapping(")
                .Append(CodeText.Literal(navigation.Name)).Append(", typeof(")
                .Append(navigation.TargetReadType).Append("), ")
                .Append(CodeText.Literal(navigation.ForeignKey))
                .Append(navigation.Inverse is null ? string.Empty : ", " + CodeText.Literal(navigation.Inverse))
                .AppendLine("),");
        }

        s.AppendLine("            ],");

        s.AppendLine("            [");
        foreach (var child in shape.Children)
        {
            s.Append("                new global::Rask.Data.ReadChildMapping(")
                .Append(CodeText.Literal(child.Name)).Append(", typeof(")
                .Append(child.ChildReadType).Append("), typeof(")
                .Append(child.ChildWriteType).Append("), ")
                .Append(CodeText.Literal(child.Inverse)).AppendLine("),");
        }

        s.AppendLine("            ],");

        s.AppendLine("            [");
        foreach (var collection in shape.ValueCollections)
        {
            s.Append("                new global::Rask.Data.ReadValueCollectionMapping(")
                .Append(CodeText.Literal(collection.Name))
                .Append(collection.IsValueObject ? ", typeof(" + collection.ElementTypeName + ")" : ", null")
                .AppendLine("),");
        }

        s.AppendLine("            ]),");
    }

    // One file per face, named after the type it reads so a stack trace or a "go to generated" lands
    // somewhere recognisable. The global:: prefix and the dots go, because a hint name is a file name.
    private static string HintName(ReadShape shape) =>
        shape.FullyQualifiedName.Substring("global::".Length).Replace('.', '_') + ".g.cs";
}
