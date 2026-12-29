using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.LCModel;
using SyncChecks.Checks;
using SyncChecks.GeneratedProjects;
using SyncChecks.Projects;
using SyncChecks.RawFwData;
using Xunit.Abstractions;

namespace SyncChecks.Footprint;

/// <summary>
/// Edits words of a real project that have all that FwLite doesn't show, see <see cref="HiddenData"/>. Of all the objects in the project, the sync may only change those that the edit is about,
/// and in them only what <see cref="Scenario.UnseenIn"/> names besides what FwLite supports.
/// </summary>
public abstract class WholeProjectTests(ITestOutputHelper output) : FootprintTests(output)
{
    protected const string GrammaticalInfo = "LexSense.MorphoSyntaxAnalysis", GrammaticalInfos = "LexEntry.MorphoSyntaxAnalyses";

    protected Task Check(Func<RawProject, Scenario> createScenario, [System.Runtime.CompilerServices.CallerMemberName] string name = "") =>
        Check(SyncedProject.Sena3WithHiddenData, createScenario, name);

    protected static Scenario Edit(RawObject[] about, Func<IMiniLcmApi, Task> inFwLite, params string[] unseen) =>
        new() { About = [.. about.Select(o => o.Id)], InFwLite = inFwLite, Edited = null, Expected = null, UnseenIn = unseen };

    protected static Task<Entry> Read(IMiniLcmApi api, RawObject entry) => Read(api, entry.Guid);

    protected static async Task<Entry> Read(IMiniLcmApi api, Guid id) => await api.GetEntry(id) ?? throw new InvalidOperationException("FwLite doesn't have the entry");
}

public class WholeProjectWordTests(ITestOutputHelper output) : WholeProjectTests(output)
{
    [Fact]
    public Task NoEdit() => Check(_ => new() { About = [], Edited = null });

    [Fact]
    public Task Texts_Edited() => Check(files =>
    {
        // Not homographs, because others would get another number
        var words = HiddenData.Stems(files).Where(e => e.Value("HomographNumber") == "0").Take(3).Concat(HiddenData.Affixes(files)[..1]).ToArray();
        var (vernacular, analysis) = (files.Vernacular[0], files.Analysis[0]);
        return Edit(words, async api =>
        {
            foreach (var word in words)
            {
                await api.EditEntry(word, e =>
                {
                    e.LexemeForm[vernacular] += "x";
                    e.CitationForm[vernacular] = "edited";
                    e.LiteralMeaning[analysis] = new RichString("edited", analysis);
                    e.Note[analysis] = new RichString("edited", analysis);
                    foreach (var sense in e.Senses)
                    {
                        sense.Gloss[analysis] = "edited";
                        sense.Definition[analysis] = new RichString("edited", analysis);
                        foreach (var example in sense.ExampleSentences)
                        {
                            example.Sentence[vernacular] = new RichString("edited", vernacular);
                            example.Reference = new RichString("edited", analysis);
                        }
                        foreach (var picture in sense.Pictures) picture.Caption[vernacular] = new RichString("edited", vernacular);
                    }
                });
            }
        });
    });

    [Fact]
    public Task Word_Created() => Check(files => Edit([], api => api.CreateEntry(new()
    {
        Id = Guid.NewGuid(),
        MorphType = MorphTypeKind.Stem,
        LexemeForm = { [files.Vernacular[0]] = "a new word" },
        Senses = [new() { Id = Guid.NewGuid(), Gloss = { [files.Analysis[0]] = "new" } }],
    })));

    [Fact]
    public Task MorphType_Changed() => Check(files =>
    {
        var words = HiddenData.Stems(files)[..2];
        return Edit(words, async api =>
        {
            foreach (var word in words) await api.EditEntry(word, e => e.MorphType = e.MorphType == MorphTypeKind.Root ? MorphTypeKind.Stem : MorphTypeKind.Root);
        });
    });

