using System.Collections;
using System.Reflection;
using FluentAssertions.Execution;
using FwLiteProjectSync.Tests.Fixtures;
using LcmCrdt;
using MiniLcm;
using MiniLcm.Attributes;
using MiniLcm.Models;
using static FwLiteProjectSync.Tests.NewFieldsInMergedEntriesTests;

namespace FwLiteProjectSync.Tests;

/// <summary>
/// What entries and senses have, found by reflection: a new text or a new kind of object fails here until the sync of merges knows it.
/// LcmCrdt.Tests has the other half, TextsInMergesTests.
/// </summary>
public class NewFieldsInMergedEntriesTests
{
    internal static PropertyInfo[] TextsOf(Type type) =>
        [.. type.GetProperties().Where(p => p.PropertyType == typeof(MultiString) || p.PropertyType == typeof(RichMultiString))];

    /// <summary>Two words never have the same form, so they aren't joined: MergeSyncTests</summary>
    internal static readonly PropertyInfo[] EntryTexts = [.. TextsOf(typeof(Entry)).Where(p => p.Name != nameof(MiniLcm.Models.Entry.LexemeForm))];

    internal static void Write(object owner, PropertyInfo text, string value)
    {
        if (text.GetValue(owner) is MultiString plain) plain["en"] = value;
        else ((RichMultiString)text.GetValue(owner)!)["en"] = new RichString(value, "en");
    }

    internal static string? Read(object owner, PropertyInfo text) => text.GetValue(owner) switch
    {
        MultiString plain => plain.Values.TryGetValue("en", out var value) ? value : null,
        RichMultiString rich => rich.TryGetValue("en", out var value) ? value.GetPlainText() : null,
        _ => throw new InvalidOperationException()
    };

    /// <summary>A word is only taken for merged when its texts are in the other one, or what FW Lite typed in it since would go to a word where nobody wrote it</summary>
    [Fact]
    public void WithoutOneOfItsTexts_AWordOrMeaning_WasNotMerged()
    {
        // FieldWorks drops it when the other word has one of its own
        foreach (var text in EntryTexts.Where(t => t.Name != nameof(MiniLcm.Models.Entry.CitationForm)))
        {
            IsMerge(a => Write(a, text, "gone"), _ => { }).Should().BeFalse(text.Name);
            IsMerge(a => Write(a, text, "gone"), b => Write(b, text, "gone")).Should().BeTrue(text.Name);
        }
        foreach (var text in TextsOf(typeof(Sense)))
        {
            IsCombined(a => Write(a, text, "gone"), _ => { }).Should().BeFalse(text.Name);
            IsCombined(a => Write(a, text, "gone"), b => Write(b, text, "gone")).Should().BeTrue(text.Name);
        }

        static bool IsMerge(Action<Entry> merged, Action<Entry> into)
        {
            var sense = new Sense { Id = Guid.NewGuid() };
            var (a, b, bAfter) = (Word(sense), Word(), (Entry?)null);
            merged(a);
            bAfter = b.Copy();
            bAfter.Senses = [sense];
            into(bAfter);
            return MergedEntries.Find([a, b], [bAfter], _ => [a.LexemeForm], (_, _) => true).Entries.ContainsKey(a.Id);
        }

        // The example says where the meaning went
        static bool IsCombined(Action<Sense> merged, Action<Sense> into)
        {
            var example = new ExampleSentence { Id = Guid.NewGuid() };
            var (sense, other) = (new Sense { Id = Guid.NewGuid(), ExampleSentences = [example] }, new Sense { Id = Guid.NewGuid() });
            // Without any text there is nothing to tell by
            foreach (var text in TextsOf(typeof(Sense))) (Read(sense, text) ?? "").Should().BeEmpty();
            sense.Gloss["fr"] = other.Gloss["fr"] = "same";
            merged(sense);
            var otherAfter = other.Copy();
            otherAfter.ExampleSentences = [example];
            into(otherAfter);
            var word = Word(sense, other);
            return MergedEntries.Find([word], [word with { Senses = [otherAfter] }], _ => [], (_, _) => true).Senses.ContainsKey(sense.Id);
        }
    }

