using Kaleido.Samples.PriorAuth.Seeder.CodeSet;

namespace Kaleido.Samples.PriorAuth.UnitTests.Seeder;

public sealed class HcpcsHistoryTests
{
    private static readonly DateOnly FirstRelease = new(2024, 1, 1);

    [Fact]
    public void TerminationReactivationAndDescriptionChangeKeepHistory()
    {
        var code = Assert.Single(HcpcsHistory.Build([
            Snapshot(FirstRelease, "Original", new DateOnly(2024, 3, 31), "D"),
            Snapshot(new DateOnly(2024, 4, 1), "Original", new DateOnly(2024, 3, 31), "N"),
            Snapshot(new DateOnly(2024, 7, 1), "Reactivated", null, "R")
        ]));

        Assert.Equal(3, code.ValidityPeriods.Count);
        Assert.Contains(code.ValidityPeriods, x => x.ValidFrom == new DateOnly(2020, 1, 1) && x.IsInferred && x.ValidThrough == new DateOnly(2023, 12, 31));
        Assert.Contains(code.ValidityPeriods, x => x.ValidFrom == FirstRelease && !x.IsInferred && x.ValidThrough == new DateOnly(2024, 3, 31));
        Assert.Equal(2, code.Revisions.Count);
    }

    [Fact]
    public void RetroactiveTerminationRemovesAnInitiallyAssumedActivePeriod()
    {
        var original = Snapshot(FirstRelease, "Original", null, "N");
        var correction = new HcpcsSnapshot("C8002", "Original", "Original", original.AddedDate,
            new DateOnly(2023, 12, 14), new DateOnly(2023, 12, 13), "D", new DateOnly(2025, 4, 1));
        var code = Assert.Single(HcpcsHistory.Build([original, correction]));

        var validity = Assert.Single(code.ValidityPeriods);
        Assert.True(validity.IsInferred);
        Assert.Equal(new DateOnly(2023, 12, 13), validity.ValidThrough);
    }

    [Fact]
    public void PackagedHistoryContainsAllReleasesAndRealCodes()
    {
        var path = Path.Join(AppContext.BaseDirectory, "assets", "codeset", "hcpcs-history.zip");
        var codes = HcpcsHistory.Load(path);
        var code = Assert.Single(codes, x => x.CodeValue == "C8002");

        Assert.Equal(new DateOnly(2026, 12, 31), code.ValidityPeriods.Last().ValidThrough);
        Assert.DoesNotContain(codes, x => x.CodeValue == "73721");
        Assert.True(codes.Count > 8_000);
        Assert.Equal(3, Assert.Single(codes, x => x.CodeValue == "J0570").ValidityPeriods.Count);
    }

    private static HcpcsSnapshot Snapshot(DateOnly release, string description, DateOnly? termination, string action) =>
        new("C8002", description, description, new DateOnly(2020, 1, 1), release, termination, action, release);
}
