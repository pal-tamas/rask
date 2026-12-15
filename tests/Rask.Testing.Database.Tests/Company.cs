using Microsoft.EntityFrameworkCore;
using Rask.Cqrs;

namespace Rask.Testing.Database.Tests;

/// <summary>A company, which refuses to go while it still has contacts — and only the database knows whether it does.</summary>
public sealed class Company : Aggregate<Guid>
{
    public global::Rask.Values.Timestamp CreatedAt { get; }
    public global::Rask.Values.Timestamp UpdatedAt { get; }

    public const string StillHasContacts = "A company that still has contacts is not removed.";

    private Company() { } // EF materialization

    public string Name { get; private set; } = "";

    public static Company Named(string name) => new() { Name = name };

    public void Rename(string name) => Name = name;

    /// <summary>Removes the company through <paramref name="db" />, unless a contact still belongs to it.</summary>
    public async Task Remove(DbContext db)
    {
        ArgumentNullException.ThrowIfNull(db);

        if (await Contact.Where(c => c.CompanyId == Id).Any())
        {
            throw new TestRefusal(StillHasContacts);
        }

        db.Remove(this);
    }

    public new void Delete() => base.Delete();
}

/// <summary>Someone at a company.</summary>
public sealed class Contact : Aggregate<Guid>
{
    public global::Rask.Values.Timestamp CreatedAt { get; }
    public global::Rask.Values.Timestamp UpdatedAt { get; }

    private Contact() { } // EF materialization

    public Guid CompanyId { get; private set; }

    public static Contact At(Company company) => new() { CompanyId = company.Id };

    public new void Delete() => base.Delete();
}
