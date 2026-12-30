using MiniLcm;
using MiniLcm.Models;
using MiniLcm.SyncHelpers;
using SIL.LCModel;
using SIL.LCModel.Core.KernelInterfaces;
using SIL.LCModel.DomainServices;
using SyncChecks.GeneratedProjects;
using SyncChecks.Projects;
using SyncChecks.RawFwData;
using Xunit.Abstractions;

namespace SyncChecks.FlexJudge;

/// <summary>Edits of the lists and writing systems, which FLEx's list screens and its writing system dialog make.</summary>
public class SameListEditTests(ITestOutputHelper output) : SameEditComparison(output)
{
    /// <summary>FLEx's list screens make an empty item, and the user types in its fields. People in FwLite give a part of speech no abbreviation, so it gets its name.</summary>
    [Fact]
    [Compares(nameof(IMiniLcmApi.CreatePartOfSpeech), nameof(IMiniLcmApi.CreatePublication), nameof(IMiniLcmApi.CreateSemanticDomain),
        nameof(IMiniLcmApi.CreateComplexFormType), nameof(IMiniLcmApi.CreateVariantType))]
    public Task ListItems_Created() => Check(SyncedProject.Untidy, (flex, files) =>
    {
        var ws = files.Analysis[0];
        var (project, lexDb) = (flex.Cache.LangProject, flex.Cache.LangProject.LexDbOA);
        var partOfSpeech = Insert(flex, project.PartsOfSpeechOA, PartOfSpeechTags.kClassId, ws, "new part of speech", abbreviation: "new part of speech");
        var publication = Insert(flex, lexDb.PublicationTypesOA, CmPossibilityTags.kClassId, ws, "new publication");
        var domain = Insert(flex, project.SemanticDomainListOA, CmSemanticDomainTags.kClassId, ws, "new domain", abbreviation: "9.9.9");
        flex.Set(flex.Get<ICmSemanticDomain>($"{domain}"), "Description", (ws, "description"));
        var complexFormType = Insert(flex, lexDb.ComplexEntryTypesOA, LexEntryTypeTags.kClassId, ws, "new complex form type");
        var variantType = Insert(flex, lexDb.VariantEntryTypesOA, LexEntryTypeTags.kClassId, ws, "new variant type");
        return async api =>
        {
            await api.CreatePartOfSpeech(new() { Id = partOfSpeech, Name = { [ws] = "new part of speech" } });
            await api.CreatePublication(new() { Id = publication, Name = { [ws] = "new publication" } });
            await api.CreateSemanticDomain(new()
            {
                Id = domain,
                Code = "9.9.9",
                Name = { [ws] = "new domain" },
                Abbreviation = { [ws] = "9.9.9" },
                Description = { [ws] = new RichString("description", ws) },
            });
            await api.CreateComplexFormType(new() { Id = complexFormType, Name = new() { [ws] = "new complex form type" } });
            await api.CreateVariantType(new() { Id = variantType, Name = new() { [ws] = "new variant type" } });
        };
    });

