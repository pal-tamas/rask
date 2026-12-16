using System.Linq.Expressions;
using Rask.Core.Forms;
using Rask.Core.Globalization;
using Rask.Values;

namespace Rask;

/// <summary>
///     One file, bound to a form's member — what <c>Ui.Field.Bind(() =&gt; f.Scan)</c> draws for an <see cref="Upload" />
///     member: Flux's file upload and the file it holds, under one label, with the field's message under it.
/// </summary>
/// <remarks>
///     <para>
///         It is <see cref="UiFileUpload" /> and <see cref="UiFileUploadDropzone" /> while it is empty, and the chosen
///         file's <see cref="UiFileItem" /> with a remove button once a file is picked. The file is read into memory as it
///         is picked (<see cref="Upload" />), so it is still there when the form is submitted; a file larger than
///         the member's <c>MaxSize</c> (else <see cref="Upload.DefaultMaxSize" />) is refused there and then, under the field.
///     </para>
///     <para>
///         Bound to a field of a file value object — an operation's <c>InvoiceScan scan</c> parameter, declared
///         <c>FileValue(File, MaxSize: 10.Megabytes, Types: [".pdf", ".jpg"])</c> — it is told the value object's rules: its
///         input's <c>accept</c> is the types, and a file too large or of another type is refused before a byte of it is
///         read (in the browser, before it is uploaded), with the value object's own message under the field. For an
///         operation that takes an <c>Attachment</c>, the file is stored with the row when the operation saves, and a file
///         the store refuses — too large, a type it does not allow — is told under this field.
///     </para>
/// </remarks>
internal sealed partial class UiFileField : Component, IFormControl<Upload?>, IUiFormControl
{
    private string? _refused;

    /// <summary>The label over it.</summary>
    public string? Label { get; set; }

    /// <summary>Help text between the label and the upload.</summary>
    public string? Description { get; set; }

    /// <summary>Flux's <c>badge</c>, beside the label.</summary>
    public string? Badge { get; set; }

    /// <summary>False: the message under it is left to a <c>Ui.Error</c> of your own.</summary>
    public bool? ShowValidation { get; set; }

    /// <inheritdoc cref="IUiFormControl.AriaRequired" />
    public Fn<bool>? AriaRequired { get; set; }

    /// <summary>Takes no file and draws the upload muted.</summary>
    public bool? Disabled { get; set; }

    /// <inheritdoc />
    public Expression<Func<Upload?>>? Bind { get; set; }

    /// <inheritdoc />
    public Validator<Upload?>? Validate { get; set; }

    /// <inheritdoc />
    public Callback<Upload?> AfterBind { get; set; }

    /// <inheritdoc />
    public Upload? Value { get; set; }

    /// <inheritdoc />
    public Callback<Upload?> OnChange { get; set; }

    /// <inheritdoc />
    string IUiFieldControl.ControlId => UiFieldId.Derive(this, id: null, Bind, Label);

    /// <inheritdoc />
    LambdaExpression? IUiFieldControl.Bound => Bind;

    /// <inheritdoc />
    string? IUiFormControl.DescriptionTrailing => null;

    /// <inheritdoc />
    bool? IUiFormControl.Invalid => _refused is null ? null : true;

    /// <inheritdoc />
    protected override Component? Render()
    {
        var (accessor, context, current) = UiFormCommit.Resolve<Upload?>(this);
        var field = UiWithField.For(this, Label, Description, badge: Badge, invalid: _refused is not null, error: _refused);
        var shape = Shape;

        // A file stored with the row, which the field never holds: a × takes it away on save (an operation's nullable Attachment).
        var clear = current is null && Disabled != true ? UiStoredClear.Of(Bind, field.ControlId) : null;
        Component control = current is { } picked
            ? Ui.FileItem.Key("picked").Heading(picked.Name).Size(picked.Size).Invalid(_refused is not null).Actions(Removal(picked, accessor, context))
            : clear switch
            {
                { IsCleared: true } => Div[Dropzone(field, shape, accessor, context, locked: true), clear.Cleared()],
                { } stored => Div.Class("flex items-start gap-2")[Div.Class("flex-1")[Dropzone(field, shape, accessor, context, locked: false)], stored.Clear()],
                _ => Dropzone(field, shape, accessor, context, locked: false),
            };

        return field.Wrap(Div.Data("ui-file-field", "")[control]);
    }

    // The upload says what the picker's member needs: it is bound to nothing itself.
    private Component Dropzone(UiWithField field, FieldShape? shape, ExpressionAccessor.Accessor? accessor, EditContext? context, bool locked) =>
        Context.Provide(UiRequiredPart.Of(field.Required))[
            Ui.FileUpload.Key("upload").Id(field.ControlId).Accept(shape?.Accept).Disabled(Disabled == true || locked)
                .OnFiles(files => Pick(files, shape, accessor, context))[
                Ui.FileUploadDropzone.Inline(true)
            ]];

    // What the bound member's field is told: a file value object's rules, or nothing for a plain Upload member.
    private FieldShape? Shape => Bind is { } bind ? RaskValidation.ShapeOf(ExpressionAccessor.Parse(bind)) : null;

    private UiFileItemRemove? Removal(Upload picked, ExpressionAccessor.Accessor? accessor, EditContext? context) =>
        Disabled == true
            ? null
            : Ui.FileItemRemove.AriaLabel(RaskStrings.Get(RaskString.FileItemRemove, "Remove file") + ": " + picked.Name)
                .OnClick(() => Remove(accessor, context));

    // Refused by its name and size before a byte is read — in the browser, before it is uploaded — else read while the
    // browser's handle is open, so the form still has it when it is submitted.
    private async Task Pick(IReadOnlyList<IRaskFile> files, FieldShape? shape, ExpressionAccessor.Accessor? accessor, EditContext? context)
    {
        if (files.Count == 0)
        {
            return;
        }

        if (shape?.FileRefusal?.Invoke(files[0].Name, files[0].Size) is { } refusal)
        {
            _refused = refusal;
            return;
        }

        try
        {
            var picked = await Upload.Read(files[0], shape?.MaxSize ?? Upload.DefaultMaxSize, CancellationToken).ConfigureAwait(false);
            _refused = null;
            await UiFormCommit.CommitAsync(this, accessor, context, picked).ConfigureAwait(false);
        }
        catch (IOException)
        {
            _refused = RaskStrings.Get(RaskString.FileTooLarge, "The file is too large.");
        }
    }

    private Task Remove(ExpressionAccessor.Accessor? accessor, EditContext? context)
    {
        _refused = null;
        return UiFormCommit.ClearAsync(this, accessor, context);
    }
}
