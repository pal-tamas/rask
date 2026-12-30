using Rask.Values;

namespace Rask.Old;

// A select bound to a code with no options written: Ui.Select.Bind(() => model.PackageType) offers the code's values by
// their names, as an enum's options are written out by the page.
public abstract partial class UiSelectControl<T>
{
    /// <summary>The code's values as options, an empty one first where nothing is an answer; null for any other type.</summary>
    private IEnumerable<Component?>? CodeOptions()
    {
        var held = Current();
        if (Search is not null || UiCodeOptions.Of(typeof(T), held.Cast<object?>()) is not { } codes)
        {
            return null;
        }

        var none = !IsMultiple && (held.Count == 0 || UiChoices.MayBeEmpty(Bound, typeof(T))) ? Ui.SelectOption.Key("").Value(null)[""] : null;
        return [none, .. codes.Select(static code => (Component?)Ui.SelectOption.Key(code.Value).Value(code)[code.Name])];
    }
}
