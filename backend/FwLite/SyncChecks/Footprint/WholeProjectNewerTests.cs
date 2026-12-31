using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.DomainServices;
using SyncChecks.Checks;
using SyncChecks.GeneratedProjects;
using SyncChecks.Projects;
using SyncChecks.RawFwData;
using Xunit.Abstractions;

namespace SyncChecks.Footprint;

/// <summary>Meanings that come back must be in the reversal entries they were in, each at its old place, once. The scenarios only see that there is a new meaning.</summary>
public class WholeProjectReversalLinkTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData("stem")]
    [InlineData("complex form")]
    [InlineData("variant")]
    public Task Word_RestoredAfterItsDeletionWasSynced(string kind) => ComesBack(
        files => kind switch
        {
            "complex form" => HiddenData.ComplexForm(files),
            "variant" => HiddenData.Variant(files),
            _ => HiddenData.Stems(files)[0],
        },
        files => HiddenData.Stems(files)[1],
        (fwLite, word, _) => fwLite.UserApi.DeleteEntry(word.Guid),
        (flex, word, _, _) => flex.Get<ILexEntry>(word.Id).Delete());

    [Fact]
    public Task CombinedMeanings_UndoneAfterTheSync() => ComesBack(
        files => HiddenData.Stems(files)[0],
        files => HiddenData.Stems(files)[1],
        async (fwLite, word, other) =>
        {
            var (source, target) = ((await fwLite.UserApi.GetEntry(word.Guid))!, (await fwLite.UserApi.GetEntry(other.Guid))!);
            await fwLite.UserApi.MergeEntries(source, target, target.Copy(), new Dictionary<Guid, Guid> { [source.Senses[0].Id] = target.Senses[0].Id });
        },
        (flex, word, other, files) =>
        {
            flex.Get<ILexEntry>(other.Id).MergeObject(flex.Get<ILexEntry>(word.Id), true);
            var (from, into) = (flex.Get<ILexSense>(files.Senses(word)[0].Id), flex.Get<ILexSense>(files.Senses(other)[0].Id));
            // On its own it names the other meaning twice in an entry of both, and our merge doesn't
            foreach (var entry in from.ReferringReversalIndexEntries.Where(r => r.SensesRS.Contains(into)).ToArray()) entry.SensesRS.Remove(from);
            into.MergeObject(from, true);
        });

    private async Task ComesBack(Func<RawProject, RawObject> chooseWord, Func<RawProject, RawObject> chooseOther, Func<FwLiteProject, RawObject, RawObject, Task> takeAway, Action<ProjectEditor, RawObject, RawObject, RawProject> takeAwayInFlex)
    {
        await using var workspace = new Workspace();
        var (fwLite, flex) = await SyncedProject.Sena3WithHiddenData.CopyTo(workspace);
        var original = flex.ReadFiles();
        var (word, other) = (chooseWord(original), chooseOther(original));
        var (meanings, others) = (original.Senses(word).Select(s => s.Id).ToArray(), HiddenData.Stems(original).Where(w => w.Id != word.Id && w.Id != other.Id).Take(2).Select(w => original.Senses(w)[0].Id).ToArray());
        var into = original.Senses(other)[0].Id;
        void AddReversals(ProjectEditor editor)
        {
            var index = editor.Cache.LangProject.LexDbOA.ReversalIndexesOC.First();
            var shared = Add(editor.Create<IReversalIndexEntry>(index, "Entries"), "shared", [others[0], .. meanings, others[1]]);
            Add(editor.Create<IReversalIndexEntry>(shared, "Subentries"), "below", [others[1], meanings[0]]);
            Add(editor.Create<IReversalIndexEntry>(index, "Entries"), "with the other word", [into, others[0], meanings[0]]);

            IReversalIndexEntry Add(IReversalIndexEntry entry, string form, string[] senses)
            {
                editor.Set(entry, "ReversalForm", (index.WritingSystem, form));
                foreach (var sense in senses) entry.SensesRS.Add(editor.Get<ILexSense>(sense));
                return entry;
            }
        }
        await flex.Edit(AddReversals);
        (await SyncStep.Run(fwLite, flex)).Findings.Should().BeEmpty();
        var before = Links(flex.ReadFiles());
        before.Values.Count(l => l.Contains(meanings[0])).Should().BeGreaterThan(3, "it is in the three new ones and in its own");

        await takeAway(fwLite, word, other);
        (await SyncStep.Run(fwLite, flex)).Findings.Should().BeEmpty();
        await using var otherWorkspace = new Workspace();
        var (_, control) = await SyncedProject.Sena3WithHiddenData.CopyTo(otherWorkspace);
        await control.Edit(AddReversals);
        await control.Edit(editor => takeAwayInFlex(editor, word, other, original));
        ByForm(flex.ReadFiles()).Should().Equal(ByForm(control.ReadFiles()), "liblcm alone does the same");

        await fwLite.RestoreEntry(word.Guid);
        (await SyncStep.Run(fwLite, flex)).Findings.Should().BeEmpty();
        var after = flex.ReadFiles();
        foreach (var (id, links) in before.Where(l => l.Value.Intersect(meanings).Any()))
            output.WriteLine($"{id}: before {string.Join(' ', links)}, now {string.Join(' ', Links(after)[id])}");
        Same(Links(after), before);
        foreach (var meaning in meanings) after.Objects[meaning].OwnerId.Should().Be(original.Objects[meaning].OwnerId);
        Same((await fwLite.Read()).ReversalEntries!.ToDictionary(r => $"{r.Id}", r => r.SenseIds.Select(id => $"{id}").ToArray()), before);

        var second = await SyncStep.Run(fwLite, flex);
        second.StoredChanges.Should().BeEmpty();
        second.ChangedFlex.Should().BeFalse();
    }

    private static Dictionary<string, string[]> Links(RawProject files) => files.All("ReversalIndexEntry").ToDictionary(r => r.Id, r => r.References("Senses"));

    private static string[] ByForm(RawProject files) =>
        [.. files.All("ReversalIndexEntry").Select(r => $"{string.Join('/', r.Parts.Where(p => p.Key.Property == "ReversalForm").Select(p => p.Value.Value))}: {string.Join(' ', r.References("Senses"))}").Order(StringComparer.Ordinal)];

    /// <summary>Compares the order too, and a link that is there twice</summary>
    private static void Same(Dictionary<string, string[]> actual, Dictionary<string, string[]> expected)
    {
        var (found, wanted) = (Lines(actual), Lines(expected));
        (Found: string.Join('\n', found.Except(wanted)), Wanted: string.Join('\n', wanted.Except(found))).Should().Be(("", ""));

        static string[] Lines(Dictionary<string, string[]> links) => [.. links.Select(l => $"{l.Key}: {string.Join(' ', l.Value)}").Order(StringComparer.Ordinal)];
    }
}

