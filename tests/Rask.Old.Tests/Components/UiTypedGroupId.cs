namespace Rask.OldTests.Components;

/// <summary>Another typed id, of another table: a select over it must never be handed a <see cref="UiTypedCompanyId" /> row.</summary>
public readonly partial record struct UiTypedGroupId(int Value);
