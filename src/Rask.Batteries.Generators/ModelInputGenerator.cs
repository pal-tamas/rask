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
/// Gives every <c>Rask.Data.Aggregate&lt;TId&gt;</c> a form-shaped companion — <c>ProductModel</c> for <c>Product</c> — and
/// the writes that take it: <c>Product.Create(id, model)</c> where the key is the caller's to give,
/// <c>Product.Create(model)</c> where one can be produced without the caller, <c>Product.Update(id, model)</c>, <c>Product.Update(id, apply)</c>
/// and <c>Product.Delete(id, version)</c> — when the aggregate names <c>Deletable</c> or <c>SoftDelete</c>. Every write takes an optional <c>apply</c> (values that do not come
/// from the form) where it builds or edits a row, and an optional <c>db</c> to join a caller's context.
/// </summary>
/// <remarks>
/// <para>
/// The model is a plain mutable class a form binds to, carrying the entity's validation attributes. The
/// writes go through <c>Rask.Data.GeneratedModelWrites</c>, so the change tracker — and with it the audit,
/// soft-delete and domain-event interceptors — sees every one.
/// </para>
/// <para>
/// <b>The model carries no key.</b> It is what a form posts back, so a key on it would be one the client
/// chooses. The id travels beside it — <c>Update(id, model)</c> — and a create takes none.
/// </para>
/// <para>
/// <b>An entity keeps its private setters and needs no <c>partial</c>.</b> Values are written through
/// <c>[UnsafeAccessor]</c> declarations: a direct, compile-time-bound call into the private member, with no
/// reflection for the trimmer to break. A member declared on a generic base is reached through a generic
/// accessor class carrying the base's type parameters AND their constraints, because the runtime matches the
/// accessor against the member's open signature and the compiler checks the constraints of every type the
/// accessor names. Value objects with non-public constructors or setters are rebuilt the same way.
/// </para>
/// </remarks>
[Generator]
public sealed partial class ModelInputGenerator : IIncrementalGenerator
{
    /// <summary>The suffix the generated model takes after the entity's name.</summary>
    internal const string ModelSuffix = GeneratedModelShape.ModelSuffix;

    // The writes a form model takes, read off the Model / CreateModel / UpdateModel traits.
    private const int NoWrites = 0;
    private const int CreateWrite = 1;
    private const int UpdateWrite = 2;
    internal const int AllWrites = CreateWrite | UpdateWrite;

    private const string DataAnnotationsNamespace = "System.ComponentModel.DataAnnotations";
    private const string UnsafeAccessor = "global::System.Runtime.CompilerServices.UnsafeAccessor";
    private const string UnsafeAccessorKind = "global::System.Runtime.CompilerServices.UnsafeAccessorKind";

