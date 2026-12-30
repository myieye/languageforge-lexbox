using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.LCModel;
using SIL.LCModel.DomainServices;
using SyncChecks.Checks;
using SyncChecks.GeneratedProjects;
using SyncChecks.Projects;
using SyncChecks.RawFwData;
using Xunit.Abstractions;

namespace SyncChecks.Footprint;

/// <summary>
/// Edits words of a real project that have all that FwLite doesn't show, see <see cref="HiddenData"/>. Of all the objects in the project, the sync may only change those that the edit is about,
/// and in them only what FwLite supports. What else it does, or does otherwise than FLEx, is in <see cref="Scenario.Differences"/> with its exact value.
/// </summary>
public abstract class WholeProjectTests(ITestOutputHelper output) : FootprintTests(output)
{
    protected Task Check(Func<RawProject, Scenario> createScenario, [System.Runtime.CompilerServices.CallerMemberName] string name = "") =>
        Check(SyncedProject.Sena3WithHiddenData, createScenario, name);

    protected static Scenario Edit(RawObject[] about, Func<IMiniLcmApi, Task> inFwLite) =>
        new() { About = [.. about.Select(o => o.Id)], InFwLite = inFwLite, Edited = null, Expected = null };

    protected static RightDifference InSync(RawObject obj, string property, string value, string why) => new(Side.Sync, new(obj.Id, $"{obj.Class}.{property}", value), why);
    protected static RightDifference OnlyInFlex(RawObject obj, string property, string value, string why) => new(Side.OnlyFlex, new(obj.Id, $"{obj.Class}.{property}", value), why);
    protected static RightDifference InFwLite(string id, string subject, string value, string why) => new(Side.FwLite, new(id, subject, value), why);

    /// <summary>LibLCM joins the texts of two objects that it merges. FwLite writes those that the user chose, here those of the one that stays.</summary>
    protected static IEnumerable<RightDifference> ChosenTexts(RawObject source, RawObject target)
    {
        string[] properties = target.Class == "LexEntry" ? ["CitationForm", "LiteralMeaning", "Comment"] : ["Gloss", "Definition"];
        foreach (var (part, value) in source.Parts.Where(p => properties.Contains(p.Key.Property) && p.Key.WritingSystem is not null && p.Value.Value != ""))
        {
            var kept = target.Text(part.Property, part.WritingSystem!);
            if (kept != value.Value) yield return OnlyInFlex(target, $"{part.Property}[{part.WritingSystem}]", kept == "" ? value.Value : $"{kept}{(target.Class == "LexEntry" ? "" : ";")} {value.Value}", "FwLite writes the texts that were chosen");
        }
    }

    /// <summary>FwLite joins custom texts too, but with a separator that people can see.</summary>
    protected static IEnumerable<RightDifference> CustomTexts(RawObject source, RawObject target)
    {
        foreach (var (part, value) in source.Parts.Where(p => p.Key.Property.StartsWith(PropertyPart.CustomFieldPrefix) && p.Key.WritingSystem is not null && p.Value.Value != ""))
        {
            var kept = target.Text(part.Property, part.WritingSystem!);
            if (kept == "" || kept == value.Value) continue;
            yield return InSync(target, $"(custom field)[{part.WritingSystem}]", $"{kept}; {value.Value}", "FwLite puts a semicolon between them");
            yield return OnlyInFlex(target, $"(custom field)[{part.WritingSystem}]", $"{kept} {value.Value}", "FwLite puts a semicolon between them");
        }
    }

    /// <summary>An unordered list after something was added to it and removed from it</summary>
    protected static string Collection(IEnumerable<string> ids) => string.Join(' ', ids.Order(StringComparer.Ordinal));

