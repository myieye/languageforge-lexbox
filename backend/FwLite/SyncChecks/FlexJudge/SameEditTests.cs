using System.Globalization;
using System.Xml.Linq;
using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.LCModel;
using SIL.LCModel.DomainServices;
using SyncChecks.Checks;
using SyncChecks.Footprint;
using SyncChecks.GeneratedProjects;
using SyncChecks.Projects;
using SyncChecks.RawFwData;
using Xunit.Abstractions;

namespace SyncChecks.FlexJudge;

/// <summary>
/// Makes an edit in FwLite and syncs it, and makes the same edit in a copy of the FLEx project with the code that FLEx's own screens call.
/// Both projects must then hold the same, also in what FwLite doesn't know of. For edits that only set a property, the footprint tests are enough.
/// </summary>
public class SameEditTests(ITestOutputHelper output)
{
    private static readonly bool ShowText = Environment.GetEnvironmentVariable(ScenarioRunner.ShowTextVariable) == "1";

    /// <summary>Set to the current time by both sides, so they are equal if they are this close.</summary>
    private static readonly HashSet<string> Times = ["DateCreated", "DateModified"];
    private static readonly TimeSpan SameTime = TimeSpan.FromMinutes(30);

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

    [Fact]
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

    /// <param name="inFlex">Makes the edit in FLEx, and returns the same edit for FwLite. FLEx goes first because it gives new entries an id of its own choice.</param>
    /// <param name="first">Is made in FLEx on both sides, and synced, before the edit</param>
    private async Task Check(SyncedProject project, Func<ProjectEditor, RawProject, Func<IMiniLcmApi, Task>> inFlex, Action<ProjectEditor>? first = null, [System.Runtime.CompilerServices.CallerMemberName] string name = "")
    {
        await using var workspace = new Workspace();
        await using var flexWorkspace = new Workspace();
        var (fwLite, synced) = await project.CopyTo(workspace);
        var (_, editedInFlex) = await project.CopyTo(flexWorkspace);
        if (first is not null)
        {
            foreach (var flex in new[] { synced, editedInFlex }) await flex.Edit(first);
            await SyncStep.Run(fwLite, synced);
        }
        var before = synced.ReadFiles();
        var inFwLite = (IMiniLcmApi _) => Task.CompletedTask;
        await editedInFlex.Edit(flex => inFwLite = inFlex(flex, before));
        var target = editedInFlex.ReadFiles();

        IReadOnlyList<Finding> findings;
        try
        {
            await inFwLite(fwLite.UserApi);
            findings = Compare(before, target, (await SyncStep.Run(fwLite, synced)).FlexAfter);
        }
        catch (Exception e)
        {
            output.WriteLine($"{(ShowText ? e : e.GetType().Name)}");
            findings = [CrashFinding.From("Sync", e)];
        }
        output.WriteLine($"Findings: {string.Join("; ", findings)}");
        Verdict.AssertOnlyKnownFailures($"{nameof(SameEditTests)}.{name}", findings, FlexJudgeKnownFailures.All);
    }

