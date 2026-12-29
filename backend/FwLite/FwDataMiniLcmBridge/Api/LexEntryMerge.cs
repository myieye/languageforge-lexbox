using System.Runtime.CompilerServices;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Application;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Core.Text;
using SIL.LCModel.Infrastructure;

namespace FwDataMiniLcmBridge.Api;

/// <summary>
/// FieldWorks' own merge of two entries, which also moves what MiniLcm doesn't know: allomorphs, pronunciations, etymologies, relations and links from texts.
/// It gives each text of the entry that stays the value of both, one after the other, so the values that somebody chose are written afterwards.
/// </summary>
internal class LexEntryMerge(FwDataMiniLcmApi api)
{
    private LcmCache Cache => api.Cache;

    /// <summary>
    /// must be called as part of an lcm action
    /// </summary>
    /// <param name="combinedSenses">Senses of the two entries, and the sense that each becomes part of</param>
    /// <param name="result">All texts, the morph type and the parts of speech as they should be. The rest of it isn't used</param>
    public void Merge(ILexEntry source, ILexEntry target, IReadOnlyDictionary<ILexSense, ILexSense> combinedSenses, Entry result)
    {
        source.KeepMsasWithinTheirEntries();
        target.KeepMsasWithinTheirEntries();
        JoinRepeatedVariantsOf(source, target);
        JoinRepeatedVariantLinks(source, target);
        if (IsHeadwordOfSource(source, target, result)) SwapLexemeForms(source, target);
        // MergeObject deletes it when only the texts are the same, and links from texts with it
        if (source.LexemeFormOA is { } form && target.LexemeFormOA is { } other && form.ClassID != other.ClassID) target.AlternateFormsOS.Add(form);
        MoveCustomFields(source, target);
        MoveCustomFieldsOfForms(source, target);
        MergeAllomorphIntoHeadword(source, target);
        var complexFormTypes = source.ComplexFormEntryRefs.Concat(target.ComplexFormEntryRefs).SelectMany(r => r.ComplexEntryTypesRS).Distinct().ToArray();
        RemoveLinksThatCloseALoop(source, target);
        var words = WordsWithGrammaticalInfo([.. source.MorphoSyntaxAnalysesOC, .. target.MorphoSyntaxAnalysesOC]);
        // It would give these the info of their sense, delete their own, and then throw when it compares that
        var withOtherInfo = words.Where(w => w.Sense is not null && w.Sense.MorphoSyntaxAnalysisRA != w.Word.MsaRA).ToArray();
        foreach (var (word, _, _) in withOtherInfo) word.SenseRA = null;
        target.MergeObject(source, true);
        foreach (var (word, sense, _) in withOtherInfo) word.SenseRA = sense;
        // It joins grammatical info that is the same, also of the target alone, and only takes the senses along
        foreach (var (word, sense, same) in words)
        {
            // Not a word that it cleared altogether
            if (word.SenseRA == sense) word.MsaRA ??= same.FirstOrDefault(info => info.IsValidObject);
        }
        // MergeObject deletes a ref without components, and its types with it
        foreach (var type in complexFormTypes.Except(target.ComplexFormEntryRefs.SelectMany(r => r.ComplexEntryTypesRS)))
            api.AddComplexFormType(target, type.Guid);

        // After the entries, so that a sense never uses the grammatical info of another entry
        foreach (var (sense, into) in combinedSenses)
        {
            var partOfSpeechId = result.Senses.Find(s => s.Id == into.Guid)?.PartOfSpeechId;
            CombineSenses(sense, into, partOfSpeechId);
        }
        api.WriteTexts(target, result);
    }