/// <summary>One case for each kind of edit that came after the others</summary>
public class WholeProjectNewerTests(ITestOutputHelper output) : WholeProjectTests(output)
{
    /// <summary>What the form of a word saves with one call: its texts, and a meaning and examples that are new, gone or somewhere else</summary>
    [Fact]
    public Task Word_SavedAtOnce() => Check(files =>
    {
        var word = HiddenData.Stems(files).First(e => files.Senses(e).Length > 1);
        var (vernacular, analysis) = (files.Vernacular[0], files.Analysis[0]);
        var last = files.Senses(word)[^1];
        return Edit([word], async api =>
        {
            var domain = await api.GetSemanticDomains().FirstAsync();
            await api.EditEntry(word, e =>
            {
                e.CitationForm[vernacular] = "edited";
                e.Note[analysis] = new RichString("edited", analysis);
                var (kept, deleted) = (e.Senses[0], e.Senses[^1]);
                kept.Gloss[analysis] = "edited";
                kept.SemanticDomains = [domain];
                kept.ExampleSentences[0].Sentence[vernacular] = new RichString("edited", vernacular);
                kept.ExampleSentences.Insert(0, new() { Id = Guid.NewGuid(), Sentence = { [vernacular] = new RichString("new", vernacular) } });
                kept.Pictures[0].Caption[vernacular] = new RichString("edited", vernacular);
                e.Senses.Remove(deleted);
                e.Senses.Insert(0, new() { Id = Guid.NewGuid(), Gloss = { [analysis] = "new" } });
            });
        }) with
        {
            // The deletion is all that other objects can notice
            ControlInFlex = flex => flex.Get<ILexSense>(last.Id).Delete(),
            Differences = _ =>
            [
                InSync(word, "MorphoSyntaxAnalyses", $"{Collection(word.References("MorphoSyntaxAnalyses"))} new MoStemMsa", "The new meaning has empty grammatical info, as in FLEx. The deleted one shared its info with others"),
                OnlyInFlex(word, "Senses", string.Join(' ', word.References("Senses").Where(id => id != last.Id)), "The control doesn't add the new meaning"),
            ],
        };
    });

