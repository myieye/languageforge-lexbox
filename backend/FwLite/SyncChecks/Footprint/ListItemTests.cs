using MiniLcm.Models;
using SIL.LCModel;
using SyncChecks.Projects;
using SyncChecks.RawFwData;
using Xunit.Abstractions;

namespace SyncChecks.Footprint;

/// <summary>Parts of speech, semantic domains and complex form types, all in one sync. <see cref="ListTests"/> has the publications.</summary>
public class ListItemTests(ITestOutputHelper output) : FootprintTests(output)
{
    private const string PartOfSpeechClass = "PartOfSpeech", DomainClass = "CmSemanticDomain", TypeClass = "LexEntryType";

    [Fact]
    public Task Created_InFwLite() => Check(SyncedProject.Untidy, files =>
    {
        var (partOfSpeech, domain, type) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        return new()
        {
            ChosenIds = [partOfSpeech, domain, type],
            InFwLite = async api =>
            {
                await api.CreatePartOfSpeech(new() { Id = partOfSpeech, Name = { ["en"] = "new part of speech", ["fr"] = "nouvelle" } });
                await api.CreateSemanticDomain(new()
                {
                    Id = domain,
                    Code = "99.1",
                    Name = { ["en"] = "new domain", ["fr"] = "nouveau" },
                    Abbreviation = { ["en"] = "99.1" },
                    Description = { ["en"] = new RichString("described", "en") },
                    OcmCodes = "772",
                    LouwNidaCodes = "1A",
                });
                await api.CreateComplexFormType(new() { Id = type, Name = new() { ["en"] = "new type", ["fr"] = "nouveau type" } });
            },
            Edited = new($"{domain}", "SemanticDomain.(created)", ""),
            Expected =
            [
                .. Added(PartOfSpeechClass, partOfSpeech, "new part of speech", "nouvelle"),
                // FLEx shows a part of speech by its abbreviation, which FwLite doesn't have
                new($"{partOfSpeech}", $"{PartOfSpeechClass}.Abbreviation[en]", "new part of speech"),
                new($"{partOfSpeech}", $"{PartOfSpeechClass}.Abbreviation[fr]", "nouvelle"),
                .. Added(DomainClass, domain, "new domain", "nouveau"),
                new($"{domain}", $"{DomainClass}.Abbreviation[en]", "99.1"),
                new($"{domain}", $"{DomainClass}.Description[en]", "described"),
                new($"{domain}", $"{DomainClass}.OcmCodes", "772"),
                new($"{domain}", $"{DomainClass}.LouwNidaCodes", "1A"),
                .. Added(TypeClass, type, "new type", "nouveau type"),
            ],
        };

        ObjectChange[] Added(string className, Guid id, string name, string otherName)
        {
            var list = files.Objects[Item(files, className).OwnerId!];
            return
            [
                new(list.Id, $"{list.Class}.Possibilities", $"{string.Join(' ', list.References("Possibilities"))} {id}"),
                new($"{id}", $"{className}.(created)", list.Id),
                new($"{id}", $"{className}.Name[en]", name),
                new($"{id}", $"{className}.Name[fr]", otherName),
            ];
        }
    });

    [Fact]
    public Task Created_InFlex() => Check(SyncedProject.Untidy, files => new()
    {
        InFlex = flex =>
        {
            var partOfSpeech = flex.Create<IPartOfSpeech>(ListOf(PartOfSpeechClass), "Possibilities");
            flex.Set(partOfSpeech, "Name", ("en", "new part of speech"), ("fr", "nouvelle"));
            var domain = flex.Create<ICmSemanticDomain>(ListOf(DomainClass), "Possibilities");
            flex.Set(domain, "Name", ("en", "new domain"), ("fr", "nouveau"));
            flex.Set(domain, "Abbreviation", ("en", "99.1"));
            flex.Set(domain, "Description", ("en", "described"));
            (domain.OcmCodes, domain.LouwNidaCodes) = ("772", "1A");
            var type = flex.Create<ILexEntryType>(ListOf(TypeClass), "Possibilities");
            flex.Set(type, "Name", ("en", "new type"), ("fr", "nouveau type"));

            ICmPossibilityList ListOf(string className) => flex.Get<ICmPossibilityList>(Item(files, className).OwnerId!);
        },
        Edited = new("new CmSemanticDomain", $"{DomainClass}.Name[en]", "new domain"),
        Expected =
        [
            new("new PartOfSpeech", "PartOfSpeech.(created)", ""),
            new("new PartOfSpeech", "PartOfSpeech.Name[en]", "new part of speech"),
            new("new PartOfSpeech", "PartOfSpeech.Name[fr]", "nouvelle"),
            new("new SemanticDomain", "SemanticDomain.(created)", ""),
            new("new SemanticDomain", "SemanticDomain.Name[en]", "new domain"),
            new("new SemanticDomain", "SemanticDomain.Name[fr]", "nouveau"),
            new("new SemanticDomain", "SemanticDomain.Abbreviation[en]", "99.1"),
            new("new SemanticDomain", "SemanticDomain.Description[en]", "described"),
            new("new SemanticDomain", "SemanticDomain.Code", "99.1"),
            new("new SemanticDomain", "SemanticDomain.OcmCodes", "772"),
            new("new SemanticDomain", "SemanticDomain.LouwNidaCodes", "1A"),
            new("new ComplexFormType", "ComplexFormType.(created)", ""),
            new("new ComplexFormType", "ComplexFormType.Name[en]", "new type"),
            new("new ComplexFormType", "ComplexFormType.Name[fr]", "nouveau type"),
        ],
        StoredChanges = new Dictionary<string, int> { ["CreatePartOfSpeechChange"] = 1, ["CreateSemanticDomainChange"] = 1, ["CreateComplexFormType"] = 1 },
    });

