using SIL.LCModel;
using SyncChecks.Projects;
using SyncChecks.RawFwData;
using Xunit.Abstractions;

namespace SyncChecks.Footprint;

public class PartOfSpeechTests(ITestOutputHelper output) : FootprintTests(output)
{
    /// <summary>Nothing else changes, so it also shows whether sync counts it.</summary>
    [Fact]
    public Task PartOfSpeechOfTheOnlySense_EditedInFwLite() => Check(SyncedProject.Sena3, files =>
    {
        var (_, sense, info) = SenseWithPartOfSpeechOfItsOwn(files);
        var other = OtherPartOfSpeech(files, info.References("PartOfSpeech"));
        return new()
        {
            InFwLite = api => api.SetSensePartOfSpeech(sense.Guid, other.Guid),
            Edited = new(sense.Id, "Sense.PartOfSpeechId", other.Id),
            Expected = [new(info.Id, "MoStemMsa.PartOfSpeech", other.Id), new(sense.Id, "LexSense.(part of speech)", other.Id)],
        };
    });

    [Fact]
    public Task PartOfSpeechOfOneOfTwoSensesThatShareIt_EditedInFwLite() => Check(SyncedProject.Sena3, files =>
    {
        var entry = files.PlainEntries().First(e => files.Senses(e) is [var a, var b]
            && files.Reference(a, "MorphoSyntaxAnalysis") is { Class: "MoStemMsa" } shared && shared.Has("PartOfSpeech") && files.Reference(b, "MorphoSyntaxAnalysis") == shared);
        var sense = files.Senses(entry)[0];
        var other = OtherPartOfSpeech(files, files.Reference(sense, "MorphoSyntaxAnalysis")!.References("PartOfSpeech"));
        return new()
        {
            InFwLite = api => api.SetSensePartOfSpeech(sense.Guid, other.Guid),
            Edited = new(sense.Id, "Sense.PartOfSpeechId", other.Id),
            Expected =
            [
                new("new MoStemMsa", "MoStemMsa.(created)", entry.Id),
                new("new MoStemMsa", "MoStemMsa.PartOfSpeech", other.Id),
                new(entry.Id, "LexEntry.MorphoSyntaxAnalyses", $"{string.Join(' ', entry.References("MorphoSyntaxAnalyses"))} new MoStemMsa"),
                new(sense.Id, "LexSense.MorphoSyntaxAnalysis", "new MoStemMsa"),
                new(sense.Id, "LexSense.(part of speech)", other.Id),
                // The words in texts that are analysed as this sense, as in FLEx
                .. files.All("WfiMorphBundle").Where(b => files.Reference(b, "Sense") == sense).Select(b => new ObjectChange(b.Id, "WfiMorphBundle.Msa", "new MoStemMsa")),
            ],
        };
    });

    [Fact]
    public Task PartOfSpeech_ClearedInFwLite() => Check(SyncedProject.Sena3, files =>
    {
        var (_, sense, info) = SenseWithPartOfSpeechOfItsOwn(files);
        return new()
        {
            InFwLite = api => api.SetSensePartOfSpeech(sense.Guid, null),
            Edited = new(sense.Id, "Sense.PartOfSpeechId", ""),
            Expected = [new(info.Id, "MoStemMsa.PartOfSpeech", ""), new(sense.Id, "LexSense.(part of speech)", "")],
        };
    });

    /// <summary>FwLite knows only one of the two parts of speech of a derivational affix.</summary>
    [Fact]
    public Task PartOfSpeechOfADerivationalAffix_EditedInFwLite() => Check(SyncedProject.Sena3, files =>
    {
        var info = files.All("MoDerivAffMsa").First(i => files.All("LexSense").Count(s => s.References("MorphoSyntaxAnalysis").Contains(i.Id)) == 1);
        var sense = files.All("LexSense").Single(s => s.References("MorphoSyntaxAnalysis").Contains(info.Id));
        var other = OtherPartOfSpeech(files, info.References("FromPartOfSpeech"));
        return new()
        {
            InFwLite = api => api.SetSensePartOfSpeech(sense.Guid, other.Guid),
            Edited = new(sense.Id, "Sense.PartOfSpeechId", other.Id),
            Expected = [new(info.Id, "MoDerivAffMsa.FromPartOfSpeech", other.Id), new(sense.Id, "LexSense.(part of speech)", other.Id)],
        };
    });