    /// <summary>Goes back to the version of the first import, as from the history</summary>
    [Fact]
    public Task OlderVersion_Restored() => Check(files =>
    {
        var word = HiddenData.Stems(files)[0];
        var (vernacular, analysis) = (files.Vernacular[0], files.Analysis[0]);
        return new()
        {
            About = [word.Id],
            FirstInFwLite = api => api.EditEntry(word, e =>
            {
                e.LexemeForm[vernacular] += "x";
                e.Note[analysis] = new RichString("edited", analysis);
                e.PublishIn = [];
                e.Senses[0].Gloss[analysis] = "edited";
                e.Senses[0].SemanticDomains = [];
            }),
            InFwLiteProject = async fwLite =>
            {
                await fwLite.RestoreFirstVersion(word.Guid);
                await fwLite.RestoreFirstVersion(files.Senses(word)[0].Guid);
            },
            Edited = null,
            Expected = null,
        };
    });

    /// <summary>FwLite keeps the tree, so the word comes back with it</summary>
    [Fact]
    public Task WordWithSubsenses_RestoredAfterItsDeletionWasSynced() => Check(files =>
    {
        var word = WholeProjectSubsenseTests.WithSubsenses(files)[0];
        return new()
        {
            About = [word.Id],
            FirstInFwLite = api => api.DeleteEntry(word.Guid),
            InFwLiteProject = fwLite => fwLite.RestoreEntry(word.Guid),
            Edited = null,
            Expected = null,
            Differences = _ => WithoutCitation(files, files.Owned(word, "LexemeForm")[0].Text("Form", files.Vernacular[0])).Select(other =>
                InSync(other, "DateModified (nothing else changed)", "", "The two are homographs for liblcm until the restored word has its citation form, so it numbers the other one, and takes the number away again")),
        };
    });

    private static IEnumerable<RawObject> WithoutCitation(RawProject files, string form) =>
        files.All("LexEntry").Where(e => files.Owned(e, "LexemeForm") is [var lexemeForm] && lexemeForm.Text("Form", files.Vernacular[0]) == form && e.Text("CitationForm", files.Vernacular[0]) == "");

    /// <summary>FieldWorks knows neither, so nothing may change, there or in FwLite.</summary>
    [Fact]
    public Task CommentsAndReviewedMark_Added() => Check(files =>
    {
        var word = HiddenData.Stems(files)[0];
        var meaning = files.Senses(word)[0];
        return new()
        {
            About = [],
            Edited = null,
            InFwLiteProject = async fwLite =>
            {
                await fwLite.SetUser("somebody");
                var api = fwLite.UserApi;
                foreach (var (type, id) in new[] { (SubjectType.Entry, word.Guid), (SubjectType.Sense, meaning.Guid), (SubjectType.ExampleSentence, files.Owned(meaning, "Examples")[0].Guid) })
                    await api.CreateCommentThread(new() { Id = Guid.NewGuid(), SubjectId = id, SubjectType = type }, new() { Id = Guid.NewGuid(), Text = "a comment" });
                var review = (await api.GetEntryReviews([word.Guid])).Single();
                (await api.MarkReviewed([new(word.Guid, review.Seen)])).Should().Be(1);
            },
        };
    });

    /// <summary>One text is edited, one is new and one is gone. Sena 3 only has such fields for words.</summary>
    [Fact]
    public Task CustomTexts_OfAMeaningAndAnExample() => Check(files =>
    {
        var word = HiddenData.Stems(files)[0];
        var sense = files.Senses(word)[0];
        var example = files.Owned(sense, "Examples")[0];
        var ws = files.Analysis[0];
        return Edit([word], async api =>
        {
            Guid Field(string className, string name) => CustomFieldDefinition.MakeId(className, "MultiUnicode", name);
            await api.SetCustomFieldTexts<Sense>(word.Guid, sense.Guid, [new(Field("LexSense", "edited"), ws, new RichString("edited", ws)), new(Field("LexSense", "gone"), ws, null), new(Field("LexSense", "new"), ws, new RichString("new", ws))]);
            await api.SetCustomFieldTexts<ExampleSentence>(word.Guid, example.Guid, [new(Field("LexExampleSentence", "edited"), ws, new RichString("edited", ws))]);
        }) with
        {
            FirstInFlex = flex =>
            {
                foreach (var name in new[] { "edited", "gone", "new" }) flex.Model.AddCustomField("LexSense", name, CellarPropertyType.MultiUnicode, 0, "", WritingSystemServices.kwsAnals, Guid.Empty);
                flex.Model.AddCustomField("LexExampleSentence", "edited", CellarPropertyType.MultiUnicode, 0, "", WritingSystemServices.kwsAnals, Guid.Empty);
                foreach (var name in new[] { "edited", "gone" }) flex.Set(flex.Get<ILexSense>(sense.Id), name, (ws, "text"));
                flex.Set(flex.Get<ILexExampleSentence>(example.Id), "edited", (ws, "text"));
            },
            ControlInFlex = flex =>
            {
                flex.Set(flex.Get<ILexSense>(sense.Id), "edited", (ws, "edited"));
                flex.Set(flex.Get<ILexSense>(sense.Id), "gone", (ws, ""));
                flex.Set(flex.Get<ILexSense>(sense.Id), "new", (ws, "new"));
                flex.Set(flex.Get<ILexExampleSentence>(example.Id), "edited", (ws, "edited"));
            },
        };
    });

