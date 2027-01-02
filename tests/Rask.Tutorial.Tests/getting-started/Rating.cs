/*
## A part of your own

What another page can use as well is a component too. Its public properties are what a caller writes after its name; a `Callback` tells
the caller that something happened.
*/

namespace Shop.Features.Counter;

public sealed partial class Rating : Component
{
    public int Stars { get; set; }

    public Callback<int> OnRate { get; set; }

    protected override Component? Render() =>
        Div[
            Enumerable.Range(1, 5).Select(star =>
                Button.Key(star).OnClick(() => OnRate.Invoke(star))[star <= Stars ? "★" : "☆"])
        ];
}

/*
`Key` says which item of a list is which. Give one to every item.
*/
