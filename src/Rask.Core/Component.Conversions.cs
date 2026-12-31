using System.Buffers;
using System.Globalization;
using System.Runtime.CompilerServices;
using Rask.Core.Components;
using Rask.Core.Forms;

namespace Rask.Core;

public abstract partial class Component
{
    // Collection-expression builder targeted by the [CollectionBuilder] attribute above. A
    // `Render()`/`Head` body written as `[Doctype(), Html(...)]` lands here and is wrapped in a
    // (tagless, internal) Fragment so the whole render pipeline keeps operating on a single
    // Component. Public because the compiler emits this call at each collection-expression site,
    // including in user assemblies where Fragment is not visible. NOT named `Create`: that would
    // shadow a user component named `Create` (its generated factory) via base-member lookup.
    public static Component RaskFragment(ReadOnlySpan<Component?> items) => new Fragment(items.ToArray());

    // A form control's chain that has not said where its value lives, as a child of a field that gives it the field's member. Public for the
    // generated conversion alone, in the app's assembly.
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public static Component RaskUnbound(IUnboundControl control) => new UnboundControl(control);

    // Heterogeneous-literal children: `Div()["Score: ", 42, Span()]`. These implicit conversions
    // (formerly on the deleted `Component` struct) let strings/primitives/dates flow into a children
    // list as auto-created Text nodes. Value types render with InvariantCulture so the HTML stays
    // locale-independent and byte-stable for the diff codec — matching Forms/Binding and
    // RouteValueParser. Narrower integer types widen to `int`; `char` renders the character.
    // Accepts string? so a nullable expression (e.g. `entity.Value?.ToString()`) can flow straight into
    // a children list; null becomes an empty text node rather than forcing callers to write `?? ""`.
    public static implicit operator Component(string? text) => new Text { Value = text ?? "" };

    public static implicit operator Component(int value) => Format(value);

    public static implicit operator Component(long value) => Format(value);

    public static implicit operator Component(double value) => Format(value);

    public static implicit operator Component(float value) => Format(value);

    public static implicit operator Component(decimal value) => Format(value);

    public static implicit operator Component(bool value) => new Text { Value = value ? "True" : "False" };

    public static implicit operator Component(char value) => new Text { Value = value.ToString() };

    public static implicit operator Component(Guid value) => new Text { Value = value.ToString() };

    public static implicit operator Component(DateOnly value) => Format(value);

    public static implicit operator Component(TimeOnly value) => Format(value);

    public static implicit operator Component(DateTime value) => Format(value);

    public static implicit operator Component(DateTimeOffset value) => Format(value);

    public static implicit operator Component(TimeSpan value) => Format(value);

    /// <summary>
    ///     A value object, written for the reader as <see cref="Rask.Format" /> writes what it holds — a moment on the wall
    ///     clock of <see cref="Clock.Zone" />, a day, a number in the visitor's culture, a text as its text — so a read
    ///     face's row is markup as it is: <c>Dd[vehicle.Plate]</c>, <c>Ui.TableCell[parcel.Moment]</c>.
    /// </summary>
    /// <remarks>A value object of several values is written as its own <see cref="object.ToString" />; none is an empty text.</remarks>
    /// <param name="value">The value object, or null.</param>
    public static implicit operator Component(Rask.Values.Value? value) => new Text { Value = Rask.Format.Value(value) };

    private static Text Format<T>(T value)
        where T : IFormattable =>
        new Text { Value = value.ToString(null, CultureInfo.InvariantCulture) };
}
