using System.Globalization;
using System.Runtime.CompilerServices;

namespace Rask.Values;

/// <summary>
///     From one moment to another, the end left open if you like: a booking, a price's validity. Add <c>Exclusive</c> and the database
///     lets no two of them overlap.
/// </summary>
/// <remarks>
///     <para>
///         The type arguments say among which rows: <c>Exclusive&lt;Room></c> is one booking at a time in each room, and
///         <c>Exclusive&lt;Room, Tenant></c> keeps the customers apart as well. A save that overlaps is refused under the range's own
///         field, naming the row it met, and a form says so before the save.
///     </para>
///     <list type="table">
///         <listheader><term>Base</term><description>Its end</description></listheader>
///         <item><term><c>Range</c></term><description>is not part of it: one may end at 10:00 and the next begin then</description></item>
///         <item><term><c>DateRange</c></term><description>is its last day: the next begins the day after</description></item>
///     </list>
///     <para>
///         A range may also be of numbers, with bounds: <c>record Trip(int Start, int End) : Range(Start, End, Strict: true)</c> refuses
///         an end that is not after the start.
///     </para>
///     <para>
///         With no end it goes on for ever. A rule for some rows only is <c>ExclusiveWhen&lt;Booking></c>, whose <c>When</c> says which.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Looking for an overlap with a query before the save. Two people pass that at the same moment; the database lets one in.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// public sealed partial record RoomName(string Value) : Text(Value, MaxLength: 50);
/// public sealed partial record Stay(DateTime From, DateTime? To) : Range(From, To), Exclusive<Room>;
///
/// public sealed partial class Room : Aggregate<RoomId>
/// {
///     public RoomName Name { get; private set; }
///
///     public static Task<Room> Create(CreateRequest r) => Create<Room>(r);
/// }
///
/// public sealed partial class Booking : Aggregate<BookingId>
/// {
///     public BelongsTo<Room> Room { get; private set; }
///     public Stay Stay { get; private set; }
///
///     public static Task<Booking> Create(CreateRequest r) => Create<Booking>(r);
/// }
///     ]]></code>
/// </example>
/// <page address="ranges" title="Ranges that may not overlap" group="Data" order="23" steps="none" search="No overlapping bookings: exclusive ranges in EF Core" />
public abstract record Range : Value
{
    // The derived record's members its ends are read from (`From`, `To`), as its constructor handed them over: what
    // Format.Value writes the range with. Names, not values, so a `with` that changes an end keeps them true.
    private readonly string? _startMember;
    private readonly string? _endMember;

    /// <summary>Checks the range the derived record holds.</summary>
    /// <param name="Start">The start; the derived record's own positional member.</param>
    /// <param name="End">The end, or null for a range open at its end.</param>
    /// <param name="Strict">Whether the end must be after the start, rather than at least the start.</param>
    /// <param name="Min">The least either end may be, of the ends' type (a number is converted to it); or null.</param>
    /// <param name="Max">The greatest either end may be, of the ends' type (a number is converted to it); or null.</param>
    /// <param name="Message">
    ///     What a range that breaks a rule declared here is told, under the member it is about and said once there however many it breaks; or null for the
    ///     framework's words for each.
    /// </param>
    /// <param name="startMember">Filled in by the compiler: the member <paramref name="Start" /> is read from.</param>
    /// <param name="endMember">Filled in by the compiler: the member <paramref name="End" /> is read from.</param>
    /// <exception cref="ArgumentException">The ends, or a bound and the ends, are of types that cannot be compared.</exception>
    /// <exception cref="UnprocessableContent">The range breaks a rule.</exception>
#pragma warning disable IDE1006 // PascalCase on purpose: the declaration reads `Range(Start, End, Strict: true)`
    protected Range(
        IComparable Start,
        IComparable? End,
        bool Strict = false,
        IComparable? Min = null,
        IComparable? Max = null,
        string? Message = null,
        [CallerArgumentExpression(nameof(Start))] string startMember = "",
        [CallerArgumentExpression(nameof(End))] string endMember = "")
#pragma warning restore IDE1006
        : base(checkNow: false)
    {
        var startName = Problem.MemberName(startMember);
        _startMember = startName;
        _endMember = Problem.MemberName(endMember);
        if (Start is null)
        {
            Check(RowLoading.IsOn ? null : [new Problem(startName, ValueWords.Say(new ValueProblem(ValueProblemKind.Required)))]);
            return;
        }

        var type = Start.GetType();
        if (End is not null && End.GetType() != type)
        {
            throw new ArgumentException(
                $"A range's ends are of one type: the start is a {type.Name}, the end a {End.GetType().Name}.", nameof(End));
        }

        var least = Aligned(Min, type, nameof(Min));
        var most = Aligned(Max, type, nameof(Max));
        if (DeclaredRules.IsReading)
        {
            DeclaredRules.Note(new RangeRules(Strict, least, most));
        }

        if (RowLoading.IsOn)
        {
            return;
        }

        List<Problem>? problems = null;
        Bounded(ref problems, Start, startName, least, most, Message);
        if (End is not null)
        {
            var endName = Problem.MemberName(endMember);
            var order = End.CompareTo(Start);
            if (Strict ? order <= 0 : order < 0)
            {
                (problems ??= []).Add(Say(endName, Strict ? ValueProblemKind.EndNotAfterStart : ValueProblemKind.EndBeforeStart, Start, Message));
            }

            Bounded(ref problems, End, endName, least, most, Message);
        }

        Check(ValueWords.Once(problems, Message));
    }

    /// <summary>The range's start and end (null when open), read off the derived record's own members; null when it cannot tell.</summary>
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2075",
        Justification = "The members are the derived record's positional properties, which its constructor and its columns keep.")]
    internal (object Start, object? End)? Ends()
    {
        var type = GetType();
        if (_startMember is null || _endMember is null ||
            type.GetProperty(_startMember)?.GetValue(this) is not { } start || type.GetProperty(_endMember) is not { } end)
        {
            return null;
        }

        return (start, end.GetValue(this));
    }

    private static void Bounded(ref List<Problem>? problems, IComparable end, string? name, IComparable? least, IComparable? most, string? message)
    {
        if (least is not null && end.CompareTo(least) < 0)
        {
            (problems ??= []).Add(Say(name, ValueProblemKind.BelowMin, least, message));
        }

        if (most is not null && end.CompareTo(most) > 0)
        {
            (problems ??= []).Add(Say(name, ValueProblemKind.AboveMax, most, message));
        }
    }

    // `Min: 1` on a range of decimals: a number is converted to the ends' type; anything else must already be it.
    private static IComparable? Aligned(IComparable? bound, Type type, string name)
    {
        if (bound is null || bound.GetType() == type)
        {
            return bound;
        }

        if (bound is IConvertible && IsNumber(type) && IsNumber(bound.GetType()))
        {
            return (IComparable)Convert.ChangeType(bound, type, CultureInfo.InvariantCulture);
        }

        throw new ArgumentException($"A range's bound is of its ends' type, a {type.Name}; this one is a {bound.GetType().Name}.", name);
    }

    private static bool IsNumber(Type type) =>
        Type.GetTypeCode(type) is >= TypeCode.SByte and <= TypeCode.Decimal;

    private static Problem Say(string? name, ValueProblemKind kind, object limit, string? message) =>
        new(name, ValueWords.Say(new ValueProblem(kind, limit, message)));
}