    private static readonly SymbolDisplayFormat TypeFormat = GeneratedModelShape.TypeFormat;

    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var entities = context.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => node is ClassDeclarationSyntax { BaseList.Types.Count: > 0 },
                static (ctx, ct) => GetEntity(ctx, ct))
            .Where(static entity => entity is not null)
            .Select(static (entity, _) => entity!);

        context.RegisterSourceOutput(
            entities.Collect().Combine(ReadFacesOnly.Of(context)).Combine(FormSeams(context)),
            static (spc, pair) =>
            {
                if (!pair.Left.Right)
                {
                    Emit(spc, pair.Left.Left, pair.Right);
                }
            });
    }

    // ---- discovery ------------------------------------------------------------------------------

    // ---- emit -----------------------------------------------------------------------------------

    private static void Emit(SourceProductionContext context, ImmutableArray<Entity> candidates, Seams seams)
    {
        if (candidates.IsDefaultOrEmpty)
        {
            return;
        }

        // Distinct because a partial entity contributes one candidate per declaration with a base list.
        var entities = candidates.Distinct().OrderBy(static e => e.FullyQualifiedName, StringComparer.Ordinal).ToList();

        var childrenWithAForm = ChildrenWithAForm(entities);

        var reportedStale = new HashSet<StaleRule>();
        var reach = RuleReachOf(entities);
        var typedIds = TypedIdsOf(entities);
        var loadable = LoadableIdsOf(entities, typedIds);

        foreach (var candidate in entities)
        {
            // A child's form surface is the ROOT's, always: its model is carried by the root's form.
            var entity = candidate;

            // A row keyed by several columns exists on a form only as the row its holder's form carries.
            if (candidate.KeyedByParts && !childrenWithAForm.Contains(candidate.FullyQualifiedName))
            {
                continue;
            }

            if (candidate.IsChild)
            {
                entity = candidate with
                {
                    Writes = childrenWithAForm.Contains(candidate.FullyQualifiedName) ? AllWrites : NoWrites,
                };
            }

            switch (entity.Refusal)
            {
                case Refusal.Nested:
                    context.ReportDiagnostic(Diagnostic.Create(
                        Rask083, entity.Location?.ToLocation(), entity.Name, entity.RefusalDetail));
                    continue;
                case Refusal.Clash:
                    context.ReportDiagnostic(Diagnostic.Create(
                        Rask082, entity.Location?.ToLocation(), entity.Name, entity.RefusalDetail));
                    continue;
                case Refusal.CompositeKey:
                    continue;
            }

            ReportFormsOverCompositeChildren(context, entity);

            ReportShapeProblems(context, entity);
            ReportStaleRules(context, entity, reportedStale);
            entity = InThisCompilation(entity, seams, reach, typedIds);
            entity = entity with { LoadsById = entity.IdTypeName is { } id && loadable.Contains(id.TrimEnd('?')) };

            var hint = entity.FullyQualifiedName.Replace("global::", "") + ModelSuffix + ".g.cs";
            context.AddSource(hint, SourceText.From(Render(entity), Encoding.UTF8));
        }
    }

    // A form saves what it carries: a row keyed by several columns that it cannot carry — as a list of ids or of rows —
    // is refused rather than given a form that silently leaves it out.
    private static void ReportFormsOverCompositeChildren(SourceProductionContext context, Entity entity)
    {
        if (entity.Writes == NoWrites)
        {
            return;
        }

        foreach (var held in entity.CompositeChildren)
        {
            var parts = held.Split(['|'], 3);
            context.ReportDiagnostic(Diagnostic.Create(
                CompositeKeyGenerator.Rask106,
                entity.Location?.ToLocation(),
                parts[1],
                $"'{entity.Name}.{parts[0]}' holds it on a form, and {parts[2]}; take 'IHasForm' (or 'IHasCreateForm' / "
                + $"'IHasUpdateForm') off '{entity.Name}' and fill '{parts[0]}' through a method of '{entity.Name}' "
                + $"— {entity.Name}.Update(id, x => x.Fill(…))"));
        }
    }

    // What only the whole compilation knows about one entity: which seams there are to announce through, and
    // what its rows have to be asked.
    private static Entity InThisCompilation(
        Entity entity, Seams seams, Dictionary<string, RuleReach> reach, EquatableArray<string> typedIds) =>
        entity with
        {
            AnnouncesFieldRules = seams.FieldRules,
            RequiredFromCatalog = seams.RequiredSentence,
            DuplicateRowFromCatalog = seams.DuplicateRowSentence,
            ChecksFromCatalog = seams.CheckSentences,
            AnnouncesRequiredFields = seams.FieldRules && seams.RequiredFields,
            AnnouncesOptionalFields = seams.OptionalFields,
            AnnouncesFieldShapes = seams.FieldShapes,
            BorrowsStatedRules = seams.StatedRules,
            TypedIds = typedIds,
            DeclaresUniqueRules = entity.DeclaresUniqueRules && seams.StoreRules,
            ChecksReferences = entity.ChecksReferences && seams.StoreRules,
            ValidatingChildren = new EquatableArray<string>(ChildrenThat(entity, reach, static r => r.Checked)),
        };

    // ---- the incremental model ------------------------------------------------------------------

    private enum Refusal
    {
        None,
        Nested,
        Clash,
        CompositeKey,
    }

    // Who produces the key of a row Create(model) inserts. See KeySourceOf.
    private enum KeySource
    {
        None,
        Caller,
        Store,
        Guid,
    }

    private sealed record Entity(
        string FullyQualifiedName,
        string Name,
        string Namespace,
        string Accessibility,
        string? IdTypeName,
        bool Constructible,
        bool Versioned,
        Write? KeyWrite,
        KeySource KeySource,
        string? KeyFactory,
        bool KeyIsReference,
        SymbolLocation? Location,
        Refusal Refusal,
        string? RefusalDetail,
        EquatableArray<Member> Members,
        EquatableArray<ValueObjectShape> ValueObjects,
        bool IsChild,
        EquatableArray<ChildShape> Children,
        EquatableArray<string> AggregateReferences,
        EquatableArray<string> UnsyncableChildren,
        EquatableArray<ValueCollectionShape> ValueCollections,
        int Writes,
        bool Deletable,
        bool DeclaresUniqueRules = false,
        bool ChecksReferences = false,
        bool AnnouncesFieldRules = true,
        bool RequiredFromCatalog = false,
        bool DuplicateRowFromCatalog = false,
        bool ChecksFromCatalog = false,
        bool AnnouncesRequiredFields = false,
        bool AnnouncesOptionalFields = false,
        bool AnnouncesFieldShapes = false,
        EquatableArray<string> TypedIds = default,
        EquatableArray<string> ValidatingChildren = default,
        EquatableArray<string> CompositeChildren = default,
        EquatableArray<IdListShape> IdLists = default,
        bool KeyedByParts = false,
        ModelOwnRules? OwnRules = null,
        bool BorrowsStatedRules = false,
        bool LoadsById = false)
    {
        public static Entity Refused(string fullyQualifiedName, string name, SymbolLocation? location, Refusal refusal, string detail) =>
            new(fullyQualifiedName, name, "", "public", null, false, false, null, KeySource.None, null, false, location, refusal, detail,
                new EquatableArray<Member>([]), new EquatableArray<ValueObjectShape>([]), false,
                new EquatableArray<ChildShape>([]), new EquatableArray<string>([]), new EquatableArray<string>([]),
                new EquatableArray<ValueCollectionShape>([]), AllWrites, true);
    }

    // A child model exists to carry its ROOT's form — it is the element type of the list the root's model
    // holds — so it follows the root rather than deciding for itself. A child of a root that wants no form
    // gets no model either; a child held by two roots keeps one as long as either still has a form. A grandchild
    // follows its child the same way, at any depth.
    private static HashSet<string> ChildrenWithAForm(List<Entity> entities)
    {
        var withAForm = new HashSet<string>(
            entities
                .Where(static e => !e.IsChild && e.Writes != NoWrites)
                .SelectMany(static e => e.Children.Select(static c => c.ChildTypeName)),
            StringComparer.Ordinal);

        for (var added = true; added;)
        {
            added = false;
            foreach (var child in entities.Where(e => e.IsChild && withAForm.Contains(e.FullyQualifiedName)).ToList())
            {
                foreach (var grandchild in child.Children)
                {
                    added |= withAForm.Add(grandchild.ChildTypeName);
                }
            }
        }

        return withAForm;
    }

    // A collection of values on the form model. The element is carried as its nested model when it is a value
    // object, exactly as a single value object is, so a form binds the same shape either way.
    private sealed record ValueCollectionShape(
        string Name,
        string ElementTypeName,
        ValueObjectShape? ElementModel,
        bool ThroughField,
        string? FieldName,
        string FieldTypeName,
        Write? Replace,
        string? FieldOwnerTypeName);

    /// <summary>One child collection, as the generator needs it: what to emit, and what to write it through.</summary>
    private sealed record ChildShape(
        string Name,
        string ChildTypeName,
        string ChildModelName,
        string ChildIdTypeName,
        bool ThroughField,
        string? FieldName,
        string FieldTypeName,
        Write? Replace,
        string? FieldOwnerTypeName,
        EquatableArray<KeyMatch> KeyParts = default)
    {
        /// <summary>Whether a posted row is matched by its key's parts rather than by an <c>Id</c>.</summary>
        public bool ByParts => KeyParts.Count > 0;
    }

    /// <summary>A part of a row's key its holder does not give: what a posted row is matched by.</summary>
    private sealed record KeyMatch(string Name, string TypeName);

    /// <summary>
    ///     A collection of links on the form as the ids of their one other part — <c>ActivityIds</c> for
    ///     <c>Activities</c> — saved as a set.
    /// </summary>
    private sealed record IdListShape(string Name, ChildShape Collection, string PartName, string PartTypeName, Write PartWrite);

    private sealed record Member(
        string Name,
        ModelMemberRole Role,
        string ModelType,
        bool Nullable,
        ValueObjectShape? ValueObject,
        Write? Write,
        EquatableArray<string> Attributes,
        EquatableArray<string> Checks,
        bool RequiredByType = false,
        bool KeyPart = false,
        string? DeclaredOn = null,
        string? Named = null,
        string? Shape = null,
        bool KeepsEmpty = false,
        string? Stated = null,
        string? Stored = null,
        string? Reference = null)
    {
        /// <summary>The entity member it is read from and written to: its own name, a BelongsTo's too.</summary>
        public string EntityMember => Reference is null ? Stored ?? Name : Name;

        /// <summary>The name the store knows it by: its own, or a BelongsTo's column — <c>VehicleId</c>.</summary>
        public string StoreName => Stored ?? Name;
    }

    private sealed record Write(
        ModelWriteKind Kind,
        string AccessorName,
        string TargetType,
        string ValueType,
        string? TypeParameters,
        string? TypeArguments,
        string Constraints,
        bool ByRef);

    private sealed record ValueObjectShape(
        string ModelName,
        string TypeName,
        ModelValueObjectBuild Build,
        EquatableArray<string> ConstructorOrder,
        EquatableArray<string> ConstructorParameterTypes,
        bool PublicConstructor,
        bool IsValueType,
        bool SingleValue,
        EquatableArray<ValueObjectMember> Members,
        bool HasRule = false,
        EquatableArray<StaleRule> StaleRules = default,
        bool Checked = false,
        string? ValueBase = null,
        bool AllowsEmpty = false);

    private sealed record ValueObjectMember(
        string Name,
        string ModelType,
        bool Nullable,
        ValueObjectShape? ValueObject,
        EquatableArray<string> Attributes,
        string ValueTypeName,
        Write? Write,
        EquatableArray<string> Checks,
        bool RequiredByType,
        string? Named = null,
        string? Shape = null);
}
