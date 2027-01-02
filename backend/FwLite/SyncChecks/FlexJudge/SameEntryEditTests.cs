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

/// <summary>The edits of words that FLEx's edit screen makes, several in one test but each in a word or meaning of its own.</summary>
public class SameEntryEditTests(ITestOutputHelper output) : SameEditComparison(output)
{
    /// <summary>As people type them: composed, with stray whitespace, and emptied again.</summary>
    [Fact]
    [Compares(nameof(IMiniLcmApi.UpdateEntry), nameof(IMiniLcmApi.UpdateSense))]
    public Task Texts_Edited() => Check(SyncedProject.Untidy, (flex, files) =>
    {
        const string composed = " caf\u00e9  noir ", decomposed = " cafe\u0301  noir ";
        var (vernacular, analysis) = (files.Vernacular[0], files.Analysis[0]);
        var entries = files.PlainEntries()[..4];
        var (typed, cleared) = (flex.Get<ILexEntry>(entries[0].Id), flex.Get<ILexEntry>(entries[1].Id));
        flex.Set(typed.LexemeFormOA, "Form", (vernacular, decomposed), (files.Vernacular[1], decomposed));
        flex.Set(typed, "CitationForm", (vernacular, decomposed));
        flex.Set(typed, "LiteralMeaning", (analysis, decomposed));
        flex.Set(typed, "Comment", (analysis, decomposed));
        flex.Set(typed.SensesOS[0], "Gloss", (analysis, decomposed));
        flex.Set(typed.SensesOS[0], "Definition", (analysis, decomposed), (vernacular, decomposed));
        flex.Set(cleared, "CitationForm", (vernacular, ""));
        flex.Set(cleared, "LiteralMeaning", (analysis, ""));
        flex.Set(cleared, "Comment", (analysis, ""));
        flex.Set(cleared.SensesOS[0], "Gloss", (analysis, ""));
        flex.Set(cleared.SensesOS[0], "Definition", (analysis, ""));
        flex.Set(flex.Get<ILexEntry>(entries[2].Id).LexemeFormOA, "Form", (vernacular, ""));
        var styled = flex.Text("plain bold", analysis).GetBldr();
        styled.SetStrPropValue(6, 10, (int)SIL.LCModel.Core.KernelInterfaces.FwTextPropType.ktptNamedStyle, "Strong");
        flex.Get<ILexEntry>(entries[3].Id).Comment.set_String(flex.Ws(analysis), styled.GetString());
        return async api =>
        {
            await api.EditEntry(entries[0].Guid, e =>
            {
                e.LexemeForm[vernacular] = e.LexemeForm[files.Vernacular[1]] = composed;
                e.CitationForm[vernacular] = composed;
                e.LiteralMeaning[analysis] = new RichString(composed, analysis);
                e.Note[analysis] = new RichString(composed, analysis);
            });
            await EditSense(api, entries[0], s =>
            {
                s.Gloss[analysis] = composed;
                s.Definition[analysis] = new RichString(composed, analysis);
                s.Definition[vernacular] = new RichString(composed, vernacular);
            });
            await api.EditEntry(entries[1].Guid, e =>
            {
                e.CitationForm.Values.Remove(vernacular);
                e.LiteralMeaning.Remove(analysis);
                e.Note.Remove(analysis);
            });
            await EditSense(api, entries[1], s =>
            {
                s.Gloss.Values.Remove(analysis);
                s.Definition.Remove(analysis);
            });
            await api.EditEntry(entries[2].Guid, e => e.LexemeForm.Values.Remove(vernacular));
            await api.EditEntry(entries[3].Guid, e => e.Note[analysis] = new RichString([new RichSpan { Text = "plain ", Ws = analysis }, new RichSpan { Text = "bold", Ws = analysis, NamedStyle = "Strong" }]));
        };

        async Task EditSense(IMiniLcmApi api, RawObject entry, Action<Sense> edit)
        {
            var before = (await api.GetEntry(entry.Guid))!.Senses[0];
            var after = before.Copy();
            edit(after);
            await api.UpdateSense(entry.Guid, before, after);
        }
    }, first: flex =>
    {
        foreach (var entry in flex.Cache.LangProject.LexDbOA.Entries.Where(e => e.SensesOS.Count > 0).ToArray())
        {
            var (vernacular, analysis) = (flex.Cache.LangProject.DefaultVernacularWritingSystem.Id, flex.Cache.LangProject.DefaultAnalysisWritingSystem.Id);
            flex.Set(entry, "CitationForm", (vernacular, $"citation {entry.Guid}"));
            flex.Set(entry, "LiteralMeaning", (analysis, "old"));
            flex.Set(entry, "Comment", (analysis, "old"));
            flex.Set(entry.SensesOS[0], "Definition", (analysis, "old"));
        }
    });

