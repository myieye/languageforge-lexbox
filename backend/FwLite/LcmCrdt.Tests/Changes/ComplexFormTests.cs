using LcmCrdt.Changes.Entries;
using LcmCrdt.Objects;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.Harmony.Changes;
using ComplexFormType = MiniLcm.Models.ComplexFormType;

namespace LcmCrdt.Tests.Changes;

public class ComplexFormTests(MiniLcmApiFixture fixture) : IClassFixture<MiniLcmApiFixture>
{
    [Fact]
    public async Task AddComplexFormType()
    {
        var complexFormType = new ComplexFormType() { Id = Guid.NewGuid(), Name = new() { { "en", "test" } } };
        await fixture.Api.CreateComplexFormType(complexFormType);
        var complexEntry = await fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "Coat rack" } }, });
        var change = new AddComplexFormTypeChange(complexEntry.Id,complexFormType);
        await fixture.DataModel.AddChange(Guid.NewGuid(), change);
        complexEntry = await fixture.Api.GetEntry(complexEntry.Id);
        complexEntry.Should().NotBeNull();
        complexEntry.ComplexFormTypes.Should().ContainSingle().Which.Id.Should().Be(change.ComplexFormType.Id);
    }

    [Fact]
    public async Task RemoveComplexFormType()
    {
        var complexEntry = await fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "Coat rack" } }, });
        var complexFormType = new ComplexFormType() { Id = Guid.NewGuid(), Name = new(){ { "en", "test" } } };
        await fixture.Api.CreateComplexFormType(complexFormType);
        await fixture.DataModel.AddChange(
            Guid.NewGuid(),
            new AddComplexFormTypeChange(complexEntry.Id, complexFormType)
        );
        complexEntry = await fixture.Api.GetEntry(complexEntry.Id);
        complexEntry.Should().NotBeNull();
        complexEntry.ComplexFormTypes.Should().ContainSingle().Which.Id.Should().Be(complexFormType.Id);
        await fixture.DataModel.AddChange(
            Guid.NewGuid(),
            new RemoveComplexFormTypeChange(complexEntry.Id, complexFormType.Id)
        );
        complexEntry = await fixture.Api.GetEntry(complexEntry.Id);
        complexEntry.Should().NotBeNull();
        complexEntry.ComplexFormTypes.Should().BeEmpty();
    }

    [Fact]
    public async Task AddEntryComponent_SenseFromAnotherEntry_UsesTheSensesEntry()
    {
        var complexEntry = await fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "Coat rack" } }, });
        var senseId = Guid.NewGuid();
        var coatEntry = await fixture.Api.CreateEntry(new()
        {
            LexemeForm = { { "en", "Coat" } },
            Senses = [new Sense { Id = senseId, Gloss = { { "en", "garment" } } }]
        });
        var rackEntry = await fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "Rack" } }, });

        await fixture.DataModel.AddChange(Guid.NewGuid(),
            new AddEntryComponentChange(Guid.NewGuid(), 1, complexEntry.Id, rackEntry.Id, senseId));

        var component = (await fixture.Api.GetEntry(complexEntry.Id))!.Components.Should().ContainSingle().Subject;
        component.ComponentEntryId.Should().Be(coatEntry.Id);
        component.ComponentSenseId.Should().Be(senseId);
        component.ComponentHeadword.Should().Be("Coat");
        (await fixture.Api.GetEntry(coatEntry.Id))!.ComplexForms.Should().ContainSingle();
        (await fixture.Api.GetEntry(rackEntry.Id))!.ComplexForms.Should().BeEmpty();
    }

    [Fact]
    public async Task AddEntryComponent_WhenTheNamedEntryIsDeleted_KeepsTheLinkToTheSense()
    {
        var complexForm = await CreateEntryWithSense(fixture, "complex form");
        var named = await CreateEntryWithSense(fixture, "named");
        var owner = await CreateEntryWithSense(fixture, "owner of the sense");
        await fixture.Api.DeleteEntry(named.EntryId);

        await fixture.DataModel.AddChange(Guid.NewGuid(), Link(complexForm.EntryId, named.EntryId, owner.SenseId));

        (await fixture.Api.GetEntry(complexForm.EntryId))!.Components.Should().ContainSingle().Which.ComponentEntryId.Should().Be(owner.EntryId);
    }

    [Fact]
    public async Task AddEntryComponent()
    {
        var complexEntry = await fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "Coat rack" } }, });

        var coatEntry = await fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "Coat" } }, });
        var rackEntry = await fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "Rack" } }, });

        await fixture.DataModel.AddChange(Guid.NewGuid(), new AddEntryComponentChange(ComplexFormComponent.FromEntries(complexEntry, coatEntry)));
        await fixture.DataModel.AddChange(Guid.NewGuid(), new AddEntryComponentChange(ComplexFormComponent.FromEntries(complexEntry, rackEntry)));
        complexEntry = await fixture.Api.GetEntry(complexEntry.Id);
        complexEntry.Should().NotBeNull();
        complexEntry.Components.Should().ContainSingle(e => e.ComponentEntryId == coatEntry.Id);
        complexEntry.Components.Should().ContainSingle(e => e.ComponentEntryId == rackEntry.Id);

        coatEntry = await fixture.Api.GetEntry(coatEntry.Id);
        coatEntry.Should().NotBeNull();
        coatEntry.ComplexForms.Should().ContainSingle(e => e.ComplexFormEntryId == complexEntry.Id);
    }

    [Fact]
    public async Task DeleteEntryComponent()
    {
        var complexEntry = await fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "Coat rack" } }, });
        var coatEntry = await fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "Coat" } }, });
        var rackEntry = await fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "Rack" } }, });

        await fixture.DataModel.AddChange(Guid.NewGuid(), new AddEntryComponentChange(ComplexFormComponent.FromEntries(complexEntry, coatEntry)));
        await fixture.DataModel.AddChange(Guid.NewGuid(), new AddEntryComponentChange(ComplexFormComponent.FromEntries(complexEntry, rackEntry)));
        complexEntry = await fixture.Api.GetEntry(complexEntry.Id);
        complexEntry.Should().NotBeNull();
        var component = complexEntry.Components.First();

        await fixture.DataModel.AddChange(Guid.NewGuid(), new DeleteChange<ComplexFormComponent>(component.Id));
        complexEntry = await fixture.Api.GetEntry(complexEntry.Id);
        complexEntry.Should().NotBeNull();
        complexEntry.Components.Should().NotContain(c => c.Id == component.Id);
    }

    [Fact]
    public async Task DuplicateComponentsAreDeleted()
    {
        var complexEntry = await fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "Coat rack" } }, });
        var coatEntry = await fixture.Api.CreateEntry(new() { LexemeForm = { { "en", "Coat" } }, });

        await fixture.DataModel.AddChange(Guid.NewGuid(), new AddEntryComponentChange(ComplexFormComponent.FromEntries(complexEntry, coatEntry)));
        await fixture.DataModel.AddChange(Guid.NewGuid(), new AddEntryComponentChange(ComplexFormComponent.FromEntries(complexEntry, coatEntry)));
        complexEntry = await fixture.Api.GetEntry(complexEntry.Id);
        complexEntry.Should().NotBeNull();
        complexEntry.Components.Should().ContainSingle(e => e.ComponentEntryId == coatEntry.Id);

        coatEntry = await fixture.Api.GetEntry(coatEntry.Id);
        coatEntry.Should().NotBeNull();
        coatEntry.ComplexForms.Should().ContainSingle(e => e.ComplexFormEntryId == complexEntry.Id);
    }

    private static AddEntryComponentChange Link(Guid complexFormId, Guid componentId, Guid? senseId = null) =>
        new(Guid.NewGuid(), 1, complexFormId, componentId, senseId);

    private static async Task<(Guid EntryId, Guid SenseId)> CreateEntryWithSense(MiniLcmApiFixture client, string headword)
    {
        var entry = await client.Api.CreateEntry(new()
        {
            LexemeForm = { { "en", headword } },
            Senses = [new Sense { Id = Guid.NewGuid(), Gloss = { { "en", headword } } }]
        });
        return (entry.Id, entry.Senses.Single().Id);
    }

    [Theory]
    [InlineData(0, 1, 2)]
    [InlineData(0, 2, 1)]
    [InlineData(1, 0, 2)]
    [InlineData(1, 2, 0)]
    [InlineData(2, 0, 1)]
    [InlineData(2, 1, 0)]
    public async Task ALoopThroughASense_KeepsAllLinksInAnyOrder(params int[] order)
    {
        var a = await CreateEntryWithSense(fixture, "a");
        var b = await CreateEntryWithSense(fixture, "b");
        var c = await CreateEntryWithSense(fixture, "c");
        AddEntryComponentChange[] links = [Link(a.EntryId, b.EntryId, b.SenseId), Link(b.EntryId, c.EntryId), Link(c.EntryId, a.EntryId)];

        foreach (var i in order) await fixture.DataModel.AddChange(Guid.NewGuid(), links[i]);

        (await fixture.Api.GetEntry(a.EntryId))!.Components.Should().ContainSingle().Which.ComponentSenseId.Should().Be(b.SenseId);
        (await fixture.Api.GetEntry(b.EntryId))!.Components.Should().ContainSingle().Which.ComponentEntryId.Should().Be(c.EntryId);
        (await fixture.Api.GetEntry(c.EntryId))!.Components.Should().ContainSingle().Which.ComponentEntryId.Should().Be(a.EntryId);
    }

    [Fact]
    public async Task ALoopOfEntries_DropsTheLinkThatClosesIt()
    {
        var a = await CreateEntryWithSense(fixture, "a");
        var b = await CreateEntryWithSense(fixture, "b");
        var c = await CreateEntryWithSense(fixture, "c");

        await fixture.DataModel.AddChange(Guid.NewGuid(), Link(a.EntryId, b.EntryId));
        await fixture.DataModel.AddChange(Guid.NewGuid(), Link(b.EntryId, c.EntryId));
        await fixture.DataModel.AddChange(Guid.NewGuid(), Link(c.EntryId, a.EntryId));

        (await fixture.Api.GetEntry(a.EntryId))!.Components.Should().ContainSingle();
        (await fixture.Api.GetEntry(b.EntryId))!.Components.Should().ContainSingle();
        (await fixture.Api.GetEntry(c.EntryId))!.Components.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ALinkToTheEntryItself_IsDropped(bool toSense)
    {
        var a = await CreateEntryWithSense(fixture, "a");

        await fixture.DataModel.AddChange(Guid.NewGuid(), Link(a.EntryId, a.EntryId, toSense ? a.SenseId : null));

        (await fixture.Api.GetEntry(a.EntryId))!.Components.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OppositeLinksAddedOffline_KeepTheEarlierOneOnBothDevices(bool firstDeviceSyncsFirst)
    {
        await using var devices = await TwoDevices.Create();
        var a = await CreateEntryWithSense(devices.First, "a");
        var b = await CreateEntryWithSense(devices.First, "b");
        await devices.Sync();

        await devices.First.DataModel.AddChange(Guid.NewGuid(), Link(a.EntryId, b.EntryId));
        await devices.Second.DataModel.AddChange(Guid.NewGuid(), Link(b.EntryId, a.EntryId));
        await devices.Sync(firstDeviceSyncsFirst);

        await devices.ShouldBothHaveComponents((a.EntryId, b.EntryId, null));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASenseMovedInAnEarlierCommitThatArrivesLater_DecidesTheLinksEntry(bool firstDeviceSyncsFirst)
    {
        await using var devices = await TwoDevices.Create();
        var complexForm = await CreateEntryWithSense(devices.First, "complex form");
        var from = await CreateEntryWithSense(devices.First, "from");
        var to = await CreateEntryWithSense(devices.First, "to");
        await devices.Sync();

        await devices.Second.Api.SubmitMoveSense(to.EntryId, from.SenseId, new BetweenPosition(to.SenseId, null), MoveKind.Reparent);
        await devices.First.DataModel.AddChange(Guid.NewGuid(), Link(complexForm.EntryId, from.EntryId, from.SenseId));
        (await devices.First.Api.GetEntry(complexForm.EntryId))!.Components.Single().ComponentEntryId.Should().Be(from.EntryId);
        await devices.Sync(firstDeviceSyncsFirst);

        await devices.ShouldBothHaveComponents((complexForm.EntryId, to.EntryId, from.SenseId));
    }

    private sealed class TwoDevices(MiniLcmApiFixture first, MiniLcmApiFixture second) : IAsyncDisposable
    {
        public MiniLcmApiFixture First { get; } = first;
        public MiniLcmApiFixture Second { get; } = second;

        public static async Task<TwoDevices> Create()
        {
            var first = MiniLcmApiFixture.Create();
            await first.InitializeAsync();
            var second = MiniLcmApiFixture.Create(seedWs: false, projectId: first.GetService<CurrentProjectService>().ProjectData.Id);
            await second.InitializeAsync();
            return new TwoDevices(first, second);
        }

        public async Task Sync(bool firstDeviceSyncsFirst = true)
        {
            var (from, to) = firstDeviceSyncsFirst ? (First, Second) : (Second, First);
            await from.DataModel.SyncWith(to.DataModel);
        }

        public async Task ShouldBothHaveComponents(params (Guid ComplexFormId, Guid ComponentId, Guid? SenseId)[] expected)
        {
            foreach (var device in new[] { First, Second })
            {
                (await Components(device)).Should().BeEquivalentTo(expected);
                await device.DataModel.RegenerateSnapshots();
                (await Components(device)).Should().BeEquivalentTo(expected, "replaying everything changes nothing");
            }
        }

        private static async Task<(Guid, Guid, Guid?)[]> Components(MiniLcmApiFixture device) =>
            [.. (await device.Api.GetAllEntries().ToArrayAsync()).SelectMany(e => e.Components)
                .Select(c => (c.ComplexFormEntryId, c.ComponentEntryId, c.ComponentSenseId))];

        public async ValueTask DisposeAsync()
        {
            await First.DisposeAsync();
            await Second.DisposeAsync();
        }
    }
}
