using CoreBanking.Ledger.Application.Abstractions;
using CoreBanking.Ledger.Contracts.Postings;
using CoreBanking.Ledger.Domain;
using CoreBanking.Ledger.Domain.Accounts;
using CoreBanking.Ledger.Domain.Entries;

namespace CoreBanking.Ledger.Application.Postings;

// Posts an entry whose lines name the accounts by code, as other modules know them.
public sealed class PostByCodesHandler(IAccountRepository accounts, PostingWorkflow workflow, TimeProvider time)
{
    public async Task<PostingResult> HandleAsync(PostByCodesCommand command, CancellationToken ct)
    {
        var lines = new List<PostingLine>();

        foreach (var line in command.Lines)
        {
            var account = await accounts.FindByCodeAsync(line.AccountCode, ct)
                ?? throw new NotFoundException("Account", line.AccountCode);

            lines.Add(new PostingLine(account.Id, ToDomain(line.Side), Money.Of(line.Amount)));
        }

        var entry = JournalEntry.Create(
            command.BookingDate, time.GetUtcNow(), command.Description, command.ExternalReference, lines);

        return await workflow.PostAsync(entry, ct);
    }

    private static PostingSide ToDomain(LedgerPostingSide side) => side switch
    {
        LedgerPostingSide.Debit => PostingSide.Debit,
        LedgerPostingSide.Credit => PostingSide.Credit,
        _ => throw new DomainException("posting.invalid_side", "Posting side must be debit or credit."),
    };
}
