using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.DomainServices;
using SyncChecks.Projects;
using SyncChecks.RawFwData;
using Xunit.Abstractions;

namespace SyncChecks.Footprint;

public class EntryTests(ITestOutputHelper output) : FootprintTests(output)
{
    private const string Vernacular = "qaa-x-alpha";

    [Fact]
    public Task Note_EditedInFwLite() => Check(SyncedProject.Untidy, files =>
    {
        // It also has a note in a writing system that is hidden in FLEx
        var entry = files.Entry("text in de");
        return new()
        {
            InFwLite = api => api.EditEntry(entry, e => e.Note["en"] = new RichString("edited", "en")),
            Edited = new(entry.Id, "Entry.Note[en]", "edited"),
            Expected = [new(entry.Id, "LexEntry.Comment[en]", "edited")],
        };
    });

    [Fact]
    public Task CitationForm_ClearedInFwLite() => Check(SyncedProject.Untidy, files =>
    {
        var ws = files.Vernacular[0];
        var entry = files.PlainEntries().First(e => e.Text("CitationForm", ws) != "");
        return new()
        {
            InFwLite = api => api.EditEntry(entry, e => e.CitationForm.Values.Remove(ws)),
            Edited = new(entry.Id, $"Entry.CitationForm[{ws}]", ""),
            Expected = [new(entry.Id, $"LexEntry.CitationForm[{ws}]", "")],
        };
    });

    [Fact]
    public Task CitationForm_EditedInFlex() => Check(SyncedProject.Untidy, files =>
    {
        var entry = files.Entry("translations").Id;
        return new()
        {
            InFlex = flex => flex.Set(flex.Get<ILexEntry>(entry), "CitationForm", (Vernacular, "edited")),
            Edited = new(entry, $"LexEntry.CitationForm[{Vernacular}]", "edited"),
            Expected = [new(entry, $"Entry.CitationForm[{Vernacular}]", "edited")],
            StoredChanges = new Dictionary<string, int> { ["jsonPatch:Entry"] = 1 },
        };
    });

    [Fact]
    public Task LiteralMeaning_EditedInFwLite() => Check(SyncedProject.Untidy, files =>
    {
        var entry = files.Entry("styled");
        return new()
        {
            InFwLite = api => api.EditEntry(entry, e => e.LiteralMeaning["en"] = new RichString("edited", "en")),
            Edited = new(entry.Id, "Entry.LiteralMeaning[en]", "edited"),
            Expected = [new(entry.Id, "LexEntry.LiteralMeaning[en]", "edited")],
        };
    });

    [Fact]
    public Task LiteralMeaning_EditedInFlex() => Check(SyncedProject.Untidy, files =>
    {
        var entry = files.Entry("translations").Id;
        return new()
        {
            InFlex = flex => flex.Set(flex.Get<ILexEntry>(entry), "LiteralMeaning", ("en", "edited")),
            Edited = new(entry, "LexEntry.LiteralMeaning[en]", "edited"),
            Expected = [new(entry, "Entry.LiteralMeaning[en]", "edited")],
            StoredChanges = new Dictionary<string, int> { ["jsonPatch:Entry"] = 1 },
        };
    });

    [Fact]
    public Task LexemeForm_BecomesAHomographInFwLite() => Check(SyncedProject.Untidy, files =>
    {
        var (entry, other) = (files.Entry("translations"), files.Entry("pictures with gaps"));
        var form = files.Owned(entry, "LexemeForm")[0];
        return new()
        {
            InFwLite = api => api.EditEntry(entry, e => e.LexemeForm[Vernacular] = "pictures with gaps"),
            Edited = new(entry.Id, $"Entry.LexemeForm[{Vernacular}]", "pictures with gaps"),
            Expected =
            [
                new(form.Id, $"MoStemAllomorph.Form[{Vernacular}]", "pictures with gaps"),
                new(entry.Id, "LexEntry.HomographNumber", "2"),
                new(other.Id, "LexEntry.HomographNumber", "1"),
            ],
        };
    });

    [Fact]
    public Task MorphType_EditedInFwLite() => Check(SyncedProject.Untidy, files =>
    {
        var entry = files.Entry("translations");
        return new()
        {
            InFwLite = api => api.EditEntry(entry, e => e.MorphType = MorphTypeKind.Phrase),
            Edited = new(entry.Id, "Entry.MorphType", nameof(MorphTypeKind.Phrase)),
            Expected = [new(files.Owned(entry, "LexemeForm")[0].Id, "MoStemAllomorph.MorphType", $"{MoMorphTypeTags.kguidMorphPhrase}")],
        };
    });