    /// <summary>FwLite's lists are flat, so its user deletes one item. FLEx deletes all below it too, and asks first.</summary>
    /// <param name="users">What refers to such items</param>
    protected static IEnumerable<RightDifference> KeptItemsBelow(RawProject files, RawObject item, params (string Class, string Property)[] users)
    {
        const string why = "Only the item itself goes, and those below it move up";
        var parent = files.Objects[item.OwnerId!];
        var list = parent.Class == "CmPossibilityList" ? "Possibilities" : "SubPossibilities";
        var siblings = parent.References(list);
        var children = item.References("SubPossibilities");
        yield return InSync(parent, list, string.Join(' ', siblings.SelectMany(id => id == item.Id ? children : [id])), why);
        yield return OnlyInFlex(parent, list, string.Join(' ', siblings.Where(id => id != item.Id)), why);
        foreach (var child in children) yield return InSync(files.Objects[child], "(owner)", parent.Id, why);
        foreach (var deleted in children.SelectMany(id => Deleted(files, files.Objects[id], Side.OnlyFlex, why))) yield return deleted;
        var below = children.SelectMany(id => files.WithOwned(files.Objects[id])).Select(o => o.Id).ToHashSet();
        foreach (var (type, property) in users)
        {
            foreach (var user in files.All(type).Where(o => o != item && !below.Contains(o.Id) && o.References(property).Any(below.Contains)))
            {
                var left = user.References(property).Where(id => !below.Contains(id) && id != item.Id);
                yield return OnlyInFlex(user, property, PropertyValue.IsUnordered(type, property) ? Collection(left) : string.Join(' ', left), why);
            }
        }
    }

    protected static string JsonList(string id) => $"[\n  \"{id}\"\n]";

    protected static IEnumerable<RawObject> ReversalsOf(RawProject files, RawObject sense) => files.All("ReversalIndexEntry").Where(r => r.References("Senses").Contains(sense.Id));

    /// <summary>All that liblcm deletes together with an object</summary>
    protected static IEnumerable<RightDifference> Deleted(RawProject files, RawObject obj, Side side, string why) =>
        files.WithOwned(obj).Select(o => new RightDifference(side, new(o.Id, $"{o.Class}.{RawComparison.Deleted}", o.OwnerId ?? ""), why));

    protected static IEnumerable<RawObject> WordsWith(RawProject files, string property, string id) => files.All("WfiMorphBundle").Where(b => b.References(property).Contains(id));

    /// <summary>With the citation forms joined, the word that stays is no homograph any more. With the one that was chosen, it still is.</summary>
    private static IEnumerable<RightDifference> OtherHomograph(RawProject files, RawObject source, RawObject target)
    {
        const string why = "The word that stays keeps its citation form, and so its homograph";
        var ws = files.Vernacular[0];
        if (target.Value("HomographNumber") == "0" || source.Text("CitationForm", ws) == "") yield break;
        var other = files.All("LexEntry").Single(e => e != target && e.Value("HomographNumber") != "0" && Headword(e) == Headword(target));
        foreach (var homograph in new[] { target, other }) yield return OnlyInFlex(homograph, "HomographNumber", "0", why);
        yield return InSync(other, "DateModified (nothing else changed)", "", "liblcm changes its number when it joins the texts, and back when the chosen one is written");

        string Headword(RawObject entry) => entry.Text("CitationForm", ws) is { Length: > 0 } citation ? citation : files.Owned(entry, "LexemeForm")[0].Text("Form", ws);
    }

