namespace Rask;

/// <summary>
///     Whether the tenant the work in flight is for is archived — what the layout's "Archivált fiók — csak olvasható"
///     banner asks. Rask.Data answers it; with no data layer nothing is archived.
/// </summary>
internal static class ArchivedTenant
{
    /// <summary>Asks whether the current tenant is archived; set by Rask.Data when it is registered.</summary>
    internal static Func<bool> IsCurrent { get; set; } = static () => false;
}
