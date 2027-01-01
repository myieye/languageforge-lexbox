using FluentAssertions.Execution;
using FwDataMiniLcmBridge.Api;
using FwDataMiniLcmBridge.Tests.MiniLcmTests;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using LcmCrdt.Utils;
using LexCore.Sync;
using Microsoft.Extensions.DependencyInjection;
using MiniLcm;
using MiniLcm.Media;
using MiniLcm.Models;
using SIL.Harmony;
using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Infrastructure;

namespace FwLiteProjectSync.Tests;

/// <summary>Words and meanings with short names on both sides, and merges made by either</summary>
public abstract class MergeSyncTestsBase(SyncFixture fixture) : IClassFixture<SyncFixture>, IAsyncLifetime
{
    protected SyncFixture Fixture { get; } = fixture;
    protected virtual FwDataMiniLcmApi FwData => Fixture.FwDataApi;
    protected virtual CrdtMiniLcmApi Crdt => Fixture.CrdtApi;
    /// <summary>Of the project that <see cref="Crdt"/> is in</summary>
    protected virtual IServiceProvider CrdtServices => Fixture.Services;
    protected Dictionary<Guid, string> Names { get; } = [];

    public virtual async Task InitializeAsync()
    {
        Fixture.DeleteSyncSnapshot();
        Fixture.SyncConfig.RepeatFieldWorksMergesInCrdt = true;
        // Comments need an author
        await Fixture.Services.GetRequiredService<CurrentProjectService>().UpdateLastUser("Test", "test");
    }

    public virtual async Task DisposeAsync()
    {
        foreach (var entry in await FwData.GetAllEntries().ToArrayAsync()) await FwData.DeleteEntry(entry.Id);
        foreach (var entry in await Crdt.GetAllEntries().ToArrayAsync()) await Crdt.DeleteEntry(entry.Id);
        Fixture.DeleteSyncSnapshot();
    }

    private static int _ids;
    private static readonly byte[] _idEnd = Guid.NewGuid().ToByteArray()[8..];

    /// <summary>In the order in which they are created, because lists of variants are sorted by them</summary>
    protected virtual Guid NewId() => new(Interlocked.Increment(ref _ids), 0, 0, _idEnd);

    protected Guid New(string name)
    {
        var id = NewId();
        Names[id] = name;
        return id;
    }

    protected Guid Id(string name) => Names.Single(n => n.Value == name).Key;

    protected Sense Sense(string name, params string[] examples) => new()
    {
        Id = New(name),
        Gloss = { { "en", name } },
        ExampleSentences = [.. examples.Select(e => new ExampleSentence { Id = New(e), Sentence = { { "en", new RichString(e, "en") } } })]
    };

    protected async Task CreateEntry(IMiniLcmApi api, string name, params Sense[] senses) =>
        await api.CreateEntry(new() { Id = New(name), LexemeForm = { { "en", name } }, Senses = [.. senses] });

    protected Task AddSense(IMiniLcmApi api, string entry, Sense sense) => api.CreateSense(Id(entry), sense);

    protected async Task AddPicture(IMiniLcmApi api, string sense, string picture)
    {
        var entryId = await EntryOf(api, sense);
        await api.CreatePicture(entryId, Id(sense), new() { Id = New(picture), MediaUri = NewMediaUri(), Caption = { { "en", new RichString(picture, "en") } } });
    }

    protected virtual MediaUri NewMediaUri() => new(Guid.NewGuid(), "localhost");

    protected Task Comment(string subject, string name) => Crdt.CreateCommentThread(
        new() { Id = New(name), SubjectId = Id(subject), SubjectType = char.IsUpper(subject[0]) ? SubjectType.Entry : SubjectType.Sense },
        new() { Id = Guid.NewGuid(), Text = name });

