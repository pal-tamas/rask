namespace Rask.Site.Kit;

/// <remarks>
///     <para><b>Right to left</b></para>
///     <para>
///         A page in Arabic, Hebrew or Persian is written from right to left by itself: <c>&lt;html&gt;</c> says <c>dir="rtl"</c> for a reader whose language is.
///         Every part follows it: a menu opens to the other side, a slider grows from the right, the arrow keys go the other way.
///     </para>
///     <para>A part of a page that is written the other way says so itself, and what stands in it follows.</para>
///     <code><![CDATA[
/// Div.Dir(Dir.Rtl)[
///     Ui.Card[Ui.CardHeader[Ui.CardTitle["تسجيل الدخول إلى حسابك"]]]
/// ]
///     ]]></code>
///     <para>In code, <c>RaskCulture.IsRightToLeft</c> says which way the reader's language goes.</para>
/// </remarks>
public partial class DirectionGuide;
