namespace Rask.Data;

/// <summary>What <c>WhenMissing(id =&gt; …)</c> says of a reference that names no row of the tenant in flight.</summary>
internal interface IMissingNamer
{
    /// <summary>The sentence for the id the reference holds, or null when it is no id of this namer's type.</summary>
    string? Say(object? id);
}
