using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.LCModel;
using SIL.LCModel.DomainServices;
using SyncChecks.Footprint;
using SyncChecks.GeneratedProjects;
using SyncChecks.Projects;
using SyncChecks.RawFwData;
using Xunit.Abstractions;

namespace SyncChecks.FlexJudge;

/// <summary>Creating and changing words and meanings, where liblcm does more than FwLite asks for.</summary>
public class SameEditTests(ITestOutputHelper output) : SameEditComparison(output)
{
    private static readonly Guid[] StemTypes =
    [
        MoMorphTypeTags.kguidMorphStem, MoMorphTypeTags.kguidMorphRoot, MoMorphTypeTags.kguidMorphBoundRoot, MoMorphTypeTags.kguidMorphBoundStem, MoMorphTypeTags.kguidMorphPhrase,
        MoMorphTypeTags.kguidMorphDiscontiguousPhrase, MoMorphTypeTags.kguidMorphParticle, MoMorphTypeTags.kguidMorphClitic, MoMorphTypeTags.kguidMorphProclitic, MoMorphTypeTags.kguidMorphEnclitic,
    ];

    private static readonly Guid[] AffixTypes =
    [
        MoMorphTypeTags.kguidMorphPrefix, MoMorphTypeTags.kguidMorphSuffix, MoMorphTypeTags.kguidMorphInfix, MoMorphTypeTags.kguidMorphSimulfix, MoMorphTypeTags.kguidMorphSuprafix,
        MoMorphTypeTags.kguidMorphPrefixingInterfix, MoMorphTypeTags.kguidMorphInfixingInterfix, MoMorphTypeTags.kguidMorphSuffixingInterfix,
    ];

    [Fact]
    [Compares(nameof(IMiniLcmApi.CreateEntry))]
    public Task Stems_Created() => Check(SyncedProject.Untidy, (flex, files) => CreateEntries(flex, files, StemTypes, withPartOfSpeech: true));

    [Fact]
    public Task Affixes_Created() => Check(SyncedProject.Untidy, (flex, files) => CreateEntries(flex, files, AffixTypes, withPartOfSpeech: true));

    [Fact]
    public Task Circumfix_Created() => Check(SyncedProject.Untidy, (flex, files) => CreateEntries(flex, files, [MoMorphTypeTags.kguidMorphCircumfix], withPartOfSpeech: true));

    [Fact]
    public Task EntriesWithoutPartOfSpeech_Created() => Check(SyncedProject.Untidy, (flex, files) =>
        CreateEntries(flex, files, [MoMorphTypeTags.kguidMorphStem, MoMorphTypeTags.kguidMorphSuffix], withPartOfSpeech: false));

    [Fact]
    public Task HomographsOfEveryKind_Created() => Check(SyncedProject.Untidy, (flex, files) =>
        CreateEntries(flex, files, [MoMorphTypeTags.kguidMorphStem, MoMorphTypeTags.kguidMorphStem, MoMorphTypeTags.kguidMorphPhrase, MoMorphTypeTags.kguidMorphSuffix, MoMorphTypeTags.kguidMorphSuffix, MoMorphTypeTags.kguidMorphEnclitic],
            withPartOfSpeech: true, form: files.PlainEntries()[0] is var e ? files.Owned(e, "LexemeForm")[0].Text("Form", files.Vernacular[0]) : ""));

