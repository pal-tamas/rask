using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Rask.Core.Forms;
using Rask.Testing;

namespace Rask.UiTests.Components;

using static Rask.Markup;

/// <summary>
///     <c>Ui.TableColumn.For&lt;TRow&gt;(r =&gt; r.X)</c> and <c>Ui.TableCell.For(() =&gt; row.X)</c>: a heading named by
///     the member's <c>[Display]</c>, a cell written for the reader by its <c>[DisplayFormat]</c> or its shape, numbers at
///     the end, and a <c>[ScaffoldColumn(false)]</c> member drawn nowhere.
/// </summary>
public partial class UiTableForTests
{
    static UiTableForTests() =>
        RaskValidation.RegisterFieldShapes(typeof(YardRow), static name => name switch
        {
            nameof(YardRow.Litres) => new FieldShape(FieldKind.Number, Scale: 2),
            nameof(YardRow.Kind) => new FieldShape(FieldKind.Choice, Options: [new FieldOption(Package.Box, "Doboz"), new FieldOption(Package.Tube, "Boríték")]),
            _ => null,
        });

    [Fact]
    public void A_heading_is_named_by_the_members_display_and_a_label_in_its_brackets_wins()
    {
        var page = Rendered.Render(() => Ui.TableColumns[
            Ui.TableColumn.For<YardRow>(t => t.Name),
            Ui.TableColumn.For<YardRow>(t => t.Code),
            Ui.TableColumn.For<YardRow>(t => t.Name)["Saját"]
        ]);

        Assert.Equal(["Megnevezés", "Code", "Saját"], page.FindAll("th").Select(th => th.TextContent.Trim()));
    }

    [Fact]
    public void A_number_keeps_to_the_end_in_its_heading_and_its_cell_unless_told_otherwise()
    {
        var row = new YardRow { Size = 12000 };

        var page = Rendered.Render(() => Div[
            Ui.Table[
                Ui.TableColumns[Ui.TableColumn.For<YardRow>(t => t.Size), Ui.TableColumn.For<YardRow>(t => t.Name)],
                Ui.TableRows[Ui.TableRow[Ui.TableCell.For(() => row.Size).Id("size"), Ui.TableCell.For(() => row.Name).Id("name")]]
            ],
            Ui.TableCell.For(() => row.Size).Align(Ui.Align.Start).Id("start")
        ]);

        Assert.Contains("group/end-align", page.FindAll("th")[0].Attribute("class"), StringComparison.Ordinal);
        Assert.DoesNotContain("group/end-align", page.FindAll("th")[1].Attribute("class") ?? "", StringComparison.Ordinal);
        Assert.Contains("text-end", page.Find("#size").Attribute("class"), StringComparison.Ordinal);
        Assert.DoesNotContain("text-end", page.Find("#name").Attribute("class") ?? "", StringComparison.Ordinal);
        Assert.DoesNotContain("text-end", page.Find("#start").Attribute("class") ?? "", StringComparison.Ordinal);
    }

    [Fact]
    public void A_cell_writes_its_value_for_the_reader_by_its_format_its_shape_or_what_it_holds()
    {
        var row = new YardRow
        {
            Name = "Polc 1",
            Size = 12000,
            Litres = 1234.5m,
            Ratio = 0.25m,
            Kind = Package.Tube,
            Opened = new DateOnly(2026, 3, 14),
            Active = true,
            Shut = false,
            Spare = Package.Box,
        };

        var cells = InHungary(() => Rendered.Render(() => Ui.TableRow[
            Ui.TableCell.For(() => row.Name), Ui.TableCell.For(() => row.Size), Ui.TableCell.For(() => row.Litres),
            Ui.TableCell.For(() => row.Ratio), Ui.TableCell.For(() => row.Kind), Ui.TableCell.For(() => row.Opened),
            Ui.TableCell.For(() => row.Active), Ui.TableCell.For(() => row.Shut), Ui.TableCell.For(() => row.Spare)
        ]).FindAll("td").Select(td => td.TextContent).ToList());

        Assert.Equal(["Polc 1", "12 000", "1 234,50", "25,0%", "Boríték", "2026. 03. 14.", "Igen", "Nem", "Doboz (karton)"], cells);
    }

    [Fact]
    public void No_value_is_its_null_display_text_else_a_dash()
    {
        var row = new YardRow();

        var page = Rendered.Render(() => Ui.TableRow[Ui.TableCell.For(() => row.Note), Ui.TableCell.For(() => row.Code)]);

        Assert.Equal(["nincs", "–"], page.FindAll("td").Select(td => td.TextContent));
    }

    [Fact]
    public void A_member_not_scaffolded_draws_neither_its_heading_nor_its_cells()
    {
        var row = new YardRow { Secret = "x" };

        var html = Rendered.Render(() => Ui.Table[
            Ui.TableColumns[Ui.TableColumn.For<YardRow>(t => t.Secret), Ui.TableColumn.For<YardRow>(t => t.Name)],
            Ui.TableRows[Ui.TableRow[Ui.TableCell.For(() => row.Secret), Ui.TableCell.For(() => row.Name)]]
        ]).Render();

        Assert.Single(Rendered.Render(() => Ui.TableColumns[Ui.TableColumn.For<YardRow>(t => t.Secret), Ui.TableColumn.For<YardRow>(t => t.Name)]).FindAll("th"));
        Assert.Equal(1, html.Split("<td", StringSplitOptions.None).Length - 1);
        Assert.DoesNotContain(">x<", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Content_in_a_bound_cells_brackets_wins_over_its_value()
    {
        var row = new YardRow { Name = "Polc 1" };

        var page = Rendered.Render(() => Ui.TableRow[Ui.TableCell.For(() => row.Name)[Ui.Badge["Polc 1"]]]);

        Assert.True(page.Exists("td [data-ui-badge]"));
    }

    private static T InHungary<T>(Func<T> read)
    {
        var before = CultureInfo.CurrentCulture;
        var beforeUi = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("hu-HU");
        try
        {
            var told = default(T)!;
            KitCulture.In("hu-HU", () =>
            {
                told = read();
                return string.Empty;
            });
            return told;
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
            CultureInfo.CurrentUICulture = beforeUi;
        }
    }

    private enum Package
    {
        [Display(Name = "Doboz (karton)")]
        Box,

        Tube,
    }

    private sealed class YardRow
    {
        [Display(Name = "Megnevezés")]
        public string Name { get; init; } = "";

        public string? Code { get; init; }

        public int Size { get; init; }

        public decimal Litres { get; init; }

        [DisplayFormat(DataFormatString = "{0:P1}")]
        public decimal Ratio { get; init; }

        public Package Kind { get; init; }

        public DateOnly Opened { get; init; }

        public bool Active { get; init; }

        public bool Shut { get; init; }

        public Package Spare { get; init; }

        [DisplayFormat(NullDisplayText = "nincs")]
        public string? Note { get; init; }

        [ScaffoldColumn(false)]
        public string? Secret { get; init; }
    }
}
