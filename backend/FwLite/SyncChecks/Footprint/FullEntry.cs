using System.Collections;
using System.Reflection;
using MiniLcm;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Core.KernelInterfaces;
using SyncChecks.GeneratedProjects;
using SyncChecks.RawFwData;

namespace SyncChecks.Footprint;

/// <summary>
/// An entry with something in every property that FwLite has, and four items in lists that have an order:
/// with fewer, an item that ends up in the wrong place can still give the right order.
/// </summary>
public class FullEntry(RawProject files)
{
    private const int ListLength = 4;
    private readonly string[] _vernacular = files.Vernacular[..3];
    private readonly string[] _analysis = files.Analysis[..3];

    public Guid Id { get; } = Guid.NewGuid();

    /// <summary>Items move past others that move too: the two last ones are now first, the others are swapped.</summary>
    public static T[] Reorder<T>(IList<T> items) => [items[2], items[3], items[1], items[0]];

    public async Task<Entry> Create(IMiniLcmApi api)
    {
        var picture = (await api.GetEntry(files.Entry("pictures with gaps").Guid))!.Senses[0].Pictures[1].MediaUri;
        var partOfSpeech = await api.GetPartsOfSpeech().FirstAsync();
        var domains = await api.GetSemanticDomains().Take(2).ToArrayAsync();
        var variantTypes = await api.GetVariantTypes().Take(2).ToArrayAsync();
        var linked = files.PlainEntries().Take(ListLength + 2).ToArray();
        var entry = new Entry
        {
            Id = Id,
            LexemeForm = { [_vernacular[0]] = "full", [_vernacular[1]] = "full 1" },
            CitationForm = { [_vernacular[0]] = "citation" },
            LiteralMeaning = RichTexts(_analysis, "literal meaning"),
            Note = RichTexts(_analysis, "note"),
            PublishIn = await api.GetPublications().ToListAsync(),
            ComplexFormTypes = await api.GetComplexFormTypes().Take(2).ToListAsync(),
            Components = [.. linked[..ListLength].Select(e => new ComplexFormComponent { Id = Guid.NewGuid(), ComplexFormEntryId = Id, ComponentEntryId = e.Guid })],
            Senses = [.. Enumerable.Range(0, ListLength).Select(CreateSense)],
            VariantOf = [.. linked[..2].Select(e => CreateLink(Id, e.Guid))],
            // not the ones above: that would be a loop
            Variants = [.. linked[ListLength..].Select(e => CreateLink(e.Guid, Id))],
        };
        AssertNothingIsEmpty(entry);
        return entry;

        Variant CreateLink(Guid variantId, Guid mainId) => new()
        {
            Id = Guid.NewGuid(),
            VariantEntryId = variantId,
            MainEntryId = mainId,
            Types = [.. variantTypes.Select(t => t.ToRef())],
            HideMinorEntry = true,
            Comment = RichTexts(_analysis, "comment"),
        };

        Sense CreateSense(int number) => new()
        {
            Id = Guid.NewGuid(),
            EntryId = Id,
            Gloss = { [_analysis[0]] = $"gloss {number}" },
            Definition = RichTexts(_analysis, "definition"),
            PartOfSpeech = partOfSpeech,
            PartOfSpeechId = partOfSpeech.Id,
            SemanticDomains = [.. domains],
            ExampleSentences = [.. Enumerable.Range(0, number == 0 ? ListLength : 1).Select(CreateExample)],
            Pictures = [.. Enumerable.Range(0, number == 0 ? ListLength : 1).Select(i => new Picture { Id = Guid.NewGuid(), MediaUri = picture, Caption = RichTexts(_vernacular, $"caption {i}") })],
        };

        ExampleSentence CreateExample(int number) => new()
        {
            Id = Guid.NewGuid(),
            Sentence = RichTexts(_vernacular, $"example {number}"),
            Reference = new RichString($"reference {number}", _analysis[0]),
            Translations = [.. InFlexOrder(2).Select((id, i) => new Translation { Id = id, Text = RichTexts(_analysis, $"translation {i}") })],
        };
    }

    // FLEx has no order for translations, and lists them by id when it opens a project
    private static IEnumerable<Guid> InFlexOrder(int count) => Enumerable.Range(0, count).Select(_ => Guid.NewGuid()).OrderBy(id => $"{id}", StringComparer.Ordinal);

    // The third writing system stays free, for a text to add
    private static RichMultiString RichTexts(string[] writingSystems, string text) => new()
    {
        [writingSystems[0]] = new RichString(text, writingSystems[0]),
        [writingSystems[1]] = new RichString($"{text} b", writingSystems[1]),
    };

    private static readonly HashSet<string> MayBeEmpty =
        ["DeletedAt", "Order", "HomographNumber", "MorphType", "ComplexForms", "SenseId", "MaybeId", "ComponentSenseId", "ComplexFormHeadword", "ComponentHeadword",
            "MainSenseId", "MainHeadword", "VariantHeadword",
            // Only merged words and meanings have them, and those that others were merged into
            nameof(IMergeable.Merged), nameof(IMergeable.FromMerged), nameof(IMergeable.MergedHere),
            // FieldWorks owns the tree of senses
            nameof(Sense.ParentSenseId),
            // FwLite has no screen that edits them yet. CustomFieldSyncTests judge their sync
            nameof(IHasCustomFields.CustomFields)];

    /// <summary>Makes a property that is new in FwLite fail here, until this entry has something in it too.</summary>
    private static void AssertNothingIsEmpty(Entry entry)
    {
        foreach (var item in Items(entry))
        {
            item.GetType().GetProperties().Where(p => p.CanWrite && !MayBeEmpty.Contains(p.Name))
                .Where(p => p.GetValue(item) is null or "" or ICollection { Count: 0 } or MultiString { Values.Count: 0 })
                .Select(p => $"{item.GetType().Name}.{p.Name}").Should().BeEmpty();
        }
    }