    /// <summary>must be called as part of an lcm action, with two senses of the same entry. The texts of the remaining one are written afterwards</summary>
    public void CombineSenses(ILexSense sense, ILexSense into, Guid? partOfSpeechId)
    {
        JoinRepeatedVariantLinks(sense, into);
        MoveCustomFields(sense, into);
        MoveOutOf(sense, into);
        RemoveRefusedLinks(sense, into);
        var wordsWithoutSense = new[] { sense, into }.Select(s => s.MorphoSyntaxAnalysisRA).OfType<IMoMorphSynAnalysis>().Distinct()
            .SelectMany(info => info.ReferringObjects.OfType<IWfiMorphBundle>()).Where(word => word.SenseRA is null).ToArray();
        // Inflection class and the like come with the part of speech
        if (partOfSpeechId is not null && sense.MorphoSyntaxAnalysisRA?.GetPartOfSpeechId() == partOfSpeechId
            && into.MorphoSyntaxAnalysisRA?.GetPartOfSpeechId() != partOfSpeechId)
            into.MorphoSyntaxAnalysisRA = sense.MorphoSyntaxAnalysisRA;
        // Texts name both a sense and its grammatical info, which MergeObject deletes when no other sense has it
        var grammaticalInfo = sense.MorphoSyntaxAnalysisRA;
        var linksFromTexts = sense.ReferringObjects.OfType<IWfiMorphBundle>().Where(b => b.SenseRA == sense && b.MsaRA == grammaticalInfo).ToArray();
        into.MergeObject(sense, true);
        foreach (var link in linksFromTexts) link.MsaRA = into.MorphoSyntaxAnalysisRA;
        // Unless another sense still has their info
        foreach (var word in wordsWithoutSense) word.MsaRA ??= into.MorphoSyntaxAnalysisRA;
    }

    /// <summary>Words in texts that name one of these, with the ones that LibLCM takes for the same</summary>
    private static (IWfiMorphBundle Word, ILexSense? Sense, IMoMorphSynAnalysis[] Same)[] WordsWithGrammaticalInfo(IMoMorphSynAnalysis[] infos)
    {
        return [.. infos.SelectMany(info => info.ReferringObjects.OfType<IWfiMorphBundle>()
            .Select(word => (word, (ILexSense?)word.SenseRA, infos.Where(other => IsSame(info, other)).ToArray())))];

        // LibLCM throws when it compares a derivation step
        static bool IsSame(IMoMorphSynAnalysis info, IMoMorphSynAnalysis other) => info == other || (info is not IMoDerivStepMsa && info.EqualsMsa(other));
    }

    /// <summary>A sense gets the subsenses of the one that is merged into it, so it can't be one of them</summary>
    private static void MoveOutOf(ILexSense sense, ILexSense subsense)
    {
        for (var owner = subsense.Owner; owner is ILexSense; owner = owner.Owner)
        {
            if (owner != sense) continue;
            var siblings = sense.Owner is ILexSense parent ? parent.SensesOS : sense.Entry.SensesOS;
            siblings.Insert(siblings.IndexOf(sense), subsense);
            return;
        }
    }

    /// <summary>FieldWorks makes the form of the entry that goes an allomorph. Only writing the text of the other form would lose the text of this one.</summary>
    private bool IsHeadwordOfSource(ILexEntry source, ILexEntry target, Entry result)
    {
        var chosen = result.LexemeForm[api.GetWritingSystemId(Cache.DefaultVernWs)];
        // Without a text of its own, the form of the target gets that of the source
        return !string.IsNullOrEmpty(chosen) && IsForm(source) && !IsForm(target) && !string.IsNullOrEmpty(target.LexemeFormOA?.Form.VernacularDefaultWritingSystem?.Text);

        bool IsForm(ILexEntry entry) =>
            entry.LexemeFormOA?.Form.VernacularDefaultWritingSystem?.Text?.Normalize() == chosen.Normalize();
    }

    private static void SwapLexemeForms(ILexEntry source, ILexEntry target)
    {
        var form = target.LexemeFormOA;
        // It would be deleted if something else took its place
        target.AlternateFormsOS.Add(form);
        target.LexemeFormOA = source.LexemeFormOA;
        source.LexemeFormOA = form;
    }

    /// <summary>
    /// Such an allomorph comes from an earlier merge the other way round. MergeObject would keep the form twice.
    /// One that is spelled differently in another writing system stays: the headword gets the texts that were chosen for it, so that spelling would be lost.
    /// </summary>
    private void MergeAllomorphIntoHeadword(ILexEntry source, ILexEntry target)
    {
        if (target.LexemeFormOA is not { } headword || TextOf(headword) is not { } text) return;
        foreach (var same in source.AlternateFormsOS.Where(f => f.ClassID == headword.ClassID && f.MorphTypeRA == headword.MorphTypeRA && TextOf(f) == text).ToArray())
        {
            if (same.Form.AvailableWritingSystemIds.Any(ws => same.Form.get_String(ws).Text is { Length: > 0 } other && other != headword.Form.get_String(ws).Text)) continue;
            MoveCustomFields(same, headword);
            headword.MergeObject(same, true);
        }
    }