    [Fact]
    public Task Word_DeletedAndRestoredBeforeTheSync() => Check(files => new()
    {
        About = [],
        InFwLiteProject = async fwLite =>
        {
            var words = HiddenData.Stems(files)[..2].Append(HiddenData.ComplexForm(files)).Append(HiddenData.Variant(files));
            foreach (var word in words)
            {
                await fwLite.UserApi.DeleteEntry(word.Guid);
                await fwLite.RestoreEntry(word.Guid);
            }
        },
        Edited = null,
        Expected = null,
    });

    /// <summary>Everything that pointed to them has to lose the reference, and nothing else.</summary>
    [Fact]
    public Task Words_Deleted() => Check(files =>
    {
        var words = HiddenData.Stems(files)[..2].Append(HiddenData.Affixes(files)[0]).ToArray();
        return Edit(words, async api =>
        {
            foreach (var word in words) await api.DeleteEntry(word.Guid);
        }) with { ControlInFlex = flex => { foreach (var word in words) flex.Get<ILexEntry>(word.Id).Delete(); } };
    });

    [Fact]
    public Task Words_Merged() => Check(files =>
    {
        var words = HiddenData.Stems(files)[..2];
        return Edit(words, async api => await Merge(api, words[0], words[1])) with { ControlInFlex = flex => Merge(flex, words[0], words[1]) };
    });

    [Fact]
    public Task Words_MergedAndUndoneBeforeTheSync() => Check(files =>
    {
        var words = HiddenData.Stems(files)[..2];
        return Edit([], async api =>
        {
            await Merge(api, words[0], words[1]);
            await api.UndoMergeEntries(words[0].Guid);
        });
    });

    [Fact]
    public Task Words_MergedAndUndoneAfterTheSync() => Check(files =>
    {
        var words = HiddenData.Stems(files)[..2];
        return Edit(words, api => api.UndoMergeEntries(words[0].Guid)) with { FirstInFwLite = api => Merge(api, words[0], words[1]) };
    });

    /// <summary>Two words into one, and a meaning into another</summary>
    [Fact]
    public Task WordsAndMeanings_Merged() => Check(files =>
    {
        var words = HiddenData.Stems(files)[..2];
        return Edit(words, async api =>
        {
            var (source, target) = (await Read(api, words[0]), await Read(api, words[1]));
            await api.MergeEntries(source, target, target.Copy(), new Dictionary<Guid, Guid> { [source.Senses[0].Id] = target.Senses[0].Id });
        }) with
        {
            ControlInFlex = flex =>
            {
                Merge(flex, words[0], words[1]);
                flex.Get<ILexSense>(files.Senses(words[1])[0].Id).MergeObject(flex.Get<ILexSense>(files.Senses(words[0])[0].Id), true);
            },
        };
    });

    [Fact]
    public Task Publications_Edited() => Check(files =>
    {
        var words = HiddenData.Stems(files)[..2];
        return Edit(words, async api =>
        {
            var publication = await api.GetPublications().FirstAsync();
            foreach (var word in words) await api.EditEntry(word, e => e.PublishIn = e.PublishIn.Any(p => p.Id == publication.Id) ? [] : [publication]);
        });
    });

    [Fact]
    public Task CustomTexts_Edited() => Check(files =>
    {
        var word = files.All("LexEntry").First(e => e.HasCustomFields);
        return Edit([word], async api =>
        {
            var entry = await Read(api, word);
            var (field, texts) = entry.CustomFields!.Texts.First();
            var ws = texts.First().Key;
            await api.SetCustomFieldTexts<Entry>(entry.Id, entry.Id, [new(field, ws, new RichString("edited", ws))]);
        }, "LexEntry.(custom field)");
    });

    private static void Merge(ProjectEditor flex, RawObject source, RawObject target) => flex.Get<ILexEntry>(target.Id).MergeObject(flex.Get<ILexEntry>(source.Id), true);

