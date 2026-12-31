using LcmCrdt.Changes;
using LcmCrdt.Changes.Entries;
using Microsoft.EntityFrameworkCore;
using MiniLcm.Models.FieldWorks;
using MiniLcm.Models.Lcm;
using SIL.Harmony.Changes;
using static LcmCrdt.Tests.StoredFormats.RealFormats;

namespace LcmCrdt.Tests.StoredFormats;

/// <summary>LAB ONLY. Variants and complex forms in formats A and B, the same cases as ForkLinkCasesTests on claude/lab-stored-formats-real-fork</summary>
public class RealEntryReferenceTests
{
    /// <summary>What both formats hold of a reference</summary>
    private record Ref(Guid Id, Guid EntryId, bool IsVariant, params Guid[] Components)
    {
        public Guid[] ShowUnder { get; init; } = [];
        public Guid[] ListedIn { get; init; } = [];
        public Guid[] Types { get; init; } = [];
        public bool Hide { get; init; }
        public RichMultiString Comment { get; init; } = new();
    }

    private abstract class Format
    {
        public abstract IChange Create(params Ref[] refsOfOneEntry);
        public abstract IChange Edit(Ref before, Ref after);
        /// <param name="others">the other references of the entry</param>
        public abstract IChange Delete(Ref reference);
        /// <summary>of an entry</summary>
        public abstract Task<Ref[]> Read(MiniLcmApiFixture device, Guid entryId);
    }

    private class FormatA : Format
    {
        private static FieldWorksData Data(Guid entryId, params Ref[] refs) => DataA(FieldWorksDataType.Entry, entryId, entryId, new FwEntry
        {
            EntryRefs = [.. refs.Select(r => new FwEntryRef
            {
                Id = r.Id, Kind = r.IsVariant ? FwEntryRefKind.Variant : FwEntryRefKind.ComplexForm, ComponentIds = [.. r.Components], PrimaryComponentIds = [.. r.ShowUnder],
                ShowComplexFormInIds = [.. r.ListedIn], ComplexFormTypeIds = r.IsVariant ? [] : [.. r.Types], VariantTypeIds = r.IsVariant ? [.. r.Types] : [],
                HideMinorEntry = r.Hide, Summary = r.Comment
            })]
        });

        public override IChange Create(params Ref[] refs) => new CreateFieldWorksDataChange(Data(refs[0].EntryId, refs));
        public override IChange Edit(Ref before, Ref after) => EditA(Data(before.EntryId, before), Data(before.EntryId, after));
        public override IChange Delete(Ref reference) => EditA(Data(reference.EntryId, reference), Data(reference.EntryId));
        public override async Task<Ref[]> Read(MiniLcmApiFixture device, Guid entryId) =>
            await device.ReaderA().GetEntry(entryId) is not FwEntry entry ? [] : [.. entry.EntryRefs.Select(r => new Ref(r.Id, entryId, r.Kind == FwEntryRefKind.Variant, [.. r.ComponentIds])
            {
                ShowUnder = [.. r.PrimaryComponentIds], ListedIn = [.. r.ShowComplexFormInIds], Types = [.. r.ComplexFormTypeIds, .. r.VariantTypeIds], Hide = r.HideMinorEntry, Comment = r.Summary
            })];
    }

    private class FormatB : Format
    {
        private static List<LcmReference>? List(Guid[] ids) => ids.Length == 0 ? null : [.. ids.Select((id, i) => new LcmReference(id, i + 1, ids.Take(i).Count(other => other == id)))];
        private static Guid[] Ids(List<LcmReference>? list) => [.. (list ?? []).OrderBy(i => i.Order).ThenBy(i => i.Target).ThenBy(i => i.Occurrence).Select(i => i.Target)];

        public static EntryReference Entity(Ref r) => new()
        {
            Id = r.Id, ClassName = "LexEntryRef", OwnerId = r.EntryId, OwnerField = "EntryRefs", OwnerKind = LcmFieldKind.Sequence, OwnerOrder = 1,
            Details = new()
            {
                RefType = r.IsVariant ? null : 1, Components = List(r.Components), PrimaryComponents = List(r.ShowUnder), ShowComplexFormsIn = List(r.ListedIn),
                ComplexFormTypes = r.IsVariant ? null : List(r.Types), VariantTypes = r.IsVariant ? List(r.Types) : null, HideMinorEntry = r.Hide ? 1 : null,
                Summary = r.Comment.Count == 0 ? null : r.Comment
            }
        };