    [Fact]
    [Compares(nameof(IMiniLcmApi.UpdatePartOfSpeech), nameof(IMiniLcmApi.UpdatePublication), nameof(IMiniLcmApi.UpdateSemanticDomain),
        nameof(IMiniLcmApi.UpdateComplexFormType), nameof(IMiniLcmApi.UpdateVariantType), nameof(IMiniLcmApi.UpdateMorphType))]
    public Task ListItems_Edited() => Check(SyncedProject.Untidy, (flex, files) =>
    {
        var (ws, second) = (files.Analysis[0], files.Analysis[1]);
        var (project, lexDb) = (flex.Cache.LangProject, flex.Cache.LangProject.LexDbOA);
        var partOfSpeech = Rename(project.PartsOfSpeechOA);
        var publication = Rename(lexDb.PublicationTypesOA);
        var domain = Rename(project.SemanticDomainListOA);
        flex.Set(domain, "Abbreviation", (ws, "1.0"));
        flex.Set(domain, "Description", (ws, "decomposed e\u0301, composed \u00e9"));
        var complexFormType = Rename(lexDb.ComplexEntryTypesOA);
        var variantType = Rename(lexDb.VariantEntryTypesOA);
        var morphType = flex.Get<IMoMorphType>($"{MoMorphTypeTags.kguidMorphSuffix}");
        flex.Set(morphType, "Name", (ws, "renamed"));
        flex.Set(morphType, "Abbreviation", (ws, "rn"));
        (morphType.Prefix, morphType.Postfix) = ("+", "~");
        return async api =>
        {
            await Edit(await api.GetPartsOfSpeech().FirstAsync(p => p.Id == partOfSpeech.Guid), p => p.Copy(), p => EditName(p.Name), api.UpdatePartOfSpeech);
            await Edit(await api.GetPublications().FirstAsync(p => p.Id == publication.Guid), p => p.Copy(), p => EditName(p.Name), api.UpdatePublication);
            await Edit((await api.GetSemanticDomain(domain.Guid))!, d => d.Copy(), d =>
            {
                EditName(d.Name);
                d.Abbreviation[ws] = "1.0";
                d.Description[ws] = new RichString("decomposed e\u0301, composed \u00e9", ws);
            }, api.UpdateSemanticDomain);
            await Edit(await api.GetComplexFormTypes().FirstAsync(t => t.Id == complexFormType.Guid), t => t.Copy(), t => EditName(t.Name), api.UpdateComplexFormType);
            await Edit(await api.GetVariantTypes().FirstAsync(t => t.Id == variantType.Guid), t => t.Copy(), t => EditName(t.Name), api.UpdateVariantType);
            await Edit((await api.GetMorphType(morphType.Guid))!, m => m.Copy(), m =>
            {
                m.Name[ws] = "renamed";
                m.Abbreviation[ws] = "rn";
                (m.Prefix, m.Postfix) = ("+", "~");
            }, api.UpdateMorphType);
        };

        ICmPossibility Rename(ICmPossibilityList list)
        {
            var item = list.PossibilitiesOS[^1];
            flex.Set(item, "Name", (ws, "e\u0301 renamed"), (second, "second name"));
            return item;
        }

        void EditName(MultiString name) => (name[ws], name[second]) = ("\u00e9 renamed", "second name");
    });

    /// <summary>Items that something uses, without others below them: those stay in FwLite, where FLEx deletes them too.</summary>
    [Fact]
    [Compares(nameof(IMiniLcmApi.DeletePartOfSpeech), nameof(IMiniLcmApi.DeletePublication), nameof(IMiniLcmApi.DeleteSemanticDomain),
        nameof(IMiniLcmApi.DeleteComplexFormType), nameof(IMiniLcmApi.DeleteVariantType))]
    public Task UsedListItems_Deleted()
    {
        Guid[] ids = [];
        return Check(SyncedProject.Untidy, (flex, files) =>
        {
            foreach (var id in ids) flex.Get<ICmObject>($"{id}").Delete();
            return async api =>
            {
                await api.DeletePartOfSpeech(ids[0]);
                await api.DeletePublication(ids[1]);
                await api.DeleteSemanticDomain(ids[2]);
                await api.DeleteComplexFormType(ids[3]);
                await api.DeleteVariantType(ids[4]);
            };
        }, first: flex =>
        {
            var (project, lexDb) = (flex.Cache.LangProject, flex.Cache.LangProject.LexDbOA);
            var ws = project.DefaultAnalysisWritingSystem.Id;
            ids =
            [
                Insert(flex, project.PartsOfSpeechOA, PartOfSpeechTags.kClassId, ws, "used part of speech"),
                Insert(flex, lexDb.PublicationTypesOA, CmPossibilityTags.kClassId, ws, "used publication"),
                Insert(flex, project.SemanticDomainListOA, CmSemanticDomainTags.kClassId, ws, "used domain", abbreviation: "9.9"),
                Insert(flex, lexDb.ComplexEntryTypesOA, LexEntryTypeTags.kClassId, ws, "used complex form type"),
                Insert(flex, lexDb.VariantEntryTypesOA, LexEntryTypeTags.kClassId, ws, "used variant type"),
            ];
            var entries = lexDb.Entries.Where(e => e.SensesOS.Count > 0 && e.EntryRefsOS.Count == 0).OrderBy(e => e.Guid).Take(3).ToArray();
            entries[0].SensesOS[0].SandboxMSA = SandboxGenericMSA.Create(MsaType.kStem, flex.Get<IPartOfSpeech>($"{ids[0]}"));
            entries[0].DoNotPublishInRC.Remove(flex.Get<ICmPossibility>($"{ids[1]}"));
            entries[0].SensesOS[0].SemanticDomainsRC.Add(flex.Get<ICmSemanticDomain>($"{ids[2]}"));
            entries[1].AddComponent(entries[0]);
            entries[1].EntryRefsOS[0].ComplexEntryTypesRS.Add(flex.Get<ILexEntryType>($"{ids[3]}"));
            entries[2].MakeVariantOf(entries[0], flex.Get<ILexEntryType>($"{ids[4]}"));
            entries[2].EntryRefsOS[0].VariantEntryTypesRS.Add((ILexEntryType)lexDb.VariantEntryTypesOA.PossibilitiesOS[0]);
        });
    }

