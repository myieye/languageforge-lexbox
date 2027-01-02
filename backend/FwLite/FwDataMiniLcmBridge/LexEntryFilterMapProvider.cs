using System.Linq.Expressions;
using FwDataMiniLcmBridge.Api;
using MiniLcm.Filtering;
using SIL.LCModel;
using SIL.LCModel.Core.KernelInterfaces;

namespace FwDataMiniLcmBridge;

public class LexEntryFilterMapProvider : EntryFilterMapProvider<ILexEntry>
{
    //used to allow comparing null to an empty list, eg Senses=null should be true when there are no senses
    private static object? EmptyToNull<T>(IList<T> list) => list.Count == 0 ? null : list;
    private static object? EmptyToNull<T>(IEnumerable<T> list) => !list.Any() ? null : list;
    private static bool IsBlank(string text) => text.All(c => char.IsWhiteSpace(c) || c == TranslationSeparator[0]);
    private static string TrimBlank(string text) => IsBlank(text) ? "" : text.Trim();

    private static string PlainText(ICmObject obj, ITsMultiString text, string writingSystems)
    {
        // a list only when needed: this runs for every object
        if (!writingSystems.Contains(' ')) return obj.PickText(text, writingSystems);
        return string.Join(TranslationSeparator, WritingSystems(writingSystems).Select(ws => obj.PickText(text, ws)).Where(t => t.Length > 0));
    }

    public override Expression<Func<ILexEntry, object?>> EntrySensesSemanticDomains => e => e.AllSenses.Select(s => EmptyToNull(s.SemanticDomainsRC));
    public override Expression<Func<ILexEntry, object?>> EntrySensesSemanticDomainsCode =>
        e => e.AllSenses.SelectMany(s => s.SemanticDomainsRC)
            //don't convert this to a method group, aka keep it as a lambda as that's what Gridify expects
            // ReSharper disable once ConvertClosureToMethodGroup
            .Select(domain => LcmHelpers.GetSemanticDomainCode(domain));
    public override Expression<Func<ILexEntry, object?>> EntrySensesSemanticDomainsId =>
        e => e.AllSenses.SelectMany(s => s.SemanticDomainsRC).Select(domain => domain.Guid);
    public override Func<string, object>? EntrySensesSemanticDomainsConverter => EntryFilter.NormalizeEmptyToNull<ICmSemanticDomain>;
    public override Expression<Func<ILexEntry, object?>> EntrySensesExampleSentences =>
        e => e.AllSenses.Select(s => EmptyToNull(s.ExamplesOS.Where(example => LcmHelpers.HasText(example.Example))));
    public override Expression<Func<ILexEntry, string, object>> EntrySensesExampleSentencesSentence => (entry, ws) =>
        entry.AllSenses.SelectMany(s => s.ExamplesOS).Select(example => PlainText(example, example.Example, ws));
    public override Expression<Func<ILexEntry, string, object>> EntrySensesExampleSentencesExistingSentence => (entry, ws) =>
        entry.AllSenses.SelectMany(s => s.ExamplesOS).Where(example => LcmHelpers.HasText(example.Example))
            .Select(example => TrimBlank(PlainText(example, example.Example, ws)));
    public override Expression<Func<ILexEntry, object?>> EntrySensesExampleSentencesTranslations =>
        e => e.AllSenses.SelectMany(s => s.ExamplesOS).Where(example => LcmHelpers.HasText(example.Example))
            .Select(example => EmptyToNull(example.TranslationsOC.Where(t => LcmHelpers.HasText(t.Translation))));
    public override Func<string, object>? EntrySensesExampleSentencesTranslationsConverter => EntryFilter.NormalizeEmptyToNull<ICmTranslation>;
    public override Expression<Func<ILexEntry, string, object>> EntrySensesExampleSentencesSentenceTranslation => (entry, ws) =>
        entry.AllSenses.SelectMany(s => s.ExamplesOS).Where(example => LcmHelpers.HasText(example.Example))
            .Select(example => string.Join(TranslationSeparator,
                example.TranslationsOC.Select(t => PlainText(example, t.Translation, ws)).Where(text => !IsBlank(text))));
    public override Expression<Func<ILexEntry, string, object>> EntrySensesExampleSentencesTranslationsText => (entry, ws) =>
        entry.AllSenses.SelectMany(s => s.ExamplesOS)
            .Select(example => string.Join(TranslationSeparator,
                example.TranslationsOC.Select(t => PlainText(example, t.Translation, ws)).Where(text => !string.IsNullOrEmpty(text))));