    private static IEnumerable<object> Items(Entry entry) =>
    [
        entry,
        .. entry.VariantOf,
        .. entry.Variants,
        .. entry.Senses,
        .. entry.Senses.SelectMany(s => s.Pictures),
        .. entry.Senses.SelectMany(s => s.ExampleSentences),
        .. entry.Senses.SelectMany(s => s.ExampleSentences).SelectMany(e => e.Translations),
    ];

    internal static IEnumerable<(object Item, PropertyInfo Property)> TextsOf(Entry entry) =>
        Items(entry).SelectMany(i => i.GetType().GetProperties().Where(p => p.CanWrite).Select(p => (i, p)));

    /// <summary>In every text, changes one writing system and adds others.</summary>
    public void EditTexts(Entry entry)
    {
        foreach (var (item, property) in TextsOf(entry))
        {
            switch (property.GetValue(item))
            {
                case MultiString text:
                    var list = ListOf(text.Values.Keys.First());
                    text[list[0]] = "edited";
                    foreach (var ws in list[1..]) text[ws] = "added";
                    break;
                case RichMultiString text:
                    list = ListOf(text.Keys.First());
                    text[list[0]] = new RichString("edited", list[0]);
                    text[list[2]] = new RichString("added", list[2]);
                    break;
                case RichString: property.SetValue(item, new RichString("edited", _analysis[1])); break;
            }
        }
    }

    /// <summary>Clears every text, except the main form of the entry.</summary>
    public void ClearTexts(Entry entry)
    {
        foreach (var (item, property) in TextsOf(entry))
        {
            switch (property.GetValue(item))
            {
                case MultiString text when property.Name == nameof(Entry.LexemeForm): text.Values.Remove(_vernacular[1]); break;
                case MultiString text: text.Values.Clear(); break;
                case RichMultiString text: text.Clear(); break;
                case RichString: property.SetValue(item, null); break;
            }
        }
    }

    /// <summary>Makes every text bold that can be, without changing a word.</summary>
    public static void FormatTexts(Entry entry)
    {
        foreach (var (item, property) in TextsOf(entry))
        {
            switch (property.GetValue(item))
            {
                case RichMultiString text:
                    foreach (var ws in text.Keys.ToArray()) text[ws] = Bold(text[ws]);
                    break;
                case RichString text: property.SetValue(item, Bold(text)); break;
            }
        }

        static RichString Bold(RichString text) => new([.. text.Spans.Select(s => s with { Bold = RichTextToggle.On })]);
    }

    /// <summary>The same in FLEx: changes one writing system of every text that FwLite supports, and adds another.</summary>
    public void EditTexts(ProjectEditor flex) => ForEachText(flex, (writingSystems, _, set, _) =>
    {
        set(writingSystems[0], flex.Text("edited", writingSystems[0]));
        set(writingSystems[2], flex.Text("added", writingSystems[2]));
    }, "edited");

    public void ClearTexts(ProjectEditor flex) => ForEachText(flex, (writingSystems, _, set, property) =>
    {
        if (property != "Form") set(writingSystems[0], null);
        set(writingSystems[1], null);
    }, null);

    public void FormatTexts(ProjectEditor flex) => ForEachText(flex, (writingSystems, get, set, property) =>
    {
        if (property is "Form" or "CitationForm" or "Gloss") return; // Can't be formatted
        set(writingSystems[0], Bold(get(writingSystems[0])));
    }, null);

    private static ITsString Bold(ITsString text)
    {
        var builder = text.GetBldr();
        builder.SetIntPropValues(0, builder.Length, (int)FwTextPropType.ktptBold, (int)FwTextPropVar.ktpvEnum, (int)FwTextToggleVal.kttvForceOn);
        return builder.GetString();
    }

    private void ForEachText(ProjectEditor flex, Action<string[], Func<string, ITsString>, Action<string, ITsString?>, string> edit, string? reference)
    {
        var entry = flex.Get<ILexEntry>($"{Id}");
        foreach (var obj in entry.AllOwnedObjects.Prepend(entry).Concat(entry.VariantFormEntryBackRefs))
        {
            var className = obj is ILexEntryRef { RefType: LexEntryRefTags.krtVariant } ? RawObject.VariantClass : obj.ClassName;
            foreach (var name in FwLiteSupport.SupportedSubjects.Select(s => s.Split('.')).Where(s => s[0] == className && !s[1].StartsWith('(')).Select(s => s[1]))
            {
                var property = flex.Property(obj, name);
                if (flex.TypeOf(property) == CellarPropertyType.String)
                    flex.Data.SetString(obj.Hvo, property, reference is null ? null : flex.Text(reference, _analysis[1]));
                else if (flex.TypeOf(property) is CellarPropertyType.MultiString or CellarPropertyType.MultiUnicode)
                {
                    var hasVernacular = flex.Data.get_MultiStringAlt(obj.Hvo, property, flex.Ws(_vernacular[0])).Length > 0;
                    edit(hasVernacular ? _vernacular : _analysis,
                        ws => flex.Data.get_MultiStringAlt(obj.Hvo, property, flex.Ws(ws)), (ws, text) => flex.Data.SetMultiStringAlt(obj.Hvo, property, flex.Ws(ws), text), name);
                }
            }
        }
    }

    private string[] ListOf(WritingSystemId ws) => _vernacular.Contains(ws.Code) ? _vernacular : _analysis;
}
