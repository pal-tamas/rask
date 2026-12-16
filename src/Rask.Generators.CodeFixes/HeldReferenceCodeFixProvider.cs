using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.CodeFixes;

// Quick-fix for RASK269 (another aggregate's or its child's typed id stored by hand, an error) and RASK196 (its plain key, a suggestion). `public VehicleId? VehicleId { get; private set; }` becomes
// `public References<Vehicle>? Vehicle { get; private set; }` — optional when the id was nullable, required when it was not —
// and every use of the id across the solution follows (HeldReferencePlan): `VehicleId = id` is `Vehicle = id`, a read is
// `Vehicle?.Id`, a comparison `Vehicle == id`, an index or a column name is the reference's, and the hand-written
// `HasOne<Vehicle>().WithMany().HasForeignKey(…)` goes — or becomes `Reference(f => f.Vehicle)` where it says more than
// Rask does by itself (an OnDelete, a constraint name). A hand-written `Vehicle` navigation to the same aggregate goes too.
//
// Offered only for an id named `{X}Id`, whose reference `X` keeps its column — the analyzer leaves the properties off any
// other — and withheld when a use could not keep its meaning mechanically: HeldReferencePlan says which.
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(HeldReferenceCodeFixProvider))]
[Shared]
public sealed class HeldReferenceCodeFixProvider : CodeFixProvider
{
    // The analyzer's property keys (Rask.Batteries.Generators' HeldReferenceAnalyzer), repeated: this assembly cannot
    // reference that one.
    private const string NavigationProperty = "Navigation";
    private const string TargetProperty = "Target";

    private const string Title = "Declare the reference as a References";

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["RASK269", "RASK196"];

    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var diagnostic = context.Diagnostics[0];
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        if (root?.FindNode(diagnostic.Location.SourceSpan).FirstAncestorOrSelf<PropertyDeclarationSyntax>() is not { } node ||
            !diagnostic.Properties.TryGetValue(NavigationProperty, out var navigation) || navigation is null ||
            !diagnostic.Properties.TryGetValue(TargetProperty, out var target) || target is null ||
            await HeldReferencePlan.MakeAsync(context.Document, node, navigation, target, context.CancellationToken).ConfigureAwait(false) is null)
        {
            return;
        }

        context.RegisterCodeFix(
            CodeAction.Create(Title, ct => FixAsync(context.Document, node, navigation, target, ct), diagnostic.Id + "_References"),
            diagnostic);
    }

    private static async Task<Solution> FixAsync(
        Document document, PropertyDeclarationSyntax node, string navigation, string target, CancellationToken cancellationToken) =>
        await HeldReferencePlan.MakeAsync(document, node, navigation, target, cancellationToken).ConfigureAwait(false) is { } plan
            ? await plan.ApplyAsync(cancellationToken).ConfigureAwait(false)
            : document.Project.Solution;
}