    /// <summary>Several edits in one sync, each in entries of its own, because sena-3 takes long. Its texts are analysed with these senses.</summary>
    [Fact]
    [Compares(nameof(IMiniLcmApi.SetSensePartOfSpeech), nameof(IMiniLcmApi.CreateSense), nameof(IMiniLcmApi.MoveSense), nameof(IMiniLcmApi.DeleteSense), nameof(IMiniLcmApi.DeleteEntry))]
    public Task AnalysedSenses_Edited() => Check(SyncedProject.Sena3, (flex, files) =>
    {
        var senses = AnalysedSenses(files).Where(s => !SharesGrammaticalInfo(files, s)).DistinctBy(s => s.OwnerId).ToArray();
        var changed = SetPartsOfSpeech(flex, files, senses[..4], clear: false);
        var cleared = SetPartsOfSpeech(flex, files, senses[4..6], clear: true);
        var added = AddSenses(flex, files);
        var moved = MoveSense(flex, files, senses[6], files.PlainEntries().First(e => senses.All(s => s.OwnerId != e.Id) && files.Senses(e).Length > 1));
        var (sense, entry) = (AnalysedSenses(files).First(s => SharesGrammaticalInfo(files, s)), files.Objects[senses[7].OwnerId!]);
        flex.Get<ILexSense>(sense.Id).Delete();
        flex.Get<ILexEntry>(entry.Id).Delete();
        return async api =>
        {
            await changed(api);
            await cleared(api);
            await added(api);
            await moved(api);
            await api.DeleteSense(Guid.Parse(sense.OwnerId!), sense.Guid);
            await api.DeleteEntry(entry.Guid);
        };
    });

    [Fact]
    public Task PartOfSpeechThatSensesShare_Changed() => Check(SyncedProject.Sena3, (flex, files) =>
        SetPartsOfSpeech(flex, files, [AnalysedSenses(files).First(s => SharesGrammaticalInfo(files, s))], clear: false));

    [Fact]
    public Task Sense_MovedToAnEntryWithoutSenses() => Check(SyncedProject.Untidy, (flex, files) =>
        MoveSense(flex, files, files.All("LexSense").First(s => PartOf(s) is not null && files.Objects[s.OwnerId!].Class == "LexEntry"), files.Entry("no senses")));

    /// <summary>To the part of speech that another sense of the entry has. FLEx then lets the two share their grammatical info.</summary>
    [Fact]
    public Task PartOfSpeech_ChangedToThatOfAnotherSense() => Check(SyncedProject.Sena3, (flex, files) =>
    {
        var senses = files.PlainEntries().Select(files.Senses).First(s => s.Length == 2 && s.All(IsStem) && PartOf(s[0]) != PartOf(s[1]));
        var target = flex.Get<IPartOfSpeech>(PartOf(senses[1])!);
        flex.Get<ILexSense>(senses[0].Id).SandboxMSA = SandboxGenericMSA.Create(MsaType.kStem, target);
        return api => api.SetSensePartOfSpeech(senses[0].Guid, target.Guid);

        bool IsStem(RawObject sense) => files.Reference(sense, "MorphoSyntaxAnalysis") is { Class: "MoStemMsa" } && PartOf(sense) is not null;
    });

    [Fact]
    [Compares(nameof(IMiniLcmApi.CreateExampleSentence))]
    public Task ExampleWithTranslation_Added() => Check(SyncedProject.Untidy, (flex, files) =>
    {
        var sense = files.Senses(files.PlainEntries()[0])[0];
        var example = flex.Cache.ServiceLocator.GetInstance<ILexExampleSentenceFactory>().Create(Guid.NewGuid(), flex.Get<ILexSense>(sense.Id));
        flex.Set(example, "Example", (files.Vernacular[0], "example"));
        var translation = flex.Cache.ServiceLocator.GetInstance<ICmTranslationFactory>().Create(example, flex.Get<ICmPossibility>($"{CmPossibilityTags.kguidTranFreeTranslation}"));
        flex.Set(translation, "Translation", (files.Analysis[0], "translation"));
        var (exampleId, translationId) = (example.Guid, translation.Guid);
        return api => api.CreateExampleSentence(Guid.Parse(sense.OwnerId!), sense.Guid, new()
        {
            Id = exampleId,
            Sentence = { [files.Vernacular[0]] = new RichString("example", files.Vernacular[0]) },
            Translations = [new() { Id = translationId, Text = { [files.Analysis[0]] = new RichString("translation", files.Analysis[0]) } }],
        });
    });