    [Fact]
    public Task Edited_InFwLite() => Check(SyncedProject.Untidy, files =>
    {
        var (partOfSpeech, domain, type) = (Item(files, PartOfSpeechClass), Item(files, DomainClass), Item(files, TypeClass));
        return new()
        {
            InFwLite = async api =>
            {
                var oldPartOfSpeech = (await api.GetPartOfSpeech(partOfSpeech.Guid))!;
                var newPartOfSpeech = oldPartOfSpeech.Copy();
                newPartOfSpeech.Name["en"] = "edited";
                await api.UpdatePartOfSpeech(oldPartOfSpeech, newPartOfSpeech);
                var oldDomain = (await api.GetSemanticDomain(domain.Guid))!;
                var newDomain = oldDomain.Copy();
                newDomain.Name["en"] = "edited";
                newDomain.Description["en"] = new RichString("edited", "en");
                (newDomain.OcmCodes, newDomain.LouwNidaCodes) = ("772", "1A");
                await api.UpdateSemanticDomain(oldDomain, newDomain);
                var oldType = (await api.GetComplexFormType(type.Guid))!;
                var newType = oldType.Copy();
                newType.Name["en"] = "edited";
                await api.UpdateComplexFormType(oldType, newType);
            },
            Edited = new(domain.Id, "SemanticDomain.Name[en]", "edited"),
            Expected =
            [
                new(partOfSpeech.Id, $"{PartOfSpeechClass}.Name[en]", "edited"),
                new(domain.Id, $"{DomainClass}.Name[en]", "edited"),
                new(domain.Id, $"{DomainClass}.Description[en]", "edited"),
                new(domain.Id, $"{DomainClass}.OcmCodes", "772"),
                new(domain.Id, $"{DomainClass}.LouwNidaCodes", "1A"),
                new(type.Id, $"{TypeClass}.Name[en]", "edited"),
            ],
        };
    });

    [Fact]
    public Task Edited_InFlex() => Check(SyncedProject.Untidy, files =>
    {
        var (partOfSpeech, domain, type) = (Item(files, PartOfSpeechClass).Id, Item(files, DomainClass).Id, Item(files, TypeClass).Id);
        return new()
        {
            InFlex = flex =>
            {
                flex.Set(flex.Get<IPartOfSpeech>(partOfSpeech), "Name", ("en", "edited"));
                var edited = flex.Get<ICmSemanticDomain>(domain);
                flex.Set(edited, "Name", ("en", "edited"));
                flex.Set(edited, "Description", ("en", "edited"));
                (edited.OcmCodes, edited.LouwNidaCodes) = ("772", "1A");
                flex.Set(flex.Get<ILexEntryType>(type), "Name", ("en", "edited"));
            },
            Edited = new(domain, $"{DomainClass}.Name[en]", "edited"),
            Expected =
            [
                new(partOfSpeech, "PartOfSpeech.Name[en]", "edited"),
                new(domain, "SemanticDomain.Name[en]", "edited"),
                new(domain, "SemanticDomain.Description[en]", "edited"),
                new(domain, "SemanticDomain.OcmCodes", "772"),
                new(domain, "SemanticDomain.LouwNidaCodes", "1A"),
                new(type, "ComplexFormType.Name[en]", "edited"),
            ],
            StoredChanges = new Dictionary<string, int> { ["jsonPatch:PartOfSpeech"] = 1, ["jsonPatch:SemanticDomain"] = 1, ["jsonPatch:ComplexFormType"] = 1 },
        };
    });

    /// <summary>One at the top of its list that nothing uses, so that no copy of it has to change too.</summary>
    private static RawObject Item(RawProject files, string className)
    {
        var used = files.All("LexSense").Concat(files.All("LexEntryRef")).Concat(files.Objects.Values.Where(o => o.Class.EndsWith("Msa")))
            .SelectMany(o => o.References("SemanticDomains").Concat(o.References("ComplexEntryTypes")).Concat(o.References("PartOfSpeech"))).ToHashSet();
        // Types of variants have the same class
        return files.All(className).First(i => !used.Contains(i.Id) && i.Text("Name", "en") != "" && files.Objects[i.OwnerId!] is { Class: "CmPossibilityList" } list
            && (className != TypeClass || files.Objects[list.OwnerId!].OwnedObjects.GetValueOrDefault("ComplexEntryTypes", []).Contains(list.Id)));
    }
}
