using CoreBanking.RegulatoryReporting.Worker.Reporting;

namespace CoreBanking.RegulatoryReporting.Tests.Reporting;

public class ReferenceDateTests
{
    [Theory]
    [InlineData("2026-10-31", 2026, 10, 31)]
    [InlineData("2026-11-30", 2026, 11, 30)]
    [InlineData("2028-02-29", 2028, 2, 29)]
    public void Parse_LastDayOfMonth_Accepts(string text, int year, int month, int day) =>
        Assert.Equal(new DateOnly(year, month, day), ReferenceDate.Parse(text));

    [Theory]
    [InlineData("2026-10-30")]
    [InlineData("2026-02-28x")]
    [InlineData("31/10/2026")]
    [InlineData("")]
    public void Parse_NotLastDay_Throws(string text) =>
        Assert.Throws<ArgumentException>(() => ReferenceDate.Parse(text));
}