    private static async Task Merge(IMiniLcmApi api, RawObject source, RawObject target)
    {
        var (from, into) = (await Read(api, source), await Read(api, target));
        await api.MergeEntries(from, into, into.Copy());
    }
}

public class WholeProjectMeaningTests(ITestOutputHelper output) : WholeProjectTests(output)
{
    [Fact]
    public Task Meanings_Created() => Check(files =>
    {
        var words = HiddenData.Stems(files)[..2].Append(HiddenData.Affixes(files)[0]).ToArray();
        return Edit(words, async api =>
        {
            foreach (var word in words)
            {
                var partOfSpeech = (await Read(api, word)).Senses[0].PartOfSpeechId;
                await api.CreateSense(word.Guid, new() { Id = Guid.NewGuid(), Gloss = { [files.Analysis[0]] = "same part of speech" }, PartOfSpeechId = partOfSpeech });
                await api.CreateSense(word.Guid, new() { Id = Guid.NewGuid(), Gloss = { [files.Analysis[0]] = "none" } });
            }
        }, GrammaticalInfos);
    });

    [Fact]
    public Task Meanings_Reordered() => Check(files =>
    {
        var word = WithTwoMeanings(files)[0];
        return Edit([word], async api =>
        {
            var senses = (await Read(api, word)).Senses;
            await api.MoveSense(word.Guid, senses[0].Id, new BetweenPosition(senses[^1].Id, null));
        });
    });

    [Fact]
    public Task Meaning_MovedToAnotherWord() => Check(files =>
    {
        var words = WithTwoMeanings(files)[..2];
        return Edit(words, async api =>
        {
            var (from, to) = (await Read(api, words[0]), await Read(api, words[1]));
            await api.MoveSense(to.Id, from.Senses[0].Id, new BetweenPosition(to.Senses[^1].Id, null), MoveKind.Reparent);
        }) with
        {
            ControlInFlex = flex =>
            {
                var target = flex.Get<ILexEntry>(words[1].Id);
                target.SensesOS.Insert(target.SensesOS.Count, flex.Get<ILexSense>(files.Senses(words[0])[0].Id));
            },
        };
    });

    [Fact]
    public Task Meaning_MovedAndMovedBackAfterTheSync() => Check(files =>
    {
        var words = WithTwoMeanings(files)[..2];
        var sense = files.Senses(words[0])[0];
        return Edit(words, async api =>
        {
            var from = await Read(api, words[0]);
            await api.MoveSense(from.Id, sense.Guid, new BetweenPosition(null, from.Senses[0].Id), MoveKind.Reparent);
        }, GrammaticalInfo, GrammaticalInfos) with
        {
            FirstInFwLite = async api => await api.MoveSense(words[1].Guid, sense.Guid, new BetweenPosition((await Read(api, words[1])).Senses[^1].Id, null), MoveKind.Reparent),
        };
    });

    [Fact]
    public Task Meaning_Deleted() => Check(files =>
    {
        var words = WithTwoMeanings(files)[..2];
        return Edit(words, async api =>
        {
            foreach (var word in words) await api.DeleteSense(word.Guid, files.Senses(word)[0].Guid);
        }) with { ControlInFlex = flex => { foreach (var word in words) flex.Get<ILexSense>(files.Senses(word)[0].Id).Delete(); } };
    });

    [Fact]
    public Task PartOfSpeech_Changed() => Check(files =>
    {
        var words = HiddenData.Stems(files)[..2].Append(HiddenData.Affixes(files)[0]).ToArray();
        return Edit(words, async api =>
        {
            foreach (var word in words)
            {
                var sense = (await Read(api, word)).Senses[0];
                await api.SetSensePartOfSpeech(sense.Id, (await api.GetPartsOfSpeech().FirstAsync(p => p.Id != sense.PartOfSpeechId)).Id);
            }
        }, GrammaticalInfo, GrammaticalInfos);
    });