    /// <summary>Within a family of morph types, which is all that FwLite allows</summary>
    [Fact]
    [Compares(nameof(IMiniLcmApi.UpdateEntry))]
    public Task MorphType_Changed() => Check(SyncedProject.Untidy, (flex, files) =>
    {
        var entries = files.PlainEntries()[..2];
        var types = new[] { (MoMorphTypeTags.kguidMorphPhrase, MorphTypeKind.Phrase), (MoMorphTypeTags.kguidMorphEnclitic, MorphTypeKind.Enclitic) };
        foreach (var (entry, (type, _)) in entries.Zip(types)) flex.Get<ILexEntry>(entry.Id).LexemeFormOA.MorphTypeRA = flex.Get<IMoMorphType>($"{type}");
        return async api =>
        {
            foreach (var (entry, (_, kind)) in entries.Zip(types)) await api.EditEntry(entry.Guid, e => e.MorphType = kind);
        };
    });

    [Fact]
    [Compares(nameof(IMiniLcmApi.AddPublication), nameof(IMiniLcmApi.RemovePublication), nameof(IMiniLcmApi.AddSemanticDomainToSense), nameof(IMiniLcmApi.RemoveSemanticDomainFromSense))]
    public Task PublicationsAndDomains_Edited() => Check(SyncedProject.Untidy, (flex, files) =>
    {
        var entry = files.PlainEntries()[0];
        var lexEntry = flex.Get<ILexEntry>(entry.Id);
        var publications = flex.Cache.LangProject.LexDbOA.PublicationTypesOA.PossibilitiesOS;
        var (added, removed) = (publications[^1], publications[0]);
        lexEntry.PublishIn.Add(added);
        lexEntry.PublishIn.Remove(removed);
        var domains = flex.Cache.LangProject.SemanticDomainListOA.PossibilitiesOS.OfType<ICmSemanticDomain>().ToArray();
        var sense = lexEntry.SensesOS[0];
        sense.SemanticDomainsRC.Add(domains[1]);
        sense.SemanticDomainsRC.Add(domains[2]);
        sense.SemanticDomainsRC.Remove(domains[0]);
        var (publicationIds, domainIds, senseId) = ((added.Guid, removed.Guid), domains.Select(d => d.Guid).ToArray(), sense.Guid);
        return async api =>
        {
            await api.AddPublication(entry.Guid, publicationIds.Item1);
            await api.RemovePublication(entry.Guid, publicationIds.Item2);
            foreach (var id in domainIds[1..3]) await api.AddSemanticDomainToSense(senseId, (await api.GetSemanticDomain(id))!);
            await api.RemoveSemanticDomainFromSense(senseId, domainIds[0]);
        };
    }, first: flex =>
    {
        var domain = (ICmSemanticDomain)flex.Cache.LangProject.SemanticDomainListOA.PossibilitiesOS[0];
        foreach (var entry in flex.Cache.LangProject.LexDbOA.Entries.Where(e => e.SensesOS.Count > 0)) entry.SensesOS[0].SemanticDomainsRC.Add(domain);
    });

