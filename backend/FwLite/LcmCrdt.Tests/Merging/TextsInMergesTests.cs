using System.Reflection;
using FluentAssertions.Execution;
using LcmCrdt.Data;
using LcmCrdt.Merging;
using LcmCrdt.MiniLcmImp;
using SIL.Harmony;

namespace LcmCrdt.Tests.Merging;

/// <summary>
/// The texts of an entry or sense are listed by hand in every place that merges them: the undo, late edits, <see cref="MergedTexts"/> and MergedEntries.Find.
/// These tests find the texts by reflection, so a new one fails here until each place knows it. FwLiteProjectSync.Tests has the other half.
/// </summary>
public class TextsInMergesTests
{
    private const string Audio = "en-Zxxx-x-audio";
    private static readonly HashSet<Guid> NoFields = [];

    private static IEnumerable<PropertyInfo> TextsOf(Type type) =>
        type.GetProperties().Where(p => p.PropertyType == typeof(MultiString) || p.PropertyType == typeof(RichMultiString));

    /// <summary>Two words never have the same form, so their lexeme forms aren't joined. Only a recording of it is carried over</summary>
    private static bool IsLexemeForm(PropertyInfo text) => text.Name == nameof(Entry.LexemeForm);

    private static T With<T>(T owner, PropertyInfo text, string value, string ws = "en")
    {
        if (text.GetValue(owner) is MultiString plain) plain[ws] = value;
        else ((RichMultiString)text.GetValue(owner)!)[ws] = new RichString(value, ws);
        return owner;
    }

    private static string? Read<T>(T owner, PropertyInfo text, string ws = "en") => text.GetValue(owner) switch
    {
        MultiString plain => plain.Values.TryGetValue(ws, out var value) ? value : null,
        RichMultiString rich => rich.TryGetValue(ws, out var value) ? value.GetPlainText() : null,
        _ => throw new InvalidOperationException()
    };

    public static TheoryData<string, string> Texts()
    {
        TheoryData<string, string> texts = [];
        foreach (var type in new[] { typeof(Entry), typeof(Sense) })
        foreach (var text in TextsOf(type)) texts.Add(type.Name, text.Name);
        return texts;
    }

    private static PropertyInfo Text<T>(string name) => typeof(T).GetProperty(name)!;

    /// <summary>A kind that can be merged needs all of this for its texts too</summary>
    [Fact]
    public void OnlyEntriesAndSensesAreMerged() =>
        LcmCrdtKernel.AllObjectTypes().Where(t => t.IsAssignableTo(typeof(IMergeable))).Should().BeEquivalentTo([typeof(Entry), typeof(Sense)]);

    /// <summary>An edit on the side that didn't merge</summary>
    [Theory]
    [MemberData(nameof(Texts))]
    public void AnEditOfTheMergedOne_IsCarriedOver(string type, string name)
    {
        var ws = name == nameof(Entry.LexemeForm) ? Audio : "en";
        if (type == nameof(Entry))
        {
            MergedTexts.Target<Entry> into = new(new(), new(), new(), new());
            MergedTexts.CarryOver(new(new Entry(), With(new Entry(), Text<Entry>(name), "late", ws)), into, NoFields, withCitationForms: true).Should().BeTrue();
            Read(into.FwData, Text<Entry>(name), ws).Should().Be("late");
        }
        else
        {
            MergedTexts.Target<Sense> into = new(new(), new(), new(), new());
            MergedTexts.CarryOver(new(new Sense(), With(new Sense(), Text<Sense>(name), "late", ws)), into, NoFields).Should().BeTrue();
            Read(into.FwData, Text<Sense>(name), ws).Should().Be("late");
        }
    }

    /// <summary>The merge filled an empty text, and on the other side somebody wrote the first one there</summary>
    [Theory]
    [MemberData(nameof(Texts))]
    public void AFirstText_StaysBesideThatOfTheMergedOne(string type, string name)
    {
        // An entry always has one
        if (name == nameof(Entry.LexemeForm)) return;
        string? kept;
        if (type == nameof(Entry))
        {
            var text = Text<Entry>(name);
            MergedTexts.Target<Entry> into = new(new(), With(new Entry(), text, "old"), With(new Entry(), text, "old"), With(new Entry(), text, "first"));
            MergedTexts.KeepFirstTexts([With(new Entry(), text, "old")], [], into, NoFields, withCitationForms: true);
            kept = Read(into.FwData, text);
        }
        else
        {
            var text = Text<Sense>(name);
            MergedTexts.Target<Sense> into = new(new(), With(new Sense(), text, "old"), With(new Sense(), text, "old"), With(new Sense(), text, "first"));
            MergedTexts.KeepFirstTexts([With(new Sense(), text, "old")], [], into, NoFields);
            kept = Read(into.FwData, text);
        }
        kept.Should().Contain("first").And.Contain("old");
    }

