#pragma warning disable RASK014

namespace Rask.Core.Tests.Live;

using static Rask.Core.Tests.Markup;

public partial class CrossParentKeyedMoveTests
{
    [Fact]
    public void A_keyed_move_across_parents_does_not_cycle()
    {
        var board = new Board();
        var html1 = board.RenderAsLiveRoot();
        Assert.Contains("card2", html1);

        board.Cols["todo"].Remove(2);
        board.Cols["done"].Insert(0, 2);

        var html2 = board.RenderAsLiveRoot();
        var count = html2.Split("card2").Length - 1;
        Assert.True(count == 1, $"expected card2 once, got {count}");
    }

    private sealed class Board : Component
    {
        private static readonly string[] Zones = { "todo", "doing", "done" };

        public readonly Dictionary<string, List<int>> Cols = new()
        {
            ["todo"] = new List<int> { 1, 2, 3 },
            ["doing"] = new List<int> { 4 },
            ["done"] = new List<int> { 5 }
        };

        private Component Column(string zone)
        {
            var cards = Cols[zone];
            var children = new List<Component>();
            foreach (var id in cards)
            {
                children.Add(Div.Key(id).Class("panel")[Div.Class("panel-body")[Span[$"card{id}"]]]);
            }

            children.Add(Div.Key($"{zone}-end").Class("tail"));
            return Div.Key(zone).Class("cell")[
                Div.Class("dd-column")[
                    Div.Class("dd-column-header")[Span[zone], Span[cards.Count.ToString()]],
                    Div.Class("dd-column-body")[children]
                ]
            ];
        }

        protected override Component? Render()
        {
            var cols = new List<Component>();
            foreach (var z in Zones)
            {
                cols.Add(Column(z));
            }

            return Div.Class("board")[cols];
        }
    }
}
