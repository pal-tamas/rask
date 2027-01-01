using System.Globalization;

namespace Rask.Site.Features.Localization;

/// <summary>
///     The same three values, formatted for four languages side by side.
/// </summary>
/// <remarks>
///     <para>
///         Two rules make this demo safe to snapshot, and both are load-bearing:
///     </para>
///     <para>
///         <b>Fixed sample values, never <c>DateTime.Now</c>.</b> Every registered demo's markup
///         skeleton is committed as a golden file, and the guide page is screenshotted — a value that
///         moves would make both go stale on a schedule rather than when something actually changed.
///     </para>
///     <para>
///         <b>An explicit <c>CultureInfo</c> per call, never an assignment to
///         <c>CultureInfo.CurrentCulture</c>.</b> A guide page mounts many demos in one render; setting
///         the ambient culture here would reformat every other demo on the page, and the golden would
///         record it.
///     </para>
///     <para><b>Languages of the smallest culture data</b>, icudt_EFIGS.dat, which is what an English browser loads here (Rask.Site.csproj): another's would be written as English.</para>
/// </remarks>
public sealed partial class CultureFormatsDemo : Component
{
    private static readonly DateTimeOffset Sample = new(2026, 3, 14, 15, 9, 26, TimeSpan.Zero);
    private const decimal Price = 1234.56m;
    private const double Ratio = 0.4567;

    private static readonly string[] Languages = ["en-US", "fr-FR", "de-DE", "es-ES"];

    protected override Component Render()
    {
        // A runtime built without culture data formats everything identically, which would make this
        // table look broken rather than instructive. Say so instead of showing four identical columns.
        if (!Rask.Core.Globalization.RaskCultureResolver.IsGlobalizationSupported)
        {
            return Ui.Callout.Warning.Icon(Ui.IconName.ExclamationCircle)[
                Ui.CalloutText["This build runs with ", Code["InvariantGlobalization"], ", so every culture formats identically. Set ", Code["<RaskGlobalization>true</RaskGlobalization>"], " to ship ICU."]
            ];
        }

        return Ui.Table[
            Ui.TableColumns[
                Ui.TableColumn["Language"],
                Ui.TableColumn["Date"],
                Ui.TableColumn["Money"],
                Ui.TableColumn["Percent"]
            ],
            // The enumerable is passed straight in: a `..` spread does not bind against the chain's
            // children indexer.
            Ui.TableRows[Languages.Select(Row)]
        ];
    }

    private static Component Row(string tag)
    {
        var culture = CultureInfo.GetCultureInfo(tag);

        // The tag goes in a data attribute, never a class: the golden records tag names and sorted
        // class tokens, so a culture in a class would bake the sample data into the snapshot.
        return Ui.TableRow.Data("culture", tag)[
            Ui.TableCell[Code[tag]],
            Ui.TableCell[Sample.ToString("d", culture)],
            Ui.TableCell[Price.ToString("C", culture)],
            Ui.TableCell[Ratio.ToString("P1", culture)]
        ];
    }
}