    protected async Task Component(IMiniLcmApi api, string complexForm, string component, string? sense = null) =>
        await api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(await Entry(api, complexForm), await Entry(api, component), sense is null ? null : Id(sense)));

    protected async Task VariantLink(IMiniLcmApi api, string variant, string main, string? sense = null, string? comment = null, params Guid[] types) =>
        await api.CreateVariant(Variant.FromEntries(await Entry(api, variant), await Entry(api, main), sense is null ? null : Id(sense)) with
        {
            Types = [.. types.Select(t => new VariantTypeRef { Id = t })],
            Comment = comment is null ? new() : new() { { "en", new RichString(comment, "en") } },
        });

    protected async Task<Entry> Entry(IMiniLcmApi api, string name) => await api.GetEntry(Id(name)) ?? throw new InvalidOperationException(name + " is gone");

    protected async Task<Guid> EntryOf(IMiniLcmApi api, string sense) =>
        (await api.GetAllEntries().ToArrayAsync()).Single(e => e.Senses.Any(s => s.Id == Id(sense))).Id;

    protected async Task Edit(IMiniLcmApi api, string name, Action<Entry> edit)
    {
        var before = await Entry(api, name);
        var after = before.Copy();
        edit(after);
        await api.UpdateEntry(before, after);
    }

    protected Task MergeInLite(string source, string into, params (string Sense, string Into)[] combine) => MergeInLite(source, into, null, combine);

    protected async Task MergeInLite(string source, string into, Action<Entry>? choose, params (string Sense, string Into)[] combine)
    {
        var target = await Entry(Crdt, into);
        var result = target.Copy();
        choose?.Invoke(result);
        await Crdt.MergeEntries(await Entry(Crdt, source), target, result, combine.ToDictionary(c => Id(c.Sense), c => Id(c.Into)));
    }

    /// <summary>FLEx's "Merge with entry...", and then "Merge Sense into..."</summary>
    protected void MergeInFieldWorks(string source, string into, params (string Sense, string Into)[] combine)
    {
        FwData.Do(() =>
        {
            LexEntry(into).MergeObject(LexEntry(source), true);
            foreach (var (sense, intoSense) in combine) LexSense(intoSense).MergeObject(LexSense(sense), true);
        });
    }

    protected ILexEntry LexEntry(string name) => FwData.EntriesRepository.GetObject(Id(name));
    protected ILexSense LexSense(string name) => FwData.SenseRepository.GetObject(Id(name));
    protected T Create<T>() where T : class => FwData.Cache.ServiceLocator.GetInstance<T>();
    /// <summary>One of each type for entries and one for senses, named like the type</summary>
    protected void CreateCustomFields(params CellarPropertyType[] types) => CreateCustomFields(FwData, types);

    protected static void CreateCustomFields(FwDataMiniLcmApi api, CellarPropertyType[] types)
    {
        api.ReadCustomFieldValues = true;
        foreach (var classId in new[] { LexEntryTags.kClassId, LexSenseTags.kClassId })
        foreach (var type in types)
        {
            if (((IFwMetaDataCacheManaged)api.Cache.MetaDataCacheAccessor).FieldExists(classId, type.ToString(), false)) continue;
            var field = new FieldDescription(api.Cache) { Class = classId, Name = type.ToString(), Userlabel = type.ToString(), HelpString = "", Type = type, WsSelector = -1 };
            api.Do(field.UpdateCustomField);
        }
    }

    protected static Guid Field(CellarPropertyType type, bool ofASense) =>
        CustomFieldDefinition.MakeId(ofASense ? CustomFieldClass.Sense : CustomFieldClass.Entry, type.ToString(), type.ToString());

    protected static string[] Allomorphs(ILexEntry entry) => [.. entry.AlternateFormsOS.Select(f => f.Form.VernacularDefaultWritingSystem.Text)];

    protected async Task<ProjectSnapshot> SavedSnapshot() =>
        await Fixture.Services.GetRequiredService<ProjectSnapshotService>().GetProjectSnapshot(FwData.Project)
        ?? throw new InvalidOperationException("no snapshot");

    protected virtual async Task Import()
    {
        await Fixture.SyncService.Import(Crdt, FwData);
        await Fixture.RegenerateAndGetSnapshot();
    }

    protected virtual async Task<SyncResult> Sync()
    {
        using var stamp = StampFieldWorks();
        var result = await Fixture.SyncService.Sync(Crdt, FwData, await SavedSnapshot());
        await Fixture.RegenerateAndGetSnapshot();
        return result;
    }

    /// <summary>As the server does: what a person deletes in FW Lite is something else</summary>
    protected IDisposable StampFieldWorks() =>
        CrdtServices.GetRequiredService<CommitMetadataInterceptor>().Intercept(metadata => metadata.AuthorName = CommitHelpers.FieldWorksAuthorName);

    /// <summary>Both sides are the same after this sync, and there is nothing left for the next one</summary>
    protected async Task<string> SyncTwice()
    {
        await Sync();
        return await ShouldBeInSync();
    }

    protected async Task<string> ShouldBeInSync()
    {
        var shown = await Show(FwData);
        (await Show(Crdt)).Should().Be(shown, "FieldWorks has this");
        SyncTests.AssertSnapshotsAreEquivalent(await FwData.TakeProjectSnapshot(), await Crdt.TakeProjectSnapshot());
        await NextSyncShouldDoNothing();
        return shown;
    }

    protected virtual async Task NextSyncShouldDoNothing()
    {
        var dryRun = await Fixture.SyncService.SyncDryRun(Crdt, FwData, await SavedSnapshot());
        using (new AssertionScope())
        {
            dryRun.CrdtDryRunRecords.Should().BeEmpty("the next sync has nothing to do");
            dryRun.FwDataDryRunRecords.Should().BeEmpty("the next sync has nothing to do");
        }
        (await Sync()).Should().Be(new SyncResult(0, 0));
    }

    /// <summary>For example <c>A(a1:e+p a2) B() B>A B~a1</c>: B is a complex form of A and a variant of a1</summary>
    protected async Task<string> Show(IMiniLcmApi api)
    {
        var entries = (await api.GetAllEntries().ToArrayAsync()).OrderBy(e => Name(e.Id), StringComparer.Ordinal).ToArray();
        return string.Join(' ',
        [
            .. entries.Select(e => $"{Name(e.Id)}({string.Join(' ', e.Senses.Select(ShowSense))})"),
            .. entries.SelectMany(e => e.Components).Select(c => $"{Name(c.ComplexFormEntryId)}>{Name(c.ComponentSenseId ?? c.ComponentEntryId)}").Order(StringComparer.Ordinal),
            .. entries.SelectMany(e => e.VariantOf).Select(v => $"{Name(v.VariantEntryId)}~{Name(v.MainSenseId ?? v.MainEntryId)}").Order(StringComparer.Ordinal)
        ]);

        string Name(Guid id) => Names.GetValueOrDefault(id, "?");
        string ShowSense(Sense s) => Name(s.Id) + string.Concat(s.ExampleSentences.Select(e => ":" + Name(e.Id))) + string.Concat(s.Pictures.Select(p => "+" + Name(p.Id)));
    }

    protected async Task<T?> Latest<T>(string name) where T : class => await CrdtServices.GetRequiredService<DataModel>().GetLatest<T>(Id(name));

    protected async Task<string?> SubjectOf(string thread) => await Latest<CommentThread>(thread) is { DeletedAt: null } t ? Names[t.SubjectId] : null;

    protected async Task<string?> MergedInto(string entry) => await Latest<Entry>(entry) is { Merged.IntoId: var id } ? Names[id] : null;
}