    /// <summary>
    /// liblcm throws for a loop that a link to the source would close, and never returns when it later finds one that the source's own links closed.
    /// </summary>
    private static void RemoveLinksThatCloseALoop(ILexEntry source, ILexEntry target)
    {
        RemoveRefusedLinks(source, target);
        foreach (var link in source.EntryRefsOS.ToArray())
        {
            foreach (var component in link.ComponentLexemesRS.Distinct().ToArray())
            {
                var entry = component as ILexEntry ?? ((ILexSense)component).Entry;
                // liblcm drops links between the two itself
                if (entry != target && FwDataMiniLcmApi.FieldWorksRefusesLink(target, component)) Remove(link, component);
            }
        }

    }

    /// <summary>Links that FieldWorks accepts to one object, but not to the other one</summary>
    private static void RemoveRefusedLinks(ICmObject from, ICmObject into)
    {
        foreach (var link in from.ReferringObjects.OfType<ILexEntryRef>().ToArray())
        {
            if (FwDataMiniLcmApi.FieldWorksRefusesLink(link.OwningEntry, into)) Remove(link, from);
        }
    }

    private static void Remove(ILexEntryRef link, ICmObject component)
    {
        FwDataMiniLcmApi.RemoveAll(link.ComponentLexemesRS, component);
        FwDataMiniLcmApi.DeleteIfEmpty(link);
    }

    /// <summary>
    /// Appends the paragraphs of each custom field with formatted text. MergeObject can't do it: it throws when the other object has no such text yet,
    /// and also when both have one, because it then deletes an object whose text it has just deleted.
    /// It also leaves out dates and formatted single lines. Of two dates, the one that is there stays.
    /// </summary>
    private void MoveCustomFields(ICmObject from, ICmObject into)
    {
        var metaData = Cache.ServiceLocator.GetInstance<IFwMetaDataCacheManaged>();
        var data = Cache.DomainDataByFlid;
        foreach (var field in metaData.GetFields(from.ClassID, true, (int)CellarPropertyTypeFilter.OwningAtomic).Where(metaData.IsCustom))
        {
            if (GetText(from) is not { } text) continue;
            var other = GetText(into) ?? (IStText)Cache.ServiceLocator.GetObject(data.MakeNewObject(StTextTags.kClassId, into.Hvo, field, -2));
            foreach (var paragraph in text.ParagraphsOS.ToArray()) other.ParagraphsOS.Add(paragraph);
            data.DeleteObj(text.Hvo);
            CustomProperties(Cache).Remove(new(from, field));

            IStText? GetText(ICmObject owner) =>
                data.get_ObjectProp(owner.Hvo, field) is var hvo and not 0 ? Cache.ServiceLocator.GetObject(hvo) as IStText : null;
        }
        var managedData = Cache.ServiceLocator.GetInstance<ISilDataAccessManaged>();
        foreach (var field in metaData.GetFields(from.ClassID, true, (int)CellarPropertyTypeFilter.All).Where(metaData.IsCustom))
        {
            switch ((CellarPropertyType)metaData.GetFieldType(field))
            {
                case CellarPropertyType.GenDate:
                    if (managedData.get_GenDateProp(into.Hvo, field).IsEmpty) managedData.SetGenDate(into.Hvo, field, managedData.get_GenDateProp(from.Hvo, field));
                    break;
                case CellarPropertyType.MultiString:
                    var (texts, others) = (data.get_MultiStringProp(from.Hvo, field), data.get_MultiStringProp(into.Hvo, field));
                    for (var i = 0; i < texts.StringCount; i++)
                    {
                        var text = texts.GetStringFromIndex(i, out var ws);
                        var other = others.get_String(ws);
                        if (string.IsNullOrEmpty(text.Text) || text.Equals(other)) continue;
                        data.SetMultiStringAlt(into.Hvo, field, ws, string.IsNullOrEmpty(other.Text) ? text : TsStringUtils.MergeString(text, other, true));
                    }
                    break;
            }
        }
    }

    /// <summary>Call this after a merge that failed: taking it back also empties fields</summary>
    public static void ForgetEmptiedFields(LcmCache cache)
    {
        var properties = CustomProperties(cache);
        foreach (var (key, _) in properties.Where(p => p.Value is null).ToArray()) properties.Remove(key);
    }

