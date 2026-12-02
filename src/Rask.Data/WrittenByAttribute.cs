namespace Rask.Data;

/// <summary>
///     Obsolete — <c>[Authorize(Roles = …)]</c> on a base class says it now. Names who may write every aggregate that carries this type — a base class or an interface it implements:
///     <c>[WrittenBy("admin")] public interface ISharedBy&lt;T&gt;</c>. Every write that names no roles of its own asks
///     them, as <c>b.Writes(roles: …)</c> in the aggregate's own <c>Configure</c> does, which overrides it.
/// </summary>
/// <param name="roles">The roles that admit, comma-separated as <c>[Authorize(Roles = …)]</c> takes them.</param>
/// <remarks>
///     For a trait a framework or a shared kernel gives its aggregates — a catalog every tenant reads but only an
///     administrator changes — so the rule is on the trait, not repeated in each <c>Configure</c>. Read by the generator
///     that writes the entries, so it costs nothing at run time.
/// </remarks>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Interface, Inherited = true, AllowMultiple = false)]
#pragma warning disable S1133 // Deprecated on purpose: RASK216's quick-fix moves it to [Authorize]; it goes at the next release.
[Obsolete(
    "Who may write an aggregate is its [Authorize]: [Authorize(Roles = …)] on the base class (its quick-fix moves it); an interface cannot carry it, so a trait's default goes on a base class or an AuthorizeAttribute of the app's own that allows interfaces.",
    DiagnosticId = OperationBuilderExtensions.RolesObsoleteId,
    UrlFormat = "https://github.com/pal-tamas/rask/blob/main/docs/diagnostics.md#rask216")]
#pragma warning restore S1133
public sealed class WrittenByAttribute(string roles) : Attribute
{
    /// <summary>The roles that admit, comma-separated; any one is enough.</summary>
    public string Roles { get; } = roles;
}
