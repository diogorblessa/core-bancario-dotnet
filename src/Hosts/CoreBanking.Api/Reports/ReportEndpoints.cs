using CoreBanking.Hosting.Auth;

using Microsoft.AspNetCore.Http.HttpResults;

namespace CoreBanking.Api.Reports;

// The regulatory reports for the back office. The files go through the API, with the token, and never by a presigned
// URL, which would work for whoever has it.
public static class ReportEndpoints
{
    public static IEndpointRouteBuilder MapReportEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/reports", ListAsync);

        // The file has the customers' full CPF.
        app.MapGet(@"/reports/{referenceMonth:regex(^\d{{4}}-\d{{2}}$)}/{fileName:regex(^\d{{14}}\.xml$)}", DownloadAsync)
            .RequireAuthorization(CoreBankingPolicies.DownloadReports)
            .Produces<Stream>(StatusCodes.Status200OK, "application/xml")
            .ProducesProblem(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<Ok<IReadOnlyList<ReportView>>> ListAsync(S3ReportReader reports, CancellationToken ct) =>
        TypedResults.Ok(await reports.ListAsync(ct));

    private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> DownloadAsync(
        string referenceMonth, string fileName, S3ReportReader reports, HttpContext http, CancellationToken ct)
    {
        var report = await reports.OpenAsync(referenceMonth, fileName, ct);
        if (report is null)
        {
            return TypedResults.Problem(
                $"There is no report {fileName} for {referenceMonth}.",
                statusCode: StatusCodes.Status404NotFound,
                extensions: new Dictionary<string, object?> { ["code"] = "report.not_found" });
        }

        http.Response.RegisterForDispose(report);

        // The month goes in the name: outside the bucket, the file's own name does not say it.
        return TypedResults.Stream(report.ResponseStream, "application/xml", $"credit-position-{referenceMonth}-{fileName}");
    }
}
