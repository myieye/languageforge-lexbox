using FwDataMiniLcmBridge;
using FwLiteProjectSync.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm.Models;

namespace FwLiteProjectSync.Tests;

[Trait("Category", "Integration")]
public class LineBreakSyncTests : IAsyncLifetime
{
    // CRLF, blank and trailing lines all end up as this character when pasted in FW Lite
    private const string Lines = "one two\u2028three\u2028\u2028 four\u2028";

    private readonly SyncFixture _fixture = SyncFixture.Create($"line-breaks-{Guid.NewGuid():N}", nameof(LineBreakSyncTests),
        mockFwProjectLoader: false); // to read back what was written to disk

    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

    [Fact]
    public async Task LineBreaksTypedInEitherAppSurviveTheSync()
    {
        var fromFieldWorks = await _fixture.FwDataApi.CreateEntry(EntryWithLines("fieldworks"));
        await _fixture.SyncService.Import(_fixture.CrdtApi, _fixture.FwDataApi);
        var snapshot = await _fixture.RegenerateAndGetSnapshot();
        AssertLines(await _fixture.CrdtApi.GetEntry(fromFieldWorks.Id));

        var fromFwLite = await _fixture.CrdtApi.CreateEntry(EntryWithLines("fwlite"));
        (await _fixture.SyncService.Sync(_fixture.CrdtApi, _fixture.FwDataApi, snapshot)).FwdataChanges.Should().BePositive();
        snapshot = await _fixture.RegenerateAndGetSnapshot();

        // from here on FieldWorks data is what was written to disk
        var project = _fixture.FwDataApi.Project;
        var factory = _fixture.Services.GetRequiredService<FwDataFactory>();
        _fixture.FwDataApi.Dispose();
        (await factory.CloseProjectIfUnusedAsync(project, TimeSpan.Zero)).Should().BeTrue();
        _fixture.FwDataApi = factory.GetFwDataMiniLcmApi(project, false);

        AssertLines(await _fixture.FwDataApi.GetEntry(fromFieldWorks.Id));
        AssertLines(await _fixture.FwDataApi.GetEntry(fromFwLite.Id));

        var secondSync = await _fixture.SyncService.Sync(_fixture.CrdtApi, _fixture.FwDataApi, snapshot);
        secondSync.CrdtChanges.Should().Be(0);
        secondSync.FwdataChanges.Should().Be(0);
        AssertLines(await _fixture.CrdtApi.GetEntry(fromFwLite.Id));
    }

    private static Entry EntryWithLines(string word) => new()
    {
        LexemeForm = { ["en"] = word },
        Note = { ["en"] = new RichString(Lines, "en") },
        LiteralMeaning = { ["en"] = new RichString(Lines, "en") },
        Senses =
        [
            new Sense
            {
                Definition = { ["en"] = new RichString(Lines, "en") },
                ExampleSentences =
                [
                    new ExampleSentence
                    {
                        Sentence = { ["en"] = new RichString(Lines, "en") },
                        Translations = [new Translation { Id = Guid.NewGuid(), Text = { ["en"] = new RichString(Lines, "en") } }],
                        Reference = new RichString(Lines, "en"),
                    }
                ]
            }
        ]
    };

    private static void AssertLines(Entry? entry)
    {
        var sense = entry!.Senses.Single();
        var example = sense.ExampleSentences.Single();
        RichString?[] fields =
        [
            entry.Note["en"],
            entry.LiteralMeaning["en"],
            sense.Definition["en"],
            example.Sentence["en"],
            example.Translations.Single().Text["en"],
            example.Reference,
        ];
        fields.Select(field => field!.GetPlainText()).Should().AllBe(Lines);
    }
}