    /// <summary>Two words that get a type and lose the only one, and components that are moved and removed, the last one too.</summary>
    [Fact]
    [Compares(nameof(IMiniLcmApi.AddComplexFormType), nameof(IMiniLcmApi.RemoveComplexFormType), nameof(IMiniLcmApi.MoveComplexFormComponent), nameof(IMiniLcmApi.DeleteComplexFormComponent))]
    public Task ComplexForms_Edited()
    {
        Guid[] ids = [];
        return Check(SyncedProject.Untidy, (flex, files) =>
        {
            var entries = ids.Select(id => flex.Get<ILexEntry>($"{id}")).ToArray();
            var types = flex.Cache.LangProject.LexDbOA.ComplexEntryTypesOA.PossibilitiesOS.OfType<ILexEntryType>().ToArray();
            var refs = entries.Select(e => e.EntryRefsOS[0]).ToArray();
            refs[0].ComplexEntryTypesRS.Add(types[3]);
            refs[0].ComplexEntryTypesRS.Remove(types[1]);
            refs[1].ComplexEntryTypesRS.Remove(types[1]);
            // The arrows of FLEx's vector slices write the whole list again
            var components = refs[2].ComponentLexemesRS.ToArray();
            refs[2].ComponentLexemesRS.Replace(0, 3, [components[2], components[0], components[1]]);
            refs[3].ComponentLexemesRS.RemoveAt(0);
            refs[4].ComponentLexemesRS.Clear();
            foreach (var entry in entries) LeaveEntry(flex, entry);
            var typeIds = types.Select(t => t.Guid).ToArray();
            return async api =>
            {
                await api.AddComplexFormType(ids[0], typeIds[3]);
                await api.RemoveComplexFormType(ids[0], typeIds[1]);
                await api.RemoveComplexFormType(ids[1], typeIds[1]);
                var moved = (await api.GetEntry(ids[2]))!.Components;
                await api.MoveComplexFormComponent(moved[2], new BetweenPosition<ComplexFormComponent>(null, moved[0]));
                await api.DeleteComplexFormComponent((await api.GetEntry(ids[3]))!.Components[0]);
                foreach (var component in (await api.GetEntry(ids[4]))!.Components) await api.DeleteComplexFormComponent(component);
            };
        }, first: flex =>
        {
            var entries = UnlinkedEntries(flex, 8);
            ids = [.. entries[..5].Select(e => e.Guid)];
            foreach (var entry in entries[..5])
            {
                foreach (var component in entries[5..]) entry.AddComponent(component);
                entry.EntryRefsOS[0].ComplexEntryTypesRS.Replace(0, 1, [(ILexEntryType)flex.Cache.LangProject.LexDbOA.ComplexEntryTypesOA.PossibilitiesOS[1]]);
            }
        });
    }

    /// <summary>"Insert Variant", whose dialog always gives a type, and the fields of the variant</summary>
    [Fact]
    [Compares(nameof(IMiniLcmApi.CreateVariant), nameof(IMiniLcmApi.UpdateVariant), nameof(IMiniLcmApi.AddVariantType), nameof(IMiniLcmApi.RemoveVariantType), nameof(IMiniLcmApi.DeleteVariant))]
    public Task Variants_Edited()
    {
        Guid[] ids = [];
        return Check(SyncedProject.Untidy, (flex, files) =>
        {
            var analysis = files.Analysis[0];
            var entries = ids.Select(id => flex.Get<ILexEntry>($"{id}")).ToArray();
            var types = flex.Cache.LangProject.LexDbOA.VariantEntryTypesOA.PossibilitiesOS.OfType<ILexEntryType>().ToArray();
            var main = entries[0];
            // With a type, without one, and of a sense
            entries[1].MakeVariantOf(main, types[1]);
            entries[2].MakeVariantOf(main, null);
            entries[3].MakeVariantOf(main.SensesOS[0], types[2]);
            var old = entries[4..8].Select(e => e.EntryRefsOS.Single()).ToArray();
            old[0].VariantEntryTypesRS.Add(types[2]);
            old[0].VariantEntryTypesRS.Remove(types[1]);
            old[1].VariantEntryTypesRS.Remove(types[1]);
            old[2].HideMinorEntry = 1;
            flex.Set(old[2], "Summary", (analysis, "comment"));
            old[3].Delete();
            foreach (var entry in entries[1..8]) LeaveEntry(flex, entry);
            var (senseId, typeIds) = (main.SensesOS[0].Guid, types.Select(t => t.Guid).ToArray());
            return async api =>
            {
                var variantTypes = await api.GetVariantTypes().ToDictionaryAsync(t => t.Id);
                await api.CreateVariant(Link(1, null, variantTypes[typeIds[1]]));
                await api.CreateVariant(Link(2, null));
                await api.CreateVariant(Link(3, senseId, variantTypes[typeIds[2]]));
                await api.AddVariantType(await Old(4), typeIds[2]);
                await api.RemoveVariantType(await Old(4), typeIds[1]);
                await api.RemoveVariantType(await Old(5), typeIds[1]);
                var before = await Old(6);
                var after = before.Copy();
                after.HideMinorEntry = true;
                after.Comment[analysis] = new RichString("comment", analysis);
                await api.UpdateVariant(before, after);
                await api.DeleteVariant(await Old(7));

                async Task<Variant> Old(int entry) => (await api.GetEntry(ids[entry]))!.VariantOf.Single();
            };

            Variant Link(int entry, Guid? sense, params VariantType[] linkTypes) =>
                new() { Id = Guid.NewGuid(), VariantEntryId = ids[entry], MainEntryId = ids[0], MainSenseId = sense, Types = [.. linkTypes.Select(t => t.ToRef())] };
        }, first: flex =>
        {
            var type = (ILexEntryType)flex.Cache.LangProject.LexDbOA.VariantEntryTypesOA.PossibilitiesOS[1];
            var entries = UnlinkedEntries(flex, 8);
            ids = [.. entries.Select(e => e.Guid)];
            foreach (var entry in entries[4..]) entry.MakeVariantOf(entries[0], type);
        });
    }

