using System.Diagnostics.CodeAnalysis;
using Rask.Core.Forms;

namespace Rask.Core;

#pragma warning disable CA1707, S101, IDE1006 // the generated seed's name, which this half only extends
// The opening of a form the generator cannot infer from HTMLFormElement<TModel>: over a query rather than a model. As an
// instance method beside the generated `Model<TModel>(TModel)` it is the more specific overload, so `Form.Model(query)`
// reaches it and `Form.Model(model)` still reaches the form over a model.
public readonly partial struct RaskSeed_Form
#pragma warning restore CA1707, S101, IDE1006
{
    /// <summary>
    ///     A form over what <paramref name="query" /> reads — <c>Query(() =&gt; Company.UpdateRequest.Of(Id))</c> — editing
    ///     a working copy of it: <c>Form.Model(Model).OnSubmit(r =&gt; Company.Update(Id, r))[r =&gt; […]]</c>. A re-read is
    ///     taken in silently while the copy is untouched, and the reader's input kept under "Someone changed this
    ///     meanwhile." once it is not — see <see cref="QueryForm{T}" />.
    /// </summary>
    /// <typeparam name="T">What the query reads.</typeparam>
    /// <param name="query">The query the copy is taken from.</param>
    /// <returns>The form; its content goes in its indexer.</returns>
    public QueryForm<T> Model<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>(Query<T> query)
        where T : class =>
        QueryForm<T>.Made(query, _key);
}
