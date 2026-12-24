using System.Xml;

namespace CoreBanking.Ledger.Domain.Customers;

public sealed class Customer
{
    public const int MaxNameLength = 200;

    public Guid Id { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public CpfNumber Document { get; private set; }

    // Used by EF Core to materialize customers from the database.
    private Customer()
    {
    }

    public static Customer Register(string name, CpfNumber document)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new DomainException("customer.name_required", "Customer name is required.");
        }

        if (name.Length > MaxNameLength)
        {
            throw new DomainException(
                "customer.name_too_long",
                $"Customer name must have at most {MaxNameLength} characters.");
        }

        if (HasInvalidCharacter(name))
        {
            throw new DomainException(
                "customer.invalid_name", "Customer name must not contain control or invalid characters.");
        }

        return new Customer
        {
            Id = Guid.NewGuid(),
            Name = name,
            Document = document,
        };
    }

    // Control characters have no place in a name. The other check is XML's: the regulatory report carries the
    // name, and a character XML cannot hold (U+FFFF, half a surrogate pair) stops the whole report.
    private static bool HasInvalidCharacter(string name)
    {
        for (var i = 0; i < name.Length; i++)
        {
            if (i + 1 < name.Length && XmlConvert.IsXmlSurrogatePair(name[i + 1], name[i]))
            {
                i++;
                continue;
            }

            if (char.IsControl(name[i]) || !XmlConvert.IsXmlChar(name[i]))
            {
                return true;
            }
        }

        return false;
    }
}
