namespace Rask;

/// <summary>What a control of its own, bound to nothing, takes of an element.</summary>
public abstract partial class UiPlain : Component, IFieldControl
{
    /// <summary>Its id.</summary>
    public string? Id { get; set; }

    /// <summary>Classes for it.</summary>
    public string? Class { get; set; }

    /// <summary>Its <c>data-*</c>.</summary>
    public IReadOnlyDictionary<string, string?>? Data { get; set; }

    /// <summary>Its <c>aria-*</c>.</summary>
    public IReadOnlyDictionary<string, string?>? Aria { get; set; }

    /// <summary>Any other attribute of it: <c>.Attributes(("title", "Said on hover"))</c>.</summary>
    public IReadOnlyDictionary<string, string?>? Attributes { get; set; }

    /// <summary>Whether it takes no input.</summary>
    public bool? Disabled { get; set; }

    /// <summary>What it is posted under, in a form of the browser's own.</summary>
    public string? Name { get; set; }

    string IFieldControl.ControlId => Id ?? "";

    LambdaExpression? IFieldControl.Bound => null;

    bool IFieldControl.Locked => Disabled == true;

    bool IFieldControl.Beside => Beside;

    private protected virtual bool Beside => false;

    Component IFieldControl.Over<T>(Expression<Func<T>> bind) => Over(bind);

    private protected abstract Component Over<T>(Expression<Func<T>> bind);
}
