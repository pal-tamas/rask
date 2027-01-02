using System.ComponentModel;

namespace Rask.Data;

/// <summary>
///     Says an assembly maps its aggregates by hand and is given read faces only (<c>RaskReadFacesOnly</c>), so its
///     aggregates have no generated writes: <c>x.Save()</c> and <c>x.Delete()</c> on one are refused. Written by the
///     generator; you do not use it directly.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class ReadFacesOnlyAttribute : Attribute;