    /// <summary>For an emptied field it keeps null, which it can't handle when it deletes the owner</summary>
    [UnsafeAccessor(UnsafeAccessorKind.Field)]
    private static extern ref Dictionary<Tuple<ICmObject, int>, object> CustomProperties(LcmCache cache);

    /// <summary>MergeObject also merges the lexeme forms, or makes that of the source an allomorph, and then merges allomorphs that are the same</summary>
    private void MoveCustomFieldsOfForms(ILexEntry source, ILexEntry target)
    {
        IEnumerable<IMoForm> allomorphs = [.. target.AlternateFormsOS, .. source.AlternateFormsOS];
        if (source.LexemeFormOA is { } from && target.LexemeFormOA is { } into)
        {
            var (fromText, intoText) = (TextOf(from), TextOf(into));
            if (fromText != intoText && fromText is not null && intoText is not null) allomorphs = allomorphs.Append(from);
            else if (from.ClassID == into.ClassID) MoveCustomFields(from, into);
        }
        // The first one in the list of the target stays
        foreach (var same in allomorphs.OrderBy(f => f.Owner == target ? 0 : f == source.LexemeFormOA ? 1 : 2).GroupBy(f => (f.ClassID, TextOf(f), f.MorphTypeRA)))
        {
            foreach (var repeated in same.Skip(1).ToArray()) MoveCustomFields(repeated, same.First());
        }
    }

    private static string? TextOf(IMoForm form) => form.Form.VernacularDefaultWritingSystem?.Text;

    /// <summary>Entries or senses that both entries are a variant of</summary>
    private void JoinRepeatedVariantsOf(ILexEntry source, ILexEntry target)
    {
        foreach (var main in source.VariantEntryRefs.SelectMany(r => r.ComponentLexemesRS).Distinct().ToArray())
        {
            if (FwDataMiniLcmApi.VariantRefFor(source, main) is { } repeated && FwDataMiniLcmApi.VariantRefFor(target, main) is { } kept)
                Join(repeated, source, main, kept, target, main);
        }
    }

    /// <summary>Entries that are a variant of both objects</summary>
    private void JoinRepeatedVariantLinks(ICmObject from, ICmObject into)
    {
        foreach (var variantEntry in FwDataMiniLcmApi.VariantBackRefs(from).Select(r => r.OwningEntry).Distinct().ToArray())
        {
            if (FwDataMiniLcmApi.VariantRefFor(variantEntry, from) is { } repeated && FwDataMiniLcmApi.VariantRefFor(variantEntry, into) is { } kept)
                Join(repeated, variantEntry, from, kept, variantEntry, into);
        }
    }

    /// <summary>Only the first ref to an entry or sense is read, so it gets the types and comment of the other one</summary>
    private void Join(ILexEntryRef repeated, ILexEntry repeatedOwner, ICmObject repeatedMain, ILexEntryRef kept, ILexEntry keptOwner, ICmObject keptMain)
    {
        if (repeated != kept)
        {
            if (kept.ComponentLexemesRS.Any(o => o != keptMain)) kept = api.MoveToOwnRef(keptOwner, kept, keptMain);
            var types = VariantTypeRef.Join([.. kept.VariantEntryTypesRS.Select(t => t.Guid)], [.. repeated.VariantEntryTypesRS.Select(t => t.Guid)]).ToHashSet();
            foreach (var type in repeated.VariantEntryTypesRS.Except(kept.VariantEntryTypesRS).Where(t => types.Contains(t.Guid)).ToArray()) kept.VariantEntryTypesRS.Add(type);
            foreach (var type in kept.VariantEntryTypesRS.Where(t => !types.Contains(t.Guid)).ToArray()) FwDataMiniLcmApi.RemoveAll(kept.VariantEntryTypesRS, type);
            kept.Summary.MergeAlternatives(repeated.Summary, true, "; ");
        }
        foreach (var entryRef in repeatedOwner.VariantEntryRefs.Where(r => r.ComponentLexemesRS.Contains(repeatedMain)).ToArray())
        {
            FwDataMiniLcmApi.RemoveAll(entryRef.ComponentLexemesRS, repeatedMain);
            FwDataMiniLcmApi.DeleteIfEmpty(entryRef);
        }
    }
}
