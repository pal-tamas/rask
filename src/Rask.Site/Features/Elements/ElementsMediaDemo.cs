using Rask.Core.Live;

namespace Rask.Site.Features;

// Media & embedded content: img, picture/source, audio, video/track, canvas, iframe (srcdoc — no
// network), embed, object, and an image map (map/area). Self-contained assets so it works offline.
public sealed partial class ElementsMediaDemo : Component
{
    private static string Asset(string name) => LiveOptions.PathBase + "/img/" + name;

    protected override Component? Render() => Div.Class("flex flex-col gap-3")[
        PictureCanvasIframe(),
        EmbedObjectMap(),
        AudioVideo()
    ];

    private static HTMLDivElement PictureCanvasIframe() =>
        Div.Class("flex gap-3 items-start flex-wrap items-center")[
            Figure.Class("m-0")[
                // <picture> picks a <source> by media query, else falls back to <img>.
                Picture[
                    Source.Srcset(Asset("rask-placeholder.svg")).Media("(min-width: 1px)"),
                    Img
                        .Src(Asset("rask-placeholder.svg"))
                        .Alt("Rask logo")
                        .Width(96)
                        .Height(96)
                        .Class("rounded border")
                ],
                Figcaption.Class("mt-2 text-sm text-zinc-500 dark:text-white/70")["picture / source / img"]
            ],
            Figure.Class("m-0")[
                // <canvas> is a JS drawing surface; shown here as the (empty) element.
                Canvas.Width(96).Height(96).Class("border rounded"),
                Figcaption.Class("mt-2 text-sm text-zinc-500 dark:text-white/70")["canvas"]
            ],
            Figure.Class("m-0")[
                Iframe
                    .Srcdoc("<p style='font:13px sans-serif;margin:8px'>An inline iframe document.</p>")
                    .Width("180")
                    .Height("96")
                    .Class("border rounded"),
                Figcaption.Class("mt-2 text-sm text-zinc-500 dark:text-white/70")["iframe (srcdoc)"]
            ]
        ];

    private static HTMLDivElement EmbedObjectMap() =>
        Div.Class("flex gap-3 items-start flex-wrap items-center")[
            Figure.Class("m-0")[
                Embed.Src(Asset("rask-placeholder.svg")).Type("image/svg+xml").Width("96").Height("96"),
                Figcaption.Class("mt-2 text-sm text-zinc-500 dark:text-white/70")["embed"]
            ],
            Figure.Class("m-0")[
                HtmlObject.DataUrl(Asset("rask-placeholder.svg")).Type("image/svg+xml").Width("96").Height("96"),
                Figcaption.Class("mt-2 text-sm text-zinc-500 dark:text-white/70")["object"]
            ],
            Figure.Class("m-0")[
                // <img usemap> + <map>/<area>: a clickable region.
                Img
                    .Src(Asset("rask-placeholder.svg"))
                    .Alt("Map")
                    .Width(96)
                    .Height(96)
                    .UseMap("#regions")
                    .Class("border rounded"),
                Map.Name("regions")[Area.Shape(AreaShape.Rect).Coords("0,0,48,96").Href("#").Alt("left half")],
                Figcaption.Class("mt-2 text-sm text-zinc-500 dark:text-white/70")["img usemap / map / area"]
            ]
        ];

    private static HTMLDivElement AudioVideo() =>
        Div.Class("grid grid-cols-12 gap-4")[
            Div.Class("col-span-12 md:col-span-6")[
                P.Class("text-sm mb-1 text-zinc-500 dark:text-white/70")["audio (controls)"],
                Audio.Controls().Preload(Preload.None).Class("w-full")
            ],
            Div.Class("col-span-12 md:col-span-6")[
                P.Class("text-sm mb-1 text-zinc-500 dark:text-white/70")["video (poster + track)"],
                Video
                    .Controls()
                    .Width(240)
                    .Poster(Asset("rask-placeholder.svg"))
                    .Preload(Preload.None)
                    .Class("border rounded")[
                    Track.Kind(TrackKind.Captions).Src(Asset("captions.vtt")).Srclang("en").Label("English").Default()
                ]
            ]
        ];
}
