# Aspect Ratio

Displays content within a desired ratio.

<!-- example:aspect-ratio-demo -->

```csharp
Ui.AspectRatio.Ratio(16 / 9.0).Class("w-full max-w-sm rounded-lg bg-muted")[
    Img.Src("/img/person.svg").Alt("Photo").Style("position:absolute;inset:0;width:100%;height:100%").Class("rounded-lg object-cover grayscale dark:brightness-20")
]
```

## Usage

```csharp
Ui.AspectRatio.Ratio(16 / 9.0)[Img.Src("...").Alt("Image").Class("rounded-md object-cover")]
```

## Square

A square aspect ratio component using `.Ratio(1 / 1)`. This is useful for displaying images in a square format.

<!-- example:aspect-ratio-square -->

```csharp
Ui.AspectRatio.Ratio(1 / 1.0).Class("w-full max-w-[12rem] rounded-lg bg-muted")[
    Img.Src("/img/person.svg").Alt("Photo").Style("position:absolute;inset:0;width:100%;height:100%").Class("rounded-lg object-cover grayscale dark:brightness-20")
]
```

## Portrait

A portrait aspect ratio component using `.Ratio(9 / 16)`. This is useful for displaying images in a portrait format.

<!-- example:aspect-ratio-portrait min-h-96 -->

```csharp
Ui.AspectRatio.Ratio(9 / 16.0).Class("w-full max-w-[10rem] rounded-lg bg-muted")[
    Img.Src("/img/person.svg").Alt("Photo").Style("position:absolute;inset:0;width:100%;height:100%").Class("rounded-lg object-cover grayscale dark:brightness-20")
]
```

## API Reference

A class at the call site wins over the part's own, whatever it says: `Ui.Button.Class("w-full")`.

### AspectRatio

shadcn's `AspectRatio`: a `<div>`.

The `AspectRatio` component displays content within a desired ratio.

| Step | Takes | |
|---|---|---|
| `.Ratio` | `double` | Its width by its height: `16 / 9.0`. A square when unset. |