    [Fact]
    public Task MorphType_EditedInFlex() => Check(SyncedProject.Untidy, files =>
    {
        var entry = files.Entry("translations");
        var form = files.Owned(entry, "LexemeForm")[0].Id;
        return new()
        {
            InFlex = flex => flex.Get<IMoForm>(form).MorphTypeRA = flex.Get<IMoMorphType>($"{MoMorphTypeTags.kguidMorphPhrase}"),
            Edited = new(form, "MoStemAllomorph.MorphType", $"{MoMorphTypeTags.kguidMorphPhrase}"),
            Expected = [new(entry.Id, "Entry.MorphType", nameof(MorphTypeKind.Phrase))],
            StoredChanges = new Dictionary<string, int> { ["jsonPatch:Entry"] = 1 },
        };
    });

    [Fact]
    public Task Publication_AddedInFwLite() => Check(SyncedProject.Untidy, files =>
    {
        var entry = files.Entry("in no publication");
        // FLEx stores where an entry is not published
        var excluded = entry.References("DoNotPublishIn");
        return new()
        {
            InFwLite = api => api.AddPublication(entry.Guid, Guid.Parse(excluded[0])),
            Edited = new(entry.Id, "Entry.PublishIn", excluded[0]),
            Expected = [new(entry.Id, "LexEntry.DoNotPublishIn", string.Join(' ', excluded[1..]))],
        };
    });

    [Theory]
    [InlineData(MorphTypeKind.Stem, "new stem")]
    [InlineData(MorphTypeKind.Prefix, "newprefix")]
    [InlineData(MorphTypeKind.Circumfix, "left- -right")]
    public Task Entry_CreatedInFwLite(MorphTypeKind morphType, string form) => Check(SyncedProject.Untidy, files =>
    {
        var (id, senseId) = (Guid.NewGuid(), Guid.NewGuid());
        var lexemeForm = morphType == MorphTypeKind.Stem ? "MoStemAllomorph" : "MoAffixAllomorph";
        var grammaticalInfo = morphType == MorphTypeKind.Stem ? "MoStemMsa" : "MoUnclassifiedAffixMsa";
        var morphTypeId = morphType switch
        {
            MorphTypeKind.Stem => MoMorphTypeTags.kguidMorphStem,
            MorphTypeKind.Prefix => MoMorphTypeTags.kguidMorphPrefix,
            _ => MoMorphTypeTags.kguidMorphCircumfix,
        };
        return new()
        {
            ChosenIds = [id, senseId],
            InFwLite = api => api.CreateEntry(new()
            {
                Id = id,
                MorphType = morphType,
                LexemeForm = { [Vernacular] = form },
                Senses = [new() { Id = senseId, Gloss = { ["en"] = "gloss" } }],
            }),
            Edited = new($"{id}", $"Entry.LexemeForm[{Vernacular}]", form),
            Expected =
            [
                new($"{id}", "LexEntry.(created)", ""),
                new($"{id}", "LexEntry.LexemeForm", $"new {lexemeForm}"),
                new($"{id}", "LexEntry.Senses", $"{senseId}"),
                new($"{id}", "LexEntry.DoNotPublishIn", files.AllButTheMainPublication),
                new($"new {lexemeForm}", $"{lexemeForm}.(created)", $"{id}"),
                new($"new {lexemeForm}", $"{lexemeForm}.Form[{Vernacular}]", form),
                new($"new {lexemeForm}", $"{lexemeForm}.MorphType", $"{morphTypeId}"),
                new($"{senseId}", "LexSense.(created)", $"{id}"),
                new($"{senseId}", "LexSense.Gloss[en]", "gloss"),
                new($"new {grammaticalInfo}", $"{grammaticalInfo}.(created)", $"{id}"),
                new($"{id}", "LexEntry.MorphoSyntaxAnalyses", $"new {grammaticalInfo}"),
                new($"{senseId}", "LexSense.MorphoSyntaxAnalysis", $"new {grammaticalInfo}"),
                .. morphType == MorphTypeKind.Circumfix ? CircumfixParts(id) : [],
            ],
        };
    }, $"Entry_CreatedInFwLite({morphType})");