    [Fact]
    [Compares(nameof(IMiniLcmApi.CreateSense), nameof(IMiniLcmApi.MoveSense), nameof(IMiniLcmApi.DeleteSense), nameof(IMiniLcmApi.DeleteEntry))]
    public Task Senses_Edited()
    {
        Guid[] ids = [];
        return Check(SyncedProject.Untidy, (flex, files) =>
        {
            var analysis = files.Analysis[0];
            var entries = ids.Select(id => flex.Get<ILexEntry>($"{id}")).ToArray();
            var senses = entries[0].SensesOS.Select(s => s.Guid).ToArray();
            var added = flex.Cache.ServiceLocator.GetInstance<ILexSenseFactory>().Create();
            entries[0].SensesOS.Insert(1, added);
            added.SandboxMSA = SandboxGenericMSA.Create(MsaType.kStem, null);
            flex.Set(added, "Gloss", (analysis, "new"));
            entries[0].SensesOS.Insert(0, flex.Get<ILexSense>($"{senses[2]}"));
            flex.Get<ILexSense>($"{senses[1]}").Delete();
            // Main entry of a variant, component of a complex form, and a complex form
            foreach (var entry in entries[1..3]) entry.Delete();
            var addedId = added.Guid;
            return async api =>
            {
                await api.CreateSense(ids[0], new() { Id = addedId, Gloss = { [analysis] = "new" } }, new BetweenPosition(senses[0], senses[1]));
                await api.MoveSense(ids[0], senses[2], new BetweenPosition(null, senses[0]));
                await api.DeleteSense(ids[0], senses[1]);
                foreach (var id in ids[1..3]) await api.DeleteEntry(id);
            };
        }, first: flex =>
        {
            var entries = UnlinkedEntries(flex, 6);
            ids = [.. entries.Select(e => e.Guid)];
            for (var i = 0; i < 2; i++) flex.Set(flex.Create<ILexSense>(entries[0], "Senses"), "Gloss", (flex.Cache.LangProject.DefaultAnalysisWritingSystem.Id, $"sense {i}"));
            entries[3].MakeVariantOf(entries[1], null);
            entries[4].AddComponent(entries[1]);
            entries[4].AddComponent(entries[5]);
            entries[2].AddComponent(entries[5]);
        });
    }

