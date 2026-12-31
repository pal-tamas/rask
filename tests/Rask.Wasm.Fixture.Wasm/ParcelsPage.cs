using Rask.Core;
using Rask.Core.Routing;
using Rask.Data;
using Rask.Values;

namespace Rask.Wasm.Fixture.Wasm;

using Ui = Rask.Old.Ui;

/// <summary>
///     An aggregate as an app writes one, a typed id and a value object, in a trimmed browser publish: what is generated for the two is
///     reached by EF Core through reflection alone, so the trimmer keeps it only when the generated code says so.
/// </summary>
[Route("/parcels")]
public sealed partial class ParcelsPage(NotesReady ready) : Component
{
    private Query<List<ParcelRead>> Parcels => Query(async () =>
    {
        await ready.Task.ConfigureAwait(false);
        return await Parcel.OrderBy(p => p.Label).Take(50).ConfigureAwait(false);
    });

    private readonly Parcel.CreateRequest _parcel = new();

    protected override Component? Render() => Section[
        Parcels.State is Failed { Error: var failed } ? P.Id("parcels-error")[failed.ToString()] : null,
        P.Id("parcel-count")[$"parcels={Parcels.Data?.Count.ToString() ?? "loading"}"],
        Ui.Form.Model(_parcel).OnSubmit(r => Parcel.Create(r))[r => [
            Ui.Field.Bind(() => r.Label).Label("Label"),
            Ui.Button.Id("add-parcel").Submit["Add parcel"]
        ]],
        Ul.Id("parcels")[(Parcels.Data ?? []).Select(p => Li.Key(p.Id)[p.Label, Button.OnClick(() => Parcel.Relabel(p.Id, ParcelLabel.Create(p.Label + "!")))["Relabel"]])]
    ];
}

public sealed partial record ParcelLabel(string Value) : Text(Value, MaxLength: 40);

public sealed partial class Parcel : Aggregate<ParcelId>
{
    public ParcelLabel Label { get; private set; }

    public static Task<Parcel> Create(ParcelLabel label) => Create<Parcel>(() => new Parcel { Label = label });

    public void Relabel(ParcelLabel label) => Label = label;
}
