using System.ComponentModel.DataAnnotations;
using Rask.Core.Forms;
using Rask.Values;

namespace Rask.Site.Features.UiDocs.Examples;

public sealed partial class FieldAutoExample : Component
{
    private readonly Booking _booking = new();

    protected override Component? Render() =>
        Div.Class("space-y-4")[
            Form.Model(_booking)[
                Div.Class("grid gap-4 sm:grid-cols-2")[
                    // Label, help text and placeholder come off [Display]; the badge off a value object held without `?`,
                    // maxlength and the input type off the value object (Text, Email, Phone); read-only off [Editable(false)].
                    Ui.Field.Bind(() => _booking.Name).Live(),
                    Ui.Field.Bind(() => _booking.Email).Live(),
                    Ui.Field.Bind(() => _booking.Phone).Live(),
                    Ui.Field.Bind(() => _booking.Reference),
                    Ui.Field.Bind(() => _booking.Seats).Live(),
                    Ui.Field.Bind(() => _booking.Plan).Live()
                ],
                Div.Class("mt-4 space-y-4")[
                    // The control picked and tuned by hand: the field still labels it from the member.
                    Ui.Field[Ui.Input.Bind(() => _booking.Plate).InputClass("uppercase").Live(), Ui.Error],
                    // A textarea off a Multiline value object, a switch off [UIHint(FieldHints.Switch)].
                    Ui.Field.Bind(() => _booking.Note).Live(),
                    Ui.Field.Bind(() => _booking.Newsletter).Live(),
                    Ui.Field.Bind(() => _booking.Agreed).Label("I agree to the terms").Live()
                ]
            ],
            Ui.Text.Data("testid", "ui-field-auto-state")[
                $"{_booking.Name?.Value} · {_booking.Email?.Value} · {_booking.Seats.ToString(System.Globalization.CultureInfo.InvariantCulture)} seats"
                + $" · plate {_booking.Plate?.Value}"
                + $" · {_booking.Plan} · newsletter {(_booking.Newsletter ? "yes" : "no")} · agreed {(_booking.Agreed ? "yes" : "no")}"
            ]
        ];

    public enum Plan
    {
        Starter,
        Team,
        Enterprise,
    }

    // The value objects: each carries its rule and tells its field what it is — its length, its input type, a textarea.
    public sealed partial record CardName(string Value) : Text(Value, MaxLength: 60);

    public sealed partial record BookingEmail(string Value) : Email(Value);

    public sealed partial record BookingPhone(string Value) : Phone(Value);

    public sealed partial record LicencePlate(string Value) : Text(Value, MaxLength: 12);

    public sealed partial record BookingNote(string Value) : Multiline(Value, MaxLength: 500);

    // An ordinary model: each member's type says what it is, [Display] names it, and the field reads both. A value object
    // held without `?` is required by its type.
    public sealed class Booking
    {
        [Display(Name = "Name", Description = "As it is on your card.", Prompt = "Ada Lovelace")]
        public CardName Name { get; set; } = null!;

        [Display(Name = "Email", Prompt = "ada@example.com")]
        public BookingEmail? Email { get; set; }

        [Display(Name = "Phone", Prompt = "+36 30 123 4567")]
        public BookingPhone? Phone { get; set; }

        [Editable(false)]
        [Display(Name = "Booking reference")]
        public string Reference { get; set; } = "BK-1042";

        [Display(Name = "Seats")]
        public int Seats { get; set; } = 1;

        [Display(Name = "Plan")]
        public Plan Plan { get; set; } = Plan.Team;

        [Display(Name = "Licence plate", Description = "Shown in capitals.")]
        public LicencePlate Plate { get; set; } = null!;

        [Display(Name = "Note", Description = "Anything we should know.")]
        public BookingNote? Note { get; set; }

        [UIHint(FieldHints.Switch)]
        [Display(Name = "Send me the newsletter")]
        public bool Newsletter { get; set; }

        public bool Agreed { get; set; }
    }
}
