namespace CoreBanking.Ledger.Contracts.Customers;

// Document is the CPF, digits only. AccountCode is the customer's deposit account.
public sealed record CustomerSummary(Guid Id, string Name, string Document, string AccountCode);
