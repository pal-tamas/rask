using Rask.Core;

#pragma warning disable RASK019 // a small test app; its <head> is not what is under test

namespace Rask.Server.Tests.Infrastructure;

/// <summary>
///     A form as an app writes a refund: a required name, a radio that says which fields come beneath it, and
///     rules of its own on the year, the quarter and the day those fields ask for.
/// </summary>
public sealed partial class KindFormApp : Component
{
    private readonly Refund _model = new();

    protected override Component? HeadAssets => Markup.Title["kind-form"];

    protected override Component? Render() =>
    [
        Main[
            Form.Model(_model).OnSubmit(Save).ConfirmLeave("Leave?")[
                Ui.Field[Ui.FieldLabel["Name"], Ui.Input.Bind(() => _model.Name).Validate(name => string.IsNullOrWhiteSpace(name) ? [Rules.Required] : [])],
                Ui.Field.Bind(() => _model.Kind)[Ui.RadioGroup[
                    Enum.GetValues<Kinds>().Select(kind => Ui.Field.Horizontal.Key(kind.ToString())[
                        Ui.RadioGroupItem.Value(kind).Id("kind-" + kind), Ui.FieldLabel.For("kind-" + kind)[kind.ToString()]])
                ]],
                Fields(),
                Ui.Button.Submit.Id("save")["Save"]
            ]
        ],
        Ui.Toaster,
    ];

    private Component? Fields() => _model.Kind switch
    {
        Kinds.Periodic => Div.Key("days")[
            Ui.Field.Key("from")[Ui.FieldLabel["From"], Ui.Input.Bind(() => _model.From).Validate(day => day == default ? ["Required"] : [])]
        ],
        _ => Div.Key("calendar")[
            Ui.Field.Key("year")[Ui.FieldLabel["Year"], Calendar(() => _model.Year)],
            _model.Kind == Kinds.Quarterly
                ? Ui.Field.Key("quarter")[Ui.FieldLabel["Quarter"], Calendar(() => _model.Quarter)]
                : null
        ],
    };

    private Component Calendar(System.Linq.Expressions.Expression<Func<int?>> field) =>
        Ui.Combobox.Bind(field).Placeholder("Choose").Validate(value => value is null ? ["Required"] : [])
            .Items(Enumerable.Range(2020, 5).Select(static year => new ChoiceRow<int>(year, year.ToString())));

    private static Task Save(Refund model) => Task.CompletedTask;

    public enum Kinds
    {
        Yearly,
        Quarterly,
        Periodic,
    }

    public sealed class Refund
    {
        public string? Name { get; set; }

        public Kinds? Kind { get; set; } = Kinds.Yearly;

        public int? Year { get; set; }

        public int? Quarter { get; set; }

        public DateOnly? From { get; set; }
    }
}
