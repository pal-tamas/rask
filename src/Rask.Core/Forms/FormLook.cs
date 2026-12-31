using System.Diagnostics.CodeAnalysis;

namespace Rask.Core.Forms;

// What a form that draws its <form> later was told about it — the steps a Form.Model(m) chain takes — kept until its
// render hands them on: Form.Model(query) and the kit's Ui.Form.
internal sealed class FormLook
{
    public string? Id { get; set; }

    public string? Class { get; set; }

    public string? Style { get; set; }

    public string? ConfirmLeave { get; set; }

    public string? Saved { get; set; }

    public IReadOnlyDictionary<string, string?>? Data { get; set; }

    public IReadOnlyDictionary<string, string?>? Attributes { get; set; }

    /// <summary>Sets one <c>data-{name}</c>.</summary>
    public void SetData(string name, string? value) => Data = new AttrBag(name, value);

    /// <summary>Sets several <c>data-*</c>; an empty list sets none.</summary>
    public void SetData(ReadOnlySpan<(string Name, string? Value)> pairs) => Data = pairs.IsEmpty ? null : new AttrBag(pairs);

    /// <summary>Sets one attribute.</summary>
    public void SetAttributes(string name, string? value) => Attributes = new AttrBag(name, value);

    /// <summary>Sets several attributes; an empty list sets none.</summary>
    public void SetAttributes(ReadOnlySpan<(string Name, string? Value)> pairs) => Attributes = pairs.IsEmpty ? null : new AttrBag(pairs);

    public HTMLFormElement<TModel> Applied<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TModel>(
        HTMLFormElement<TModel> form) =>
        form.Id(Id).Class(Class).Style(Style).Data(Data).Attributes(Attributes).ConfirmLeave(ConfirmLeave).Saved(Saved);
}
