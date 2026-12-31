using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.ExceptionServices;

namespace Rask.Core.Forms;

// Public binding API: parses Bind / For expressions into a runtime (owner-instance, PropertyInfo)
// accessor. This is the entry point consumers use to build their own form-bound controls (see the
// MultiSelect sample) — it pairs with Binding.ResolveBindingContext to wire a control to the
// ambient EditContext.
// The body must end in a *property* access — anything that produces a value via a property
// getter/setter. The expression *under* that terminal access can be arbitrary: a parameter
// reference, a foreach-captured local, a chain of member accesses, an array indexer, a
// list/dictionary indexer (compiled as MethodCallExpression on get_Item), …
//
// Supported shapes (terminal property in bold):
//   () => p.**Name**                      simple
//   () => p.Address.**Street**            nested member chain (any depth)
//   () => item.**Name**                   foreach-captured local
//   () => p.Items[i].**Name**             list/array indexer
//   () => p.Settings["smtp"].**Host**     dictionary indexer
//   any combination of the above
//
// Rejected shapes (with a precise rejection message pointing at the workaround):
//   () => p.Items[i]                whole list-item bind — no terminal property
//   () => p.GetName()               method call as terminal
//   () => 1 + 1                     not a member access at all
//   () => SomeStatic.Field          static or non-property member
public static partial class ExpressionAccessor
{
    /// <summary>
    ///     Turns a bind over a nullable value-type property into the non-nullable bind a control over
    ///     <typeparamref name="T" /> takes: <c>() =&gt; model.InStock</c> over a <c>bool?</c> for a checkbox's
    ///     <c>Expression&lt;Func&lt;bool&gt;&gt;</c>. Called by the generated <c>Bind</c> overload.
    /// </summary>
    /// <remarks>
    ///     The body is wrapped in a <c>Convert</c>, which <see cref="Parse" /> strips, so the accessor still
    ///     reads and writes the nullable property itself: a null reads as the control's empty state, and a
    ///     write boxes a <typeparamref name="T" />, which the nullable property takes. The expression is never
    ///     compiled, so the conversion never runs on a null.
    /// </remarks>
    /// <param name="bind">The bind over the nullable property.</param>
    /// <typeparam name="T">The control's value type.</typeparam>
    /// <returns>The same bind, typed for the control.</returns>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public static Expression<Func<T>> NonNullable<T>(Expression<Func<T?>> bind)
        where T : struct
    {
        ArgumentNullException.ThrowIfNull(bind);
        return Expression.Lambda<Func<T>>(Expression.Convert(bind.Body, typeof(T)), bind.Parameters);
    }

    /// <summary>
    ///     Widens a bind expression over a concrete collection — <c>List&lt;T&gt;</c>, <c>T[]</c>,
    ///     <c>HashSet&lt;T&gt;</c> — to the <c>ICollection&lt;T&gt;</c> a multi-value control binds.
    /// </summary>
    /// <remarks>
    ///     The model says which collection it holds, and a control cannot declare an opening per shape without
    ///     one of them being the <b>single</b>-valued control's exact match instead (see the collection openings
    ///     in ComponentFactoryGenerator). The rebuilt expression carries a <c>Convert</c> around the same property
    ///     access, which <see cref="Parse" /> strips — so the accessor still reads and writes the model's own
    ///     property, in its own type.
    /// </remarks>
    public static Expression<Func<ICollection<T>>> AsCollection<TCollection, T>(Expression<Func<TCollection>> bind)
        where TCollection : ICollection<T>
    {
        ArgumentNullException.ThrowIfNull(bind);
        return Expression.Lambda<Func<ICollection<T>>>(
            Expression.Convert(bind.Body, typeof(ICollection<T>)), bind.Parameters);
    }