    [Fact]
    [Compares(nameof(IMiniLcmApi.CreateExampleSentence), nameof(IMiniLcmApi.UpdateExampleSentence), nameof(IMiniLcmApi.MoveExampleSentence), nameof(IMiniLcmApi.DeleteExampleSentence),
        nameof(IMiniLcmApi.AddTranslation), nameof(IMiniLcmApi.UpdateTranslation), nameof(IMiniLcmApi.RemoveTranslation))]
    public Task Examples_Edited()
    {
        Guid[] ids = [];
        return Check(SyncedProject.Untidy, (flex, files) =>
        {
            var (vernacular, analysis) = (files.Vernacular[0], files.Analysis[0]);
            var senses = ids.Select(id => flex.Get<ILexEntry>($"{id}").SensesOS[0]).ToArray();
            var examples = senses[0].ExamplesOS.ToArray();
            var translations = examples.Select(e => e.TranslationsOC.Single().Guid).ToArray();
            // "Insert Example" makes one without a translation, and "Insert Translation" adds it
            var added = flex.Cache.ServiceLocator.GetInstance<ILexExampleSentenceFactory>().Create();
            senses[0].ExamplesOS.Insert(1, added);
            var translation = flex.Cache.ServiceLocator.GetInstance<ICmTranslationFactory>().Create(added, flex.Get<ICmPossibility>($"{CmPossibilityTags.kguidTranFreeTranslation}"));
            flex.Set(translation, "Translation", (analysis, "new"));
            flex.Set(examples[0], "Example", (vernacular, "edited"));
            examples[0].Reference = flex.Text("edited", analysis);
            flex.Get<ICmTranslation>($"{translations[0]}").Translation.set_String(flex.Ws(analysis), flex.Text("edited", analysis));
            flex.Get<ICmTranslation>($"{translations[1]}").Delete();
            senses[0].ExamplesOS.Insert(0, examples[2]);
            senses[1].ExamplesOS.Insert(0, examples[3]);
            examples[4].Delete();
            var (sense, target, addedId, translationId, exampleIds) = (senses[0].Guid, senses[1].Guid, added.Guid, translation.Guid, examples.Select(e => e.Guid).ToArray());
            return async api =>
            {
                await api.CreateExampleSentence(ids[0], sense, new() { Id = addedId }, new BetweenPosition(exampleIds[0], exampleIds[1]));
                await api.AddTranslation(ids[0], sense, addedId, new() { Id = translationId, Text = { [analysis] = new RichString("new", analysis) } });
                var before = (await api.GetEntry(ids[0]))!.Senses[0].ExampleSentences[0];
                var after = before.Copy();
                after.Sentence[vernacular] = new RichString("edited", vernacular);
                after.Reference = new RichString("edited", analysis);
                await api.UpdateExampleSentence(ids[0], sense, before, after);
                await api.UpdateTranslation(ids[0], sense, exampleIds[0], translations[0], new UpdateObjectInput<Translation>().Set(t => t.Text[analysis], new RichString("edited", analysis)));
                await api.RemoveTranslation(ids[0], sense, exampleIds[1], translations[1]);
                await api.MoveExampleSentence(ids[0], sense, exampleIds[2], new BetweenPosition(null, exampleIds[0]));
                await api.MoveExampleSentence(ids[1], target, exampleIds[3], new BetweenPosition(null, null), MoveKind.Reparent);
                await api.DeleteExampleSentence(ids[0], sense, exampleIds[4]);
            };
        }, first: flex =>
        {
            var entries = UnlinkedEntries(flex, 40).Where(e => e.SensesOS[0].ExamplesOS.Count == 0).Take(2).ToArray();
            ids = [.. entries.Select(e => e.Guid)];
            for (var i = 0; i < 5; i++)
            {
                var example = flex.Create<ILexExampleSentence>(entries[0].SensesOS[0], "Examples");
                flex.Set(example, "Example", (flex.Cache.LangProject.DefaultVernacularWritingSystem.Id, $"example {i}"));
                var translation = flex.Cache.ServiceLocator.GetInstance<ICmTranslationFactory>().Create(example, flex.Get<ICmPossibility>($"{CmPossibilityTags.kguidTranFreeTranslation}"));
                flex.Set(translation, "Translation", (flex.Cache.LangProject.DefaultAnalysisWritingSystem.Id, $"translation {i}"));
            }
        });
    }

    [Fact]
    [Compares(nameof(IMiniLcmApi.UpdatePicture), nameof(IMiniLcmApi.MovePicture), nameof(IMiniLcmApi.DeletePicture))]
    public Task Pictures_Edited()
    {
        Guid[] ids = [];
        return Check(SyncedProject.Untidy, (flex, files) =>
        {
            var vernacular = files.Vernacular[0];
            var senses = ids.Select(id => flex.Get<ILexEntry>($"{id}").SensesOS[0]).ToArray();
            var pictures = senses[0].PicturesOS.ToArray();
            flex.Set(pictures[0], "Caption", (vernacular, "edited"));
            senses[0].PicturesOS.Insert(0, pictures[1]);
            senses[1].PicturesOS.Insert(0, pictures[2]);
            var (sense, target, pictureIds) = (senses[0].Guid, senses[1].Guid, pictures.Select(p => p.Guid).ToArray());
            pictures[3].Delete();
            return async api =>
            {
                var before = (await api.GetEntry(ids[0]))!.Senses[0].Pictures[0];
                var after = before.Copy();
                after.Caption[vernacular] = new RichString("edited", vernacular);
                await api.UpdatePicture(ids[0], sense, before, after);
                await api.MovePicture(ids[0], sense, pictureIds[1], new BetweenPosition(null, pictureIds[0]));
                await api.MovePicture(ids[1], target, pictureIds[2], new BetweenPosition(null, null), MoveKind.Reparent);
                await api.DeletePicture(ids[0], sense, pictureIds[3]);
            };
        }, first: flex =>
        {
            PictureTests.AddMissingFile(flex);
            var entries = UnlinkedEntries(flex, 40).Where(e => e.SensesOS[0].PicturesOS.Count == 0).Take(2).ToArray();
            ids = [.. entries.Select(e => e.Guid)];
            for (var i = 0; i < 4; i++)
            {
                var picture = flex.Create<ICmPicture>(entries[0].SensesOS[0], "Pictures");
                flex.Set(picture, "Caption", (flex.Cache.LangProject.DefaultVernacularWritingSystem.Id, $"caption {i}"));
                picture.PictureFileRA = flex.Cache.LangProject.PicturesOC.First().FilesOC.First();
            }
        });
    }

