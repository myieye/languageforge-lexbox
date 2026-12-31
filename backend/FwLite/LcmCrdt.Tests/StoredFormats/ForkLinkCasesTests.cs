using LcmCrdt.Changes;
using LcmCrdt.Changes.Entries;
using LcmCrdt.Changes.Merging;
using SIL.Harmony.Changes;
using SystemTextJsonPatch;
using static LcmCrdt.Tests.StoredFormats.ForkFormats;

namespace LcmCrdt.Tests.StoredFormats;

/// <summary>LAB ONLY. The same cases as RealEntryReferenceTests on claude/lab-stored-formats-real. Here each component of a reference is a link of its own</summary>
public class ForkLinkCasesTests
{
    private sealed class Project(TwoDevices devices, Dictionary<string, Entry> words) : IAsyncDisposable
    {
        public TwoDevices Devices => devices;
        public Entry this[string word] => words[word];
        public Guid Id(string word) => words[word].Id;
        private string Name(Guid id) => words.FirstOrDefault(w => w.Value.Id == id).Key ?? words.FirstOrDefault(w => w.Value.Senses[0].Id == id).Key?.Insert(0, "sense of ") ?? "?";

        private async Task<string> Read(MiniLcmApiFixture device, string word)
        {
            var entry = await device.Api.GetEntry(Id(word));
            if (entry is null) return "-";
            List<string> parts = [.. entry.Components.Count == 0 ? [] : new[] { $"form({string.Join(",", entry.Components.Select(c => Name(c.ComponentSenseId ?? c.ComponentEntryId)))})" }];
            parts.AddRange(entry.VariantOf.OrderBy(v => Name(v.Ends().TargetId), StringComparer.Ordinal).Select(v => $"variant({Name(v.Ends().TargetId)})" + (v.Types.Count == 0 ? "" : $" types {v.Types.Count}")
                + (v.HideMinorEntry ? " hidden" : "") + (v.Comment.Count == 0 ? "" : $" {Show(v.Comment)}")));
            return string.Join(" & ", parts);
        }

        public Task Has(string word, string expected) => devices.ShouldBothHave(async d => [await Read(d, word)], expected);

        public static async Task<Project> Create()
        {
            var devices = await TwoDevices.Create();
            var words = new Dictionary<string, Entry>();
            foreach (var word in new[] { "x", "y", "a", "b", "c", "d" }) words[word] = await devices.First.Word(word);
            await devices.Sync();
            return new Project(devices, words);
        }

        public AddEntryComponentChange Component(string word, string component, double order = 1) => new(Guid.NewGuid(), order, Id(word), Id(component));
        public AddVariantChange Variant(string word, string main, string? comment = null) =>
            new(Guid.NewGuid(), Id(word), Id(main), comment: comment is null ? null : Rich(("en", comment)));

        public async Task Start(params IChange[] changes)
        {
            await devices.First.Add(changes);
            await devices.Sync();
        }

        public ValueTask DisposeAsync() => devices.DisposeAsync();
    }

    private static IChange SetComment(Guid variantId, string ws, string text) =>
        new JsonPatchChange<Variant>(variantId, new JsonPatchDocument<Variant>().Add(v => v.Comment[ws], new RichString(text, ws)));

    /// <summary>
    /// What there is a place for. There is none for the order of "show under", "listed in", the comment, "hide" and the order of types of a
    /// complex form, one target twice in one reference, or which links are one reference
    /// </summary>
    [Fact]
    public async Task RoundTrip_EverythingOfAReference()
    {
        await using var p = await Project.Create();
        await p.Start(p.Component("x", "c", 1), p.Component("x", "a", 2), p.Component("x", "b", 3),
            new AddVariantChange(Guid.NewGuid(), p.Id("y"), p.Id("a"), p["a"].Senses[0].Id, [new() { Id = Guid.NewGuid() }, new() { Id = Guid.NewGuid() }], true, Rich(("en", "why"), ("fr", "quoi"))),
            p.Variant("y", "b"), p.Variant("y", "b"));
        await p.Has("x", "form(c,a,b)");
        await p.Has("y", "variant(b) & variant(sense of a) types 2 hidden en=why,fr=quoi");
    }