    /// <summary>FLEx's "Merge with entry", with entries that have no texts to join. Sync uses the same method, and must not undo any of it.</summary>
    [Fact]
    [Compares(nameof(IMiniLcmApi.MergeEntries))]
    public Task Entries_Merged() => Check(SyncedProject.Untidy, (flex, files) =>
    {
        var entries = files.PlainEntries().Where(e => files.Senses(e).Length > 0).Take(2).ToArray();
        flex.Get<ILexEntry>(entries[1].Id).MergeObject(flex.Get<ILexEntry>(entries[0].Id), true);
        return async api =>
        {
            var (source, target) = ((await api.GetEntry(entries[0].Guid))!, (await api.GetEntry(entries[1].Guid))!);
            await api.MergeEntries(source, target, target.Copy());
        };
    });

    /// <summary>And then "Merge sense into". Texts are analysed with these senses.</summary>
    [Fact]
    public Task EntriesWithAnalysedSenses_Merged() => Check(SyncedProject.Sena3, (flex, files) =>
    {
        var senses = AnalysedSenses(files).Where(s => files.PlainEntries().Any(e => e.Id == s.OwnerId) && files.Senses(files.Objects[s.OwnerId!]).Length == 1).DistinctBy(s => s.OwnerId).Take(2).ToArray();
        var (sourceId, targetId) = (Guid.Parse(senses[0].OwnerId!), Guid.Parse(senses[1].OwnerId!));
        flex.Get<ILexEntry>(senses[1].OwnerId!).MergeObject(flex.Get<ILexEntry>(senses[0].OwnerId!), true);
        return async api =>
        {
            var (source, target) = ((await api.GetEntry(sourceId))!, (await api.GetEntry(targetId))!);
            await api.MergeEntries(source, target, target.Copy());
        };
    });

    /// <summary>"Merge with entry" and then "Merge sense into". People in FwLite choose the texts, here the ones that FLEx makes of both.</summary>
    [Fact]
    [Compares(nameof(IMiniLcmApi.MergeEntries))]
    public Task EntriesWithCombinedSenses_Merged()
    {
        Guid[] ids = [];
        return Check(SyncedProject.Untidy, (flex, files) =>
        {
            var entries = ids.Select(id => flex.Get<ILexEntry>($"{id}")).ToArray();
            return MergeAndCombine(flex, files, entries[0].SensesOS[0], entries[1].SensesOS[0]);
        }, first: flex =>
        {
            var (project, factory) = (flex.Cache.LangProject, flex.Cache.ServiceLocator.GetInstance<ILexSenseFactory>());
            var (vernacular, analysis) = (project.DefaultVernacularWritingSystem.Id, project.DefaultAnalysisWritingSystem.Id);
            var entries = project.LexDbOA.Entries.Where(e => e.SensesOS.Count > 0 && e.EntryRefsOS.Count == 0 && !e.ReferringObjects.OfType<ILexEntryRef>().Any()
                && e.LexemeFormOA is IMoStemAllomorph).OrderBy(e => e.Guid).Take(2).ToArray();
            ids = [.. entries.Select(e => e.Guid)];
            var domains = project.SemanticDomainListOA.ReallyReallyAllPossibilities.Cast<ICmSemanticDomain>().OrderBy(d => d.Guid).Take(3).ToArray();
            var partsOfSpeech = project.AllPartsOfSpeech.OrderBy(p => p.Guid).Take(2).ToArray();
            foreach (var (i, entry) in entries.Index())
            {
                var sense = factory.Create(entry, SandboxGenericMSA.Create(MsaType.kStem, partsOfSpeech[i]), flex.Text($"gloss {i}", analysis));
                entry.SensesOS.Insert(0, sense);
                flex.Set(sense, "Definition", (analysis, $"definition {i}"));
                flex.Set(sense, "GeneralNote", (analysis, $"note {i}"));
                if (i == 0) flex.Set(sense, "Bibliography", (analysis, "only in one"));
                foreach (var domain in new[] { domains[0], domains[i + 1] }) sense.SemanticDomainsRC.Add(domain);
                var example = flex.Create<ILexExampleSentence>(sense, "Examples");
                flex.Set(example, "Example", (vernacular, $"example {i}"));
                var below = flex.Cache.ServiceLocator.GetInstance<ILexSenseFactory>().Create();
                sense.SensesOS.Add(below);
                flex.Set(below, "Gloss", (analysis, $"below {i}"));
            }
        });
    }

