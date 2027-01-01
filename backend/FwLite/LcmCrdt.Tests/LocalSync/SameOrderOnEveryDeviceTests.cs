using System.Text.Json;
using static LcmCrdt.Tests.LocalSync.LocalSyncTestHelpers;

namespace LcmCrdt.Tests.LocalSync;

/// <summary>
/// Rows are stored in the order they arrived in, which differs between devices that hold the same commits. Nothing may be shown in that order.
/// </summary>
public class SameOrderOnEveryDeviceTests : IAsyncLifetime
{
    private static readonly Guid ProjectId = Guid.Parse("8f0a3c52-71d6-4b0e-9a35-5d2be1c47f60");
    private readonly MiniLcmApiFixture _first = CreateFixture(ProjectId);
    private readonly MiniLcmApiFixture _second = CreateFixture(ProjectId, seedWs: false);
    private readonly MiniLcmApiFixture _joinsLater = CreateFixture(ProjectId, seedWs: false);

    public async Task InitializeAsync()
    {
        foreach (var device in (MiniLcmApiFixture[])[_first, _second, _joinsLater]) await device.InitializeAsync();
        await MakeEditor(_first, "first");
        await MakeEditor(_second, "second");
        // only managers add views
        foreach (var device in (MiniLcmApiFixture[])[_first, _second]) await device.GetService<CurrentProjectService>().UpdateUserRole(UserProjectRole.Manager);
    }

    public async Task DisposeAsync()
    {
        foreach (var device in (MiniLcmApiFixture[])[_first, _second, _joinsLater]) await device.DisposeAsync();
    }

    [Fact]
    public async Task WhatTwoDevicesAddedOffline_HasTheSameOrderEverywhere()
    {
        var word = await _first.Api.CreateEntry(new Entry
        {
            LexemeForm = { ["en"] = "word" },
            Senses = [new Sense { Id = Guid.NewGuid(), ExampleSentences = [new ExampleSentence { Id = Guid.NewGuid() }] }]
        });
        await _second.DataModel.SyncWith(_first.DataModel);
        // Random ids, so that several of each make it all but certain that the order of arrival isn't the order of the ids
        for (var i = 0; i < 4; i++)
        {
            await AddOneOfEach(_first.Api, word);
            await AddOneOfEach(_second.Api, word);
        }

        await _first.DataModel.SyncWith(_second.DataModel);
        await _joinsLater.DataModel.SyncWith(_first.DataModel);

        var expected = await Everything(_first);
        expected["Entries"].Should().HaveCount(25);
        expected["CustomViews"].Should().HaveCount(8);
        (await Everything(_second)).Should().BeEquivalentTo(expected, o => o.WithStrictOrdering());
        (await Everything(_joinsLater)).Should().BeEquivalentTo(expected, o => o.WithStrictOrdering());
        await _first.DataModel.RegenerateSnapshots();
        (await Everything(_first)).Should().BeEquivalentTo(expected, o => o.WithStrictOrdering());
    }

    private static async Task AddOneOfEach(IMiniLcmApi api, Entry word)
    {
        var sense = word.Senses[0];
        await api.CreateSense(word.Id, new Sense { Id = Guid.NewGuid() });
        await api.CreateExampleSentence(word.Id, sense.Id, new ExampleSentence { Id = Guid.NewGuid() });
        await api.AddTranslation(word.Id, sense.Id, sense.ExampleSentences[0].Id, new Translation { Id = Guid.NewGuid() });
        await api.CreatePicture(word.Id, sense.Id, new Picture { Id = Guid.NewGuid() });
        var domain = await api.CreateSemanticDomain(new SemanticDomain { Id = Guid.NewGuid(), Code = "9.9", Name = { ["en"] = "same" } });
        await api.AddSemanticDomainToSense(sense.Id, domain);
        var publication = await api.CreatePublication(new Publication { Id = Guid.NewGuid(), Name = { ["en"] = "same" } });
        await api.AddPublication(word.Id, publication.Id);
        var complexFormType = await api.CreateComplexFormType(new ComplexFormType { Id = Guid.NewGuid(), Name = new() { ["en"] = "same" } });
        await api.AddComplexFormType(word.Id, complexFormType.Id);
        await api.CreatePartOfSpeech(new PartOfSpeech { Id = Guid.NewGuid(), Name = { ["en"] = "same" } });
        await api.CreateVariantType(new VariantType { Id = Guid.NewGuid(), Name = new() { ["en"] = "same" } });
        await api.CreateCustomView(new CustomView { Id = Guid.NewGuid(), Name = "same", Base = ViewBase.FwLite, EntryFields = [], SenseFields = [], ExampleFields = [] });
        await api.CreateReversalEntries([new() { Id = Guid.NewGuid(), WritingSystem = "en", Form = { { "en", "same" } } }]);

        var component = await api.CreateEntry(new Entry { LexemeForm = { ["en"] = "same" } });
        await api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(word, component));
        var complexForm = await api.CreateEntry(new Entry { LexemeForm = { ["en"] = "same" } });
        await api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(complexForm, word));
        var variant = await api.CreateEntry(new Entry { LexemeForm = { ["en"] = "same" } });
        await api.CreateVariant(Variant.FromEntries(variant, word));
    }

    private static async Task<Dictionary<string, string[]>> Everything(MiniLcmApiFixture device)
    {
        var api = device.Api;
        return new()
        {
            ["Entries"] = await Json(api.GetEntries()),
            ["SemanticDomains"] = await Json(api.GetSemanticDomains()),
            ["Publications"] = await Json(api.GetPublications()),
            ["ComplexFormTypes"] = await Json(api.GetComplexFormTypes()),
            ["PartsOfSpeech"] = await Json(api.GetPartsOfSpeech()),
            ["VariantTypes"] = await Json(api.GetVariantTypes()),
            ["MorphTypes"] = await Json(api.GetMorphTypes()),
            ["CustomViews"] = await Json(api.GetCustomViews()),
            ["ReversalEntries"] = await Json(api.GetReversalEntries("en")),
        };

        async Task<string[]> Json<T>(IAsyncEnumerable<T> list) =>
            await list.Select(item => JsonSerializer.Serialize(item, JsonOptions(device))).ToArrayAsync();
    }
}
