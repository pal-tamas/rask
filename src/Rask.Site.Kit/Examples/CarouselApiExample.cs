namespace Rask.Site.Kit;

public sealed partial class CarouselApiExample : Component
{
    private Ui.CarouselApi? _api;

    protected override Component? Render() =>
        Div.Class("mx-auto max-w-[10rem] sm:max-w-xs")[
            Ui.Carousel.OnSelect(api => _api = api).Class("w-full max-w-xs")[
                Ui.CarouselContent[
                    Enumerable.Range(0, 5).Select(index =>
                        Ui.CarouselItem.Key(index)[
                            Ui.Card.Class("m-px")[
                                Ui.CardContent.Class("flex aspect-square items-center justify-center p-6")[
                                    Span.Class("text-4xl font-semibold")[$"{index + 1}"]
                                ]
                            ]
                        ])
                ],
                Ui.CarouselPrevious,
                Ui.CarouselNext
            ],
            Div.Class("py-2 text-center text-sm text-muted-foreground")[$"Slide {_api?.SelectedScrollSnap + 1} of {_api?.ScrollSnapCount}"]
        ];
}
