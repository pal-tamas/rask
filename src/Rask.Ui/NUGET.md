# Rask.Ui

[shadcn/ui](https://ui.shadcn.com)'s components for [Rask](https://github.com/pal-tamas/rask), as typed C#: the same parts under the same
names, drawn from shadcn's own source, in its nova and vega looks. No npm, no React.

```csharp
Ui.Card[
    Ui.CardHeader[Ui.CardTitle["Parcels"], Ui.CardDescription["What leaves the depot today."]],
    Ui.CardContent[
        Ui.Table[
            Ui.TableHeader[Ui.TableRow[Ui.TableHead["To"], Ui.TableHead["Town"]]],
            Ui.TableBody[parcels.Select(p => Ui.TableRow.Key(p.Id)[Ui.TableCell[p.To], Ui.TableCell[p.Town]])]]],
    Ui.CardFooter[Ui.Button.OnClick(Add)[Lucide.Plus, "New parcel"]]]
```

- **A variant is a step.** `Ui.Button.Outline.Sm["Cancel"]`.
- **An icon is a child.** `Ui.Button[Lucide.Plus, "New"]`: all of Lucide's, drawn where they stand. A WebAssembly publish keeps the
  ones you draw.
- **A field is one line.** `Ui.Field.Bind(() => parcel.To)` takes its label, its control, the required mark and the message from the member.
  What you write inside takes that part's place: `Ui.Field.Bind(() => parcel.Depot)[Ui.Combobox.Items(Depot.Choices(d => d.Name))]`.
- **The browser does its part.** A dialog is a real modal `<dialog>`, a menu a popover; the arrow keys, Escape and the way back of the focus
  are there, over the server and in WebAssembly alike.
- **English and Hungarian** for the few words the kit says by itself.

## Use

```bash
dotnet add package Rask.Ui
```

One line in the app's `Styles/app.css`, in place of `@import "tailwindcss";`, picks the look:

```css
@import "./vendor/rask-ui/nova.css";
```

or `vega.css`, whose controls are larger. The build writes the sheets into `Styles/vendor/rask-ui/` (do not commit them) and Tailwind compiles
them with your own classes into one stylesheet. The colours, the radius and the fonts are shadcn's CSS variables: set `--primary` or `--radius`
in `:root` and in `.dark` after the import.

Dark mode follows the system until the reader chooses; the host writes the script for it on every page.

The licences of what the kit is drawn from (shadcn/ui, Base UI, Lucide, tw-animate-css) are in `NOTICES.txt`.
