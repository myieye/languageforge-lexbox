using System.Reflection;
using System.Text.Json;
using LcmCrdt.Changes;
using LcmCrdt.Changes.Entries;
using Microsoft.EntityFrameworkCore;
using SIL.Harmony.Changes;
using SIL.Harmony.Db;

namespace LcmCrdt.Tests.Changes;

/// <summary>
/// A sense, an entry or a change that only refers to a list item may hold its short texts, never its long ones:
/// they would be stored again for every referrer, and again for every snapshot of it.
/// </summary>
public class ListItemCopiesTests(MiniLcmApiFixture fixture) : IClassFixture<MiniLcmApiFixture>
{
    // enough to show, sort and filter by. Any other text counts as long.
    private static readonly string[] ShortTexts =
    [
        nameof(SemanticDomain.Name),
        nameof(SemanticDomain.Abbreviation),
        nameof(SemanticDomain.Code),
        nameof(SemanticDomain.OcmCodes),
        nameof(SemanticDomain.LouwNidaCodes),
    ];

    private readonly Entry _entry = new() { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "entry" } };
    private readonly Entry _variantEntry = new() { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "variant" } };
    private readonly Sense _sense = new() { Id = Guid.NewGuid(), Gloss = { ["en"] = "sense" } };

    private static readonly Type[] ListItems =
        [..typeof(IPossibility).Assembly.GetTypes().Where(t => t.IsClass && t.IsAssignableTo(typeof(IPossibility)))];

    public static IEnumerable<object[]> ListItemTypes() => ListItems.Select(type => new object[] { type });

    /// <summary>Everything a user or a sync can do that makes an entry or a sense refer to the item</summary>
    private IChange[] ChangesThatRefer(IPossibility item)
    {
        return item switch
        {
            SemanticDomain domain =>
            [
                new CreateSenseChange(new Sense { Id = Guid.NewGuid(), SemanticDomains = [domain] }, _entry.Id),
                new AddSemanticDomainChange(domain, _sense.Id),
                new ReplaceSemanticDomainChange(domain.Id, domain, _sense.Id),
            ],
            PartOfSpeech partOfSpeech =>
            [
                new CreateSenseChange(new Sense { Id = Guid.NewGuid(), PartOfSpeech = partOfSpeech, PartOfSpeechId = partOfSpeech.Id }, _entry.Id),
                new SetPartOfSpeechChange(_sense.Id, partOfSpeech.Id),
            ],
            Publication publication =>
            [
                new AddPublicationChange(_entry.Id, publication),
                new ReplacePublicationChange(_entry.Id, publication, publication.Id),
            ],
            ComplexFormType complexFormType => [new AddComplexFormTypeChange(_entry.Id, complexFormType)],
            // the entries hold neither, they get their variants when they are read. The link has the ids of its types
            VariantType variantType => ChangesThatRefer(variantType),
            // an entry holds only the kind, which is an enum
            MorphType morphType => [new CreateEntryChange(new Entry { Id = Guid.NewGuid(), MorphType = morphType.Kind })],
            _ => throw new NotImplementedException($"List here how entries and senses refer to a {item.GetType().Name}"),
        };
    }

    private IChange[] ChangesThatRefer(VariantType variantType)
    {
        var link = new Variant { Id = Guid.NewGuid(), VariantEntryId = _variantEntry.Id, MainEntryId = _entry.Id };
        return
        [
            new AddVariantChange(link),
            new AddVariantTypeChange(link.Id, variantType.Id),
            new AddVariantChange(new Variant
            {
                Id = Guid.NewGuid(), VariantEntryId = _variantEntry.Id, MainEntryId = _entry.Id, MainSenseId = _sense.Id, Types = [variantType.ToRef()],
            }),
        ];
    }

    private static IChange CreateChange(IPossibility item)
    {
        return item switch
        {
            SemanticDomain domain => new CreateSemanticDomainChange(domain),
            PartOfSpeech partOfSpeech => new CreatePartOfSpeechChange(partOfSpeech.Id, partOfSpeech.Name),
            Publication publication => new CreatePublicationChange(publication.Id, publication.Name),
            ComplexFormType complexFormType => new CreateComplexFormType(complexFormType.Id, complexFormType.Name),
            VariantType variantType => new CreateVariantTypeChange(variantType.Id, variantType.Name),
            MorphType morphType => new CreateMorphTypeChange(morphType),
            _ => throw new NotImplementedException($"List here how a {item.GetType().Name} is created"),
        };
    }

    [Theory]
    [MemberData(nameof(ListItemTypes))]
    public async Task LongTextsStayOffReferrers(Type type)
    {
        var item = CreateItemWithTexts(type);
        await AddChanges([new CreateEntryChange(_entry), new CreateSenseChange(_sense, _entry.Id), new CreateEntryChange(_variantEntry)]);
        // the project already has every morph type
        if (item is not MorphType)
        {
            await AddChanges([CreateChange(item)]);
            // a text that doesn't arrive in the project can't show up on a referrer either
            var stored = await fixture.DataModel.GetLatestSnapshotByObjectId(item.Id);
            stored.Entity.DbObject.Should().BeEquivalentTo((object)item, options => options.PreferringRuntimeMemberTypes());
        }
        var changes = ChangesThatRefer(item);
        foreach (var change in changes) await AddChanges([change]);

        var written = changes.Select(c => JsonSerializer.Serialize(c, fixture.HarmonyConfig.JsonSerializerOptions)).ToList();
        var referrers = changes.Select(c => c.EntityId).ToHashSet();
        await using var dbContext = await fixture.GetService<IDbContextFactory<LcmCrdtDbContext>>().CreateDbContextAsync();
        var snapshots = await ((ICrdtDbContext)dbContext).Snapshots.Where(s => referrers.Contains(s.EntityId)).ToArrayAsync();
        snapshots.Should().HaveCountGreaterThanOrEqualTo(changes.Length);
        written.AddRange(snapshots.Select(s => JsonSerializer.Serialize(s.Entity.DbObject, s.Entity.DbObject.GetType(), fixture.HarmonyConfig.JsonSerializerOptions)));
        written.AddRange(await dbContext.Senses.Where(s => referrers.Contains(s.Id)).Select(s => JsonSerializer.Serialize(s, (JsonSerializerOptions?)null)).ToArrayAsync());

        // proves that the item was referred to at all
        if (item is not MorphType) written.Should().Contain(json => json.Contains(item.Id.ToString()));
        written.Should().AllSatisfy(json => json.Should().NotContain(LongTextMarker));
    }

    [Fact]
    public void EveryChangeThatHoldsAListItemIsCovered()
    {
        var holdingAnItem = LcmCrdtKernel.AllChangeTypes().Where(t => t.GetProperties().Any(p => HoldsListItem(p.PropertyType)));

        var covered = ListItems.SelectMany(type => ChangesThatRefer(CreateItemWithTexts(type))).Select(c => c.GetType());

        covered.Should().Contain(holdingAnItem);
    }

    [Fact]
    public async Task AChangeFromAnOlderAppReplaysUnchanged()
    {
        // every client has to derive the same sense from it, and older ones keep the description
        var domain = new SemanticDomain { Id = Guid.NewGuid(), Name = { ["en"] = "Sky" }, Code = "1.1" };
        var json = $$$"""
            {
              "$type": "AddSemanticDomainChange",
              "SemanticDomain": {
                "Id": "{{{domain.Id}}}",
                "Name": { "en": "Sky" },
                "Abbreviation": { "en": "1.1" },
                "Code": "1.1",
                "Description": { "en": { "Spans": [{ "Text": "about the sky", "Ws": "en" }] } },
                "OcmCodes": null,
                "LouwNidaCodes": null,
                "DeletedAt": null,
                "Predefined": true
              },
              "EntityId": "{{{_sense.Id}}}"
            }
            """;
        var change = JsonSerializer.Deserialize<IChange>(json, fixture.HarmonyConfig.JsonSerializerOptions)!;
        JsonSerializer.Serialize(change, fixture.HarmonyConfig.JsonSerializerOptions).Should().Contain("about the sky");
        await AddChanges([new CreateEntryChange(_entry), new CreateSenseChange(_sense, _entry.Id), new CreateSemanticDomainChange(domain), change]);

        await AssertDescription();
        await fixture.DataModel.RegenerateSnapshots();
        await AssertDescription();

        async Task AssertDescription()
        {
            var sense = await fixture.Api.GetSense(_entry.Id, _sense.Id);
            sense!.SemanticDomains.Should().ContainSingle().Which.Description["en"].GetPlainText().Should().Be("about the sky");
        }
    }

    private async Task AddChanges(IEnumerable<IChange> changes)
    {
        await fixture.DataModel.AddChanges(Guid.NewGuid(), changes);
    }

    private const string LongTextMarker = "long text that belongs to the list item only";

    /// <summary>Fills every text, so a new property on any list item is covered without touching this test</summary>
    private static IPossibility CreateItemWithTexts(Type type)
    {
        var item = (IPossibility)Activator.CreateInstance(type)!;
        type.GetProperty(nameof(IPossibility.Id))!.SetValue(item, Guid.NewGuid());
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.CanWrite))
        {
            var text = ShortTexts.Contains(property.Name) ? "short" : LongTextMarker;
            if (property.PropertyType == typeof(string)) property.SetValue(item, text);
            else if (property.PropertyType == typeof(MultiString)) property.SetValue(item, new MultiString { ["en"] = text });
            else if (property.PropertyType == typeof(RichMultiString)) property.SetValue(item, new RichMultiString { ["en"] = new RichString(text, "en") });
            else if (!HoldsNoText(property.PropertyType))
                throw new NotImplementedException($"Fill {type.Name}.{property.Name} here, it may hold a long text");
        }
        return item;
    }

    private static bool HoldsNoText(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        return type.IsPrimitive || type.IsEnum || type == typeof(Guid) || type == typeof(DateTimeOffset);
    }

    /// <summary>Also finds one inside something else, e.g. in the senses of an entry</summary>
    private static bool HoldsListItem(Type type)
    {
        return Search(type, []);

        static bool Search(Type type, HashSet<Type> seen)
        {
            if (type.IsAssignableTo(typeof(IPossibility))) return true;
            if (!seen.Add(type)) return false;
            if (type.IsArray) return Search(type.GetElementType()!, seen);
            // a json patch only names the type it changes, it doesn't hold one
            if (type.IsAssignableTo(typeof(SystemTextJsonPatch.IJsonPatchDocument))) return false;
            if (type.IsGenericType && type.GetGenericArguments().Any(argument => Search(argument, seen))) return true;
            return type.Assembly == typeof(IPossibility).Assembly && type.GetProperties().Any(p => Search(p.PropertyType, seen));
        }
    }
}
