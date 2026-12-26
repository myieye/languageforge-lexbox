using MiniLcm;
using SIL.LCModel;
using SyncChecks.GeneratedProjects;
using SyncChecks.Projects;
using SyncChecks.RawFwData;
using Xunit.Abstractions;

namespace SyncChecks.Footprint;

/// <summary>
/// Someone replaces an item of a list wherever it is used and then deletes it, all in FwLite and before the next sync.
/// Sync deletes the item in FLEx before it reads the entries, and FLEx clears every reference to it.
/// The replacement must not be lost to that.
/// </summary>
public class ReplacedListItemTests(ITestOutputHelper output) : FootprintTests(output)
{
    [Fact]
    public Task PartOfSpeech() => Check(SyncedProject.Untidy, files =>
    {
        var sense = files.Senses(files.Entry("nameless part of speech"))[0];
        var info = files.Reference(sense, "MorphoSyntaxAnalysis")!;
        var old = files.Reference(info, "PartOfSpeech")!;
        var replacement = files.All("PartOfSpeech").First(p => p.Id != old.Id);
        return new()
        {
            InFwLite = async api =>
            {
                await api.SetSensePartOfSpeech(sense.Guid, replacement.Guid);
                await api.DeletePartOfSpeech(old.Guid);
            },
            Edited = new(sense.Id, "Sense.PartOfSpeechId", replacement.Id),
            Expected =
            [
                new(info.Id, "MoStemMsa.PartOfSpeech", replacement.Id),
                new(sense.Id, "LexSense.(part of speech)", replacement.Id),
                .. Deleted(files, old),
            ],
        };
    });

    [Fact]
    public Task SemanticDomain() => Check(SyncedProject.Untidy, files =>
    {
        var domains = files.All("CmSemanticDomain").Where(d => !d.OwnedObjects.ContainsKey("SubPossibilities")).Take(2).ToArray();
        var (old, replacement) = (domains[0], domains[1]);
        var sense = files.Senses(files.Entry("translations"))[0];
        return new()
        {
            FirstInFlex = flex => flex.Get<ILexSense>(sense.Id).SemanticDomainsRC.Add(flex.Get<ICmSemanticDomain>(old.Id)),
            InFwLite = async api =>
            {
                await api.AddSemanticDomainToSense(sense.Guid, (await api.GetSemanticDomain(replacement.Guid))!);
                await api.RemoveSemanticDomainFromSense(sense.Guid, old.Guid);
                await api.DeleteSemanticDomain(old.Guid);
            },
            Edited = new(sense.Id, "Sense.SemanticDomains", replacement.Id),
            Expected = [new(sense.Id, "LexSense.SemanticDomains", replacement.Id), .. Deleted(files, old)],
            // Other domains refer to it too
            ControlInFlex = Delete(old),
        };
    });

    /// <summary>FLEx stores where an entry is not published, so for FLEx the replacement is a removal.</summary>
    [Fact]
    public Task Publication() => Check(SyncedProject.Untidy, files =>
    {
        var entry = files.Entry("in no publication");
        var excluded = entry.References("DoNotPublishIn");
        var (old, replacement) = (files.Objects[excluded[0]], excluded[1]);
        return new()
        {
            FirstInFlex = flex => flex.Get<ILexEntry>(entry.Id).DoNotPublishInRC.Remove(flex.Get<ICmPossibility>(old.Id)),
            InFwLite = async api =>
            {
                await api.AddPublication(entry.Guid, Guid.Parse(replacement));
                await api.RemovePublication(entry.Guid, old.Guid);
                await api.DeletePublication(old.Guid);
            },
            Edited = new(entry.Id, "Entry.PublishIn", replacement),
            Expected = [new(entry.Id, "LexEntry.DoNotPublishIn", string.Join(' ', excluded[2..])), .. Deleted(files, old)],
            // Other entries refer to it too
            ControlInFlex = Delete(old),
        };
    });

    [Fact]
    public Task ComplexFormType() => Check(SyncedProject.Untidy, files =>
    {
        var entry = files.Entry("no components");
        var reference = files.Owned(entry, "EntryRefs")[0];
        var old = files.Reference(reference, "ComplexEntryTypes")!;
        var replacement = files.All("LexEntryType").First(t => t.Id != old.Id && t.OwnerId == old.OwnerId);
        return new()
        {
            InFwLite = async api =>
            {
                await api.AddComplexFormType(entry.Guid, replacement.Guid);
                await api.RemoveComplexFormType(entry.Guid, old.Guid);
                await api.DeleteComplexFormType(old.Guid);
            },
            Edited = new(entry.Id, "Entry.ComplexFormTypes", replacement.Id),
            Expected = [new(reference.Id, "LexEntryRef.ComplexEntryTypes", replacement.Id), .. Deleted(files, old)],
        };
    });

    private static Action<ProjectEditor> Delete(RawObject item) => flex => flex.Get<ICmPossibility>(item.Id).Delete();

    private static IEnumerable<ObjectChange> Deleted(RawProject files, RawObject item)
    {
        var owner = files.Objects[item.OwnerId!];
        var list = owner.OwnedObjects.Single(o => o.Value.Contains(item.Id));
        return files.WithOwned(item).Select(o => new ObjectChange(o.Id, $"{o.Class}.(deleted)", o.OwnerId!))
            .Append(new(owner.Id, $"{owner.Class}.{list.Key}", string.Join(' ', list.Value.Where(id => id != item.Id))));
    }
}
