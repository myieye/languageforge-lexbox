using LexCore.Sync;
using MiniLcm;
using MiniLcm.Models;

namespace Testing.FwHeadless.Services;

/// <summary>
/// Somebody gives a word a publication and a complex form type, and somebody deletes both before the next sync.
/// The word keeps them in Harmony, and FieldWorks refuses to add what it doesn't have. That blocked every later sync.
/// </summary>
public class DeletedListItemTests(SyncSimulationTemplate template) : IClassFixture<SyncSimulationTemplate>
{
    [Fact]
    public async Task AnItemAddedAndDeletedBetweenTwoSyncsDoesntBlockThem()
    {
        await using var simulation = await template.StartSimulation();
        await AddAndDeleteItems(simulation);
        await simulation.EditInLite("lite");
        simulation.EditInFieldWorks("fieldworks");

        await ShouldSync(simulation);
    }

    public static TheoryData<CrashPoint> CrashPoints => [.. Enum.GetValues<CrashPoint>()];

    [Theory]
    [MemberData(nameof(CrashPoints))]
    public async Task AMergeWithSuchAnItemCanBeKilled(CrashPoint point)
    {
        await using var simulation = await template.StartSimulation();
        await AddAndDeleteItems(simulation);
        await simulation.EditInLite("lite");
        simulation.EditInFieldWorks("fieldworks");
        simulation.NextCrash = point;

        (await simulation.SyncUnlessKilled()).Should().BeNull();

        await ShouldSync(simulation);
    }

    [Fact]
    public async Task ItemsDeletedWhileAMergeRunsDontBlockTheNextOne()
    {
        await using var simulation = await template.StartSimulation();
        await simulation.EditInLite("lite");
        simulation.EditInFieldWorks("fieldworks");
        simulation.DuringNextMerge = () => AddAndDeleteItems(simulation);

        await ShouldSync(simulation);
    }

    private static async Task ShouldSync(SyncSimulation simulation)
    {
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
        // it takes the items off the word, and if the first merge started without them, that takes one more
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);
        (await simulation.Sync()).Status.Should().Be(SyncJobStatusEnum.Success);

        (await simulation.Sync()).Should().Be(new SyncJobResult(new SyncResult(0, 0)));
        (await simulation.GlossesEverywhere()).Should().AllBeEquivalentTo(new SyncSimulation.Glosses("lite", "fieldworks"));
        await simulation.InLite(async api =>
        {
            var publications = await api.GetPublications().Select(p => p.Id).ToArrayAsync();
            var entry = (await api.GetEntry(simulation.LiteWord.EntryId))!;
            entry.ComplexFormTypes.Should().BeEmpty();
            entry.PublishIn.Select(p => p.Id).Should().BeSubsetOf(publications);
        });
    }

    private static Task AddAndDeleteItems(SyncSimulation simulation) => simulation.InLite(async api =>
    {
        var publication = await api.CreatePublication(new Publication { Id = Guid.NewGuid(), Name = { { "en", "short-lived" } } });
        var type = await api.CreateComplexFormType(new ComplexFormType { Id = Guid.NewGuid(), Name = new() { { "en", "short-lived" } } });
        await api.AddPublication(simulation.LiteWord.EntryId, publication.Id);
        await api.AddComplexFormType(simulation.LiteWord.EntryId, type.Id);
        await api.DeletePublication(publication.Id);
        await api.DeleteComplexFormType(type.Id);
    });
}
