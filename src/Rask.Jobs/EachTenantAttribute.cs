namespace Rask.Jobs;

/// <summary>
///     Runs the job once per tenant, each run in its own tenant: on a job's handler —
///     <c>[EachTenant] public sealed class SendDigests : IJobHandler&lt;SendDigest&gt; { … }</c> — or on the job itself.
/// </summary>
/// <remarks>
///     <para>
///         A job of it enqueued with no tenant in flight — a recurring job, work at startup, or one enqueued under
///         <c>Tenant.Across()</c> — does not run its handler: it enqueues the same job once for every tenant the app's
///         <c>ITenant</c> aggregate has, each in that tenant, and is done. Each is a job of its own, so one tenant's failure is
///         retried, dead-lettered and logged on its own and stops no other tenant's. Enqueued inside a tenant, it runs for that
///         tenant alone, as any job does.
///     </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class EachTenantAttribute : Attribute;