    /// <summary>
    /// FwLite's list is flat, and a move in it never changes the tree of FieldWorks: the subsense that goes behind all others becomes the last one of its parent,
    /// and the meaning that goes between a parent and its subsenses stays at the top level, behind that parent.
    /// </summary>
    [Fact]
    public Task SubsenseAndMeaning_MovedInTheFlatList() => Check(files =>
    {
        var word = HiddenData.Stems(files).First(e => files.Senses(e).Length > 1);
        var (parent, last) = (files.Senses(word)[0], files.Senses(word)[^1]);
        Guid[] below = [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()];
        return Edit([word], async api =>
        {
            await api.MoveSense(word.Guid, below[0], new BetweenPosition(last.Guid, null));
            await api.MoveSense(word.Guid, last.Guid, new BetweenPosition(parent.Guid, below[1]));
        }) with
        {
            FirstInFlex = flex =>
            {
                foreach (var id in below)
                {
                    var subsense = flex.Cache.ServiceLocator.GetInstance<ILexSenseFactory>().Create(id, flex.Get<ILexSense>(parent.Id));
                    flex.Set(subsense, "Gloss", (files.Analysis[0], "below"));
                }
            },
            ControlInFlex = flex =>
            {
                var subsenses = flex.Get<ILexSense>(parent.Id).SensesOS;
                subsenses.Insert(subsenses.Count, flex.Get<ILexSense>($"{below[0]}"));
                flex.Get<ILexEntry>(word.Id).SensesOS.Insert(1, flex.Get<ILexSense>(last.Id));
            },
            Differences = _ =>
            [
                InFwLite(word.Id, "Entry.Senses", string.Join(' ', [parent.Id, $"{below[1]}", $"{below[2]}", $"{below[0]}", last.Id, .. word.References("Senses")[1..^1]]), "The sync puts FwLite's list in the order of the tree"),
            ],
        };
    });

    /// <summary>The meaning's subsenses go below the one that it becomes part of.</summary>
    [Fact]
    public Task MeaningWithSubsenses_CombinedInAMerge() => Check(files =>
    {
        const string fromFieldWorks = "FwLite copies the tree of FieldWorks, so it only knows the new parent after the sync";
        var (word, target) = (WholeProjectSubsenseTests.WithSubsenses(files)[0], HiddenData.Stems(files)[0]);
        var (sense, into) = (WholeProjectSubsenseTests.WithSubsense(files, word), files.Senses(target)[0]);
        return Edit([word, target], async api =>
        {
            var result = await Read(api, target);
            await api.MergeEntries(await Read(api, word), result, result.Copy(), new Dictionary<Guid, Guid> { [sense.Guid] = into.Guid });
        }) with
        {
            ControlInFlex = flex =>
            {
                flex.Get<ILexEntry>(target.Id).MergeObject(flex.Get<ILexEntry>(word.Id), true);
                flex.Get<ILexSense>(into.Id).MergeObject(flex.Get<ILexSense>(sense.Id), true);
            },
            Differences = _ =>
            [
                .. MergedMeanings(files, word, target),
                .. files.Senses(sense).Select(subsense => InFwLite(subsense.Id, "Sense.ParentSenseId", into.Id, fromFieldWorks)),
                InFwLite(target.Id, "Entry.Senses", string.Join(' ', files.Senses(target).SelectMany(s => s == into ? [s, .. files.Senses(sense)] : new[] { s }).Select(s => s.Id)), fromFieldWorks),
            ],
        };
    });
}