    [Fact]
    public Task SemanticDomains_Edited() => Check(files =>
    {
        var words = HiddenData.Stems(files)[..2];
        return Edit(words, async api =>
        {
            var domains = await api.GetSemanticDomains().Take(3).ToArrayAsync();
            foreach (var word in words) await api.EditEntry(word, e => e.Senses[0].SemanticDomains = [domains[2]]);
        });
    });

    [Fact]
    public Task Examples_CreatedReorderedMovedAndDeleted() => Check(files =>
    {
        var word = WithTwoMeanings(files)[0];
        return Edit([word], async api =>
        {
            var senses = (await Read(api, word)).Senses;
            await api.CreateExampleSentence(word.Guid, senses[0].Id, new() { Id = Guid.NewGuid(), Sentence = { [files.Vernacular[0]] = new RichString("new", files.Vernacular[0]) } }, new(null, senses[0].ExampleSentences[0].Id));
            await api.MoveExampleSentence(word.Guid, senses[1].Id, senses[0].ExampleSentences[0].Id, new BetweenPosition(null, senses[1].ExampleSentences[0].Id), MoveKind.Reparent);
            await api.DeleteExampleSentence(word.Guid, senses[1].Id, senses[1].ExampleSentences[0].Id);
        });
    });

    [Fact]
    public Task Pictures_CreatedReorderedMovedAndDeleted() => Check(files =>
    {
        var word = WithTwoMeanings(files)[0];
        return Edit([word], async api =>
        {
            var senses = (await Read(api, word)).Senses;
            await api.CreatePicture(word.Guid, senses[0].Id, new() { Id = Guid.NewGuid(), MediaUri = senses[0].Pictures[0].MediaUri, Caption = { [files.Vernacular[0]] = new RichString("new", files.Vernacular[0]) } });
            await api.MovePicture(word.Guid, senses[1].Id, senses[0].Pictures[0].Id, new BetweenPosition(null, senses[1].Pictures[0].Id), MoveKind.Reparent);
            await api.DeletePicture(word.Guid, senses[1].Id, senses[1].Pictures[0].Id);
        });
    });

    private static RawObject[] WithTwoMeanings(RawProject files) => [.. HiddenData.Stems(files).Where(e => files.Senses(e).Length > 1)];
}

public class WholeProjectLinkTests(ITestOutputHelper output) : WholeProjectTests(output)
{
    [Fact]
    public Task Component_AddedToAComplexForm() => Check(files =>
    {
        var (complexForm, component) = (HiddenData.ComplexForm(files), HiddenData.Stems(files)[0]);
        return Edit([complexForm], api => api.CreateComplexFormComponent(new() { Id = Guid.NewGuid(), ComplexFormEntryId = complexForm.Guid, ComponentEntryId = component.Guid })) with
        {
            ControlInFlex = flex => flex.Get<ILexEntry>(complexForm.Id).AddComponent(flex.Get<ILexEntry>(component.Id)),
        };
    });

    [Fact]
    public Task Components_Reordered() => Check(files =>
    {
        var complexForm = HiddenData.ComplexForm(files);
        return Edit([complexForm], async api =>
        {
            var components = (await Read(api, complexForm)).Components;
            await api.MoveComplexFormComponent(components[0], new BetweenPosition<ComplexFormComponent>(components[^1], null));
        });
    });

    [Fact]
    public Task Component_Deleted() => Check(files =>
    {
        var complexForm = HiddenData.ComplexForm(files);
        return Edit([complexForm], async api => await api.DeleteComplexFormComponent((await Read(api, complexForm)).Components[1]), "LexEntryRef.ShowComplexFormsIn");
    });