    [Theory, InlineData(true, "variant(a) en=two"), InlineData(false, "variant(a) en=one")]
    public async Task TwoPeople_TheCommentInTheSameLanguage_TheLaterWins(bool firstIsEarlier, string expected)
    {
        await using var p = await Project.Create();
        var link = p.Variant("x", "a", "old");
        await p.Start(link);
        await p.Devices.AtOnce(firstIsEarlier, [SetComment(link.EntityId, "en", "one")], [SetComment(link.EntityId, "en", "two")]);
        await p.Has("x", expected);
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task TwoPeople_TheCommentInTwoLanguages(bool firstIsEarlier)
    {
        await using var p = await Project.Create();
        var link = p.Variant("x", "a", "old");
        await p.Start(link);
        await p.Devices.AtOnce(firstIsEarlier, [SetComment(link.EntityId, "fr", "one")], [SetComment(link.EntityId, "en", "two")]);
        await p.Has("x", "variant(a) en=two,fr=one");
    }

    /// <summary>Both have the place 2, so the ids of the links decide, the same everywhere</summary>
    [Theory, InlineData(true), InlineData(false)]
    public async Task TwoPeople_AddTwoComponents(bool firstIsEarlier)
    {
        await using var p = await Project.Create();
        await p.Start(p.Component("x", "a"));
        var (b, c) = (p.Component("x", "b", 2), p.Component("x", "c", 2));
        await p.Devices.AtOnce(firstIsEarlier, [b], [c]);
        await p.Has("x", b.EntityId.CompareTo(c.EntityId) < 0 ? "form(a,b,c)" : "form(a,c,b)");
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task TwoPeople_AddTwoTypes(bool firstIsEarlier)
    {
        await using var p = await Project.Create();
        var link = p.Variant("x", "a");
        await p.Start(link);
        await p.Devices.AtOnce(firstIsEarlier, [new AddVariantTypeChange(link.EntityId, Guid.NewGuid())], [new AddVariantTypeChange(link.EntityId, Guid.NewGuid())]);
        await p.Has("x", "variant(a) types 2");
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task TwoPeople_MakeTheFirstReferenceOfAnEntry(bool firstIsEarlier)
    {
        await using var p = await Project.Create();
        await p.Devices.AtOnce(firstIsEarlier, [p.Variant("x", "a")], [p.Variant("x", "b")]);
        await p.Has("x", "variant(a) & variant(b)");
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task AReferenceDeletedByOneAndEditedByAnother(bool deleteIsEarlier)
    {
        await using var p = await Project.Create();
        var link = p.Variant("x", "a");
        await p.Start(link);
        await p.Devices.AtOnce(deleteIsEarlier, [new DeleteChange<Variant>(link.EntityId)], [SetComment(link.EntityId, "en", "new")]);
        await p.Has("x", "");
    }

    [Theory, InlineData(true, "form(y)", ""), InlineData(false, "", "form(x)")]
    public async Task ACircleMadeByTwoDevices_KeepsTheEarlierLink(bool firstIsEarlier, string ofX, string ofY)
    {
        await using var p = await Project.Create();
        await p.Devices.AtOnce(firstIsEarlier, [p.Component("x", "y")], [p.Component("y", "x")]);
        await p.Has("x", ofX);
        await p.Has("y", ofY);
    }

    /// <summary>Restored with the bare patch, as on the other side. The app's own restore also brings links back: EntryRestoreTests</summary>
    [Fact]
    public async Task AComponentDeletedAndRestored()
    {
        await using var p = await Project.Create();
        await p.Start(p.Component("x", "a"), p.Component("x", "b", 2), p.Variant("y", "a"));
        await p.Devices.First.Add(new DeleteChange<Entry>(p.Id("a")));
        await p.Devices.Sync();
        await p.Has("x", "form(b)");
        await p.Has("y", "");
        await p.Devices.First.Add(Undelete<Entry>(p.Id("a")));
        await p.Devices.Sync();
        await p.Has("x", "form(b)");
        await p.Has("y", "");
    }

    [Fact]
    public async Task TheComplexFormDeletedAndRestored()
    {
        await using var p = await Project.Create();
        await p.Start(p.Component("x", "a"), p.Variant("x", "b"));
        await p.Devices.First.Add(new DeleteChange<Entry>(p.Id("x")));
        await p.Devices.Sync();
        await p.Has("x", "-");
        await p.Devices.First.Add(Undelete<Entry>(p.Id("x")));
        await p.Devices.Sync();
        await p.Has("x", "");
    }

    /// <summary>The same as on the other side: x goes into y, while someone else hides a link of x, gives x another one, and links x from d</summary>
    [Theory, InlineData(true), InlineData(false)]
    public async Task MergingTwoEntries_WhileSomeoneElseLinksTheMergedOne(bool mergeIsEarlier)
    {
        await using var p = await Project.Create();
        var ofX = p.Variant("x", "a");
        await p.Start(ofX, p.Component("b", "x"));
        await p.Devices.AtOnce(mergeIsEarlier, [new MergeChange<Entry>(p.Id("x"), p.Id("y"))],
            [new JsonPatchChange<Variant>(ofX.EntityId, new JsonPatchDocument<Variant>().Replace(v => v.HideMinorEntry, true)), p.Variant("x", "c"), p.Component("d", "x")]);
        await p.Has("b", "form(y)");
        await p.Has("y", "variant(a) hidden & variant(c)");
        await p.Has("d", "form(y)");
    }
}
