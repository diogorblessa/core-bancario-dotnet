using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using CoreBanking.Ledger.Application.Abstractions;
using CoreBanking.Ledger.Application.Idempotency;
using CoreBanking.Ledger.Application.Postings;
using CoreBanking.Ledger.Contracts.Postings;
using CoreBanking.Ledger.Domain;
using CoreBanking.Ledger.Infrastructure.Idempotency;

namespace CoreBanking.Ledger.Infrastructure.Postings;

// The in-process entry to the ledger for other modules. It goes through the same IdempotentExecutor as the HTTP API,
// and only types from Ledger.Contracts leave it.
internal sealed class LedgerPostingService(IdempotentExecutor executor) : ILedgerPostingService
{
    // Saved with the key like the HTTP status of a posting route; no one reads it here.
    private const int Created = 201;

    public async Task<LedgerPostingResult> PostAsync(
        LedgerPostingRequest request, string idempotencyKey, CancellationToken ct)
    {
        var command = new PostByCodesCommand(
            request.BookingDate, request.Description, request.ExternalReference, request.Lines);

        try
        {
            var result = await executor.ExecuteAsync<PostByCodesHandler, PostingResult>(
                IdempotencyRecord.ModuleKeyPrefix + idempotencyKey,
                Hash(request),
                Created,
                (handler, token) => handler.HandleAsync(command, token),
                posted => JsonSerializer.Serialize(posted, JsonSerializerOptions.Web),
                ct);

            // The body is the one saved with the key, so a replay returns the first entry's id.
            var saved = JsonSerializer.Deserialize<PostingResult>(result.Body, JsonSerializerOptions.Web)!;

            return new LedgerPostingResult(saved.JournalEntryId, result.Replayed);
        }
        catch (DomainException ex)
        {
            throw new LedgerRejectedException(ex.Code, ex.Message);
        }
        catch (NotFoundException ex)
        {
            // A posting only looks accounts up.
            throw new LedgerRejectedException("account.not_found", ex.Message);
        }
    }

    // The prefix keeps these hashes apart from the HTTP ones, which start with the method and the path.
    private static string Hash(LedgerPostingRequest request)
    {
        // Adding 0.00 writes 100 as 100.00. Without it, a resend whose amount was read back from a decimal(19,2)
        // column would be a mismatch instead of a replay.
        var normalized = request with { Lines = [.. request.Lines.Select(l => l with { Amount = l.Amount + 0.00m })] };
        var json = JsonSerializer.Serialize(normalized, JsonSerializerOptions.Web);

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"ledger-posting\n{json}")));
    }
}