    [Fact]
    public Task AnalysedSenses_MergedAndCombined() => Check(SyncedProject.Sena3, (flex, files) =>
    {
        var senses = AnalysedSenses(files).Where(s => files.PlainEntries().Any(e => e.Id == s.OwnerId) && files.Senses(files.Objects[s.OwnerId!]).Length == 1).DistinctBy(s => s.OwnerId).Take(2).ToArray();
        return MergeAndCombine(flex, files, flex.Get<ILexSense>(senses[0].Id), flex.Get<ILexSense>(senses[1].Id));
    });

    private static Func<IMiniLcmApi, Task> MergeAndCombine(ProjectEditor flex, RawProject files, ILexSense sense, ILexSense into)
    {
        var (sourceId, targetId, senseId, intoId) = (sense.Entry.Guid, into.Entry.Guid, sense.Guid, into.Guid);
        into.Entry.MergeObject(sense.Entry, true);
        into.MergeObject(sense, true);
        var gloss = files.Analysis.Select(ws => (ws, text: into.Gloss.get_String(flex.Ws(ws)).Text)).Where(t => t.text is not null).ToArray();
        var definition = files.Analysis.Select(ws => (ws, text: into.Definition.get_String(flex.Ws(ws)).Text)).Where(t => t.text is not null).ToArray();
        return async api =>
        {
            var (source, target) = ((await api.GetEntry(sourceId))!, (await api.GetEntry(targetId))!);
            var result = target.Copy();
            var chosen = result.Senses.Single(s => s.Id == intoId);
            foreach (var (ws, text) in gloss) chosen.Gloss[ws] = text;
            foreach (var (ws, text) in definition) chosen.Definition[ws] = new RichString(text, ws);
            await api.MergeEntries(source, target, result, new Dictionary<Guid, Guid> { [senseId] = intoId });
        };
    }

    [Fact]
    [Compares(nameof(IMiniLcmApi.CreateComplexFormComponent))]
    public Task Components_Added() => Check(SyncedProject.Untidy, (flex, files) =>
    {
        var entries = files.PlainEntries();
        var complexForm = flex.Get<ILexEntry>(entries[0].Id);
        foreach (var component in entries[1..3]) complexForm.AddComponent(flex.Get<ILexEntry>(component.Id));
        return async api =>
        {
            foreach (var component in entries[1..3])
                await api.CreateComplexFormComponent(new() { Id = Guid.NewGuid(), ComplexFormEntryId = entries[0].Guid, ComponentEntryId = component.Guid });
        };
    });

    /// <summary>With a file that another picture already uses, so FLEx makes no second one.</summary>
    [Fact]
    [Compares(nameof(IMiniLcmApi.CreatePicture))]
    public Task Picture_Added() => Check(SyncedProject.Untidy, (flex, files) =>
    {
        var (source, target) = (files.Entry("pictures with gaps"), files.PlainEntries()[0]);
        var (from, to) = (files.Senses(source)[0], files.Senses(target)[0]);
        var file = flex.Get<ICmPicture>(from.References("Pictures")[1]).PictureFileRA.AbsoluteInternalPath;
        var picture = flex.Create<ICmPicture>(flex.Get<ILexSense>(to.Id), "Pictures");
        picture.UpdatePicture(file, flex.Text("caption", files.Vernacular[0]), CmFolderTags.DefaultPictureFolder, flex.Ws(files.Vernacular[0]));
        var id = picture.Guid;
        return async api => await api.CreatePicture(target.Guid, to.Guid, new()
        {
            Id = id,
            MediaUri = (await api.GetEntry(source.Guid))!.Senses[0].Pictures[1].MediaUri,
            Caption = { [files.Vernacular[0]] = new RichString("caption", files.Vernacular[0]) },
        });
    }, first: PictureTests.AddMissingFile);