    /// <summary>
    ///     A field's bind as the control in it takes one: the same, or of a type that differs in <c>?</c> alone.
    /// </summary>
    /// <remarks>As with <see cref="NonNullable{T}" />, the conversion is never run: <see cref="Parse" /> strips it and reads and writes the member itself.</remarks>
    /// <param name="bind">The field's bind.</param>
    /// <param name="control">The control's name, for the message.</param>
    /// <typeparam name="TMember">The member's type.</typeparam>
    /// <typeparam name="T">The control's.</typeparam>
    /// <exception cref="InvalidOperationException">The control does not hold a member of that type. The build says so first (RASK391).</exception>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public static Expression<Func<T>> For<TMember, T>(Expression<Func<TMember>> bind, string control)
    {
        ArgumentNullException.ThrowIfNull(bind);
        if (bind is Expression<Func<T>> same)
        {
            return same;
        }

        if ((Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T)) != (Nullable.GetUnderlyingType(typeof(TMember)) ?? typeof(TMember)))
        {
            throw new InvalidOperationException($"{control} is a control for {Called(typeof(T))}, and the field's member {Parse(bind).Field.FieldName} is {Called(typeof(TMember))}.");
        }

        return Expression.Lambda<Func<T>>(Expression.Convert(bind.Body, typeof(T)), bind.Parameters);