    [Fact]
    public Task Variant_CreatedEditedAndDeleted() => Check(files =>
    {
        var (word, main, variant) = (HiddenData.Stems(files)[0], HiddenData.Stems(files)[1], HiddenData.Variant(files));
        return Edit([word, variant], async api =>
        {
            await api.CreateVariant(new() { Id = Guid.NewGuid(), VariantEntryId = word.Guid, MainEntryId = main.Guid });
            var before = (await Read(api, variant)).VariantOf[0];
            var after = before.Copy();
            after.HideMinorEntry = !before.HideMinorEntry;
            await api.UpdateVariant(before, after);
        }, "LexEntry.EntryRefs", "LexEntryRef(variant).HideMinorEntry");
    });

    [Fact]
    public Task MainEntryWithVariants_MergedIntoAnotherWord() => Check(files =>
    {
        var main = files.Objects[OwnerEntry(files, files.Owned(HiddenData.Variant(files), "EntryRefs")[0].References("ComponentLexemes")[0])];
        var target = HiddenData.Stems(files)[0];
        return Edit([main, target], async api =>
        {
            var (from, into) = (await Read(api, main), await Read(api, target));
            await api.MergeEntries(from, into, into.Copy());
        }) with { ControlInFlex = flex => flex.Get<ILexEntry>(target.Id).MergeObject(flex.Get<ILexEntry>(main.Id), true) };
    });

    private static string OwnerEntry(RawProject files, string id) => files.Objects[id] is { Class: not "LexEntry" } obj ? OwnerEntry(files, obj.OwnerId!) : id;
}

public class WholeProjectListTests(ITestOutputHelper output) : WholeProjectTests(output)
{
    [Fact]
    public Task ListItems_Renamed() => Check(files =>
    {
        var analysis = files.Analysis[0];
        var (part, domain, morphType) = (files.All("PartOfSpeech").First(), files.All("CmSemanticDomain").First(), files.All("MoMorphType").First());
        var publication = files.All(RawObject.PublicationClass).First();
        var complexFormType = files.Objects[files.Owned(HiddenData.ComplexForm(files), "EntryRefs")[0].References("ComplexEntryTypes")[0]];
        return Edit([part, domain, morphType, publication, complexFormType], async api =>
        {
            await Rename((await api.GetPartOfSpeech(part.Guid))!, p => p.Copy(), p => p.Name[analysis] = "renamed", api.UpdatePartOfSpeech);
            await Rename((await api.GetSemanticDomain(domain.Guid))!, p => p.Copy(), p => p.Name[analysis] = "renamed", api.UpdateSemanticDomain);
            await Rename((await api.GetMorphType(morphType.Guid))!, p => p.Copy(), p => p.Name[analysis] = "renamed", api.UpdateMorphType);
            await Rename((await api.GetPublication(publication.Guid))!, p => p.Copy(), p => p.Name[analysis] = "renamed", api.UpdatePublication);
            await Rename((await api.GetComplexFormType(complexFormType.Guid))!, p => p.Copy(), p => p.Name[analysis] = "renamed", api.UpdateComplexFormType);
        });

        static async Task Rename<T>(T before, Func<T, T> copy, Action<T> edit, Func<T, T, IMiniLcmApi?, Task<T>> update)
        {
            var after = copy(before);
            edit(after);
            await update(before, after, null);
        }
    });

    [Fact]
    public Task ListItems_Created() => Check(files =>
    {
        var analysis = files.Analysis[0];
        return Edit([], async api =>
        {
            await api.CreatePartOfSpeech(new() { Id = Guid.NewGuid(), Name = { [analysis] = "new" } });
            await api.CreateSemanticDomain(new() { Id = Guid.NewGuid(), Code = "9.9.9", Name = { [analysis] = "new" }, Abbreviation = { [analysis] = "9.9.9" } });
            await api.CreateComplexFormType(new() { Id = Guid.NewGuid(), Name = new() { [analysis] = "new" } });
        });
    });

    /// <summary>FLEx puts every word in a new publication, and FwLite none. So sync has to leave all of them out, and nothing else.</summary>
    [Fact]
    public Task Publication_Created() => Check(files =>
    {
        var publication = Guid.NewGuid();
        return Edit([.. files.All("LexEntry")], api => api.CreatePublication(new() { Id = publication, Name = { [files.Analysis[0]] = "new" } })) with
        {
            ChosenIds = [publication],
        };
    });

