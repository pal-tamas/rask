[assembly: RaskChainGroup(typeof(Rask.Ui))]

namespace Rask;

/// <summary>shadcn/ui's components in C#: the same parts, names, look and examples, drawn on the server or in the browser.</summary>
/// <example>
///     <code><![CDATA[
/// Ui.Card[
///     Ui.CardHeader[Ui.CardTitle["Delivery"], Ui.CardDescription["Where the parcel goes."]],
///     Ui.CardFooter[Ui.Button.Outline["Cancel"], Ui.Button[Lucide.Check, "Save"]]
/// ]
///     ]]></code>
/// </example>
/// <remarks>
///     <para><b>Installation</b></para>
///     <para>The package is <c>Rask.Ui</c>. Its look is one import of the app's stylesheet: nova, which these pages show, or vega, the roomier of the two.</para>
///     <para><b>How it is written</b></para>
///     <para>
///         A part is a step off <c>Ui</c>, called as shadcn calls it: <c>&lt;Button variant="outline" size="sm"&gt;</c> is <c>Ui.Button.Outline.Sm</c>. What
///         stands inside a part stands between its brackets. A part with nothing said is shadcn's default. Icons are Lucide's, written where they stand.
///     </para>
///     <para><b>Colours</b></para>
///     <para>
///         The app sets shadcn's variables, <c>--primary</c>, <c>--muted</c>, <c>--radius</c> and the rest, in its stylesheet; under <c>.dark</c> it sets those of the
///         dark. A class at a call site wins over the part's own.
///     </para>
///     <para><b>What stays the app's</b></para>
///     <para>
///         The kit holds shadcn's components and nothing else. What an app repeats, a list with its search and its pages or a row's menu, is a component of the app's
///         own, built of these.
///     </para>
/// </remarks>
/// <page address="/docs/components" title="Rask.Ui" steps="none" search="Rask.Ui: shadcn/ui components in C#"
///     description="shadcn/ui's components as typed C# for ASP.NET Core and WebAssembly: the same parts, names, look and examples, with no npm and no JavaScript to write." />
public static partial class Ui;
