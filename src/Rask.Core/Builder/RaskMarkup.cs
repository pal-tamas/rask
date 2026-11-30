namespace Rask.Core;

/// <summary>
///     The builder surface, and nothing else: the half of <see cref="Component" /> that carries the framework's chain
///     entries (<c>Div</c>, <c>Span</c>, <c>Input</c>, …), which every component inherits.
/// </summary>
/// <remarks>
///     <para>
///         Every framework entry is a <c>protected static</c> member emitted onto <i>this</i> class, and
///         <see cref="Component" /> derives from it — so the entries exist once, in one place, and every component
///         reaches them by the same rule.
///     </para>
///     <para>
///         Not a base for anything else. Code that is not a component — a test, a fixture, a mail or job handler, a
///         static helper — writes markup through the project's generated <c>Markup</c> class:
///         <c>using static &lt;Root&gt;.Markup;</c> below the file's <c>namespace</c> line. Deriving from this class
///         anywhere else is RASK134, an error: the constructor stays <c>protected</c> only because a public
///         <see cref="Component" /> has to be able to call it.
///     </para>
/// </remarks>
public abstract partial class RaskMarkup
{
    /// <summary>Only a derived type can construct one; nothing here has state to initialise.</summary>
    protected RaskMarkup()
    {
    }
}