    /// <summary>One that senses, word analyses and inflectional templates use</summary>
    [Fact]
    public Task PartOfSpeechInUse_Deleted() => Check(files =>
    {
        var part = files.All("PartOfSpeech").First(p => p.OwnedObjects.ContainsKey("AffixTemplates") && !p.OwnedObjects.ContainsKey("SubPossibilities"));
        return Edit([part], api => api.DeletePartOfSpeech(part.Guid)) with { ControlInFlex = flex => flex.Get<IPartOfSpeech>(part.Id).Delete() };
    });

    [Fact]
    public Task SemanticDomainInUse_Deleted() => Check(files =>
    {
        var used = files.All("LexSense").SelectMany(s => s.References("SemanticDomains")).First();
        return Edit([files.Objects[used]], api => api.DeleteSemanticDomain(Guid.Parse(used))) with { ControlInFlex = flex => flex.Get<ICmSemanticDomain>(used).Delete() };
    });

    [Fact]
    public Task WritingSystem_CreatedAndReordered() => Check(files => Edit([files.LangProject], async api =>
    {
        await api.CreateWritingSystem(new() { Id = Guid.NewGuid(), WsId = "sw", Name = "Swahili", Abbreviation = "Swa", Font = "Arial", Type = WritingSystemType.Analysis });
        var all = (await api.GetWritingSystems()).Analysis;
        await api.MoveWritingSystem(all[^1].WsId, WritingSystemType.Analysis, new(all[0].WsId, all[1].WsId));
    }, "LangProject.AnalysisWss"));
}

/// <summary>Merges in which the two words have more between them than their own data</summary>
public class WholeProjectMergeTests(ITestOutputHelper output) : WholeProjectTests(output)
{
    [Fact]
    public Task Affixes_Merged() => Merge(files => (HiddenData.Affixes(files)[0], HiddenData.Affixes(files)[1]));

    [Fact]
    public Task RelatedWords_Merged() => Merge(files =>
    {
        var senses = files.All("LexReference").Select(r => r.References("Targets")).First(t => t.Length == 2 && files.Objects[t[0]].Class == "LexEntry" && t.All(id => HiddenData.Stems(files).Any(e => e.Id == id)));
        return (files.Objects[senses[0]], files.Objects[senses[1]]);
    });

    [Fact]
    public Task ComplexForm_MergedIntoAnotherWord() => Merge(files => (HiddenData.ComplexForm(files), HiddenData.Stems(files)[0]));

    [Fact]
    public Task Variant_MergedIntoItsMainEntry() => Merge(files =>
    {
        var variant = files.All("LexEntry").First(e => files.Owned(e, "EntryRefs") is [{ Class: RawObject.VariantClass } r] && files.Objects[r.References("ComponentLexemes")[0]].Class == "LexEntry" && e.OwnedObjects.ContainsKey("Pronunciations"));
        return (variant, files.Objects[files.Owned(variant, "EntryRefs")[0].References("ComponentLexemes")[0]]);
    });

