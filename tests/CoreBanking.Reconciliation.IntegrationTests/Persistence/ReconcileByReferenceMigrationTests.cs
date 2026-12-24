using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

using CoreBanking.Reconciliation.Infrastructure.Persistence;
using CoreBanking.Reconciliation.IntegrationTests.Api;
using CoreBanking.Reconciliation.IntegrationTests.Infrastructure;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace CoreBanking.Reconciliation.IntegrationTests.Persistence;

// Each test migrates its own database step by step, to see what the ReconcileByReference migration does to rows
// written by the version before it.
[Collection(ReconciliationCollection.Name)]
public sealed class ReconcileByReferenceMigrationTests(ReconciliationFixture fixture)
{
    private const string PreviousMigration = "20261219210617_StoreReferencesAsUnicode";

    // Before the migration, the ledger item kept the reference as sent, so an old row can hold "PIX-1 ". SQL Server
    // ignores trailing spaces when it compares strings, the Reconciler does not: left as it was, the old item and the
    // statement line "PIX-1" are two groups with the same key (date, reference, position 0), and every upload of the
    // date fails. A leading space is not ignored, so " PIX-2" never matches "PIX-2". The migration trims the old rows,
    // so they match like new ones.
    //
    // The same database then goes back down: the results of two references both start at position 0, and the old key
    // (date, position) must still be created.
    [Fact]
    public async Task OldReferenceWithSpaces_IsTrimmed_AndTheMigrationGoesBackDown()
    {
        var ct = TestContext.Current.CancellationToken;
        // As admin: the test creates and drops its own database, which only the init step may do.
        var connectionString = new SqlConnectionStringBuilder(fixture.AdminConnectionString)
        {
            InitialCatalog = $"CoreBankingReconciliationMigration{Guid.NewGuid():N}",
        }.ConnectionString;
        await using var api = new ReconciliationServiceFactory(connectionString);
        await using var scope = api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ReconciliationDbContext>();
        var migrator = db.GetService<IMigrator>();
        try
        {
            await migrator.MigrateAsync(PreviousMigration, cancellationToken: ct);
            await db.Database.ExecuteSqlRawAsync(
                """
                INSERT INTO reconciliation.LedgerItems (JournalEntryId, ExternalReference, BookingDate, RecordedAt, Amount)
                VALUES
                    (NEWID(), N'PIX-1 ', '2026-04-07', SYSDATETIMEOFFSET(), 10.00),
                    (NEWID(), N' PIX-2', '2026-04-07', SYSDATETIMEOFFSET(), 5.00)
                """,
                ct);
            await db.Database.MigrateAsync(ct);

            using var content = new MultipartFormDataContent
            {
                { new StringContent("2026-04-07"), "date" },
                {
                    new ByteArrayContent(Encoding.UTF8.GetBytes(
                        "external_reference,date,amount\nPIX-1,2026-04-07,10.00\nPIX-2,2026-04-07,5.00\n")),
                    "file",
                    "extrato.csv"
                },
            };
            var upload = await api.CreateClient().PostAsync("/statements", content, ct);

            Assert.Equal(HttpStatusCode.OK, upload.StatusCode);
            var items = (await upload.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("items").EnumerateArray()
                .Select(i => (i.GetProperty("externalReference").GetString(), i.GetProperty("status").GetString()))
                .ToList();
            Assert.Equal([("PIX-1", "Matched"), ("PIX-2", "Matched")], items);

            await migrator.MigrateAsync(PreviousMigration, cancellationToken: ct);
            var positions = await db.Database
                .SqlQueryRaw<int>("SELECT Position AS Value FROM reconciliation.ReconciliationResults ORDER BY Position")
                .ToListAsync(ct);
            Assert.Equal([0, 1], positions);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }
}