    /// <summary>One below another item is renamed, and another one, which a word uses, is deleted. FwLite shows these lists flat.</summary>
    [Fact]
    [Compares(nameof(IMiniLcmApi.UpdatePartOfSpeech), nameof(IMiniLcmApi.UpdateSemanticDomain), nameof(IMiniLcmApi.UpdateComplexFormType), nameof(IMiniLcmApi.UpdateVariantType),
        nameof(IMiniLcmApi.DeletePartOfSpeech), nameof(IMiniLcmApi.DeleteSemanticDomain), nameof(IMiniLcmApi.DeleteComplexFormType), nameof(IMiniLcmApi.DeleteVariantType))]
    public Task NestedListItems_RenamedAndDeleted()
    {
        Guid[] renamed = [], deleted = [];
        return Check(SyncedProject.Untidy, (flex, files) =>
        {
            var ws = files.Analysis[0];
            foreach (var id in renamed) flex.Set(flex.Get<ICmObject>($"{id}"), "Name", (ws, "renamed"));
            foreach (var id in deleted) flex.Get<ICmObject>($"{id}").Delete();
            return async api =>
            {
                await Edit(await api.GetPartsOfSpeech().FirstAsync(p => p.Id == renamed[0]), p => p.Copy(), p => p.Name[ws] = "renamed", api.UpdatePartOfSpeech);
                await Edit((await api.GetSemanticDomain(renamed[1]))!, d => d.Copy(), d => d.Name[ws] = "renamed", api.UpdateSemanticDomain);
                await Edit(await api.GetComplexFormTypes().FirstAsync(t => t.Id == renamed[2]), t => t.Copy(), t => t.Name[ws] = "renamed", api.UpdateComplexFormType);
                await Edit(await api.GetVariantTypes().FirstAsync(t => t.Id == renamed[3]), t => t.Copy(), t => t.Name[ws] = "renamed", api.UpdateVariantType);
                await api.DeletePartOfSpeech(deleted[0]);
                await api.DeleteSemanticDomain(deleted[1]);
                await api.DeleteComplexFormType(deleted[2]);
                await api.DeleteVariantType(deleted[3]);
            };
        }, first: flex =>
        {
            var (project, lexDb) = (flex.Cache.LangProject, flex.Cache.LangProject.LexDbOA);
            var ws = project.DefaultAnalysisWritingSystem.Id;
            (ICmPossibilityList List, int ClassId)[] lists =
            [
                (project.PartsOfSpeechOA, PartOfSpeechTags.kClassId),
                (project.SemanticDomainListOA, CmSemanticDomainTags.kClassId),
                (lexDb.ComplexEntryTypesOA, LexEntryTypeTags.kClassId),
                (lexDb.VariantEntryTypesOA, LexEntryTypeTags.kClassId),
            ];
            var parents = lists.Select((l, i) => flex.Get<ICmPossibility>($"{Insert(flex, l.List, l.ClassId, ws, "parent", abbreviation: $"9.{i}")}")).ToArray();
            Guid[] InsertBelow(string name) => [.. lists.Zip(parents, (l, parent) =>
            {
                var item = flex.Create(parent, CmPossibilityTags.kflidSubPossibilities, l.ClassId);
                flex.Set(item, "Name", (ws, name));
                flex.Set(item, "Abbreviation", (ws, $"9.9.{name}"));
                return item.Guid;
            })];
            (renamed, deleted) = (InsertBelow("renamed later"), InsertBelow("deleted later"));
            var entries = lexDb.Entries.Where(e => e.SensesOS.Count > 0 && e.EntryRefsOS.Count == 0).OrderBy(e => e.Guid).Take(3).ToArray();
            entries[0].SensesOS[0].SandboxMSA = SandboxGenericMSA.Create(MsaType.kStem, flex.Get<IPartOfSpeech>($"{deleted[0]}"));
            entries[0].SensesOS[0].SemanticDomainsRC.Add(flex.Get<ICmSemanticDomain>($"{deleted[1]}"));
            entries[1].AddComponent(entries[0]);
            entries[1].EntryRefsOS[0].ComplexEntryTypesRS.Add(flex.Get<ILexEntryType>($"{deleted[2]}"));
            entries[2].MakeVariantOf(entries[0], flex.Get<ILexEntryType>($"{deleted[3]}"));
            entries[2].EntryRefsOS[0].VariantEntryTypesRS.Add((ILexEntryType)lexDb.VariantEntryTypesOA.PossibilitiesOS[0]);
        });
    }