    private static Entry Word(params Sense[] senses) => new() { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "same" }, Senses = [.. senses] };

    private static PropertyInfo[] ListsOf(Type type) =>
        [.. type.GetProperties().Where(p => p.PropertyType != typeof(string) && p.PropertyType.IsAssignableTo(typeof(IEnumerable)) && !p.PropertyType.IsAssignableTo(typeof(IDictionary))
            // Not in a snapshot
            && p.GetCustomAttribute<MiniLcmInternalAttribute>() is null && !TextsOf(type).Contains(p))];

    private static Type ItemOf(PropertyInfo list) => list.PropertyType.IsGenericType && list.PropertyType.GetGenericArguments() is [var item] ? item
        : throw new InvalidOperationException($"{list.DeclaringType!.Name}.{list.Name} isn't a list of one kind: say here how to fill it");

    private static object NewItem(Type type, Guid id)
    {
        var item = Activator.CreateInstance(type)!;
        type.GetProperty("Id")!.SetValue(item, id);
        return item;
    }

    private static void Add(object owner, PropertyInfo list, object item) => ((IList)list.GetValue(owner)!).Add(item);

    private static IEnumerable<PropertyInfo> NamesAWord(Type type) => type.GetProperties().Where(p => p.CanWrite && p.PropertyType == typeof(Guid) && p.Name.EndsWith("EntryId"));
    private static IEnumerable<PropertyInfo> NamesAMeaning(Type type) => type.GetProperties().Where(p => p.CanWrite && p.PropertyType == typeof(Guid?) && p.Name.EndsWith("SenseId"));

    /// <summary>Without it, the first diff after a merge takes what the remaining one got for new or deleted, and deletes it on the other side</summary>
    [Fact]
    public void EveryKindOfObject_GoesAlongInTheSnapshot()
    {
        using var _ = new AssertionScope();
        foreach (var list in ListsOf(typeof(Entry)))
        {
            var (a, b, other) = (Word(), Word(), Word());
            var item = NewItem(ItemOf(list), Guid.NewGuid());
            foreach (var end in NamesAWord(item.GetType())) end.SetValue(item, other.Id);
            // One end is the word that has it in this list
            if (NamesAWord(item.GetType()).FirstOrDefault(p => Owns(list, p)) is { } own) own.SetValue(item, a.Id);
            Add(a, list, item);

            var after = new MergedEntries(new Dictionary<Guid, Guid> { [a.Id] = b.Id }, new Dictionary<Guid, Guid>()).ApplyTo([a, b, other]).Single(e => e.Id == b.Id);

            ((IList)list.GetValue(after)!).Count.Should().Be(1, $"{list.Name} of the merged word go along: WithAll");
        }
        foreach (var list in ListsOf(typeof(Sense)))
        {
            var (a1, b1) = (new Sense { Id = Guid.NewGuid() }, new Sense { Id = Guid.NewGuid() });
            Add(a1, list, NewItem(ItemOf(list), Guid.NewGuid()));

            var after = new MergedEntries(new Dictionary<Guid, Guid>(), new Dictionary<Guid, Guid> { [a1.Id] = b1.Id }).ApplyTo([Word(a1, b1)]).Single();

            ((IList)list.GetValue(after.Senses.Single())!).Count.Should().Be(1, $"{list.Name} of the merged meaning go along: WithParts");
        }

        static bool Owns(PropertyInfo list, PropertyInfo end) => list.Name switch
        {
            nameof(MiniLcm.Models.Entry.ComplexForms) => end.Name == nameof(ComplexFormComponent.ComponentEntryId),
            nameof(MiniLcm.Models.Entry.Variants) => end.Name == nameof(Variant.MainEntryId),
            _ => true
        };
    }

    /// <summary>What is in a third word and names the merged one, or a meaning that was combined</summary>
    [Fact]
    public void EveryReferenceToAMergedWordOrMeaning_LeadsToTheRemainingOne()
    {
        using var _ = new AssertionScope();
        foreach (var list in ListsOf(typeof(Entry)))
        foreach (var reference in NamesAWord(ItemOf(list)).Concat(NamesAMeaning(ItemOf(list))).Where(_ => ItemOf(list) != typeof(Sense)))
        {
            var (a1, b1) = (new Sense { Id = Guid.NewGuid() }, new Sense { Id = Guid.NewGuid() });
            var (a, b, third) = (Word(a1), Word(b1), Word());
            var item = NewItem(ItemOf(list), Guid.NewGuid());
            foreach (var end in NamesAWord(item.GetType())) end.SetValue(item, third.Id);
            var isMeaning = reference.PropertyType == typeof(Guid?);
            if (isMeaning) NamesAWord(item.GetType()).Single(p => $"{p.Name[..^"EntryId".Length]}SenseId" == reference.Name).SetValue(item, a.Id);
            reference.SetValue(item, isMeaning ? a1.Id : a.Id);
            Add(third, list, item);

            var after = new MergedEntries(new Dictionary<Guid, Guid> { [a.Id] = b.Id }, new Dictionary<Guid, Guid> { [a1.Id] = b1.Id }).ApplyTo([a, b, third]).Single(e => e.Id == third.Id);

            var only = ((IList)list.GetValue(after)!).Cast<object>().Should().ContainSingle(list.Name).Subject;
            reference.GetValue(only).Should().Be(isMeaning ? b1.Id : b.Id, $"{list.Name}.{reference.Name} follows the merge: WithLinks");
        }
    }
}

/// <summary>The same with both sides</summary>
public class NewFieldsInMergesTests(SyncFixture fixture) : MergeSyncTestsBase(fixture)
{
    /// <summary>One side merges a word and a meaning, and on the other side somebody writes every text of them. Nothing of it is lost</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public async Task EveryTextTypedInTheMergedOne_GoesAlong(bool mergedInLite, bool repeatInCrdt)
    {
        Fixture.SyncConfig.RepeatFieldWorksMergesInCrdt = repeatInCrdt;
        await CreateEntry(FwData, "A", Sense("a1", "e"));
        await CreateEntry(FwData, "B", Sense("b1"));
        await Import();
        if (mergedInLite) await MergeInLite("A", "B", ("a1", "b1"));
        else MergeInFieldWorks("A", "B", ("a1", "b1"));
        await Edit(mergedInLite ? FwData : Crdt, "A", a =>
        {
            foreach (var text in EntryTexts) Write(a, text, "typed " + text.Name);
            foreach (var text in TextsOf(typeof(Sense))) Write(a.Senses[0], text, "typed " + text.Name);
        });

        await SyncTwice();

        // It can be what the other word is listed under, so the sync only takes it along when the first diff would delete it otherwise: fwheadless-merge.md
        var citationForm = mergedInLite || repeatInCrdt ? typeof(Entry).GetProperty(nameof(MiniLcm.Models.Entry.CitationForm)) : null;
        using var _ = new AssertionScope();
        foreach (var api in new IMiniLcmApi[] { FwData, Crdt })
        {
            var into = await Entry(api, "B");
            foreach (var text in EntryTexts.Where(t => t != citationForm)) Read(into, text).Should().Contain("typed " + text.Name);
            foreach (var text in TextsOf(typeof(Sense))) Read(into.Senses.Single(), text).Should().Contain("typed " + text.Name);
        }
    }
}
