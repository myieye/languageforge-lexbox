using MiniLcm.Tests;
using MiniLcm.Wrappers;

namespace LcmCrdt.Tests.MiniLcmTests;

/// <summary>Every pair of edits of a variant's types, by one person and by two people offline, from either word.</summary>
public class VariantTypeHistoriesTests : IAsyncLifetime
{
    private enum Start { Unspecified, Dialect, DialectAndSpelling, OldWithoutType, NoLink }

    private enum Edit
    {
        RemoveTypes, RemoveDialect, RemoveSpelling, AddDialect, AddUnspecified, OnlySpelling, OnlyUnspecified,
        RemoveLink, AddLink, AddLinkFromMain, DeleteWord,
    }

    private static readonly Guid Unspecified = MiniLcmApiVariantDefaultsWrapper.UnspecifiedVariantTypeId;
    private static readonly Guid Dialect = Guid.NewGuid();
    private static readonly Guid Spelling = Guid.NewGuid();
    private static readonly Guid ProjectId = Guid.NewGuid();
    private static readonly (Start Start, Edit First, Edit Second)[] Histories =
    [
        .. from start in Enum.GetValues<Start>()
           from first in Enum.GetValues<Edit>()
           from second in Enum.GetValues<Edit>()
           select (start, first, second)
    ];

    private readonly MiniLcmApiFixture _mine = MiniLcmApiFixture.Create(projectId: ProjectId);
    private readonly MiniLcmApiFixture _theirs = MiniLcmApiFixture.Create(seedWs: false, projectId: ProjectId);

    public async Task InitializeAsync()
    {
        await _mine.InitializeAsync();
        await _theirs.InitializeAsync();
        await _mine.Api.CreateVariantType(new() { Id = Dialect, Name = new() { { "en", "Dialect" } } });
        await _mine.Api.CreateVariantType(new() { Id = Spelling, Name = new() { { "en", "Spelling" } } });
    }

    public async Task DisposeAsync()
    {
        await _theirs.DisposeAsync();
        await _mine.DisposeAsync();
    }

    [Fact]
    public async Task OnePerson_GetsTheTypesTheyChoseOrUnspecified()
    {
        var api = PersonOn(_mine);
        var problems = new List<string>();
        foreach (var history in Histories)
        {
            var link = await Create(history.Start);
            foreach (var edit in new[] { history.First, history.Second })
            {
                if (await api.GetEntry(link.VariantEntryId) is not { } before) continue;
                await Do(edit, api, link);
                if (edit == Edit.DeleteWord) continue;
                var (old, chosen) = (Types(before), edit is Edit.AddLink or Edit.AddLinkFromMain ? Types(before) ?? [] : Edited(Types(before), edit));
                var expected = Expected(old, chosen);
                var found = Types(await api.GetEntry(link.VariantEntryId));
                if (Names(expected) != Names(found)) problems.Add($"{history}, {edit}: {Names(expected)} expected, {Names(found)} found");
            }
        }
        problems.Should().BeEmpty();
    }

    [Fact]
    public async Task TwoPeopleOffline_AgreeAndKeepAType()
    {
        var links = new List<Variant>();
        foreach (var history in Histories) links.Add(await Create(history.Start));
        await _theirs.DataModel.SyncWith(_mine.DataModel);
        var (me, them) = (PersonOn(_mine), PersonOn(_theirs));
        foreach (var (history, link) in Histories.Zip(links))
        {
            await Do(history.First, me, link);
            await Do(history.Second, them, link);
        }

        await _theirs.DataModel.SyncWith(_mine.DataModel);

        var problems = new List<string>();
        foreach (var (history, link) in Histories.Zip(links))
        {
            var (mine, theirs) = (await _mine.Api.GetEntry(link.VariantEntryId), await _theirs.Api.GetEntry(link.VariantEntryId));
            if ((mine is null) != (theirs is null) || Names(Types(mine)) != Names(Types(theirs))) problems.Add($"{history}: {Names(Types(mine))} on one device, {Names(Types(theirs))} on the other");
            if (Types(mine) is [] && history.Start != Start.OldWithoutType && !IsKnownLimit(history)) problems.Add($"{history}: no type");
        }
        problems.Should().BeEmpty();
    }