    [Fact]
    [Compares(nameof(IMiniLcmApi.CreateWritingSystem), nameof(IMiniLcmApi.UpdateWritingSystem), nameof(IMiniLcmApi.MoveWritingSystem))]
    public Task WritingSystems_Edited() => Check(SyncedProject.Untidy, (flex, files) =>
    {
        // FwWritingSystemSetupModel.Save
        var container = flex.Cache.ServiceLocator.WritingSystems;
        var manager = flex.Cache.ServiceLocator.WritingSystemManager;
        foreach (var (tag, all, current) in new[]
        {
            ("sw", container.VernacularWritingSystems, container.CurrentVernacularWritingSystems),
            ("pt-BR", container.AnalysisWritingSystems, container.CurrentAnalysisWritingSystems),
        })
        {
            var added = manager.Create(tag);
            added.Abbreviation = "Abb";
            manager.Replace(added);
            all.Add(added);
            current.Add(added);
        }
        var edited = container.CurrentAnalysisWritingSystems[0];
        edited.Abbreviation = "edited";
        var moved = container.CurrentVernacularWritingSystems[2];
        container.CurrentVernacularWritingSystems.Remove(moved);
        container.CurrentVernacularWritingSystems.Insert(1, moved);
        return async api =>
        {
            await api.CreateWritingSystem(new() { Id = Guid.NewGuid(), WsId = "sw", Type = WritingSystemType.Vernacular, Name = "Swahili (macrolanguage)", Abbreviation = "Abb", Font = "" });
            await api.CreateWritingSystem(new() { Id = Guid.NewGuid(), WsId = "pt-BR", Type = WritingSystemType.Analysis, Name = "Portuguese", Abbreviation = "Abb", Font = "" });
            var before = (await api.GetWritingSystems()).Analysis[0];
            await api.UpdateWritingSystem(before, before with { Abbreviation = "edited" });
            await api.MoveWritingSystem(files.Vernacular[2], WritingSystemType.Vernacular, new(files.Vernacular[0], files.Vernacular[1]));
        };
    });

    /// <summary>RecordList.CreateNewObject, below the last one</summary>
    private static Guid Insert(ProjectEditor flex, ICmPossibilityList list, int classId, string ws, string name, string? abbreviation = null)
    {
        var hvo = ((ISilDataAccess)flex.Data).MakeNewObject(classId, list.Hvo, CmPossibilityListTags.kflidPossibilities, list.PossibilitiesOS.Count);
        var item = flex.Cache.ServiceLocator.GetObject(hvo);
        flex.Set(item, "Name", (ws, name));
        if (abbreviation is not null) flex.Set(item, "Abbreviation", (ws, abbreviation));
        return item.Guid;
    }

    private static async Task Edit<T>(T before, Func<T, T> copy, Action<T> edit, Func<T, T, IMiniLcmApi?, Task<T>> update)
    {
        var after = copy(before);
        edit(after);
        await update(before, after, null);
    }
}