    /// <summary>For a merge of two words that also merges the first sense of one into that of the other</summary>
    protected static IEnumerable<RightDifference> MergedMeanings(RawProject files, RawObject source, RawObject target)
    {
        var (from, into) = (files.Senses(source)[0], files.Senses(target)[0]);
        var (oldInfo, newInfo) = (from.References("MorphoSyntaxAnalysis")[0], into.References("MorphoSyntaxAnalysis")[0]);
        foreach (var word in WordsWith(files, "Msa", oldInfo).Where(b => b.References("Sense").Contains(from.Id)))
            yield return InSync(word, "Msa", newInfo, "liblcm leaves the grammatical info of the sense that is gone, or none. The sense that stays has this one");
        foreach (var difference in ChosenTexts(source, target).Concat(CustomTexts(source, target)).Concat(ChosenTexts(from, into)).Concat(OtherHomograph(files, source, target))) yield return difference;
        foreach (var reversal in ReversalsOf(files, from))
            yield return InFwLite(reversal.Id, "ReversalEntry.SenseIds", JsonList(into.Id), "FwLite only reads reversal entries, so the sync brings what FLEx does with them");
    }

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
        }) with
        {
            // The edit changes homograph numbers, also of a word that nobody edited
            ControlInFlex = flex =>
            {
                foreach (var entry in words.Select(w => flex.Get<ILexEntry>(w.Id)))
                {
                    flex.Set(entry.LexemeFormOA, "Form", (vernacular, entry.LexemeFormOA.Form.VernacularDefaultWritingSystem.Text + "x"));
                    flex.Set(entry, "CitationForm", (vernacular, "edited"));
                    foreach (var property in new[] { "LiteralMeaning", "Comment" }) flex.Set(entry, property, (analysis, "edited"));
                    foreach (var sense in entry.AllSenses)
                    {
                        foreach (var property in new[] { "Gloss", "Definition" }) flex.Set(sense, property, (analysis, "edited"));
                        foreach (var picture in sense.PicturesOS) flex.Set(picture, "Caption", (vernacular, "edited"));
                        foreach (var example in sense.ExamplesOS)
                        {
                            flex.Set(example, "Example", (vernacular, "edited"));
                            example.Reference = flex.Text("edited", analysis);
                        }
                    }
                }
            },
        };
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
        return Edit(words, async api => await Merge(api, words[0], words[1])) with { ControlInFlex = flex => Merge(flex, words[0], words[1]), Differences = _ => [.. ChosenTexts(words[0], words[1]), .. CustomTexts(words[0], words[1])] };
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
        return Edit(words, api => api.UndoMergeEntries(words[0].Guid)) with { FirstInFwLite = api => Merge(api, words[0], words[1]), Differences = merged => TakenApart(files, merged, words[0], words[1], files.Senses(words[0])) };
    });

    /// <summary>
    /// The word that comes back gets copies of the forms and grammatical info that its meanings and their words in texts use, as when meanings move to a new word in FLEx.
    /// What FwLite doesn't know, such as its pronunciations and the other word's copy of its forms, stays with the other word.
    /// </summary>
    /// <param name="moved">The meanings that only moved. One that became part of another meaning is new to FLEx.</param>
    internal static IEnumerable<RightDifference> TakenApart(RawProject original, RawProject merged, RawObject source, RawObject target, IEnumerable<RawObject> moved)
    {
        const string why = "The word that comes back has a copy";
        yield return InSync(target, "MorphoSyntaxAnalyses", Collection(target.References("MorphoSyntaxAnalyses")), "It only has its own grammatical info again");
        foreach (var info in merged.Owned(merged.Objects[target.Id], "MorphoSyntaxAnalyses").Where(i => !target.References("MorphoSyntaxAnalyses").Contains(i.Id)))
            foreach (var deleted in Deleted(merged, info, Side.Sync, "None of its meanings uses it any more")) yield return deleted;
        foreach (var (part, _) in source.Parts.Where(p => p.Key.Property.StartsWith(PropertyPart.CustomFieldPrefix) && p.Key.WritingSystem is not null && p.Value.Value != ""))
            yield return InSync(target, $"(custom field)[{part.WritingSystem}]", target.Text(part.Property, part.WritingSystem!), "It only has its own text again");
        foreach (var sense in moved)
        {
            yield return InSync(sense, "MorphoSyntaxAnalysis", "new MoStemMsa", why);
            foreach (var word in WordsWith(original, "Sense", sense.Id))
            {
                yield return InSync(word, "Msa", "new MoStemMsa", why);
                var isLexemeForm = source.References("LexemeForm").Contains(word.References("Morph")[0]);
                yield return InSync(word, "Morph", ObjectChange.NewId(isLexemeForm ? "MoStemAllomorph" : RawObject.OtherAllomorphClass), why);
            }
        }
    }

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
            Differences = _ => MergedMeanings(files, words[0], words[1]),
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
        var edited = "";
        return Edit([word], async api =>
        {
            var entry = await Read(api, word);
            var (field, texts) = entry.CustomFields!.Texts.First();
            var ws = texts.First().Key;
            edited = ws.Code;
            await api.SetCustomFieldTexts<Entry>(entry.Id, entry.Id, [new(field, ws, new RichString("edited", ws))]);
        }) with
        {
            // liblcm also writes the element in another way than the older version that this project comes from
            ControlInFlex = flex =>
            {
                var entry = flex.Get<ILexEntry>(word.Id);
                flex.Data.SetString(entry.Hvo, flex.Property(entry, word.Parts.Keys.Single(p => p.Property.StartsWith(PropertyPart.CustomFieldPrefix)).Property[PropertyPart.CustomFieldPrefix.Length..]), flex.Text("edited", edited));
            },
        };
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
        }) with
        {
            Differences = _ => words.Select(w => InSync(w, "MorphoSyntaxAnalyses",
                $"{Collection(w.References("MorphoSyntaxAnalyses"))} {(w == words[^1] ? "new MoInflAffMsa new MoUnclassifiedAffixMsa" : "new MoStemMsa new MoStemMsa")}",
                "Each new meaning has its own grammatical info: that of the others has a stratum, slots or features that nobody chose for it")),
        };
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
        }) with
        {
            Differences = moved =>
            [
                .. new[] { (sense, "MorphoSyntaxAnalysis") }.Concat(WordsWith(files, "Sense", sense.Id).SelectMany(w => new[] { (w, "Morph"), (w, "Msa") }))
                    .Select(r => InSync(r.Item1, r.Item2, r.Item1.References(r.Item2)[0], "As it was before the first move")),
                InSync(words[1], "MorphoSyntaxAnalyses", Collection(words[1].References("MorphoSyntaxAnalyses")), "As it was before the first move"),
                .. Deleted(moved, moved.Reference(moved.Objects[sense.Id], "MorphoSyntaxAnalysis")!, Side.Sync, "The copy that the first move made"),
            ],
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
        var parts = new Dictionary<Guid, Guid>();
        var words = HiddenData.Stems(files)[..2].Append(HiddenData.Affixes(files)[0]).ToArray();
        return Edit(words, async api =>
        {
            foreach (var word in words)
            {
                var sense = (await Read(api, word)).Senses[0];
                parts[sense.Id] = (await api.GetPartsOfSpeech().FirstAsync(p => p.Id != sense.PartOfSpeechId)).Id;
                await api.SetSensePartOfSpeech(sense.Id, parts[sense.Id]);
            }
        }) with
        {
            ControlInFlex = flex =>
            {
                foreach (var (id, part) in parts)
                {
                    var sense = flex.Get<ILexSense>($"{id}");
                    sense.SandboxMSA = SandboxGenericMSA.Create(sense.GetDesiredMsaType(), flex.Get<IPartOfSpeech>($"{part}"));
                }
            },
            Differences = _ => WithChangedPartsOfSpeech(files, words, parts),
        };
    });

    /// <summary>The words in texts have the right part of speech either way.</summary>
    private static IEnumerable<RightDifference> WithChangedPartsOfSpeech(RawProject files, RawObject[] words, Dictionary<Guid, Guid> parts)
    {
        const string why = "No other meaning uses this grammatical info. FwLite changes it, and FLEx's own code replaces it";
        const string features = "FLEx's own code leaves an empty list of features behind";
        const string created = "new MoInflAffMsa", stemInfo = "new MoStemMsa";
        var affix = words[^1];
        var sense = files.Senses(affix)[0];
        var info = files.Reference(sense, "MorphoSyntaxAnalysis")!;
        yield return InSync(info, "PartOfSpeech", $"{parts[sense.Guid]}", why);
        yield return InSync(info, "Slots", "", why);
        yield return InSync(info, "InflFeats", "", why);
        yield return OnlyInFlex(info, "(deleted)", affix.Id, why);
        yield return OnlyInFlex(affix, "MorphoSyntaxAnalyses", $"{Collection(affix.References("MorphoSyntaxAnalyses").Where(id => id != info.Id))} {created}", why);
        yield return OnlyInFlex(sense, "MorphoSyntaxAnalysis", created, why);
        foreach (var word in WordsWith(files, "Msa", info.Id)) yield return OnlyInFlex(word, "Msa", created, why);
        yield return new(Side.OnlyFlex, new(created, "MoInflAffMsa.(created)", affix.Id), why);
        yield return new(Side.OnlyFlex, new(created, "MoInflAffMsa.PartOfSpeech", $"{parts[sense.Guid]}"), why);
        yield return new(Side.OnlyFlex, new(stemInfo, "MoStemMsa.MsFeatures", "new FsFeatStruc"), features);
        yield return new(Side.OnlyFlex, new("new FsFeatStruc", "FsFeatStruc.(created)", stemInfo), features);
        yield return new(Side.OnlyFlex, new("new FsFeatStruc", "FsFeatStruc.Type", files.Owned(files.Reference(files.Senses(words[0])[0], "MorphoSyntaxAnalysis")!, "MsFeatures")[0].References("Type")[0]), features);
    }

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
        return Edit([complexForm], async api => await api.DeleteComplexFormComponent((await Read(api, complexForm)).Components[1])) with
        {
            Differences = _ =>
            {
                var link = files.Owned(complexForm, "EntryRefs")[0];
                return [InSync(link, "ShowComplexFormsIn", string.Join(' ', link.References("ShowComplexFormsIn").Except([link.References("ComponentLexemes")[1]])), "It can't be shown under a word that isn't part of it")];
            },
        };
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
        }) with
        {
            Differences = _ =>
            [
                InSync(word, "EntryRefs", ObjectChange.NewId(RawObject.VariantClass), "The new link"),
            ],
        };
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
        }) with { ControlInFlex = flex => flex.Get<ILexEntry>(target.Id).MergeObject(flex.Get<ILexEntry>(main.Id), true), Differences = _ => [.. ChosenTexts(main, target), .. CustomTexts(main, target)] };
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
        }) with
        {
            ControlInFlex = flex =>
            {
                foreach (var item in new[] { part, domain, morphType, publication, complexFormType }) flex.Set(flex.Get<ICmObject>(item.Id), "Name", (analysis, "renamed"));
            },
        };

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
        }) with
        {
            Differences = _ =>
            [
                .. new[] { "PartOfSpeech", "CmSemanticDomain", "LexEntryType" }.Select(type =>
                {
                    var list = files.All("CmPossibilityList").Single(l => files.Owned(l, "Possibilities") is [{ } first, ..] && first.Class == type && !IsVariantTypes(files, l));
                    return InSync(list, "Possibilities", $"{string.Join(' ', list.References("Possibilities"))} {ObjectChange.NewId(type)}", "The new item is the last one");
                }),
            ],
        };
    });

    private static bool IsVariantTypes(RawProject files, RawObject list) => files.All("LexDb").Single().References("VariantEntryTypes").Contains(list.Id);

    /// <summary>FLEx puts every word in a new publication, and FwLite none. So sync has to leave all of them out, and nothing else.</summary>
    [Fact]
    public Task Publication_Created() => Check(files =>
    {
        var publication = Guid.NewGuid();
        return Edit([.. files.All("LexEntry")], api => api.CreatePublication(new() { Id = publication, Name = { [files.Analysis[0]] = "new" } })) with
        {
            ChosenIds = [publication],
            ControlInFlex = flex =>
            {
                var list = flex.Cache.LangProject.LexDbOA.PublicationTypesOA;
                var created = flex.Cache.ServiceLocator.GetInstance<ICmPossibilityFactory>().Create(publication, list);
                flex.Set(created, "Name", (files.Analysis[0], "new"));
                foreach (var entry in flex.Cache.LangProject.LexDbOA.Entries) entry.DoNotPublishInRC.Add(created);
            },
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
        return Edit([files.Objects[used]], api => api.DeleteSemanticDomain(Guid.Parse(used))) with { ControlInFlex = flex => flex.Get<ICmSemanticDomain>(used).Delete(), Differences = _ => KeptItemsBelow(files, files.Objects[used], ("LexSense", "SemanticDomains"), ("CmSemanticDomain", "RelatedDomains")) };
    });

    [Fact]
    public Task WritingSystem_CreatedAndReordered() => Check(files =>
    {
        string font = null!;
        return Edit([files.LangProject], async api =>
    {
        await api.CreateWritingSystem(new() { Id = Guid.NewGuid(), WsId = "sw", Name = "Swahili", Abbreviation = "Swa", Font = "Arial", Type = WritingSystemType.Analysis });
        var all = (await api.GetWritingSystems()).Analysis;
        await api.MoveWritingSystem(all[^1].WsId, WritingSystemType.Analysis, new(all[0].WsId, all[1].WsId));
    }) with
        {
            ControlInFlex = flex =>
            {
                flex.Cache.ServiceLocator.WritingSystemManager.GetOrSet("sw", out var ws);
                flex.Cache.ServiceLocator.WritingSystems.AnalysisWritingSystems.Add(ws);
                flex.Cache.ServiceLocator.WritingSystems.CurrentAnalysisWritingSystems.Insert(1, ws);
                ws.Abbreviation = "Swa";
                font = ws.DefaultFontName;
            },
            Differences = _ => [InFwLite("Analysis sw", "WritingSystem.Font", font, "FLEx chooses the font for the language, not FwLite")],
        };
    });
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
            Differences = _ => MergedMeanings(files, source, target),
        };
    }, $"{nameof(MeaningsWithAnalysesWithoutSense_Merged)}({itStays})");

    private Task Merge(Func<RawProject, (RawObject Source, RawObject Target)> choose, [System.Runtime.CompilerServices.CallerMemberName] string name = "") => Check(files =>
    {
        var (source, target) = choose(files);
        return Edit([source, target], async api =>
        {
            var into = await Read(api, target);
            await api.MergeEntries(await Read(api, source), into, into.Copy());
        }) with { ControlInFlex = flex => flex.Get<ILexEntry>(target.Id).MergeObject(flex.Get<ILexEntry>(source.Id), true), Differences = _ => [.. ChosenTexts(source, target), .. CustomTexts(source, target)] };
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
            Differences = _ => [.. WithoutItsSubsenses(files, word, sense, target), .. AtTheTopLevel(files, sense)],
        };
    });

    private static IEnumerable<RightDifference> WithoutItsSubsenses(RawProject files, RawObject word, RawObject sense, RawObject target)
    {
        const string stays = "FwLite's list is flat, so its user moves one meaning. FLEx moves the ones below it too";
        const string info = "FLEx takes grammatical info for the same if only the stratum and slots differ, so the meaning gets those of the other word";
        yield return InSync(sense, "Senses", "", stays);
        yield return OnlyInFlex(word, "Senses", string.Join(' ', word.References("Senses").Where(id => id != sense.Id)), stays);
        yield return InSync(sense, "MorphoSyntaxAnalysis", "new MoStemMsa", info);
        yield return InSync(target, "MorphoSyntaxAnalyses", $"{Collection(target.References("MorphoSyntaxAnalyses"))} new MoStemMsa", info);
        yield return OnlyInFlex(sense, "MorphoSyntaxAnalysis", target.References("MorphoSyntaxAnalyses").Single(), info);
        yield return OnlyInFlex(word, "MorphoSyntaxAnalyses", "", stays);
        foreach (var deleted in Deleted(files, files.Reference(sense, "MorphoSyntaxAnalysis")!, Side.OnlyFlex, stays)) yield return deleted;
        foreach (var subsense in files.Senses(sense))
        {
            const string lost = "liblcm loses the grammatical info of subsenses that move along";
            yield return OnlyInFlex(subsense, "MorphoSyntaxAnalysis", "", lost);
            yield return OnlyInFlex(subsense, "(part of speech)", "", lost);
        }
    }

    /// <summary>FwLite copies the tree of FieldWorks. The sync moves the subsenses up there, so their owner is the word, which "LexSense.(owner)" checks.</summary>
    private static IEnumerable<RightDifference> AtTheTopLevel(RawProject files, RawObject sense) =>
        files.Senses(sense).Select(subsense => InFwLite(subsense.Id, "Sense.ParentSenseId", "", "In FieldWorks it has no parent any more"));

    /// <summary>The user deletes one meaning, and sees that the others stay.</summary>
    [Fact]
    public Task MeaningWithSubsenses_Deleted() => Check(files =>
    {
        var word = WithSubsenses(files)[0];
        var sense = WithSubsense(files, word);
        return Edit([word], api => api.DeleteSense(word.Guid, sense.Guid)) with { Differences = _ => AtTheTopLevel(files, sense) };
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
        }) with { ControlInFlex = flex => flex.Get<ILexEntry>(target.Id).MergeObject(flex.Get<ILexEntry>(word.Id), true), Differences = _ => [.. ChosenTexts(word, target), .. CustomTexts(word, target)] };
    });

    internal static RawObject[] WithSubsenses(RawProject files) => [.. files.All("LexEntry").Where(e => files.Senses(e).Any(s => files.Senses(s).Length > 0))];

    internal static RawObject WithSubsense(RawProject files, RawObject entry) => files.Senses(entry).First(s => files.Senses(s).Length > 0);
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
        }) with
        {
            InFlex = flex => EditHiddenData(flex, files, words),
            ControlInFlex = flex => flex.Get<ILexEntry>(words[1].Id).MergeObject(flex.Get<ILexEntry>(words[0].Id), true),
            Differences = edited => [.. ChosenTexts(edited.Objects[words[0].Id], edited.Objects[words[1].Id]), .. CustomTexts(edited.Objects[words[0].Id], edited.Objects[words[1].Id])],
        };
    });

    [Fact]
    public Task WordsMergedInFlex_MeaningAddedAndEditedInFwLite() => Check(files =>
    {
        var words = HiddenData.Stems(files)[..2];
        return Edit(words, async api =>
        {
            await api.CreateSense(words[0].Guid, new() { Id = Guid.NewGuid(), Gloss = { [files.Analysis[0]] = "new" } });
            await api.EditEntry(words[0], e => e.Senses[0].Gloss[files.Analysis[0]] = "edited");
        }) with
        {
            InFlex = flex => flex.Get<ILexEntry>(words[1].Id).MergeObject(flex.Get<ILexEntry>(words[0].Id), true),
            Differences = merged =>
            [
                InSync(merged.Objects[words[1].Id], "MorphoSyntaxAnalyses", $"{Collection(merged.Objects[words[1].Id].References("MorphoSyntaxAnalyses"))} new MoStemMsa", "The new meaning has empty grammatical info, as in FLEx"),
            ],
        };
    });

    [Fact]
    public Task MeaningMovedInFlex_PartOfSpeechChangedInFwLite() => Check(files =>
    {
        var words = HiddenData.Stems(files).Where(e => files.Senses(e).Length > 1).Take(2).ToArray();
        var sense = files.Senses(words[0])[0];
        var part = Guid.Empty;
        return Edit(words, async api =>
        {
            var current = (await Read(api, words[0])).Senses[0].PartOfSpeechId;
            part = (await api.GetPartsOfSpeech().FirstAsync(p => p.Id != current)).Id;
            await api.SetSensePartOfSpeech(sense.Guid, part);
        }) with
        {
            Differences = moved =>
            {
                const string why = "The meaning has its own copy after the move, so that changes. The features aren't valid for the new part of speech";
                var info = moved.Reference(moved.Objects[sense.Id], "MorphoSyntaxAnalysis")!;
                return [InSync(info, "PartOfSpeech", $"{part}", why), InSync(info, "MsFeatures", "", why), .. Deleted(moved, moved.Owned(info, "MsFeatures")[0], Side.Sync, why)];
            },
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
        }) with
        {
            ControlInFlex = flex =>
            {
                var target = flex.Get<ILexEntry>(words[1].Id);
                target.SensesOS.Insert(target.SensesOS.Count, flex.Get<ILexSense>(files.Senses(words[0])[0].Id));
            },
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