        static string Called(Type type) => Nullable.GetUnderlyingType(type) is { } held ? held.Name + "?" : type.Name;
    }

    public static Accessor Parse(LambdaExpression expression)
    {
        ArgumentNullException.ThrowIfNull(expression);

        var body = expression.Body;
        // Every Convert, not one: a bind lifted by NonNullable over a cast the caller wrote carries two.
        while (body is UnaryExpression { NodeType: ExpressionType.Convert } u)
        {
            body = u.Operand;
        }

        // Indexer access at the body level — covers `IndexExpression` (custom indexers built
        // via Expression.MakeIndex), `BinaryExpression(ArrayIndex)` (arrays), and the special
        // case of List<T>/Dictionary indexers, which the C# compiler lowers to
        // MethodCallExpression on the synthesised `get_Item` method.
        var isIndexerCall = body is MethodCallExpression mce
                            && mce.Method.IsSpecialName
                            && string.Equals(mce.Method.Name, "get_Item", StringComparison.Ordinal);

        if (isIndexerCall
            || body is IndexExpression
            || body is BinaryExpression { NodeType: ExpressionType.ArrayIndex })
        {
            throw new ArgumentException(
                "Bind expression body is an indexer with no terminal property — Rask binds a property of " +
                $"the indexed item, not the item itself. Use '() => model.Items[i].SomeProperty' instead. Got: {expression}",
                nameof(expression));
        }

        if (body is MethodCallExpression methodCall)
        {
            throw new ArgumentException(
                $"Bind expression body is a method call ('{methodCall.Method.Name}'). Bind requires a property, " +
                $"not a method invocation. Got: {expression}",
                nameof(expression));
        }

        if (body is not MemberExpression me || me.Member is not PropertyInfo prop)
        {
            throw new ArgumentException(
                $"Bind expression must end in a property access. Supported shapes include simple " +
                $"properties, nested chains, foreach-captured locals, and indexer access on the inner " +
                $"expression (e.g. '() => model.Items[i].Name'). Got: {expression}",
                nameof(expression));
        }

        if (me.Expression is null)
        {
            throw new ArgumentException(
                $"Bind expression must access an instance property, not a static one. Got: {expression}",
                nameof(expression));
        }

        // A member of a value object of several values the model holds as it is: bound to the member of its draft.
        return DraftOf(me, expression) ?? Plain(me, prop, expression);
    }

    private static Accessor Plain(MemberExpression me, PropertyInfo prop, LambdaExpression expression)
    {
        var target = EvaluateTarget(me.Expression!)
                     ?? throw new InvalidOperationException(
                         $"Bind({expression}) reached null before its last property. Create the object it walks through (e.g. `= new()` on the field) before the form renders.");

        return new Accessor(target, OfTheObject(target, prop)) { Owner = FindRootConstant(me), UnderOptional = RaskValidation.IsUnderOptional(me.Expression) };
    }

    // Bound through an interface, `Company.IRequest r`, a member is the object's own: what it is called, its rules and its type's marks are said there.
    [UnconditionalSuppressMessage(
        "Trimming", "IL2075",
        Justification = "The property is read by the expression through the interface it implements, which keeps it on the object's type.")]
    private static PropertyInfo OfTheObject(object target, PropertyInfo member) =>
        member.DeclaringType?.IsInterface == true
        && target.GetType().GetProperty(member.Name, BindingFlags.Instance | BindingFlags.Public) is { } own
            ? own
            : member;

    /// <summary>The member <paramref name="read" /> ends in, the object's own where it is read through an interface: what is said of it is said there.</summary>
    internal static MemberInfo OwnMember(MemberExpression read) =>
        read is { Member: PropertyInfo { DeclaringType.IsInterface: true } member, Expression: { } holder } && TryEvaluate(holder, out var target) && target is not null
            ? OfTheObject(target, member)
            : read.Member;

    // Evaluates the target sub-expression (everything left of the terminal property) with plain
    // reflection — no Expression.Compile(). Parse runs on every render of every bound control
    // (Input/Select/Textarea/Bs*), so compiling a throwaway lambda per render was pure overhead, and
    // this walks the tree once instead, and needs no runtime code generation under AOT. Covers every
    // documented Bind/For shape: captured closure constants, member chains, foreach-captured locals,
    // and array / list / dictionary indexers. An undocumented shape (e.g. arithmetic inside an index,
    // a method call mid-chain) falls back to compiling the sub-expression — Compile() self-interprets
    // on Mono and is not a RequiresDynamicCode site, so backward compatibility is preserved.
    private static object? EvaluateTarget(Expression e)
    {
        try
        {
            return TryEvaluate(e, out var value) ? value : CompileEvaluate(e);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is { } inner)
        {
            // A property getter / indexer reached by reflection (PropertyInfo.GetValue,
            // MethodInfo.Invoke) wraps its exception in TargetInvocationException; the old
            // Expression.Compile() path surfaced the original (e.g. KeyNotFoundException on a missing
            // dictionary key). Unwrap one level so error handling sees the same exception as before.
            ExceptionDispatchInfo.Throw(inner);
            return null; // unreachable — Throw always throws.
        }
    }

    internal static bool TryEvaluate(Expression e, out object? value)
    {
        switch (e)
        {
            case ConstantExpression c:
                value = c.Value;
                return true;

            case UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } u:
                return TryEvaluate(u.Operand, out value);

            case MemberExpression m:
            {
                object? owner = null;
                if (m.Expression is not null && !TryEvaluate(m.Expression, out owner))
                {
                    value = null;
                    return false;
                }

                switch (m.Member)
                {
                    case FieldInfo f:
                        value = f.GetValue(owner);
                        return true;
                    case PropertyInfo p:
                        value = p.GetValue(owner);
                        return true;
                    default:
                        value = null;
                        return false;
                }
            }

            // Array element: p.Items[i] where Items is T[].
            case BinaryExpression { NodeType: ExpressionType.ArrayIndex } b
                when TryEvaluate(b.Left, out var arrObj) && arrObj is Array arr
                     && TryEvaluate(b.Right, out var idxObj) && idxObj is not null:
                value = arr.GetValue(Convert.ToInt32(idxObj, CultureInfo.InvariantCulture));
                return true;

            // Custom indexer via Expression.MakeIndex.
            case IndexExpression { Indexer: { } indexer, Object: { } indexed } ix
                when TryEvaluate(indexed, out var idxObj) && idxObj is not null
                     && TryEvaluateAll(ix.Arguments, out var idxArgs):
                value = indexer.GetValue(idxObj, idxArgs);
                return true;

            // List<T> / Dictionary indexer: the C# compiler lowers these to a get_Item call.
            case MethodCallExpression { Method: { IsSpecialName: true, Name: "get_Item" }, Object: { } receiver } mc
                when TryEvaluate(receiver, out var obj) && obj is not null
                     && TryEvaluateAll(mc.Arguments, out var args):
                value = mc.Method.Invoke(obj, args);
                return true;

            default:
                value = null;
                return false;
        }
    }

    private static bool TryEvaluateAll(System.Collections.ObjectModel.ReadOnlyCollection<Expression> exprs, out object?[] values)
    {
        values = new object?[exprs.Count];
        for (var i = 0; i < exprs.Count; i++)
        {
            if (!TryEvaluate(exprs[i], out values[i]))
            {
                return false;
            }
        }

        return true;
    }

    // Fallback for the rare undocumented shape. Not a RequiresDynamicCode/IL3050 site — Expression
    // .Compile() falls back to the expression interpreter when the runtime can't emit code.
    private static object? CompileEvaluate(Expression e) =>
        Expression.Lambda<Func<object>>(Expression.Convert(e, typeof(object))).Compile()();

    // Walks an expression chain down to its root captured constant and returns its value. For a binding
    // authored in a component as `() => _model.Field`, the field/`this` access compiles to a chain ending
    // in a ConstantExpression holding the component instance — so this returns that component (the
    // *consumer* that owns the binding). When the binding closes over a local instead (the value is a
    // compiler closure, not a component), it returns that — callers treat a non-Component result as "no
    // owner". This is the bound-mode analogue of a callback delegate's Target.
    private static object? FindRootConstant(Expression? e)
    {
        while (e is not null)
        {
            switch (e)
            {
                case ConstantExpression c:
                    return c.Value;
                case MemberExpression m:
                    e = m.Expression;
                    break;
                case UnaryExpression u:
                    e = u.Operand;
                    break;
                case BinaryExpression { NodeType: ExpressionType.ArrayIndex } b:
                    e = b.Left;
                    break;
                case MethodCallExpression { Object: { } obj }:
                    e = obj; // list/dictionary indexer (get_Item)
                    break;
                default:
                    return null;
            }
        }

        return null;
    }

    // Target is the resolved owner instance; Getter/Setter read and write the terminal property on it.
    // Caveat: if the target is a value type (e.g. binding `() => structLocal.Field`), Target is a boxed
    // copy, so Setter writes to that copy, not the original — value-type targets are read-only in practice.
    // Bind to properties of reference-type models (the normal case) for round-tripping writes.
    public sealed record Accessor(object Target, PropertyInfo Property)
    {
        /// <summary>Reads the terminal property off <see cref="Target" />.</summary>
        /// <remarks>
        ///     A method rather than the <c>Func&lt;object?&gt;</c> this used to carry. The delegate held
        ///     nothing the record did not already have — it closed over the same <c>Target</c> and
        ///     <c>Property</c> — and building it cost a display class and two delegates on <b>every
        ///     Parse</b>, which is every render of every bound control. Every call site reads
        ///     <c>acc.Getter()</c> either way (#793). A member an <see cref="IUnsetMembers" /> model holds empty reads as
        ///     null until it is set, so a control shows it empty and a required one is refused — and so does a typed id
        ///     another model holds without <c>?</c> while it is at its default, which names no row (<see cref="TypedIds" />).
        /// </remarks>
        public object? Getter()
        {
            if (Target is IUnsetMembers unset)
            {
                return unset.IsUnset(Property.Name) ? null : Property.GetValue(Target);
            }

            var value = Property.GetValue(Target);
            return value is not null && TypedIds.Is(Property.PropertyType) && TypedIds.IsUnset(value) ? null : value;
        }

        /// <summary>Writes the terminal property on <see cref="Target" />.</summary>
        /// <remarks>See <see cref="Getter" /> for why this is a method and not an <c>Action</c>.</remarks>
        public void Setter(object? value) => Property.SetValue(Target, value);

        public Type PropertyType => Property.PropertyType;
        public string PropertyName => Property.Name;
        public FieldIdentifier Field => new(Target, Property.Name);

        // The component that authored the bind expression (the closure root, when it is a component) —
        // used to re-render the consumer on a two-way write so derived UI outside the control/Form
        // updates without any StateHasChanged. Null when the binding closed over a non-component root.
        public object? Owner { get; init; }

        // Whether the expression walks through an object that may be left wholly empty
        // (RaskValidation.RegisterOptionalFields): nothing under one is required, and its type's rules are asked
        // only about a value that was filled in.
        internal bool UnderOptional { get; init; }
    }
}