        public override IChange Create(params Ref[] refs) => new CreateLcmEntityChange<EntryReference>(Entity(refs.Single()));
        public override IChange Edit(Ref before, Ref after) => EditB(Entity(before), Entity(after));
        public override IChange Delete(Ref reference) => new DeleteChange<EntryReference>(reference.Id);
        public override async Task<Ref[]> Read(MiniLcmApiFixture device, Guid entryId) =>
        [
            .. (await device.DbContext.Set<EntryReference>().AsNoTracking().Where(r => r.OwnerId == entryId).ToListAsync()).OrderBy(r => r.OwnerOrder).ThenBy(r => r.Id)
                .Select(r => new Ref(r.Id, entryId, r.Details.RefType is null, Ids(r.Details.Components))
                {
                    ShowUnder = Ids(r.Details.PrimaryComponents), ListedIn = Ids(r.Details.ShowComplexFormsIn), Types = [.. Ids(r.Details.ComplexFormTypes), .. Ids(r.Details.VariantTypes)],
                    Hide = r.Details.HideMinorEntry == 1, Comment = r.Details.Summary ?? new()
                })
        ];
    }

    private static Format Of(string format) => format == "A" ? new FormatA() : new FormatB();

    private sealed class Project(TwoDevices devices, Format format, Dictionary<string, Entry> words) : IAsyncDisposable
    {
        public TwoDevices Devices => devices;
        public Format Format => format;
        public Entry this[string word] => words[word];
        public Guid Id(string word) => words[word].Id;
        private string Name(Guid id) => words.FirstOrDefault(w => w.Value.Id == id).Key ?? words.FirstOrDefault(w => w.Value.Senses[0].Id == id).Key?.Insert(0, "sense of ") ?? "?";

        private async Task<string> Read(MiniLcmApiFixture device, string word) => string.Join(" & ", (await format.Read(device, Id(word))).Select(r =>
            $"{(r.IsVariant ? "variant" : "form")}({string.Join(",", r.Components.Select(Name))})" + (r.ShowUnder.Length == 0 ? "" : $" under({string.Join(",", r.ShowUnder.Select(Name))})")
            + (r.ListedIn.Length == 0 ? "" : $" in({string.Join(",", r.ListedIn.Select(Name))})") + (r.Types.Length == 0 ? "" : $" types {r.Types.Length}") + (r.Hide ? " hidden" : "")
            + (r.Comment.Count == 0 ? "" : $" {Show(r.Comment)}")));

        public Task Has(string word, string expected) => devices.ShouldBothHave(async d => [await Read(d, word)], expected);
        /// <summary>What released apps store and show of the word</summary>
        public Task FwLiteHas(string word, string expected) => devices.ShouldBothHave(async d =>
            [string.Join(",", ((await d.Api.GetEntry(Id(word)))?.Components ?? []).Select(c => c.ComponentHeadword))], expected);

        public static async Task<Project> Create(string format)
        {
            var devices = await TwoDevices.Create();
            var words = new Dictionary<string, Entry>();
            foreach (var word in new[] { "x", "y", "a", "b", "c", "d" }) words[word] = await devices.First.Word(word);
            return new Project(devices, Of(format), words);
        }

        public Ref Form(string word, params string[] components) => new(Guid.NewGuid(), Id(word), false, [.. components.Select(Id)]);

        public async Task Start(params Ref[] refs)
        {
            await devices.First.Add([.. refs.GroupBy(r => r.EntryId).Select(g => format.Create([.. g]))]);
            await devices.Sync();
        }

        public ValueTask DisposeAsync() => devices.DisposeAsync();
    }

    [Theory, InlineData("A"), InlineData("B")]
    public async Task RoundTrip_EverythingOfAReference(string format)
    {
        await using var p = await Project.Create(format);
        await p.Start(p.Form("x", "c", "a", "b") with
        {
            // An order of its own, and one that isn't a component
            ShowUnder = [p.Id("b"), p.Id("c")], ListedIn = [p.Id("a"), p.Id("y")], Types = [Guid.NewGuid(), Guid.NewGuid()], Hide = true, Comment = Rich(("en", "why"), ("fr", "quoi"))
        }, new Ref(Guid.NewGuid(), p.Id("y"), true, p["a"].Senses[0].Id, p.Id("b"), p.Id("b")) { Types = [Guid.NewGuid()] });
        await p.Has("x", "form(c,a,b) under(b,c) in(a,y) types 2 hidden en=why,fr=quoi");
        await p.Has("y", "variant(sense of a,b,b) types 1");
    }

    private static async Task TwoEdits(string format, bool firstIsEarlier, Func<Project, Ref, Ref> onFirst, Func<Project, Ref, Ref> onSecond, string expected)
    {
        await using var p = await Project.Create(format);
        var start = p.Form("x", "a") with { Comment = Rich(("en", "old")) };
        await p.Start(start);
        await p.Devices.AtOnce(firstIsEarlier, p.Format.Edit(start, onFirst(p, start)), p.Format.Edit(start, onSecond(p, start)));
        await p.Has("x", expected);
    }

