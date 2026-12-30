namespace Rask.Old;

/// <summary>
///     <c>.Placeholder()</c> with no words on <c>Ui.Select</c>: the catalog's "Choose..."
///     (<see cref="Core.Globalization.RaskString.SelectChoose" />), in the reader's language, for a select of options
///     written as children — the words a select given <c>.Choices(…)</c> shows by itself.
/// </summary>
public static class UiSelectPlaceholder
{
    extension<T>(UiSelect<T> select)
    {
        /// <summary>Shows the catalog's "Choose..." while nothing is picked.</summary>
        /// <remarks>
        ///     <code>
        ///     Ui.Select.Bind(() =&gt; model.Country).Placeholder()[countries.Select(c =&gt; Ui.SelectOption.Value(c.Code)[c.Name])]
        ///     </code>
        /// </remarks>
        /// <returns>The select.</returns>
        public UiSelect<T> Placeholder()
        {
            // Through the generated step, so the chain counts the prop as written and its reset leaves it.
            ArgumentNullException.ThrowIfNull(select);
            return select.Placeholder(UiChoices.Placeholder);
        }
    }

    extension<T>(UiSelectMultiple<T> select)
    {
        /// <summary>Shows the catalog's "Choose..." while nothing is picked.</summary>
        /// <returns>The select.</returns>
        public UiSelectMultiple<T> Placeholder()
        {
            // Through the generated step, so the chain counts the prop as written and its reset leaves it.
            ArgumentNullException.ThrowIfNull(select);
            return select.Placeholder(UiChoices.Placeholder);
        }
    }
}
