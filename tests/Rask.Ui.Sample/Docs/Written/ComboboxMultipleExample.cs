namespace Parcels.Docs;

public sealed partial class ComboboxMultipleExample : Component
{
    private static readonly string[] Frameworks = ["Next.js", "SvelteKit", "Nuxt.js", "Remix", "Astro"];

    private List<string> Chosen { get; set; } = [Frameworks[0]];

    protected override Component? Render() =>
        Ui.Combobox.Bind(() => Chosen).Items(Frameworks).Class("w-full max-w-xs");
}
