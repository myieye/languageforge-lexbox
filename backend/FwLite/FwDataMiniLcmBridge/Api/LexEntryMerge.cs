using System.Runtime.CompilerServices;
using MiniLcm.Models;
using SIL.LCModel;
using SIL.LCModel.Application;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Core.KernelInterfaces;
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
        TakeChosenRecordings(source.CitationForm, target.CitationForm, result.CitationForm);
        if (source.LexemeFormOA is { } sourceForm && target.LexemeFormOA is { } targetForm) TakeChosenRecordings(sourceForm.Form, targetForm.Form, result.LexemeForm);
        // MergeObject would join them. Until the chosen text is written, the target would have another headword, and come back as the last of its homographs
        source.CitationForm.VernacularDefaultWritingSystem = target.CitationForm.VernacularDefaultWritingSystem;
        RemoveSecondRecordings(source, target);
        MoveCustomFields(source, target);
        PrepareFormsThatAreMerged(source, target);
        MergeAllomorphIntoHeadword(source, target);
        var complexFormTypes = target.ComplexFormEntryRefs.Concat(source.ComplexFormEntryRefs).SelectMany(r => r.ComplexEntryTypesRS).Distinct().ToArray();
        RemoveLinksThatCloseALoop(source, target);
        RemoveRepeatedComponents(source, target);
        RemoveComponentsOfBoth(source, target);
        KeepInfoOfWords([.. source.MorphoSyntaxAnalysesOC, .. target.MorphoSyntaxAnalysesOC], () => target.MergeObject(source, true));
        // MergeObject deletes a ref without components, and its types with it
        foreach (var type in complexFormTypes.Except(target.ComplexFormEntryRefs.SelectMany(r => r.ComplexEntryTypesRS)))
            api.AddComplexFormType(target, type.Guid);

        // After the entries, so that a sense never uses the grammatical info of another entry
        foreach (var (sense, into) in combinedSenses)
        {
            CombineSenses(sense, into, result.Senses.Find(s => s.Id == into.Guid));
        }
        api.WriteTexts(target, result);
    }

    /// <summary>must be called as part of an lcm action, with two senses of the same entry. The texts of the remaining one are written afterwards</summary>
    public void CombineSenses(ILexSense sense, ILexSense into, Sense? result)
    {
        var partOfSpeechId = result?.PartOfSpeechId;
        JoinRepeatedVariantLinks(sense, into);
        MoveCustomFields(sense, into);
        MoveOutOf(sense, into);
        RemoveRefusedLinks(sense, into);
        RemoveRepeatedComponents(sense, into);
        RemoveRepeatedReversalLinks(sense, into);
        if (result is not null) TakeChosenRecordings(sense.Definition, into.Definition, result.Definition);
        RemoveSecondRecordings(sense, into);
        KeepInfoOfWords([.. into.Entry.MorphoSyntaxAnalysesOC], () =>
        {
            // Inflection class and the like come with the part of speech
            if (partOfSpeechId is not null && sense.MorphoSyntaxAnalysisRA?.GetPartOfSpeechId() == partOfSpeechId
                && into.MorphoSyntaxAnalysisRA?.GetPartOfSpeechId() != partOfSpeechId)
                into.MorphoSyntaxAnalysisRA = sense.MorphoSyntaxAnalysisRA;
            into.MergeObject(sense, true);
        }, sense, into);
    }

    /// <summary>
    /// LibLCM deletes grammatical info that is repeated or that no sense has any more, and most words in texts that name it lose it then.
    /// Here a word that has the info of its sense follows that sense. Any other word keeps its own as long as it is there,
    /// then gets the one that LibLCM took for the same, and otherwise that of its sense or of the combined one.
    /// </summary>
    private static void KeepInfoOfWords(IMoMorphSynAnalysis[] infos, Action merge, ILexSense? combined = null, ILexSense? into = null)
    {
        var words = infos.SelectMany(info => info.ReferringObjects.OfType<IWfiMorphBundle>().Select(word =>
            (Word: word, Sense: word.SenseRA, HasThatOfItsSense: word.SenseRA?.MorphoSyntaxAnalysisRA == info, Same: infos.Where(other => IsSame(info, other)).ToArray()))).ToArray();
        // It would give these the info of their sense, delete their own, and then throw when it compares that
        foreach (var (word, _, hasThatOfItsSense, _) in words) if (!hasThatOfItsSense) word.SenseRA = null;
        merge();
        foreach (var (word, sense, hasThatOfItsSense, _) in words)
        {
            var now = SenseNow(sense);
            if (!hasThatOfItsSense) word.SenseRA = now;
            // Not a word that it cleared altogether
            else if (word.SenseRA == now) word.MsaRA = now?.MorphoSyntaxAnalysisRA;
        }
        // Only now, because LibLCM can delete info as soon as one word gets another
        foreach (var (word, sense, _, same) in words)
        {
            var now = SenseNow(sense);
            if (word.SenseRA == now) word.MsaRA ??= same.FirstOrDefault(info => info.IsValidObject) ?? now?.MorphoSyntaxAnalysisRA ?? into?.MorphoSyntaxAnalysisRA;
        }

        ILexSense? SenseNow(ILexSense? sense) => sense is not null && sense == combined ? into : sense;

        // LibLCM throws when it compares a derivation step
        static bool IsSame(IMoMorphSynAnalysis info, IMoMorphSynAnalysis other) => info == other || (info is not IMoDerivStepMsa && info.EqualsMsa(other));
    }

    /// <summary>One without a file on this computer can't be written afterwards, so its name has to come from the one that goes</summary>
    private void TakeChosenRecordings(ITsMultiString from, ITsMultiString into, MultiString chosen) =>
        TakeChosenRecordings(from, into, ws => chosen.Values.TryGetValue(ws, out var text) ? text : null);

    private void TakeChosenRecordings(ITsMultiString from, ITsMultiString into, RichMultiString chosen) =>
        TakeChosenRecordings(from, into, ws => chosen.TryGetValue(ws, out var text) ? text.GetPlainText() : null);

    private void TakeChosenRecordings(ITsMultiString from, ITsMultiString into, Func<WritingSystemId, string?> chosen)
    {
        for (var i = 0; i < from.StringCount; i++)
        {
            var recording = from.GetStringFromIndex(i, out var ws);
            var other = into.get_String(ws).Text;
            if (recording.Length == 0 || string.IsNullOrEmpty(other) || !api.GetWritingSystemId(ws).IsAudio) continue;
            if (chosen(api.GetWritingSystemId(ws)) is { } uri && uri == api.ToMediaUri(recording.Text) && uri != api.ToMediaUri(other)) into.set_String(ws, recording);
        }
    }

    /// <summary>
    /// MergeObject joins the names of two recordings like texts, and then neither can be played.
    /// Writing the chosen one afterwards isn't enough: one without a file on this computer can't be written.
    /// </summary>
    private void RemoveSecondRecordings(ICmObject from, ICmObject into)
    {
        var data = Cache.DomainDataByFlid;
        var metaData = Cache.ServiceLocator.GetInstance<IFwMetaDataCacheManaged>();
        var audio = Cache.ServiceLocator.WritingSystems.AllWritingSystems.Select(ws => ws.Handle).Where(ws => api.GetWritingSystemId(ws).IsAudio).ToArray();
        foreach (var field in metaData.GetFields(from.ClassID, true, (int)CellarPropertyTypeFilter.All).Where(f => !metaData.get_IsVirtual(f)))
        {
            switch ((CellarPropertyType)metaData.GetFieldType(field))
            {
                case CellarPropertyType.String when IsRecording(data.get_StringProp(from.Hvo, field)) && IsRecording(data.get_StringProp(into.Hvo, field)):
                    data.SetString(from.Hvo, field, null);
                    break;
                case CellarPropertyType.MultiString or CellarPropertyType.MultiUnicode:
                    foreach (var ws in audio.Where(ws => data.get_MultiStringAlt(from.Hvo, field, ws).Length > 0 && data.get_MultiStringAlt(into.Hvo, field, ws).Length > 0))
                        data.SetMultiStringAlt(from.Hvo, field, ws, TsStringUtils.EmptyString(ws));
                    break;
            }
        }

        bool IsRecording(ITsString? text) => text is { Length: > 0 } && audio.Contains(text.get_WritingSystemAt(0));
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
            RemoveSecondRecordings(same, headword);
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

    /// <summary>MergeObject puts the remaining one in the place of the other, so a complex form of both would have that component twice, and keep that when the merge is undone</summary>
    private static void RemoveRepeatedComponents(ICmObject from, ICmObject into)
    {
        foreach (var link in from.ReferringObjects.OfType<ILexEntryRef>().Where(r => r.ComponentLexemesRS.Contains(from) && r.ComponentLexemesRS.Contains(into)).ToArray())
        {
            foreach (var list in new[] { link.PrimaryLexemesRS, link.ShowComplexFormsInRS, link.ComponentLexemesRS })
            {
                if (list.Contains(from) && !list.Contains(into)) list.Insert(list.IndexOf(from), into);
                FwDataMiniLcmApi.RemoveAll(list, from);
            }
        }
        // FLEx can have several refs for one complex form
        foreach (var link in from.ReferringObjects.OfType<ILexEntryRef>().Where(r => r.RefType == LexEntryRefTags.krtComplexForm && r.ComponentLexemesRS.Contains(from)).ToArray())
        {
            if (ComplexFormRefWith(link.OwningEntry, into) is { } kept) RemoveRepeated(link, from, kept, into);
        }
    }

    /// <summary>MergeObject keeps the refs of both entries, so a component of both would be there twice</summary>
    private static void RemoveComponentsOfBoth(ILexEntry source, ILexEntry target)
    {
        foreach (var link in source.ComplexFormEntryRefs.ToArray())
        {
            foreach (var component in link.ComponentLexemesRS.Distinct().ToArray())
            {
                if (ComplexFormRefWith(target, component) is { } kept) RemoveRepeated(link, component, kept, component);
            }
        }
    }

    private static ILexEntryRef? ComplexFormRefWith(ILexEntry complexForm, ICmObject component) =>
        complexForm.ComplexFormEntryRefs.FirstOrDefault(r => r.ComponentLexemesRS.Contains(component));

    /// <summary>A ref that has no other component left goes, so its types and comment go to the one that stays</summary>
    /// <param name="same">What the component is in the ref that stays</param>
    private static void RemoveRepeated(ILexEntryRef link, ICmObject component, ILexEntryRef kept, ICmObject same)
    {
        // Where FLEx shows the complex form. LCM adds a primary one to the second list too, so that one comes last
        var isShown = link.ShowComplexFormsInRS.Contains(component) || kept.ShowComplexFormsInRS.Contains(same);
        if (link.PrimaryLexemesRS.Contains(component) && !kept.PrimaryLexemesRS.Contains(same)) kept.PrimaryLexemesRS.Add(same);
        if (!isShown) FwDataMiniLcmApi.RemoveAll(kept.ShowComplexFormsInRS, same);
        else if (!kept.ShowComplexFormsInRS.Contains(same)) kept.ShowComplexFormsInRS.Add(same);
        FwDataMiniLcmApi.RemoveAll(link.ComponentLexemesRS, component);
        if (link.ComponentLexemesRS.Count > 0) return;
        foreach (var type in link.ComplexEntryTypesRS.Except(kept.ComplexEntryTypesRS).ToArray()) kept.ComplexEntryTypesRS.Add(type);
        kept.Summary.MergeAlternatives(link.Summary, true, "; ");
        FwDataMiniLcmApi.DeleteIfEmpty(link);
    }

    /// <summary>As with components</summary>
    private static void RemoveRepeatedReversalLinks(ILexSense from, ILexSense into)
    {
        foreach (var entry in from.ReferringReversalIndexEntries.Where(e => e.SensesRS.Contains(into)).ToArray())
        {
            FwDataMiniLcmApi.RemoveAll(entry.SensesRS, from);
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
        ForgetDeletedItems(from);
        ForgetDeletedItems(into);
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

    /// <summary>
    /// When a list item is deleted, liblcm mostly leaves its id in custom fields with room for one item, and saves it.
    /// MergeObject throws for such a field, and so does every other way to read or clear it.
    /// </summary>
    private void ForgetDeletedItems(ICmObject obj)
    {
        var metaData = Cache.ServiceLocator.GetInstance<IFwMetaDataCacheManaged>();
        lock (Cache)
        {
            var properties = CustomProperties(Cache);
            foreach (var field in metaData.GetFields(obj.ClassID, true, (int)CellarPropertyTypeFilter.ReferenceAtomic).Where(metaData.IsCustom))
            {
                var isDeleted = properties.GetValueOrDefault(new(obj, field)) switch
                {
                    ICmObject item => !item.IsValidObject,
                    // As it is in the file, until something reads it
                    ICmObjectId id => !Cache.ServiceLocator.ObjectRepository.IsValidObjectId(id.Guid),
                    _ => false
                };
                if (isDeleted) properties.Remove(new(obj, field));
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
    private void PrepareFormsThatAreMerged(ILexEntry source, ILexEntry target)
    {
        IEnumerable<IMoForm> allomorphs = [.. target.AlternateFormsOS, .. source.AlternateFormsOS];
        if (source.LexemeFormOA is { } from && target.LexemeFormOA is { } into)
        {
            var (fromText, intoText) = (TextOf(from), TextOf(into));
            if (fromText != intoText && fromText is not null && intoText is not null) allomorphs = allomorphs.Append(from);
            else if (from.ClassID == into.ClassID) Move(from, into);
        }
        // The first one in the list of the target stays
        foreach (var same in allomorphs.OrderBy(f => f.Owner == target ? 0 : f == source.LexemeFormOA ? 1 : 2).GroupBy(f => (f.ClassID, TextOf(f), f.MorphTypeRA)))
        {
            foreach (var repeated in same.Skip(1).ToArray()) Move(repeated, same.First());
        }

        void Move(IMoForm from, IMoForm into)
        {
            MoveCustomFields(from, into);
            RemoveSecondRecordings(from, into);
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
