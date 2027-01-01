using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt.Changes;
using Microsoft.Extensions.DependencyInjection;
using SIL.Harmony;

namespace FwLiteProjectSync.Tests;

/// <summary>FieldWorks can only have a picture once, but in FW Lite it can be in two meanings, for example after a restore.</summary>
[Trait("Category", "Integration")]
public class PictureInTwoMeaningsTests(SyncFixture fixture) : MergeSyncTestsBase(fixture)
{
    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await CreateEntry(FwData, "A", Sense("a1"));
        await CreateEntry(FwData, "B", Sense("b1"));
        await AddPicture(FwData, "b1", "p");
        await Import();
    }

    /// <summary>However it got there</summary>
    [Theory]
    [InlineData("A", "B", true)]
    [InlineData("A", "B", false)]
    [InlineData("B", "A", true)]
    [InlineData("B", "A", false)]
    public async Task APictureThatIsInTwoMeanings_DoesNotStopTheSync_WhenFieldWorksMergesTheirWords(string source, string into, bool repeatsMerges)
    {
        Fixture.SyncConfig.RepeatFieldWorksMergesInCrdt = repeatsMerges;
        var picture = (await Crdt.GetSense(Id("B"), Id("b1")))!.Pictures.Single();
        await Fixture.Services.GetRequiredService<DataModel>().AddChange(Guid.NewGuid(), new CreateSensePictureChange(picture, Id("a1")));
        MergeInFieldWorks(source, into);

        await Sync();
        await Sync();

        (await Show(FwData)).Should().BeOneOf(into == "A" ? ["A(a1 b1+p)", "A(a1+p b1)"] : ["B(b1+p a1)", "B(b1 a1+p)"]);
    }
}
