using Vispl.HRManagement.BM.Mobile;
using Vispl.HRManagement.Contracts.Recruitment;
using Xunit;

namespace Vispl.HRManagement.Tests;

public sealed class OpeningPipelineStageTests
{
    [Theory]
    [InlineData("Offer", ApplicationStages.Offered)]
    [InlineData("offer", ApplicationStages.Offered)]
    [InlineData(" Offer ", ApplicationStages.Offered)]
    [InlineData("Offered", ApplicationStages.Offered)]
    [InlineData("applied", ApplicationStages.Applied)]
    [InlineData("HIRED", ApplicationStages.Hired)]
    [InlineData("rejected", ApplicationStages.Rejected)]
    [InlineData("withdrawn", ApplicationStages.Withdrawn)]
    [InlineData("offerdeclined", ApplicationStages.OfferDeclined)]
    [InlineData(null, ApplicationStages.Applied)]
    [InlineData("   ", ApplicationStages.Applied)]
    public void NormalizeApplicationStage_maps_legacy_Offer_and_case_variants(string? input, string expected)
    {
        Assert.Equal(expected, WorkforceReportService.NormalizeApplicationStage(input));
    }

    [Fact]
    public void SummarizeOpeningStages_reconciles_StoreManager_including_legacy_Offer_rows()
    {
        var t = new DateTimeOffset(2026, 12, 21, 10, 0, 0, TimeSpan.Zero);
        var stages = new (string Stage, int Count, DateTimeOffset LatestUtc)[]
        {
            ("Applied", 1, t.AddHours(-5)),
            ("Interviewing", 1, t.AddHours(-4)),
            ("Shortlisted", 1, t.AddHours(-3)),
            ("Offered", 1, t.AddHours(-2)),
            ("Hired", 1, t.AddHours(-1)),
            ("Offer", 2, t)
        };

        var summary = WorkforceReportService.SummarizeOpeningStages(stages);

        Assert.Equal(7, summary.TotalApplicants);
        Assert.Equal(1, summary.NewApplicants);
        Assert.Equal(5, summary.InProgress);
        Assert.Equal(1, summary.Hired);
        Assert.Equal(0, summary.Rejected);
        Assert.Equal(summary.TotalApplicants, summary.NewApplicants + summary.InProgress + summary.Hired + summary.Rejected);

        var offeredEntry = Assert.Single(summary.ByStage, s => s.Stage == ApplicationStages.Offered);
        Assert.Equal(3, offeredEntry.Count);
        Assert.DoesNotContain(summary.ByStage, s => s.Stage == "Offer");
    }

    [Fact]
    public void SummarizeOpeningStages_reconciles_VisualMerchandiser_with_Rejected_stage()
    {
        var t = new DateTimeOffset(2026, 12, 21, 10, 0, 0, TimeSpan.Zero);
        var stages = new (string Stage, int Count, DateTimeOffset LatestUtc)[]
        {
            ("Shortlisted", 1, t.AddHours(-1)),
            ("Rejected", 1, t)
        };

        var summary = WorkforceReportService.SummarizeOpeningStages(stages);

        Assert.Equal(2, summary.TotalApplicants);
        Assert.Equal(0, summary.NewApplicants);
        Assert.Equal(1, summary.InProgress);
        Assert.Equal(0, summary.Hired);
        Assert.Equal(1, summary.Rejected);
        Assert.Equal(summary.TotalApplicants, summary.NewApplicants + summary.InProgress + summary.Hired + summary.Rejected);
    }

    [Fact]
    public void SummarizeOpeningStages_preserves_sum_invariant_across_all_canonical_and_unknown_stages()
    {
        var t = new DateTimeOffset(2026, 12, 21, 10, 0, 0, TimeSpan.Zero);
        var stages = ApplicationStages.All
            .Select((stage, index) => (stage, index + 1, t.AddMinutes(index)))
            .Append(("ExecutiveReview", 2, t.AddHours(1)))
            .ToList();

        var summary = WorkforceReportService.SummarizeOpeningStages(stages);
        var expectedTotal = stages.Sum(s => s.Item2);

        Assert.Equal(expectedTotal, summary.TotalApplicants);
        Assert.Equal(summary.TotalApplicants, summary.NewApplicants + summary.InProgress + summary.Hired + summary.Rejected);
        Assert.Equal(1, summary.NewApplicants); // Applied
        Assert.Equal(9, summary.Hired);         // Hired (index 8 -> 9)
        Assert.Equal(7 + 10 + 11, summary.Rejected); // OfferDeclined(7) + Rejected(10) + Withdrawn(11)
    }
}
