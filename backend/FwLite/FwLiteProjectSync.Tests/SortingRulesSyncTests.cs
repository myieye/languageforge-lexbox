using FwDataMiniLcmBridge;
using FwDataMiniLcmBridge.Api;
using FwLiteProjectSync.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Core.WritingSystems;
using SIL.LCModel.DomainServices;
using SIL.LCModel.Infrastructure;
using SIL.LCModel.Utils;
using SIL.WritingSystems;

namespace FwLiteProjectSync.Tests;

/// <summary>Only FieldWorks users can edit the sorting rules of a writing system. FwLite sorts by them.</summary>
public class SortingRulesSyncTests : IAsyncLifetime
{
    // liblcm keeps the settings of a code for the next project on this machine, so each test has its own
    private readonly string _code = "qaa-x-" + Guid.NewGuid().ToString("N")[..8];
    private const string BBeforeA = "&b < a &B < A";
    private readonly SyncFixture _fixture = SyncFixture.Create("ws-sort-" + Guid.NewGuid().ToString("N")[..8], mockFwProjectLoader: false);

    public async Task InitializeAsync()
    {
        await _fixture.InitializeAsync();
        await _fixture.FwDataApi.CreateWritingSystem(new WritingSystem
        {
            Id = Guid.NewGuid(), Type = WritingSystemType.Vernacular, WsId = _code, Name = "Private", Abbreviation = "De", Font = "Charis SIL",
        });
        foreach (var word in new[] { "a", "b" })
        {
            await _fixture.FwDataApi.CreateEntry(new Entry { Id = Guid.NewGuid(), LexemeForm = { ["en"] = word, [_code] = word } });
        }
        await _fixture.SyncService.Import(_fixture.CrdtApi, _fixture.FwDataApi);
        await _fixture.RegenerateAndGetSnapshot();
    }

    public Task DisposeAsync() => _fixture.DisposeAsync();

    private async Task<(int, int)> Sync()
    {
        var snapshots = _fixture.Services.GetRequiredService<ProjectSnapshotService>();
        var result = await _fixture.SyncService.Sync(_fixture.CrdtApi, _fixture.FwDataApi, (await snapshots.GetProjectSnapshot(_fixture.FwDataApi.Project))!);
        await _fixture.RegenerateAndGetSnapshot();
        return (result.CrdtChanges, result.FwdataChanges);
    }

    private Task SetRulesInFieldWorks(string rules) => SetSortingInFieldWorks(new IcuRulesCollationDefinition("standard") { IcuRules = rules });

    private async Task SetSortingInFieldWorks(CollationDefinition collation)
    {
        InFieldWorks(cache => cache.ServiceLocator.WritingSystemManager.Get(_code).DefaultCollation = collation);
        await ReopenFieldWorks();
    }

    private void InFieldWorks(Action<LcmCache> edit) =>
        NonUndoableUnitOfWorkHelper.Do(_fixture.FwDataApi.Cache.ActionHandlerAccessor, () => edit(_fixture.FwDataApi.Cache));

    private async Task DeleteInFieldWorks()
    {
        InFieldWorks(cache => WritingSystemServices.DeleteWritingSystem(cache, cache.ServiceLocator.WritingSystemManager.Get(_code)));
        await ReopenFieldWorks();
    }

    private string DeletedFile => Path.Combine(_fixture.FwDataApi.Project.ProjectFolder, "WritingSystemStore", "trash", _code + ".ldml");

    private async Task ReopenFieldWorks()
    {
        var project = _fixture.FwDataApi.Project;
        var factory = _fixture.Services.GetRequiredService<FwDataFactory>();
        _fixture.FwDataApi.Save();
        await factory.CloseProjectAsync(project);
        _fixture.FwDataApi = factory.GetFwDataMiniLcmApi(project, false);
    }

    private async Task<(string? Rules, string? Locale)> Sorting(IMiniLcmReadApi api)
    {
        var ws = (await api.GetWritingSystem(_code, WritingSystemType.Vernacular))!;
        return (ws.IcuCollationRules, ws.SystemCollationLocale);
    }

    private async Task<string[]> WordsInFwLite() =>
        await _fixture.CrdtApi.GetEntries(new(new(SortField.Headword, _code))).Select(e => e.LexemeForm[_code]).ToArrayAsync();

