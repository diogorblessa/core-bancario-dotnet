using CoreBanking.RegulatoryReporting.Worker.Hosting;
using CoreBanking.RegulatoryReporting.Worker.Reporting;

namespace CoreBanking.RegulatoryReporting.Tests.Hosting;

public class RunOnceServiceTests
{
    // One line of JSON, camelCase, for whoever ran the command (a scheduler, a pipeline, a person in the terminal).
    [Fact]
    public void FailureJson_HasReferenceDateAndEveryError()
    {
        var json = RunOnceService.FailureJson(new DateOnly(2026, 10, 31),
        [
            new ValidationError("period.not_closed", "Period 2026-10 is not closed."),
            new ValidationError("report.empty", "No customer."),
        ]);

        Assert.Equal(
            """{"referenceDate":"2026-10-31","errors":[{"code":"period.not_closed","message":"Period 2026-10 is not closed."},{"code":"report.empty","message":"No customer."}]}""",
            json);
    }
}