    /// <summary>Of the words with an analysis that names only the grammatical info and no sense, one stays and one goes.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task MeaningsWithAnalysesWithoutSense_Merged(bool itStays) => Check(files =>
    {
        var infos = files.All("WfiMorphBundle").Where(b => !b.Has("Sense")).SelectMany(b => b.References("Msa")).ToHashSet();
        var used = HiddenData.Stems(files).First(e => infos.Overlaps(files.Senses(e)[0].References("MorphoSyntaxAnalysis")));
        var other = HiddenData.Stems(files).Last(e => e != used && !infos.Overlaps(files.Senses(e)[0].References("MorphoSyntaxAnalysis")));
        var (source, target) = itStays ? (other, used) : (used, other);
        return Edit([source, target], async api =>
        {
            var (from, into) = (await Read(api, source), await Read(api, target));
            await api.MergeEntries(from, into, into.Copy(), new Dictionary<Guid, Guid> { [from.Senses[0].Id] = into.Senses[0].Id });
        }) with
        {
            ControlInFlex = flex =>
            {
                flex.Get<ILexEntry>(target.Id).MergeObject(flex.Get<ILexEntry>(source.Id), true);
                flex.Get<ILexSense>(files.Senses(target)[0].Id).MergeObject(flex.Get<ILexSense>(files.Senses(source)[0].Id), true);
            },
        };
    }, $"{nameof(MeaningsWithAnalysesWithoutSense_Merged)}({itStays})");

    private Task Merge(Func<RawProject, (RawObject Source, RawObject Target)> choose, [System.Runtime.CompilerServices.CallerMemberName] string name = "") => Check(files =>
    {
        var (source, target) = choose(files);
        return Edit([source, target], async api =>
        {
            var into = await Read(api, target);
            await api.MergeEntries(await Read(api, source), into, into.Copy());
        }) with { ControlInFlex = flex => flex.Get<ILexEntry>(target.Id).MergeObject(flex.Get<ILexEntry>(source.Id), true) };
    }, name);
}

/// <summary>Words whose senses have subsenses, which FwLite shows as senses of the word</summary>
public class WholeProjectSubsenseTests(ITestOutputHelper output) : WholeProjectTests(output)
{
    [Fact]
    public Task MeaningWithSubsenses_MovedToAnotherWord() => Check(files =>
    {
        var (word, sense, target) = (WithSubsenses(files)[0], WithSubsense(files, WithSubsenses(files)[0]), HiddenData.Stems(files)[0]);
        return Edit([word, target], api => api.MoveSense(target.Guid, sense.Guid, new BetweenPosition(files.Senses(target)[^1].Guid, null), MoveKind.Reparent)) with
        {
            ControlInFlex = flex =>
            {
                var senses = flex.Get<ILexEntry>(target.Id).SensesOS;
                senses.Insert(senses.Count, flex.Get<ILexSense>(sense.Id));
            },
        };
    });

    /// <summary>The user deletes one meaning, and sees that the others stay.</summary>
    [Fact]
    public Task MeaningWithSubsenses_Deleted() => Check(files =>
    {
        var word = WithSubsenses(files)[0];
        return Edit([word], api => api.DeleteSense(word.Guid, WithSubsense(files, word).Guid));
    });

    [Fact]
    public Task Subsense_Deleted() => Check(files =>
    {
        var word = WithSubsenses(files)[0];
        var subsense = files.Senses(WithSubsense(files, word))[0];
        return Edit([word], api => api.DeleteSense(word.Guid, subsense.Guid)) with { ControlInFlex = flex => flex.Get<ILexSense>(subsense.Id).Delete() };
    });

    [Fact]
    public Task Word_MergedIntoAnother() => Check(files =>
    {
        var (word, target) = (WithSubsenses(files)[0], HiddenData.Stems(files)[0]);
        return Edit([word, target], async api =>
        {
            var into = await Read(api, target);
            await api.MergeEntries(await Read(api, word), into, into.Copy());
        }) with { ControlInFlex = flex => flex.Get<ILexEntry>(target.Id).MergeObject(flex.Get<ILexEntry>(word.Id), true) };
    });

    private static RawObject[] WithSubsenses(RawProject files) => [.. files.All("LexEntry").Where(e => files.Senses(e).Any(s => files.Senses(s).Length > 0))];

    private static RawObject WithSubsense(RawProject files, RawObject entry) => files.Senses(entry).First(s => files.Senses(s).Length > 0);
}