    [Theory]
    [InlineData("A", true, "form(a) en=two"), InlineData("A", false, "form(a) en=one")]
    [InlineData("B", true, "form(a) en=two"), InlineData("B", false, "form(a) en=one")]
    public Task TwoPeople_TheCommentInTheSameLanguage_TheLaterWins(string format, bool firstIsEarlier, string expected) => TwoEdits(format, firstIsEarlier,
        (_, r) => r with { Comment = Rich(("en", "one")) }, (_, r) => r with { Comment = Rich(("en", "two")) }, expected);

    [Theory]
    [InlineData("A", true, "form(a) en=two"), InlineData("A", false, "form(a) en=old,fr=one")]
    [InlineData("B", true, "form(a) en=two,fr=one"), InlineData("B", false, "form(a) en=two,fr=one")]
    public Task TwoPeople_TheCommentInTwoLanguages(string format, bool firstIsEarlier, string expected) => TwoEdits(format, firstIsEarlier,
        (_, r) => r with { Comment = Rich(("en", "old"), ("fr", "one")) }, (_, r) => r with { Comment = Rich(("en", "two")) }, expected);

    [Theory]
    [InlineData("A", true, "form(a,c) en=old"), InlineData("A", false, "form(a,b) en=old")]
    [InlineData("B", true, null), InlineData("B", false, null)]
    public async Task TwoPeople_AddTwoComponents(string format, bool firstIsEarlier, string? expected)
    {
        await using var p = await Project.Create(format);
        var start = p.Form("x", "a") with { Comment = Rich(("en", "old")) };
        await p.Start(start);
        await p.Devices.AtOnce(firstIsEarlier, p.Format.Edit(start, start with { Components = [p.Id("a"), p.Id("b")] }), p.Format.Edit(start, start with { Components = [p.Id("a"), p.Id("c")] }));
        await p.Has("x", expected ?? (p.Id("b").CompareTo(p.Id("c")) < 0 ? "form(a,b,c) en=old" : "form(a,c,b) en=old"));
    }

    [Theory]
    [InlineData("A", true, "form(a) types 1 en=old"), InlineData("A", false, "form(a) types 1 en=old")]
    [InlineData("B", true, "form(a) types 2 en=old"), InlineData("B", false, "form(a) types 2 en=old")]
    public Task TwoPeople_AddTwoTypes(string format, bool firstIsEarlier, string expected) => TwoEdits(format, firstIsEarlier,
        (_, r) => r with { Types = [Guid.NewGuid()] }, (_, r) => r with { Types = [Guid.NewGuid()] }, expected);

    /// <summary>Both link the entry for the first time. A: the data of one entry is one record with one id, and the first to make it wins</summary>
    [Theory, InlineData("A", true, "form(a)"), InlineData("A", false, "form(b)"), InlineData("B", true, null), InlineData("B", false, null)]
    public async Task TwoPeople_MakeTheFirstReferenceOfAnEntry(string format, bool firstIsEarlier, string? expected)
    {
        await using var p = await Project.Create(format);
        await p.Devices.Sync();
        var (one, two) = (p.Form("x", "a"), p.Form("x", "b"));
        await p.Devices.AtOnce(firstIsEarlier, p.Format.Create(one), p.Format.Create(two));
        await p.Has("x", expected ?? (one.Id.CompareTo(two.Id) < 0 ? "form(a) & form(b)" : "form(b) & form(a)"));
    }

    [Theory]
    [InlineData("A", true, "form(a) en=new"), InlineData("A", false, "")]
    [InlineData("B", true, ""), InlineData("B", false, "")]
    public async Task AReferenceDeletedByOneAndEditedByAnother(string format, bool deleteIsEarlier, string expected)
    {
        await using var p = await Project.Create(format);
        var start = p.Form("x", "a");
        await p.Start(start);
        await p.Devices.AtOnce(deleteIsEarlier, p.Format.Delete(start), p.Format.Edit(start, start with { Comment = Rich(("en", "new")) }));
        await p.Has("x", expected);
    }

    /// <summary>Nothing looks for it when the change is applied, and nothing in LcmStore does when the project is opened (read, not run)</summary>
    [Theory, InlineData("A", true), InlineData("A", false), InlineData("B", true), InlineData("B", false)]
    public async Task ACircleMadeByTwoDevices_IsStored(string format, bool firstIsEarlier)
    {
        await using var p = await Project.Create(format);
        await p.Devices.Sync();
        await p.Devices.AtOnce(firstIsEarlier, p.Format.Create(p.Form("x", "y")), p.Format.Create(p.Form("y", "x")));
        await p.Has("x", "form(y)");
        await p.Has("y", "form(x)");
    }