    /// <summary>One removes one of two types and the other the other one. It ends up like an old variant.</summary>
    private static bool IsKnownLimit((Start Start, Edit First, Edit Second) history)
    {
        Edit[] edits = [history.First, history.Second];
        return history.Start == Start.DialectAndSpelling && edits.Contains(Edit.RemoveSpelling) && edits.Any(e => e is Edit.RemoveDialect or Edit.OnlySpelling);
    }

    private static IMiniLcmApi PersonOn(MiniLcmApiFixture device) => TestMiniLcmWrappers.CreateUserFacingWrappers().Apply(device.Api, null!);

    private async Task<Variant> Create(Start start)
    {
        var word = await _mine.Api.CreateEntry(new() { LexemeForm = { { "en", "word" } } });
        var main = await _mine.Api.CreateEntry(new() { LexemeForm = { { "en", "main" } } });
        Guid[] types = start switch
        {
            Start.Unspecified => [Unspecified],
            Start.Dialect => [Dialect],
            Start.DialectAndSpelling => [Dialect, Spelling],
            _ => [],
        };
        var link = Variant.FromEntries(word, main) with { Types = Refs(types) };
        if (start != Start.NoLink) await _mine.Api.CreateVariant(link);
        return link;
    }

    private static async Task Do(Edit edit, IMiniLcmApi api, Variant link)
    {
        if (edit == Edit.DeleteWord)
        {
            await api.DeleteEntry(link.VariantEntryId);
            return;
        }
        var before = (await api.GetEntry(edit == Edit.AddLinkFromMain ? link.MainEntryId : link.VariantEntryId))!;
        var after = before.Copy();
        var links = edit == Edit.AddLinkFromMain ? after.Variants : after.VariantOf;
        if (edit is Edit.AddLink or Edit.AddLinkFromMain)
        {
            if (links.Count == 0) links.Add(link with { Types = [] });
        }
        else if (edit == Edit.RemoveLink) links.Clear();
        else after.VariantOf = [.. links.Select(v => v with { Types = Refs(Edited(Types(before), edit)!) })];
        await api.UpdateEntry(before, after);
    }

    private static Guid[]? Edited(Guid[]? types, Edit edit) => types is null || edit == Edit.RemoveLink ? null : edit switch
    {
        Edit.RemoveTypes => [],
        Edit.RemoveDialect => [.. types.Except([Dialect])],
        Edit.RemoveSpelling => [.. types.Except([Spelling])],
        Edit.AddDialect => [.. types.Union([Dialect])],
        Edit.AddUnspecified => [.. types.Union([Unspecified])],
        Edit.OnlySpelling => [Spelling],
        Edit.OnlyUnspecified => [Unspecified],
        _ => types,
    };

    private static Guid[]? Expected(Guid[]? old, Guid[]? chosen) => (old, chosen) switch
    {
        (_, null) => null,
        (null, []) => [Unspecified],
        // An old variant without a type stays so until somebody edits its types
        ({ Length: > 0 }, []) => [Unspecified],
        ([var only], { Length: > 1 }) when only == Unspecified => [.. chosen.Except([Unspecified])],
        _ => chosen,
    };

    /// <returns>null if there is no link</returns>
    private static Guid[]? Types(Entry? word) => word?.VariantOf.SingleOrDefault() is { } link ? [.. link.Types.Select(t => t.Id)] : null;

    private static List<VariantTypeRef> Refs(IEnumerable<Guid> types) => [.. types.Select(id => new VariantTypeRef { Id = id })];

    private static string Names(Guid[]? types) => types is null
        ? "no link"
        : $"[{string.Join(", ", types.Select(t => t == Unspecified ? "Unspecified" : t == Dialect ? "Dialect" : "Spelling").Order())}]";
}
