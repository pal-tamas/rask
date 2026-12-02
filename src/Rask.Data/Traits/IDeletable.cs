namespace Rask.Data;

/// <summary>The aggregate gets a generated <c>X.Delete(id)</c>, which removes the row.</summary>
#pragma warning disable CA1040 // a marker: the interface IS the declaration, read by the generator
public interface IDeletable : IDeletes;
#pragma warning restore CA1040