    /// <summary>Ben writes every text of a word that Ann has merged, and syncs</summary>
    [Fact]
    public async Task LateEdits_OfEveryText_AreTakenAlong()
    {
        await using var ann = MiniLcmApiFixture.Create();
        await ann.InitializeAsync();
        await using var ben = MiniLcmApiFixture.Create(seedWs: false);
        await ben.InitializeAsync();
        var (merged, into) = (await ann.Api.CreateEntry(Word("merged")), await ann.Api.CreateEntry(Word("into")));
        await ben.DataModel.SyncWith(ann.DataModel);
        await ann.Api.MergeEntries(merged, into, into.Copy(), new Dictionary<Guid, Guid> { [merged.Senses[0].Id] = into.Senses[0].Id });
        var edited = merged.Copy();
        foreach (var text in TextsOf(typeof(Entry))) With(edited, text, "late " + text.Name);
        foreach (var text in TextsOf(typeof(Sense))) With(edited.Senses[0], text, "late " + text.Name);
        await ben.Api.UpdateEntry(merged, edited);

        var results = await ben.DataModel.SyncWith(ann.DataModel);
        var late = await ben.GetService<LateEditsOfMerged>().TakeAlong(results.MissingFromLocal, results.MissingFromRemote, withUndated: true);

        var now = (await ben.Api.GetEntry(into.Id))!;
        using var _ = new AssertionScope();
        late.Edits.SelectMany(e => e.LeftOut).Select(l => (l.Kind, l.Text)).Should().Equal((LeftOutEditKind.LexemeForm, "late " + nameof(Entry.LexemeForm)));
        foreach (var text in TextsOf(typeof(Entry)).Where(t => !IsLexemeForm(t))) Read(now, text).Should().Contain("late " + text.Name);
        foreach (var text in TextsOf(typeof(Sense))) Read(now.Senses.Single(), text).Should().Contain("late " + text.Name);
    }

    [Fact]
    public async Task EveryTextChosenInAMerge_IsWritten_AndAnUndoTakesItBack()
    {
        await using var app = MiniLcmApiFixture.Create();
        await app.InitializeAsync();
        var (merged, into) = (await app.Api.CreateEntry(Word("merged")), await app.Api.CreateEntry(Word("into")));
        var chosen = into.Copy();
        foreach (var text in TextsOf(typeof(Entry))) With(chosen, text, "chosen " + text.Name);
        foreach (var text in TextsOf(typeof(Sense))) With(chosen.Senses[0], text, "chosen " + text.Name);

        var result = await app.Api.MergeEntries(merged, into, chosen, new Dictionary<Guid, Guid> { [merged.Senses[0].Id] = into.Senses[0].Id });
        ShouldHave(result, "chosen ");

        await app.Api.UndoMergeEntries(merged.Id);
        ShouldHave((await app.Api.GetEntry(into.Id))!, "into ");
        ShouldHave((await app.Api.GetEntry(merged.Id))!, "merged ");

        static void ShouldHave(Entry entry, string prefix)
        {
            using var _ = new AssertionScope();
            foreach (var text in TextsOf(typeof(Entry))) Read(entry, text).Should().Be(prefix + text.Name);
            foreach (var text in TextsOf(typeof(Sense))) Read(entry.Senses.Single(), text).Should().Be(prefix + text.Name);
        }
    }

    private static Entry Word(string name)
    {
        var (entry, sense) = (new Entry { Id = Guid.NewGuid() }, new Sense { Id = Guid.NewGuid() });
        foreach (var text in TextsOf(typeof(Entry))) With(entry, text, $"{name} {text.Name}");
        foreach (var text in TextsOf(typeof(Sense))) With(sense, text, $"{name} {text.Name}");
        return entry with { Senses = [sense] };
    }
}
