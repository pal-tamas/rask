namespace Rask.Values;

/// <summary>
///     The base of a value object that holds one uploaded file, with its rules declared where it is:
///     <c>public sealed partial record InvoiceScan(Upload File) : FileValue(File, MaxSize: 10.Megabytes, Types: [".pdf", ".jpg"]);</c>
/// </summary>
/// <remarks>
///     <para>
///         The constructor checks the file — given, not empty, at most <c>MaxSize</c>, an extension of <c>Types</c>, and
///         bytes that start the way a file of that extension does (a <c>.pdf</c> with <c>%PDF-</c>; a type without a known
///         signature, a <c>.csv</c>, by its name alone) — and throws a <see cref="Rask.Cqrs.RaskValidationException" />
///         when a rule refuses it. Every check reads the <see cref="Upload" /> already in hand: no I/O, so the value object
///         stays synchronous. The generated half adds <c>InvoiceScan.Create(upload, field)</c>, <c>TryCreate</c> and
///         <c>CreateOptional</c>, as for any value object.
///     </para>
///     <para>
///         A form field over it (an operation's <c>InvoiceScan scan</c> parameter) is a <c>Ui.FilePicker</c> told the rules:
///         its input's <c>accept</c> is <c>Types</c>, and a file too large or of another type is refused in the browser,
///         before it is uploaded, with the value object's own message.
///     </para>
///     <para>
///         <c>Rask:Uploads:InvoiceScan:MaxSize</c> (bytes) and <c>Rask:Uploads:InvoiceScan:Types</c> (a list, or
///         <c>".pdf,.jpg"</c>) in the app's configuration win over what is declared here, which stays the default; they
///         are read once as the host starts.
///     </para>
///     <para>
///         The value object is the file on its way in. An aggregate keeps it as an <c>Attachment</c> —
///         <c>Scan = Attachment.Of(scan)</c> (Rask.Storage) — stored with the row when the operation saves.
///     </para>
/// </remarks>
public abstract record FileValue : Value
{
    /// <summary>Keeps <paramref name="File" /> once the rules the other arguments declare accept it.</summary>
    /// <param name="File">The file as given; the derived record's own positional parameter.</param>
    /// <param name="MaxSize">The most bytes it may hold (<c>10.Megabytes</c>); 0 for no limit of its own.</param>
    /// <param name="Types">
    ///     The extensions it may have — <c>[".pdf", ".jpg"]</c>, the dot and the case as you like — or null for any. Its
    ///     input's <c>accept</c>.
    /// </param>
    /// <param name="Message">
    ///     What a file that breaks a rule declared here — empty, too large, of another type, bytes not of its type — is
    ///     told, said once however many it breaks; or null for the framework's words for each. A missing file is still
    ///     told it is required.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="MaxSize" /> is negative.</exception>
    /// <exception cref="Rask.Cqrs.RaskValidationException">A rule refuses the file.</exception>
#pragma warning disable IDE1006 // PascalCase on purpose: the declaration reads `FileValue(File, MaxSize: …)`, like an attribute's named argument
    protected FileValue(Upload File, long MaxSize = 0, IReadOnlyList<string>? Types = null, string? Message = null)
#pragma warning restore IDE1006
        : base(checkNow: false)
    {
        var rules = UploadLimits.Over(GetType().Name, FileRules.Declared(MaxSize, Types, Message));
        if (DeclaredRules.IsReading)
        {
            DeclaredRules.Note(rules);
        }

        this.File = File;
        if (RowLoading.IsOn)
        {
            return;
        }

        Check(rules.Problems(File));
    }

    /// <summary>The file it holds.</summary>
    public Upload File { get; }

    /// <summary>The file's name.</summary>
    /// <returns>Its name, as the reader's machine called it.</returns>
    public sealed override string ToString() => File?.Name ?? "";
}