/// <summary>Edits in FLEx and FwLite before the same sync</summary>
public class WholeProjectBothSidesTests(ITestOutputHelper output) : WholeProjectTests(output)
{
    [Fact]
    public Task HiddenDataInFlex_TextsInFwLite() => Check(files =>
    {
        var words = HiddenData.Stems(files)[..2];
        return Edit(words, async api =>
        {
            foreach (var word in words) await api.EditEntry(word, e => e.Senses[0].Gloss[files.Analysis[0]] = "edited");
        }) with { InFlex = flex => EditHiddenData(flex, files, words) };
    });

    [Fact]
    public Task HiddenDataInFlex_WordsMergedInFwLite() => Check(files =>
    {
        var words = HiddenData.Stems(files)[..2];
        return Edit(words, async api =>
        {
            var (from, into) = (await Read(api, words[0]), await Read(api, words[1]));
            await api.MergeEntries(from, into, into.Copy());
        }) with { InFlex = flex => EditHiddenData(flex, files, words) };
    });

    [Fact]
    public Task WordsMergedInFlex_MeaningAddedAndEditedInFwLite() => Check(files =>
    {
        var words = HiddenData.Stems(files)[..2];
        return Edit(words, async api =>
        {
            await api.CreateSense(words[0].Guid, new() { Id = Guid.NewGuid(), Gloss = { [files.Analysis[0]] = "new" } });
            await api.EditEntry(words[0], e => e.Senses[0].Gloss[files.Analysis[0]] = "edited");
        }) with { InFlex = flex => flex.Get<ILexEntry>(words[1].Id).MergeObject(flex.Get<ILexEntry>(words[0].Id), true) };
    });

    [Fact]
    public Task MeaningMovedInFlex_PartOfSpeechChangedInFwLite() => Check(files =>
    {
        var words = HiddenData.Stems(files).Where(e => files.Senses(e).Length > 1).Take(2).ToArray();
        var sense = files.Senses(words[0])[0];
        return Edit(words, async api =>
        {
            var current = (await Read(api, words[0])).Senses[0].PartOfSpeechId;
            await api.SetSensePartOfSpeech(sense.Guid, (await api.GetPartsOfSpeech().FirstAsync(p => p.Id != current)).Id);
        }, GrammaticalInfo, GrammaticalInfos) with
        {
            InFlex = flex =>
            {
                var target = flex.Get<ILexEntry>(words[1].Id);
                target.SensesOS.Insert(target.SensesOS.Count, flex.Get<ILexSense>(sense.Id));
            },
        };
    });

    /// <summary>Grammatical info that only FLEx knows more of than its part of speech</summary>
    [Fact]
    public Task GrammaticalInfoInFlex_MeaningMovedInFwLite() => Check(files =>
    {
        var words = HiddenData.Stems(files).Where(e => files.Senses(e).Length > 1).Take(2).ToArray();
        return Edit(words, async api =>
        {
            var (from, to) = (await Read(api, words[0]), await Read(api, words[1]));
            await api.MoveSense(to.Id, from.Senses[0].Id, new BetweenPosition(to.Senses[^1].Id, null), MoveKind.Reparent);
        }, GrammaticalInfo, GrammaticalInfos) with
        {
            InFlex = flex => ((IMoStemMsa)flex.Get<ILexSense>(files.Senses(words[0])[0].Id).MorphoSyntaxAnalysisRA).StratumRA = null,
        };
    });

    private static void EditHiddenData(ProjectEditor flex, RawProject files, RawObject[] words)
    {
        foreach (var word in words.Select(w => flex.Get<ILexEntry>(w.Id)))
        {
            flex.Set(word, "Bibliography", (files.Analysis[0], "edited in FLEx"));
            flex.Set(word.AlternateFormsOS[^1], "Form", (files.Vernacular[0], "edited"));
            flex.Set(word.EtymologyOS[0], "Comment", (files.Analysis[0], "edited in FLEx"));
            flex.Set(word.SensesOS[0], "GeneralNote", (files.Analysis[0], "edited in FLEx"));
        }
    }
}
