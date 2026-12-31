using System.Text.Json;
using LcmCrdt.Changes;
using LcmCrdt.FieldWorks;
using Microsoft.EntityFrameworkCore;
using MiniLcm.Models.FieldWorks;
using MiniLcm.Models.Lcm;
using SIL.Harmony.Changes;
using static LcmCrdt.Tests.StoredFormats.RealFormats;

namespace LcmCrdt.Tests.StoredFormats;

/// <summary>LAB ONLY. Reversal entries in formats A and B, the same cases as ForkReversalCasesTests on claude/lab-stored-formats-real-fork</summary>
public class RealReversalTests
{
    /// <summary>What both formats hold of a reversal entry</summary>
    private record Reversal(Guid Id, Guid IndexId, Guid? ParentId, MultiString Form, params Guid[] SenseIds)
    {
        public Guid? PartOfSpeechId { get; init; }
    }

    private static readonly Guid Index = new("11110000-0000-0000-0000-000000000000");

    private abstract class Format
    {
        public abstract IChange CreateIndex();
        public abstract IChange Create(Reversal entry);
        public abstract IChange Edit(Reversal before, Reversal after);
        public abstract IChange Delete(Guid id);
        /// <summary>null when it isn't there</summary>
        public abstract Task<Reversal?> Read(MiniLcmApiFixture device, Guid id);
    }

    private class FormatA : Format
    {
        private static FieldWorksData Data(Reversal e) => DataA(FieldWorksDataType.ReversalEntry, e.Id,
            e.ParentId is { } parent ? FieldWorksData.IdFor(FieldWorksDataType.ReversalEntry, parent) : FieldWorksData.IdFor(FieldWorksDataType.ReversalIndex, e.IndexId),
            new FwReversalEntry { Id = e.Id, ReversalIndexId = e.IndexId, ParentId = e.ParentId, Form = e.Form, PartOfSpeechId = e.PartOfSpeechId, SenseIds = [.. e.SenseIds] });

        public override IChange CreateIndex() => new CreateFieldWorksDataChange(DataA(FieldWorksDataType.ReversalIndex, Index, null,
            new FwReversalIndex { Id = Index, WritingSystem = "en", Name = Plain(("en", "English")), Description = Rich(("en", "about")), PartsOfSpeechListId = Index }));
        public override IChange Create(Reversal entry) => new CreateFieldWorksDataChange(Data(entry));
        public override IChange Edit(Reversal before, Reversal after) => EditA(Data(before), Data(after));
        public override IChange Delete(Guid id) => new DeleteChange<FieldWorksData>(FieldWorksData.IdFor(FieldWorksDataType.ReversalEntry, id));
        public override async Task<Reversal?> Read(MiniLcmApiFixture device, Guid id) =>
            await device.ReaderA().GetReversalEntries().SingleOrDefaultAsync(e => e.Id == id) is { } e
                ? new(e.Id, e.ReversalIndexId, e.ParentId, e.Form, [.. e.SenseIds]) { PartOfSpeechId = e.PartOfSpeechId } : null;
    }

    private class FormatB : Format
    {
        private static ReversalEntry Entity(Reversal e) => new()
        {
            Id = e.Id, ClassName = "ReversalIndexEntry", OwnerId = e.ParentId ?? e.IndexId, OwnerField = e.ParentId is null ? "Entries" : "Subentries",
            OwnerKind = e.ParentId is null ? LcmFieldKind.Collection : LcmFieldKind.Sequence, OwnerOrder = e.ParentId is null ? 0 : 1,
            Details = new() { Form = e.Form, PartOfSpeechId = e.PartOfSpeechId, Senses = e.SenseIds.Length == 0 ? null : [.. e.SenseIds.Select((id, i) => new LcmReference(id, i + 1))] }
        };