    /// <summary>FLEx's "Insert Allomorph" (Slice.InsertObject), and then the text typed. Allomorphs aren't synced, so FwLite only adds them in a FieldWorks project.</summary>
    [Fact]
    [Compares(nameof(IMiniLcmApi.AddAllomorph))]
    public Task Allomorphs_Added()
    {
        Guid prefix = default;
        return Check(SyncedProject.Untidy, (flex, files) =>
        {
            const string composed = "caf\u00e9", decomposed = "cafe\u0301";
            var (first, second) = (files.Vernacular[0], files.Vernacular[1]);
            var stem = UnlinkedEntries(flex, 1)[0];
            var (stemForm, prefixForm) = (Insert(stem, MoStemAllomorphTags.kClassId), Insert(flex.Get<ILexEntry>($"{prefix}"), MoAffixAllomorphTags.kClassId));
            flex.Set(stemForm, "Form", (first, decomposed));
            flex.Set(prefixForm, "Form", (first, decomposed), (second, "im"));
            var (stemId, stemFormId, prefixFormId) = (stem.Guid, stemForm.Guid, prefixForm.Guid);
            return async api =>
            {
                await api.AddAllomorph(stemId, stemFormId, new() { [first] = composed }, MorphTypeKind.Stem);
                await api.AddAllomorph(prefix, prefixFormId, new() { [first] = composed, [second] = "im" }, MorphTypeKind.Prefix);
            };

            IMoForm Insert(ILexEntry entry, int classId) => flex.Get<IMoForm>($"{flex.Cache.ServiceLocator.GetObject(
                flex.Data.MakeNewObject(classId, entry.Hvo, LexEntryTags.kflidAlternateForms, entry.AlternateFormsOS.Count)).Guid}");
        }, first: flex =>
        {
            var entry = flex.CreateEntry();
            var form = flex.Cache.ServiceLocator.GetInstance<IMoAffixAllomorphFactory>().Create();
            entry.LexemeFormOA = form;
            form.MorphTypeRA = flex.Get<IMoMorphType>($"{MoMorphTypeTags.kguidMorphPrefix}");
            foreach (var ws in flex.Cache.LangProject.CurrentVernacularWritingSystems.Take(2)) flex.Set(form, "Form", (ws.Id, "in"));
            prefix = entry.Guid;
        }, onlyInFieldWorksProject: true);
    }

    /// <summary>LexEntryChangeHandler.Fixup, which FLEx's edit screen calls when the user goes to another word</summary>
    private static void LeaveEntry(ProjectEditor flex, ILexEntry entry)
    {
        foreach (var entryRef in entry.EntryRefsOS.ToArray())
        {
            var types = entryRef.RefType == LexEntryRefTags.krtVariant ? entryRef.VariantEntryTypesRS : entryRef.ComplexEntryTypesRS;
            if (types.Count > 0) continue;
            if (entryRef.ComponentLexemesRS.Count == 0) entryRef.Delete();
            else types.Add(flex.Get<ILexEntryType>($"{(entryRef.RefType == LexEntryRefTags.krtVariant ? LexEntryTypeTags.kguidLexTypeUnspecifiedVar : LexEntryTypeTags.kguidLexTypeUnspecifiedComplexForm)}"));
        }
    }

    /// <summary>Stems with a form and a sense that no other word is linked to</summary>
    private static ILexEntry[] UnlinkedEntries(ProjectEditor flex, int count) =>
        [.. flex.Cache.LangProject.LexDbOA.Entries.Where(e => e.LexemeFormOA?.MorphTypeRA?.Guid == MoMorphTypeTags.kguidMorphStem && e.SensesOS.Count > 0
            && e.LexemeFormOA.Form.VernacularDefaultWritingSystem.Length > 0 && e.EntryRefsOS.Count == 0 && !e.ReferringObjects.OfType<ILexEntryRef>().Any())
            .OrderBy(e => e.Guid).Take(count)];
}
