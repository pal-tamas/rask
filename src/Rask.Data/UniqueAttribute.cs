namespace Rask.Data;

/// <summary>
///     No two rows hold the same value of this member — within a tenant, on a type that belongs to one:
///     <c>[Unique] public TankName Name { get; private set; }</c>, as Rails' <c>validates :name, uniqueness: true</c>.
/// </summary>
/// <remarks>
///     <para>
///         The database decides: a unique index over the member — and the tenant's column after it on an aggregate that
///         <see cref="IBelongsTo{TTenant}" /> a tenant, <c>(Name, TenantId)</c>; a child's index is over the member alone — exactly the index
///         <c>b.HasIndex(x =&gt; new { x.Name, x.TenantId }).IsUnique("…")</c> makes, so a model moving to the attribute
///         changes no column, no index and no migration.
///     </para>
///     <para>
///         A save that collides fails under the member's field, in the sentence given here, or else in one made of the
///         type's and the member's names (<c>[DisplayName]</c>, <c>[Display(Name = …)]</c>): "A tank with this name already
///         exists." — "Ilyen néven már létezik tartály." in Hungarian; on a reference, "The pistol already belongs to another
///         tank.". An index over several members, a filtered one or a named one stays in <c>Configure</c>.
///     </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
public sealed class UniqueAttribute : Attribute
{
    /// <summary>Unique, said in the sentence made of the type's and the member's names.</summary>
    public UniqueAttribute()
    {
    }

    /// <summary>Unique, said in <paramref name="message" />.</summary>
    /// <param name="message">What to tell the person whose value collided. Shown as written.</param>
    public UniqueAttribute(string message) => Message = message;

    /// <summary>The sentence a collision says, or null for the one made of the names.</summary>
    public string? Message { get; }
}