    private static ObjectChange[] CircumfixParts(Guid entry) =>
    [
        new("new MoAffixAllomorph", "MoAffixAllomorph.IsAbstract", "True"),
        new($"{entry}", "LexEntry.AlternateForms", "new MoForm(not the lexeme form) new MoForm(not the lexeme form)"),
        new("new MoForm(not the lexeme form)", "MoForm(not the lexeme form).(created)", $"{entry}"),
        new("new MoForm(not the lexeme form)", $"MoForm(not the lexeme form).Form[{Vernacular}]", "left"),
        new("new MoForm(not the lexeme form)", "MoForm(not the lexeme form).MorphType", $"{MoMorphTypeTags.kguidMorphPrefix}"),
        new("new MoForm(not the lexeme form)", "MoForm(not the lexeme form).(created)", $"{entry}"),
        new("new MoForm(not the lexeme form)", $"MoForm(not the lexeme form).Form[{Vernacular}]", "right"),
        new("new MoForm(not the lexeme form)", "MoForm(not the lexeme form).MorphType", $"{MoMorphTypeTags.kguidMorphSuffix}"),
    ];

    [Fact]
    public Task Entry_CreatedInFlex() => Check(SyncedProject.Untidy, files =>
    {
        return new()
        {
            InFlex = flex => flex.Cache.ServiceLocator.GetInstance<ILexEntryFactory>().Create(
                flex.Get<IMoMorphType>($"{MoMorphTypeTags.kguidMorphStem}"), flex.Text("new stem", Vernacular), "gloss", SandboxGenericMSA.Create(MsaType.kStem, null)),
            Edited = new("new MoStemAllomorph", $"MoStemAllomorph.Form[{Vernacular}]", "new stem"),
            Expected =
            [
                new("new Entry", "Entry.(created)", ""),
                new("new Entry", $"Entry.LexemeForm[{Vernacular}]", "new stem"),
                new("new Entry", "Entry.MorphType", nameof(MorphTypeKind.Stem)),
                new("new Entry", "Entry.PublishIn", files.MainPublication),
                new("new Entry", "Entry.Senses", "new Sense"),
                new("new Sense", "Sense.(created)", "new Entry"),
                new("new Sense", "Sense.Gloss[en]", "gloss"),
            ],
            StoredChanges = new Dictionary<string, int> { ["CreateEntryChange"] = 1, ["CreateSenseChange"] = 1, ["AddPublicationChange"] = 1 },
        };
    });

    [Fact]
    public Task Entry_DeletedInFwLite() => Check(SyncedProject.Untidy, files =>
    {
        var entry = files.PlainEntries()[0];
        return new()
        {
            InFwLite = api => api.DeleteEntry(entry.Guid),
            Edited = new(entry.Id, "Entry.(deleted)", ""),
            Expected = Deleted(files, entry),
        };
    });

    [Fact]
    public Task Entry_DeletedInFwLiteWhileEditedInFlex() => Check(SyncedProject.Untidy, files =>
    {
        var entry = files.Entry("translations");
        return new()
        {
            InFwLite = api => api.DeleteEntry(entry.Guid),
            InFlex = flex => flex.Set(flex.Get<ILexEntry>(entry.Id), "CitationForm", (Vernacular, "edited")),
            Edited = new(entry.Id, "Entry.(deleted)", ""),
            Expected = Deleted(files, entry),
            // The edit stays in the history of the deleted entry
            StoredChanges = new Dictionary<string, int> { ["jsonPatch:Entry"] = 1 },
        };
    });

    [Fact]
    public Task Entry_DeletedInFlex() => Check(SyncedProject.Untidy, files =>
    {
        var entry = files.Entry("embedded object");
        var sense = files.Senses(entry)[0];
        return new()
        {
            InFlex = flex => flex.Get<ILexEntry>(entry.Id).Delete(),
            Edited = new(entry.Id, "LexEntry.(deleted)", ""),
            Expected = [new(entry.Id, "Entry.(deleted)", ""), new(sense.Id, "Sense.(deleted)", entry.Id)],
            StoredChanges = new Dictionary<string, int> { ["delete:Entry"] = 1 },
        };
    });

    private static ObjectChange[] Deleted(RawProject files, RawObject obj) =>
        [.. files.WithOwned(obj).Select(o => new ObjectChange(o.Id, $"{o.Class}.(deleted)", o.OwnerId ?? ""))];
}