        public override IChange CreateIndex() => new CreateLcmEntityChange<ReversalIndex>(new()
        {
            Id = Index, ClassName = "ReversalIndex", OwnerId = Index, OwnerField = "ReversalIndexes", OwnerKind = LcmFieldKind.Collection,
            Details = new() { WritingSystem = "en", Name = Plain(("en", "English")), Description = Rich(("en", "about")), DateCreated = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc) }
        });
        public override IChange Create(Reversal entry) => new CreateLcmEntityChange<ReversalEntry>(Entity(entry));
        public override IChange Edit(Reversal before, Reversal after) => EditB(Entity(before), Entity(after));
        public override IChange Delete(Guid id) => new DeleteChange<ReversalEntry>(id);
        public override async Task<Reversal?> Read(MiniLcmApiFixture device, Guid id) =>
            await device.DbContext.Set<ReversalEntry>().AsNoTracking().SingleOrDefaultAsync(e => e.Id == id) is { } e
                ? new(e.Id, e.OwnerField == "Entries" ? e.OwnerId!.Value : Index, e.OwnerField == "Entries" ? null : e.OwnerId, e.Details.Form ?? [],
                    [.. (e.Details.Senses ?? []).OrderBy(s => s.Order).ThenBy(s => s.Target).Select(s => s.Target)]) { PartOfSpeechId = e.Details.PartOfSpeechId } : null;
    }

    private static Format Of(string format) => format == "A" ? new FormatA() : new FormatB();

    private sealed class Project(TwoDevices devices, Format format, Entry word) : IAsyncDisposable
    {
        public TwoDevices Devices => devices;
        public Format Format => format;
        public Entry Word => word;
        public Guid Sense(int i) => word.Senses[i - 1].Id;
        private string Name(Guid sense) => word.Senses.FindIndex(s => s.Id == sense) is >= 0 and var i ? $"s{i + 1}" : "?";
        public Reversal Entry(string form, params Guid[] senses) => new(Guid.NewGuid(), Index, null, Plain(("en", form)), senses);

        /// <summary>"form [senses]" of each, "-" for one that isn't there</summary>
        public Task Has(string expected, params Reversal[] entries) => devices.ShouldBothHave(async d =>
        {
            List<string> read = [];
            foreach (var entry in entries)
            {
                var e = await format.Read(d, entry.Id);
                var parent = entries.FirstOrDefault(p => p.Id == e?.ParentId)?.Form["en"];
                read.Add(e is null ? "-" : $"{Show(e.Form)}{(e.ParentId is null ? "" : $" under {parent}")} [{string.Join(",", e.SenseIds.Select(Name))}]");
            }
            return [string.Join(" | ", read)];
        }, expected);

        public static async Task<Project> Create(string format)
        {
            var devices = await TwoDevices.Create();
            var word = await devices.First.Word("word", senses: 3);
            await devices.First.Add(Of(format).CreateIndex());
            return new Project(devices, Of(format), word);
        }

        public async Task Start(params Reversal[] entries)
        {
            await devices.First.Add([.. entries.Select(format.Create)]);
            await devices.Sync();
        }

        public ValueTask DisposeAsync() => devices.DisposeAsync();
    }

    [Theory, InlineData("A"), InlineData("B")]
    public async Task RoundTrip_IndexEntrySubentryPartOfSpeechAndSensesInOrder(string format)
    {
        await using var p = await Project.Create(format);
        var top = p.Entry("top", p.Sense(3), p.Sense(1)) with { Form = Plain(("en", "top"), ("fr", "haut")), PartOfSpeechId = Guid.NewGuid() };
        var sub = p.Entry("sub", p.Sense(2)) with { ParentId = top.Id };
        await p.Start(top, sub);
        await p.Has("en=top,fr=haut [s3,s1] | en=sub under top [s2]", top, sub);
        foreach (var device in new[] { p.Devices.First, p.Devices.Second })
        {
            (await p.Format.Read(device, top.Id))!.PartOfSpeechId.Should().Be(top.PartOfSpeechId);
            var index = format == "A"
                ? await device.ReaderA().GetReversalIndexes().Select(i => (i.WritingSystem, Show(i.Name), Show(i.Description))).SingleAsync()
                : (await device.DbContext.Set<ReversalIndex>().AsNoTracking().ToListAsync()).Select(i => (i.Details.WritingSystem, Show(i.Details.Name), Show(i.Details.Description))).Single();
            index.Should().Be(("en", "en=English", "en=about"));
        }
    }

    private static async Task TwoEdits(string format, bool firstIsEarlier, Func<Project, Reversal, Reversal> onFirst, Func<Project, Reversal, Reversal> onSecond, string whenFirstIsEarlier, string whenSecondIsEarlier)
    {
        await using var p = await Project.Create(format);
        var start = p.Entry("old", p.Sense(1));
        await p.Start(start);
        await p.Devices.AtOnce(firstIsEarlier, p.Format.Edit(start, onFirst(p, start)), p.Format.Edit(start, onSecond(p, start)));
        await p.Has(firstIsEarlier ? whenFirstIsEarlier : whenSecondIsEarlier, start);
    }

    [Theory, InlineData("A", true), InlineData("A", false), InlineData("B", true), InlineData("B", false)]
    public Task TwoPeople_TheSameLanguage_TheLaterWins(string format, bool firstIsEarlier) => TwoEdits(format, firstIsEarlier,
        (_, e) => e with { Form = Plain(("en", "one")) }, (_, e) => e with { Form = Plain(("en", "two")) }, "en=two [s1]", "en=one [s1]");

    [Theory]
    [InlineData("A", true, "en=two [s1]"), InlineData("A", false, "en=old,fr=one [s1]")]
    [InlineData("B", true, "en=two,fr=one [s1]"), InlineData("B", false, "en=two,fr=one [s1]")]
    public Task TwoPeople_TwoLanguages(string format, bool firstIsEarlier, string expected) => TwoEdits(format, firstIsEarlier,
        (_, e) => e with { Form = Plain(("en", "old"), ("fr", "one")) }, (_, e) => e with { Form = Plain(("en", "two")) }, expected, expected);

    [Theory]
    [InlineData("A", true, "en=old [s1,s3]"), InlineData("A", false, "en=old [s1,s2]")]
    [InlineData("B", true, null), InlineData("B", false, null)]
    public async Task TwoPeople_LinkTwoSenses(string format, bool firstIsEarlier, string? expected)
    {
        await using var p = await Project.Create(format);
        var start = p.Entry("old", p.Sense(1));
        await p.Start(start);
        await p.Devices.AtOnce(firstIsEarlier, p.Format.Edit(start, start with { SenseIds = [p.Sense(1), p.Sense(2)] }), p.Format.Edit(start, start with { SenseIds = [p.Sense(1), p.Sense(3)] }));
        // B: both have the place 2, so their ids decide, the same everywhere
        await p.Has(expected ?? (p.Sense(2).CompareTo(p.Sense(3)) < 0 ? "en=old [s1,s2,s3]" : "en=old [s1,s3,s2]"), start);
    }

    [Theory, InlineData("A", true), InlineData("A", false), InlineData("B", true), InlineData("B", false)]
    public async Task AnEntryDeletedByOneAndEditedByAnother_IsDeleted(string format, bool deleteIsEarlier)
    {
        await using var p = await Project.Create(format);
        var start = p.Entry("old", p.Sense(1));
        await p.Start(start);
        await p.Devices.AtOnce(deleteIsEarlier, p.Format.Delete(start.Id), p.Format.Edit(start, start with { Form = Plain(("en", "new")) }));
        await p.Has("-", start);
    }

    /// <summary>A takes the id out of the entry when the sense is deleted. B keeps it: only liblcm's reader leaves it out (LcmObjectReader, read and not run)</summary>
    [Theory, InlineData("A", "en=old [s2]", "en=old [s2]"), InlineData("B", "en=old [s1,s2]", "en=old [s1,s2]")]
    public async Task ASenseDeletedAndRestored(string format, string whenDeleted, string whenRestored)
    {
        await using var p = await Project.Create(format);
        var start = p.Entry("old", p.Sense(1), p.Sense(2));
        await p.Start(start);
        await p.Devices.First.Add(new DeleteChange<Sense>(p.Sense(1)));
        await p.Devices.Sync();
        await p.Has(whenDeleted, start);
        await p.Devices.First.Add(Undelete<Sense>(p.Sense(1)));
        await p.Devices.Sync();
        await p.Has(whenRestored, start);
    }

    /// <summary>The same when the word with the senses is deleted and restored</summary>
    [Theory, InlineData("A", "en=old []"), InlineData("B", "en=old [s1,s2]")]
    public async Task AWordDeleted(string format, string expected)
    {
        await using var p = await Project.Create(format);
        var start = p.Entry("old", p.Sense(1), p.Sense(2));
        await p.Start(start);
        await p.Devices.First.Add(new DeleteChange<Entry>(p.Word.Id));
        await p.Devices.Sync();
        await p.Has(expected, start);
    }

    [Theory]
    [InlineData("A", true, "en=old [s1]"), InlineData("A", false, "en=old [s1]")]
    [InlineData("B", true, "en=old [s1,s2]"), InlineData("B", false, "en=old [s1,s2]")]
    public async Task ASenseDeletedByOneAndLinkedByAnother(string format, bool deleteIsEarlier, string expected)
    {
        await using var p = await Project.Create(format);
        var start = p.Entry("old", p.Sense(1));
        await p.Start(start);
        await p.Devices.AtOnce(deleteIsEarlier, new DeleteChange<Sense>(p.Sense(2)), p.Format.Edit(start, start with { SenseIds = [p.Sense(1), p.Sense(2)] }));
        await p.Has(deleteIsEarlier && format == "A" ? "en=old [s1,s2]" : expected, start);
    }

    /// <summary>
    /// Nothing looks for a circle when the change is applied. In B both are then in nothing, so liblcm's reader loads neither
    /// (LcmObjectReader takes what it reaches from an object without an owner; read and not run)
    /// </summary>
    [Theory, InlineData("A", true), InlineData("A", false), InlineData("B", true), InlineData("B", false)]
    public async Task TwoEntriesMovedIntoEachOther_AreACircle(string format, bool firstIsEarlier)
    {
        await using var p = await Project.Create(format);
        var (x, y) = (p.Entry("x"), p.Entry("y"));
        await p.Start(x, y);
        await p.Devices.AtOnce(firstIsEarlier, p.Format.Edit(x, x with { ParentId = y.Id }), p.Format.Edit(y, y with { ParentId = x.Id }));
        await p.Has("en=x under y [] | en=y under x []", x, y);
    }

    /// <summary>B keeps the subentry with the id of an owner that is gone</summary>
    [Theory, InlineData("A", "- | -"), InlineData("B", "- | en=sub under top [s1]")]
    public async Task AParentDeleted(string format, string expected)
    {
        await using var p = await Project.Create(format);
        var top = p.Entry("top");
        var sub = p.Entry("sub", p.Sense(1)) with { ParentId = top.Id };
        await p.Start(top, sub);
        await p.Devices.First.Add(p.Format.Delete(top.Id));
        await p.Devices.Sync();
        await p.Has(expected, top, sub);
    }

    /// <summary>
    /// Neither format has a change for merging. What liblcm's merge of two senses saves is imitated: the links go to the other sense and
    /// the merged one is deleted. Someone else links the merged sense at the same time.
    /// </summary>
    [Theory, InlineData("A", true), InlineData("A", false), InlineData("B", true), InlineData("B", false)]
    public async Task ASenseMergedByOneAndLinkedByAnother(string format, bool mergeIsEarlier)
    {
        await using var p = await Project.Create(format);
        var (linked, other) = (p.Entry("linked", p.Sense(1)), p.Entry("other"));
        await p.Start(linked, other);
        async Task Merge() => await p.Devices.First.Add(p.Format.Edit(linked, linked with { SenseIds = [p.Sense(2)] }), new DeleteChange<Sense>(p.Sense(1)));
        if (mergeIsEarlier) await Merge();
        await p.Devices.Second.Add(p.Format.Edit(other, other with { SenseIds = [p.Sense(1)] }));
        if (!mergeIsEarlier) await Merge();
        await p.Devices.Sync();
        await p.Has(format == "A" && !mergeIsEarlier ? "en=linked [s2] | en=other []" : "en=linked [s2] | en=other [s1]", linked, other);
    }
}