    [Fact]
    public async Task RulesFromFieldWorks_SortTheWordsInFwLite_AndLeaveNothingForTheNextSync()
    {
        (await WordsInFwLite()).Should().Equal("a", "b");
        await SetRulesInFieldWorks(BBeforeA);

        (await Sync()).Should().Be((1, 0));

        (await Sorting(_fixture.CrdtApi)).Should().Be((BBeforeA, null));
        (await WordsInFwLite()).Should().Equal("b", "a");
        (await Sync()).Should().Be((0, 0));
    }

    [Fact]
    public async Task AnEditInFwLite_LeavesTheRulesOnBothSides()
    {
        await SetRulesInFieldWorks(BBeforeA);
        await Sync();
        await _fixture.CrdtApi.UpdateWritingSystem(_code, WritingSystemType.Vernacular, new UpdateObjectInput<WritingSystem>().Set(ws => ws.Abbreviation, "New"));

        await Sync();
        await ReopenFieldWorks();

        (await _fixture.FwDataApi.GetWritingSystem(_code, WritingSystemType.Vernacular))!.Abbreviation.Should().Be("New");
        (await Sorting(_fixture.FwDataApi)).Should().Be((BBeforeA, null));
        (await Sorting(_fixture.CrdtApi)).Should().Be((BBeforeA, null));
        (await Sync()).Should().Be((0, 0));
    }

    /// <summary>The sync brings back what was deleted (upstream issue 3204). FwLite then has the only copy of the rules.</summary>
    [Theory]
    [InlineData(BBeforeA, null)]
    [InlineData(null, "sv")]
    public async Task AWritingSystemDeletedInFieldWorks_ComesBackWithItsSorting(string? rules, string? locale)
    {
        await SetSortingInFieldWorks(rules is null ? new SystemCollationDefinition { LanguageTag = locale } : new IcuRulesCollationDefinition("standard") { IcuRules = rules });
        await Sync();
        await DeleteInFieldWorks();
        (await _fixture.FwDataApi.GetWritingSystem(_code, WritingSystemType.Vernacular)).Should().BeNull();
        // FwHeadless never sees the deleted file, and the store is empty after it was started again
        File.Delete(DeletedFile);
        var shared = SingletonsContainer.Get<CoreGlobalWritingSystemRepository>();
        shared.Remove(_code);
        shared.Save();

        await Sync();
        await ReopenFieldWorks();

        (await Sorting(_fixture.FwDataApi)).Should().Be((rules, locale));
        (await Sorting(_fixture.CrdtApi)).Should().Be((rules, locale));
        (await Sync()).Should().Be((0, 0));
    }

    [Fact]
    public async Task RulesThatFwLiteNeverGot_ComeBackWithTheDeletedWritingSystem()
    {
        await SetRulesInFieldWorks(BBeforeA);
        await Sync();
        await SetRulesInFieldWorks("&c < a");
        await DeleteInFieldWorks();

        await Sync();
        await ReopenFieldWorks();

        (await Sorting(_fixture.FwDataApi)).Should().Be(("&c < a", null));
        await Sync(); // takes them over at the latest
        (await Sorting(_fixture.CrdtApi)).Should().Be(("&c < a", null));
        (await Sync()).Should().Be((0, 0));
    }

    [Fact]
    public async Task AWritingSystemDeletedOnceMore_DoesNotGetTheRulesOfTheFirstTime()
    {
        await SetRulesInFieldWorks("&c < a");
        await Sync();
        await DeleteInFieldWorks();
        var firstTime = await File.ReadAllTextAsync(DeletedFile);
        await Sync();
        await Task.Delay(TimeSpan.FromSeconds(1.5)); // the files only have full seconds
        await SetRulesInFieldWorks(BBeforeA);
        await Sync();
        // On another machine, so that the file here is still the one of the first time
        await DeleteInFieldWorks();
        await File.WriteAllTextAsync(DeletedFile, firstTime);

        await Sync();
        await ReopenFieldWorks();

        (await Sorting(_fixture.FwDataApi)).Should().Be((BBeforeA, null));
        (await Sorting(_fixture.CrdtApi)).Should().Be((BBeforeA, null));
    }
}
