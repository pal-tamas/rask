namespace Rask.Data;

/// <summary>
///     One app, many customers: each customer is a tenant, and a table that belongs to it shows a user only the rows of their own
///     tenant.
/// </summary>
/// <remarks>
///     <para>
///         <c>ITenant</c> says which aggregate is the customer, and <see cref="IBelongsTo{TTenant}" /> which tables are theirs. Every
///         read of such a table is filtered and every row written to it is marked, with nothing at the call. A table that says
///         nothing is shared by everybody.
///     </para>
///     <para>
///         The tenant is the signed-in user's: put it on the account, and the sign-in carries it. <c>Tenant.Current</c> is its row. A job,
///         a mail and an event run in the tenant they came from. An app that knows it by something else, the host name for one, says so
///         with <c>AddRaskTenant(services => …)</c>.
///     </para>
///     <para><b>Working in another tenant</b></para>
///     <list type="table">
///         <listheader><term>Write</term><description>Work inside it</description></listheader>
///         <item><term><c>using (Tenant.Use(id))</c></term><description>is that tenant's</description></item>
///         <item><term><c>using (Tenant.Across())</c></term><description>reads every tenant's rows: an operator's report</description></item>
///         <item><term><c>using (Tenant.None())</c></term><description>writes a row of no tenant: an administrator's account</description></item>
///         <item><term><c>[EachTenant]</c> on a job</term><description>runs once for every tenant</description></item>
///         <item><term><c>User.ActInTenant(id)</c></term><description>lets a signed-in administrator work in one until they leave it</description></item>
///     </list>
///     <para><b>When something goes wrong</b></para>
///     <para>
///         A read of a tenant's table with no tenant throws. So does a read that would hand over a row of another tenant: it never
///         shows it.
///     </para>
///     <para>
///         A row stays in the tenant it was loaded in: saving it while another tenant is in flight throws, unless <c>Tenant.Across()</c> is open. A
///         reference to another tenant's row is refused as if there were no such row, so the answer gives nothing away.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         A name that must be unique written as <c>Unique</c>: it is then taken for every customer at once. Write
///         <c>Unique&lt;Tenant></c>, as above.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// public sealed partial record CompanyName(string Value) : Text(Value, MaxLength: 100);
/// public sealed partial record InvoiceNumber(string Value) : Text(Value, MaxLength: 20), Unique<Tenant>;
///
/// public sealed partial class Tenant : Aggregate<TenantId>, ITenant
/// {
///     public CompanyName Name { get; private set; }
///
///     public static Task<Tenant> Create(CreateRequest r) => Create<Tenant>(r);
/// }
///
/// public sealed partial class User : Aggregate<UserId>, IUser, IBelongsTo<Tenant>
/// {
///     public TenantId? TenantId { get; private set; }
///
///     public void Join(TenantId tenant) => TenantId = tenant;
/// }
///
/// public sealed partial class Invoice : Aggregate<InvoiceId>, IBelongsTo<Tenant>
/// {
///     public InvoiceNumber Number { get; private set; }
///
///     public static Task<Invoice> Create(CreateRequest r) => Create<Invoice>(r);
/// }
///     ]]></code>
///     <para>Anywhere in the app:</para>
///     <code><![CDATA[
/// var mine = await Invoice.OrderBy(i => i.Number);
/// var customer = Tenant.Current?.Name;
///
/// using (Tenant.Across())
/// {
///     var all = await Invoice.Count();
/// }
///     ]]></code>
/// </example>
/// <page address="multi-tenancy" title="Multi-tenancy" group="Data" order="18" steps="none" search="Multi-tenancy in .NET: one database, rows per tenant" />
public interface ITenant;