    /// <summary>FwLite users can set the types along with the components, where FLEx sets them afterwards.</summary>
    [Fact]
    public Task ComponentsAndTypes_Added() => Check(SyncedProject.Untidy, (flex, files) =>
    {
        var entries = files.PlainEntries();
        var types = files.All("LexEntryType").Where(t => files.Objects[t.OwnerId!].OwnerId is { } db && files.Objects[db].Class == "LexDb"
            && files.Objects[db].OwnedObjects["ComplexEntryTypes"].Contains(t.OwnerId)).Take(2).ToArray();
        var complexForm = flex.Get<ILexEntry>(entries[0].Id);
        complexForm.AddComponent(flex.Get<ILexEntry>(entries[1].Id));
        var reference = complexForm.ComplexFormEntryRefs.Single();
        reference.ComplexEntryTypesRS.Replace(0, reference.ComplexEntryTypesRS.Count, types.Select(t => flex.Get<ILexEntryType>(t.Id)));
        return async api =>
        {
            foreach (var type in types) await api.AddComplexFormType(entries[0].Guid, type.Guid);
            await api.CreateComplexFormComponent(new() { Id = Guid.NewGuid(), ComplexFormEntryId = entries[0].Guid, ComponentEntryId = entries[1].Guid });
        };
    });

    /// <summary>One with the part of speech that the entry's sense already has, and one with another.</summary>
    private static Func<IMiniLcmApi, Task> AddSenses(ProjectEditor flex, RawProject files)
    {
        var entry = files.PlainEntries().First(e => files.Senses(e) is [var s] && PartOf(s) is not null);
        var used = flex.Get<IPartOfSpeech>(PartOf(files.Senses(entry)[0])!);
        var other = flex.Get<IPartOfSpeech>(files.All("PartOfSpeech").First(p => p.Id != $"{used.Guid}").Id);
        var senses = new List<Sense>();
        foreach (var partOfSpeech in new[] { used, other })
        {
            var sense = flex.Cache.ServiceLocator.GetInstance<ILexSenseFactory>().Create(flex.Get<ILexEntry>(entry.Id), SandboxGenericMSA.Create(MsaType.kStem, partOfSpeech), flex.Text("new", files.Analysis[0]));
            senses.Add(new() { Id = sense.Guid, Gloss = { [files.Analysis[0]] = "new" }, PartOfSpeechId = partOfSpeech.Guid });
        }
        return async api =>
        {
            foreach (var sense in senses) await api.CreateSense(entry.Guid, sense);
        };
    }

    /// <summary>To the end of the other entry. Insert also takes along what the sense needs from its old entry, and is what liblcm's own MoveTo calls.</summary>
    private static Func<IMiniLcmApi, Task> MoveSense(ProjectEditor flex, RawProject files, RawObject sense, RawObject target)
    {
        var senses = flex.Get<ILexEntry>(target.Id).SensesOS;
        senses.Insert(senses.Count, flex.Get<ILexSense>(sense.Id));
        return api => api.MoveSense(target.Guid, sense.Guid, new BetweenPosition(files.Senses(target).LastOrDefault()?.Guid, null), MoveKind.Reparent);
    }

