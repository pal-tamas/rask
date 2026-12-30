namespace Rask;

/// <summary>
///     A row put away but kept: out of every list and picker, still named where it was used, and no longer written. What a write to it
///     is refused with.
/// </summary>
/// <remarks>
///     <para>
///         Declare <c>ArchivedAt</c> and open <c>Archive</c> and <c>Restore</c>, as <c>Delete</c> is opened. A row that says so has no need
///         of a delete.
///     </para>
///     <list type="table">
///         <listheader><term>Write</term><description>You read</description></listheader>
///         <item><term><c>Van.Where(…)</c></term><description>those in use</description></item>
///         <item><term><c>Van.Where(…).Archived()</c></term><description>the archived ones alone</description></item>
///         <item><term><c>Van.Where(…).Archived(only)</c></term><description>either, by a switch on the page</description></item>
///         <item><term><c>Van.Where(…).WithArchived()</c></term><description>both</description></item>
///         <item><term><c>trip.Van.Name</c>, inside a query</term><description>the van, archived or not</description></item>
///     </list>
///     <para>
///         <c>Find</c> loads an archived row too, so that it can be shown and restored. Every other write to it is refused with <c>Archived</c>:
///         restore first, change afterwards.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Adding an <c>IsDeleted</c> of your own and forgetting it in one query. This one is left out until a query asks for it.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// public sealed partial record VanName(string Value) : Text(Value, MaxLength: 60);
///
/// public sealed partial class Van : Aggregate<VanId>
/// {
///     public VanName Name { get; private set; }
///     public Moment? ArchivedAt { get; }
///
///     public static Task<Van> Create(VanName name) => Create<Van>(() => new Van { Name = name });
///
///     public new void Archive() => base.Archive();
///
///     public new void Restore() => base.Restore();
/// }
///     ]]></code>
///     <para>Anywhere in the app:</para>
///     <code><![CDATA[
/// var van = await Van.Create(VanName.Create("The blue one"));
/// await Van.Archive(van.Id);
///
/// var put = await Van.OrderBy(v => v.Name).Archived();
/// await Van.Restore(van.Id);
///     ]]></code>
/// </example>
/// <page address="archiving" title="Archiving" group="Data" order="14" steps="none" search="Soft delete in EF Core: archive a row and restore it" />
#pragma warning disable CA1710 // named by what happened, as Stale is (contributing/api-style.md); an Exception suffix would read worse at every throw and catch
#pragma warning disable RCS1194 // a refusal is built from its sentence, never from a bare message
public sealed class Archived : Conflict
#pragma warning restore RCS1194
#pragma warning restore CA1710
{
    private readonly string _sentence;

    internal Archived(string sentence) => _sentence = sentence;

    /// <inheritdoc />
    public override string Sentence => _sentence;
}
