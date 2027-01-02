using System.Diagnostics;
using MiniLcm;
using MiniLcm.SyncHelpers;
using Xunit.Abstractions;

namespace LcmCrdt.Tests;

/// <summary>The sync puts senses in the order that fits FieldWorks' tree</summary>
public class ReorderSensesTests(ITestOutputHelper output) : IAsyncLifetime
{
    private readonly MiniLcmApiFixture _fixture = new();
    private CrdtMiniLcmApi Api => _fixture.Api;

    public Task InitializeAsync() => _fixture.InitializeAsync();
    public Task DisposeAsync() => _fixture.DisposeAsync();

    [Theory]
    [InlineData(3)]
    [InlineData(60)]
    [InlineData(120)]
    public async Task ManySubsensesFollowTheirParent_WhenItWasMovedWithoutThem(int count)
    {
        // The parent was moved behind q alone, so its subsenses are first
        var (p, q, r) = (Sense("p"), Sense("q"), Sense("r"));
        Sense[] subsenses = [.. Enumerable.Range(1, count).Select(i => Sense($"s{i}"))];
        var entry = await Api.CreateEntry(new Entry { LexemeForm = { ["en"] = "word" }, Senses = [.. subsenses, q, p, r] });
        Sense[] ordered = [q, p, .. subsenses, r];

        var watch = Stopwatch.StartNew();
        var changes = await EntrySync.ReorderSenses(entry, ordered, subsenses.Select(s => s.Id).ToHashSet(), Api);
        output.WriteLine($"{changes} changes in {watch.ElapsedMilliseconds} ms");

        var senses = (await Api.GetEntry(entry.Id))!.Senses;
        senses.Select(s => s.Gloss["en"]).Should().Equal(ordered.Select(s => s.Gloss["en"]));
        senses.Select(s => s.Order).Should().OnlyHaveUniqueItems();
        changes.Should().Be(count);
    }

    private static Sense Sense(string gloss) => new() { Id = Guid.NewGuid(), Gloss = { ["en"] = gloss } };
}