    public override Expression<Func<ILexEntry, string, object>> EntryCustomFields => (entry, flid) => CustomFieldTexts.PlainText(entry, int.Parse(flid));
    public override Expression<Func<ILexEntry, string, object>> EntrySensesCustomFields => (entry, flid) =>
        entry.AllSenses.Select(s => CustomFieldTexts.PlainText(s, int.Parse(flid)));
    public override Expression<Func<ILexEntry, string, object>> EntrySensesExampleSentencesCustomFields => (entry, flid) =>
        entry.AllSenses.SelectMany(s => s.ExamplesOS).Select(example => CustomFieldTexts.PlainText(example, int.Parse(flid)));

    public override Expression<Func<ILexEntry, object?>> EntrySensesPictures => e => e.AllSenses.Select(s => EmptyToNull(s.PicturesOS));
    public override Func<string, object>? EntrySensesPicturesConverter => EntryFilter.NormalizeEmptyToNull<ICmPicture>;

    public override Expression<Func<ILexEntry, object?>> EntrySensesPartOfSpeechId =>
        e => e.AllSenses.Select(s =>
            s.MorphoSyntaxAnalysisRA == null ? null : s.MorphoSyntaxAnalysisRA.GetPartOfSpeechId());
    public override Expression<Func<ILexEntry, object?>> EntrySenses => e => EmptyToNull(e.AllSenses);
    public override Expression<Func<ILexEntry, string, object>> EntrySensesGloss => (entry, ws) => entry.AllSenses.Select(s => PlainText(s, s.Gloss, ws));
    public override Expression<Func<ILexEntry, string, object>> EntrySensesDefinition => (entry, ws) => entry.AllSenses.Select(s => PlainText(s, s.Definition, ws));
    public override Expression<Func<ILexEntry, string, object>> EntryNote => (entry, ws) => PlainText(entry, entry.Comment, ws);
    public override Expression<Func<ILexEntry, string, object>> EntryLexemeForm => (entry, ws) => entry.LexemeFormOA == null ? string.Empty : PlainText(entry, entry.LexemeFormOA.Form, ws);

    public override Expression<Func<ILexEntry, string, object>> EntryCitationForm => (entry, ws) => PlainText(entry, entry.CitationForm, ws);
    public override Expression<Func<ILexEntry, string, object>> EntryLiteralMeaning => (entry, ws) => PlainText(entry, entry.LiteralMeaning, ws);
    public override Expression<Func<ILexEntry, object?>> EntryMorphType => e => LcmHelpers.FromLcmMorphType(e.PrimaryMorphType);
    public override Expression<Func<ILexEntry, object?>> EntryComplexFormTypes => e => EmptyToNull(e.ComplexFormEntryRefs.SelectMany(r => r.ComplexEntryTypesRS));
    public override Func<string, object>? EntryComplexFormTypesConverter => EntryFilter.NormalizeEmptyToNull<ILexEntryType>;

    // ILexEntry.PublishIn is a virtual property that inverts DoNotPublishInRC against all publications
    public override Expression<Func<ILexEntry, object?>> EntryPublishIn => e => EmptyToNull(e.PublishIn);
    public override Expression<Func<ILexEntry, object?>> EntryPublishInId => e => e.PublishIn.Select(p => p.Guid);
    public override Func<string, object>? EntryPublishInConverter => EntryFilter.NormalizeEmptyToNull<ICmPossibility>;
    public override Expression<Func<ILexEntry, object?>> EntryCommentThreads => e => null;
    public override Expression<Func<ILexEntry, object?>> EntryOpenCommentThreads => e => null;
    public override Expression<Func<ILexEntry, object?>> EntryUnreadComments => e => null;
}