    private IReadOnlyList<Finding> Compare(RawProject before, RawProject target, RawProject result)
    {
        var (matched, ambiguous) = NewObjectMatcher.UseTargetIds(before, target, result);
        var (targetObjects, resultObjects) = (NameGrammaticalInfoByContent(target.Objects), NameGrammaticalInfoByContent(matched));
        var findings = ambiguous.Select(c => new Finding(FindingKind.AmbiguousMatch, c)).ToList();
        if (RawChanges.Between(before, target, new HashSet<string>()).Count == 0) findings.Add(new(FindingKind.NothingToActOn, "FLEx"));
        foreach (var id in targetObjects.Keys.Union(resultObjects.Keys).Order(StringComparer.Ordinal))
        {
            var (inFlex, bySync) = (targetObjects.GetValueOrDefault(id), resultObjects.GetValueOrDefault(id));
            if (inFlex is null) Add(bySync!, "(extra)");
            else if (bySync is null) Add(inFlex, "(missing)");
            else
            {
                if (inFlex.OwnerId != bySync.OwnerId) Add(inFlex, "(owner)");
                foreach (var part in inFlex.Parts.Keys.Union(bySync.Parts.Keys))
                {
                    var (expected, found) = (inFlex.Parts.GetValueOrDefault(part), bySync.Parts.GetValueOrDefault(part));
                    // liblcm doesn't date the project in every minute of the hour, see RawComparison
                    if (Times.Contains(part.Property) && (inFlex.Class == "LangProject" || AreAtTheSameTime(expected, found))) continue;
                    if (PropertyValue.Compare(expected, found) is Difference.None or Difference.EmptyVsMissing) continue;
                    Add(inFlex, part.ReportedName, $": '{expected}' in FLEx, '{found}' by sync");
                }
            }
        }
        return Finding.Sum(findings);

        void Add(RawObject obj, string what, string values = "")
        {
            findings.Add(new(FindingKind.DiffersFromFlex, $"{obj.Class}.{what}"));
            output.WriteLine($"{obj.Class}.{what} of {obj.Id}{(ShowText ? values : "")}");
        }
    }

    private static bool AreAtTheSameTime(XElement? x, XElement? y) => TimeOf(x) is { } a && TimeOf(y) is { } b && (a - b).Duration() < SameTime;

    private static DateTime? TimeOf(XElement? date) =>
        DateTime.TryParse(date?.Attribute("val")?.Value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var time) ? time : null;

    /// <summary>
    /// FLEx makes new grammatical info where sync changes the old one. Which object it is matters to nobody, only what it says and who uses it.
    /// So references name its content instead of its id, and the objects themselves are left out.
    /// </summary>
    private static Dictionary<string, RawObject> NameGrammaticalInfoByContent(IReadOnlyDictionary<string, RawObject> objects)
    {
        var contents = objects.Values.Where(o => o.Class.EndsWith("Msa")).ToDictionary(o => o.Id, o => Describe(o.Id));
        var named = new Dictionary<string, RawObject>();
        foreach (var obj in objects.Values.Where(o => !IsInGrammaticalInfo(o)))
            named.Add(obj.Id, obj with { Parts = obj.Parts.ToDictionary(p => p.Key, p => Rename(p.Value)) });
        return named;

        bool IsInGrammaticalInfo(RawObject obj) =>
            contents.ContainsKey(obj.Id) || (obj.OwnerId is not null && objects.TryGetValue(obj.OwnerId, out var owner) && IsInGrammaticalInfo(owner));

        string Describe(string id) => !objects.TryGetValue(id, out var obj) ? "missing" : $"{obj.Class}({string.Join("; ", obj.Parts
            .Where(p => !Times.Contains(p.Key.Property))
            .Select(p => $"{p.Key.Property}{p.Key.WritingSystem}={string.Join(' ', p.Value.DescendantsAndSelf().SelectMany(e => e.Attributes().Where(a => a.Name != "t").Select(a => IsOwned(e) ? Describe(a.Value) : a.Value).Append(e.HasElements ? "" : e.Value)))}")
            .Order(StringComparer.Ordinal))})";

        static bool IsOwned(XElement reference) => reference.Attribute("t")?.Value == "o";

        XElement Rename(XElement value)
        {
            if (!value.Elements("objsur").Any(o => contents.ContainsKey(o.Attribute("guid")!.Value))) return value;
            var copy = new XElement(value);
            foreach (var reference in copy.Elements("objsur").Select(o => o.Attribute("guid")!)) reference.Value = contents.GetValueOrDefault(reference.Value, reference.Value);
            copy.ReplaceNodes(copy.Elements().OrderBy(e => e.Attribute("guid")!.Value, StringComparer.Ordinal).ToArray());
            return copy;
        }
    }
}
