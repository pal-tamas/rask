using Rask.Values;

namespace Rask.Site.Features;

public sealed class CheckoutModel : IRules
{
    public string Name { get; set; } = "";

    public string Email { get; set; } = "";

    public AddressModel Address { get; set; } = new();

    // A problem with the address is named by its path, Address.Street, and shown under that nested field.
    public async IAsyncEnumerable<Problem> Rules()
    {
        if (string.IsNullOrWhiteSpace(Name))
        {
            yield return Problem.At(Name, "Name is required.");
        }
        else if (Name.Length > 60)
        {
            yield return Problem.At(Name, "Name must be 60 characters or fewer.");
        }

        if (string.IsNullOrWhiteSpace(Email))
        {
            yield return Problem.At(Email, "Email is required.");
        }
        else if (!EmailShape.Fits(Email))
        {
            yield return Problem.At(Email, "Looks like an invalid email.");
        }

        if (string.IsNullOrWhiteSpace(Address.Street))
        {
            yield return Problem.At(() => Address.Street, "Street is required.");
        }

        if (string.IsNullOrWhiteSpace(Address.City))
        {
            yield return Problem.At(() => Address.City, "City is required.");
        }

        if (string.IsNullOrWhiteSpace(Address.Country))
        {
            yield return Problem.At(() => Address.Country, "Country is required.");
        }
        else if (Address.Country is not [>= 'A' and <= 'Z', >= 'A' and <= 'Z'])
        {
            yield return Problem.At(() => Address.Country, "Use the ISO 2-letter code.");
        }
    }
}
