using System.Globalization;

namespace Rask.Site.Features;

public sealed partial class BindingClearDefaultDemo : Component
{
    private readonly Holder _model = new();

    protected override Component? Render() =>
    [
        Div.Class("mb-3")[
            Ui.Input.Bind(() => _model.Age).Live().Label("Age (non-nullable int) — clear → required")
                .Id("bind-clear-age")
        ],
        Div.Class("mb-3")[
            Ui.Input.Bind(() => _model.OptionalAge).Live().Label("Optional age (int?) — clear → null")
                .Id("bind-clear-optage")
                .Description("Leave it empty for null.")
        ],
        Pre.Class("text-sm mb-0 p-3 bg-zinc-50 dark:bg-zinc-900 border rounded")[
            Code.Id("bind-clear-echo")[
                $"Age         = {_model.Age}\n" +
                $"OptionalAge = {_model.OptionalAge?.ToString(CultureInfo.InvariantCulture) ?? "null"}"
            ]
        ]
    ];

    private sealed class Holder
    {
        public int Age { get; set; } = 30;
        public int? OptionalAge { get; set; } = 7;
    }
}