    private static Func<IMiniLcmApi, Task> CreateEntries(ProjectEditor flex, RawProject files, Guid[] morphTypes, bool withPartOfSpeech, string? form = null)
    {
        var (vernacular, analysis) = (files.Vernacular[0], files.Analysis[0]);
        var partOfSpeech = withPartOfSpeech ? flex.Get<IPartOfSpeech>(files.All("PartOfSpeech").First().Id) : null;
        var created = new List<(ILexEntry Entry, Guid Sense, Guid MorphType, string Form)>();
        foreach (var (i, morphType) in morphTypes.Index())
        {
            var text = form ?? (morphType == MoMorphTypeTags.kguidMorphCircumfix ? "left right" : $"form {i}");
            var type = flex.Get<IMoMorphType>($"{morphType}");
            // The grammatical info that FLEx's Insert Entry dialog starts with for this morph type
            var info = SandboxGenericMSA.Create(type.IsAffixType ? MsaType.kUnclassified : MsaType.kStem, partOfSpeech);
            var entry = flex.Cache.ServiceLocator.GetInstance<ILexEntryFactory>().Create(type, flex.Text(text, vernacular), "gloss", info);
            created.Add((entry, entry.SensesOS[0].Guid, morphType, text));
        }
        var ids = created.Select(c => (c.Entry.Guid, c.Sense, c.MorphType, c.Form)).ToArray();
        return async api =>
        {
            var kinds = await api.GetMorphTypes().ToDictionaryAsync(m => m.Id, m => m.Kind);
            foreach (var (id, sense, morphType, text) in ids)
            {
                await api.CreateEntry(new()
                {
                    Id = id,
                    MorphType = kinds[morphType],
                    LexemeForm = { [vernacular] = text },
                    Senses = [new() { Id = sense, Gloss = { [analysis] = "gloss" }, PartOfSpeechId = partOfSpeech?.Guid }],
                });
            }
        };
    }

    private static Func<IMiniLcmApi, Task> SetPartsOfSpeech(ProjectEditor flex, RawProject files, RawObject[] senses, bool clear)
    {
        var edits = new List<(Guid Sense, Guid? PartOfSpeech)>();
        foreach (var sense in senses)
        {
            var target = clear ? null : files.All("PartOfSpeech").First(p => p.Id != PartOf(sense));
            var lexSense = flex.Get<ILexSense>(sense.Id);
            lexSense.SandboxMSA = SandboxGenericMSA.Create(lexSense.GetDesiredMsaType(), target is null ? null : flex.Get<IPartOfSpeech>(target.Id));
            edits.Add((sense.Guid, target?.Guid));
        }
        return async api =>
        {
            foreach (var (sense, partOfSpeech) in edits) await api.SetSensePartOfSpeech(sense, partOfSpeech);
        };
    }

    private static string? PartOf(RawObject sense) => sense.Parts.GetValueOrDefault(RawObject.PartOfSpeech)?.Element("objsur")?.Attribute("guid")?.Value;

    private static RawObject[] AnalysedSenses(RawProject files)
    {
        var bundles = files.All("WfiMorphBundle").ToArray();
        var used = bundles.SelectMany(b => b.References("Sense")).ToHashSet();
        // FLEx replaces grammatical info instead of changing it, and an analysis that doesn't name the sense then loses it. Sync does better there.
        var usedWithoutSense = bundles.Where(b => !b.Has("Sense")).SelectMany(b => b.References("Msa")).ToHashSet();
        return [.. files.All("LexSense").Where(s => used.Contains(s.Id) && !s.References("MorphoSyntaxAnalysis").Any(usedWithoutSense.Contains) && PartOf(s) is not null && files.Objects[s.OwnerId!].Class == "LexEntry"
            && files.Reference(s, "MorphoSyntaxAnalysis")?.Class == "MoStemMsa")];
    }

    private static bool SharesGrammaticalInfo(RawProject files, RawObject sense) =>
        files.Senses(files.Objects[sense.OwnerId!]).Count(s => s.References("MorphoSyntaxAnalysis").SequenceEqual(sense.References("MorphoSyntaxAnalysis"))) > 1;
}
