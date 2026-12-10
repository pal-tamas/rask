using System.Collections.Concurrent;
using System.ComponentModel;
using System.Linq.Expressions;

namespace Rask.Data;

/// <summary>
///     The path each read face's <see cref="HasOne{TTarget}" /> and <see cref="BelongsToThrough{TTarget, TVia}" /> navigation
///     stands for, handed over by the generated read face as its assembly loads: what a query reads it as, and what an
///     <c>Include</c> of it loads.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class HasOnePaths
{
    private static readonly ConcurrentDictionary<(Type Face, string Navigation), (LambdaExpression Read, string Include)> Declared = new();

    /// <summary>Whether any read face declared one: a query of an app with none is left untouched.</summary>
    internal static bool Any => !Declared.IsEmpty;

    /// <summary>Records <paramref name="navigation" /> of <typeparamref name="TFace" />. Called by generated code.</summary>
    /// <typeparam name="TFace">The read face declaring it — <c>PistolRead</c>.</typeparam>
    /// <typeparam name="TTarget">The read face it reads — <c>TankRead</c>.</typeparam>
    /// <param name="navigation">Its name — <c>Tank</c>.</param>
    /// <param name="read">The navigations it is read through — <c>p =&gt; p.TankPistols.Select(l =&gt; l.Tank).FirstOrDefault()</c>.</param>
    /// <param name="include">The same as an include path — <c>TankPistols.Tank</c>.</param>
    public static void Declare<TFace, TTarget>(string navigation, Expression<Func<TFace, TTarget?>> read, string include)
        where TFace : class
        where TTarget : class
    {
        ArgumentNullException.ThrowIfNull(navigation);
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(include);
        Declared[(typeof(TFace), navigation)] = (read, include);
    }

    /// <summary>The path <paramref name="navigation" /> of <paramref name="face" /> stands for, or null when it is none.</summary>
    internal static (LambdaExpression Read, string Include)? Find(Type face, string navigation) =>
        Declared.TryGetValue((face, navigation), out var path) ? path : null;
}