    [Theory, InlineData("A", "form(b) under(b)", "form(b) under(b)"), InlineData("B", "form(a,b) under(a,b)", "form(a,b) under(a,b)")]
    public async Task AComponentDeletedAndRestored(string format, string whenDeleted, string whenRestored)
    {
        await using var p = await Project.Create(format);
        await p.Start(p.Form("x", "a", "b") with { ShowUnder = [p.Id("a"), p.Id("b")] });
        await p.Devices.First.Add(new DeleteChange<Entry>(p.Id("a")));
        await p.Devices.Sync();
        await p.Has("x", whenDeleted);
        await p.Devices.First.Add(Undelete<Entry>(p.Id("a")));
        await p.Devices.Sync();
        await p.Has("x", whenRestored);
    }

    /// <summary>The entry that has the reference. B's is left with an owner that is gone, and is in it again after a restore</summary>
    [Theory, InlineData("A", "", ""), InlineData("B", "form(a)", "form(a)")]
    public async Task TheComplexFormDeletedAndRestored(string format, string whenDeleted, string whenRestored)
    {
        await using var p = await Project.Create(format);
        await p.Start(p.Form("x", "a"));
        await p.Devices.First.Add(new DeleteChange<Entry>(p.Id("x")));
        await p.Devices.Sync();
        await p.Has("x", whenDeleted);
        await p.Devices.First.Add(Undelete<Entry>(p.Id("x")));
        await p.Devices.Sync();
        await p.Has("x", whenRestored);
    }

    /// <summary>
    /// B has no change for merging. What liblcm's merge of x into y saves is imitated: the reference moves, links to x go to y, x is deleted.
    /// Meanwhile someone else adds a component to that reference, gives x another one, and links x from d.
    /// </summary>
    [Theory, InlineData(true), InlineData(false)]
    public async Task B_MergingTwoEntries_WhileSomeoneElseLinksTheMergedOne(bool mergeIsEarlier)
    {
        await using var p = await Project.Create("B");
        var (ofX, toX) = (p.Form("x", "a"), p.Form("b", "x"));
        await p.Start(ofX, toX);
        Task Merge() => p.Devices.First.Add(p.Format.Edit(ofX, ofX with { EntryId = p.Id("y") }), p.Format.Edit(toX, toX with { Components = [p.Id("y")] }), new DeleteChange<Entry>(p.Id("x")));
        if (mergeIsEarlier) await Merge();
        await p.Devices.Second.Add(p.Format.Edit(ofX, ofX with { Hide = true }), p.Format.Create(new Ref(Guid.NewGuid(), p.Id("x"), true, p.Id("c"))), p.Format.Create(p.Form("d", "x")));
        if (!mergeIsEarlier) await Merge();
        await p.Devices.Sync();
        await p.Has("y", "form(a) hidden");
        await p.Has("b", "form(y)");
        // These two stay with the entry that is gone
        await p.Has("x", "variant(c)");
        await p.Has("d", "form(x)");
    }

    /// <summary>The two copies: the reference, and the ComplexFormComponent that released apps store. An edit in FW Lite changes only the second</summary>
    [Theory, InlineData("A"), InlineData("B")]
    public async Task FwLiteEditsItsCopy_TheReferenceStaysAsItWas(string format)
    {
        await using var p = await Project.Create(format);
        await p.Start(p.Form("x", "a", "b"));
        foreach (var component in new[] { "a", "b" }) await p.Devices.First.Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(p["x"], p[component]));
        await p.Devices.Sync();
        await p.FwLiteHas("x", "a,b");
        await p.Has("x", "form(a,b)");

        var entry = (await p.Devices.Second.Api.GetEntry(p.Id("x")))!;
        await p.Devices.Second.Api.DeleteComplexFormComponent(entry.Components[0]);
        await p.Devices.Second.Api.CreateComplexFormComponent(ComplexFormComponent.FromEntries(p["x"], p["c"]));
        await p.Devices.Sync();

        await p.FwLiteHas("x", "b,c");
        await p.Has("x", "form(a,b)");
    }

    /// <summary>The circle again, with both copies: FW Lite's rule refuses the later link, the reference keeps both</summary>
    [Theory, InlineData("A"), InlineData("B")]
    public async Task ACircleInBothCopies_IsRefusedInOneAndStoredInTheOther(string format)
    {
        await using var p = await Project.Create(format);
        await p.Devices.Sync();
        await p.Devices.First.Add(p.Format.Create(p.Form("x", "y")), new AddEntryComponentChange(ComplexFormComponent.FromEntries(p["x"], p["y"])));
        await p.Devices.Second.Add(p.Format.Create(p.Form("y", "x")), new AddEntryComponentChange(ComplexFormComponent.FromEntries(p["y"], p["x"])));
        await p.Devices.Sync();
        await p.FwLiteHas("x", "y");
        await p.FwLiteHas("y", "");
        await p.Has("x", "form(y)");
        await p.Has("y", "form(x)");
    }
}