    [Fact]
    public Task Name_EditedInFlex() => Check(SyncedProject.Untidy, files =>
    {
        var id = files.All("PartOfSpeech").First().Id;
        return new()
        {
            InFlex = flex => flex.Set(flex.Get<IPartOfSpeech>(id), "Name", ("en", "edited")),
            Edited = new(id, "PartOfSpeech.Name[en]", "edited"),
            Expected = [new(id, "PartOfSpeech.Name[en]", "edited")],
            StoredChanges = new Dictionary<string, int> { ["jsonPatch:PartOfSpeech"] = 1 },
        };
    });

    /// <summary>FwLite doesn't have abbreviations yet (#3091), so this one has to survive a sync that writes to the same object.</summary>
    [Fact]
    public Task Abbreviation_EditedInFlexWhileNameEditedInFwLite() => Check(SyncedProject.Untidy, files =>
    {
        var id = files.All("PartOfSpeech").First().Id;
        return new()
        {
            InFwLite = async api =>
            {
                var before = (await api.GetPartOfSpeech(Guid.Parse(id)))!;
                var after = before.Copy();
                after.Name["en"] = "edited";
                await api.UpdatePartOfSpeech(before, after);
            },
            InFlex = flex => flex.Set(flex.Get<IPartOfSpeech>(id), "Abbreviation", ("en", "edited")),
            Edited = new(id, "PartOfSpeech.Name[en]", "edited"),
            Expected = [new(id, "PartOfSpeech.Name[en]", "edited")],
        };
    });

    /// <summary>FLEx deletes nested parts of speech along with it, but FwLite shows them side by side, so they have to stay (#3145).</summary>
    [Fact]
    public Task PartOfSpeechWithNestedOnes_DeletedInFwLite() => Check(SyncedProject.Sena3, files =>
    {
        var deleted = files.All("PartOfSpeech").First(p => p.References("SubPossibilities").Length > 0 && files.Objects[p.OwnerId!].Class == "CmPossibilityList");
        var list = files.Objects[deleted.OwnerId!];
        var nested = files.Owned(deleted, "SubPossibilities");
        var siblings = list.References("Possibilities").SelectMany(id => id == deleted.Id ? nested.Select(n => n.Id) : [id]);
        return new()
        {
            InFwLite = api => api.DeletePartOfSpeech(deleted.Guid),
            Edited = new(deleted.Id, "PartOfSpeech.(deleted)", ""),
            Expected =
            [
                new(list.Id, "CmPossibilityList.Possibilities", string.Join(' ', siblings)),
                .. nested.Select(n => new ObjectChange(n.Id, "PartOfSpeech.(owner)", list.Id)),
                .. files.WithOwned(deleted with { OwnedObjects = deleted.OwnedObjects.Where(o => o.Key != "SubPossibilities").ToDictionary() })
                    .Select(o => new ObjectChange(o.Id, $"{o.Class}.(deleted)", o.OwnerId!)),
            ],
            // FLEx also clears it wherever it was used, in the lexicon and in analyzed texts
            ControlInFlex = flex =>
            {
                var partOfSpeech = flex.Get<IPartOfSpeech>(deleted.Id);
                var index = partOfSpeech.IndexInOwner;
                foreach (var child in partOfSpeech.SubPossibilitiesOS.ToArray()) ((ICmPossibilityList)partOfSpeech.Owner).PossibilitiesOS.Insert(index++, child);
                partOfSpeech.Delete();
            },
        };
    });

    private static (RawObject Entry, RawObject Sense, RawObject GrammaticalInfo) SenseWithPartOfSpeechOfItsOwn(RawProject files)
    {
        var entry = files.PlainEntries().First(e => files.Senses(e) is [var only]
            && files.Reference(only, "MorphoSyntaxAnalysis") is { Class: "MoStemMsa" } info && info.Has("PartOfSpeech"));
        var sense = files.Senses(entry)[0];
        return (entry, sense, files.Reference(sense, "MorphoSyntaxAnalysis")!);
    }

    private static RawObject OtherPartOfSpeech(RawProject files, string[] current) => files.All("PartOfSpeech").First(p => !current.Contains(p.Id));
}
