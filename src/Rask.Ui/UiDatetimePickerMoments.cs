using System.Linq.Expressions;
using Rask.Values;

namespace Rask;

/// <summary><c>Ui.DatetimePicker.Bind(() =&gt; m.StartsAt)</c> over a <see cref="Moment" /> value object.</summary>
/// <remarks>
///     The moment is held in UTC and shown and picked on the clocks of <see cref="Clock.Zone" />, as a <c>DateTime</c> is.
///     The moment picked is made into the value object with its generated <c>TryCreate</c>: a moment its rules refuse is
///     said under the picker and not written, and the calendar offers no day outside the bounds its base declares
///     (<c>NotBefore</c>, <c>NotAfter</c>, <c>NotAfterNow</c>). Emptied, it is null; a member declared without <c>?</c> is
///     then refused as required on submit. The member is the field: its label, the model's rules and messages under the
///     picker.
/// </remarks>
public static class UiDatetimePickerMoments
{
    extension(RaskSeed_UiDatetimePicker entry)
    {
        /// <summary>Binds a moment value object, which may be unset.</summary>
        /// <param name="bind">The model's moment: <c>() =&gt; m.StartsAt</c>.</param>
        /// <typeparam name="TMoment">The value object.</typeparam>
        /// <returns>The picker, bound to it.</returns>
        public UiDatetimePicker Bind<TMoment>(Expression<Func<TMoment?>> bind)
            where TMoment : Moment =>
            entry.Value(default).BindMember(UiMomentMembers.Moment(bind));
    }
}
