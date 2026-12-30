using System.Linq.Expressions;
using Gridify;
using LcmCrdt.Data;
using LinqToDB;
using MiniLcm.Filtering;

namespace LcmCrdt;

public class EntryFilterMapProvider : EntryFilterMapProvider<Entry>
{
    //Sql.Property reaches the raw jsonb column, dodging the Json.Query rewrite: the
    //empty-list check must compare the column (= '[]'), which linq2db can't do through
    //the json_each table form.
    public override Expression<Func<Entry, object?>> EntrySensesSemanticDomains =>
        e => e.Senses.Select(s => Sql.Property<IList<SemanticDomain>>(s, nameof(Sense.SemanticDomains)));
    public override Expression<Func<Entry, object?>> EntrySensesSemanticDomainsCode =>
        e => e.Senses.SelectMany(s => s.SemanticDomains).Select(sd => Json.Value(sd, sd => sd.Code));
    public override Expression<Func<Entry, object?>> EntrySensesSemanticDomainsId =>
        e => e.Senses.SelectMany(s => s.SemanticDomains).Select(sd => Json.Value(sd, sd => sd.Id.ToString()));
    public override Func<string, object>? EntrySensesSemanticDomainsConverter =>
        EntryFilter.NormalizeEmptyToEmptyList<SemanticDomain>;
    public override Expression<Func<Entry, object?>> EntrySensesExampleSentences => e => e.Senses.Select(s => s.ExampleSentences);
    public override Expression<Func<Entry, string, object>> EntrySensesExampleSentencesSentence =>
        (e, ws) => e.Senses.SelectMany(s => s.ExampleSentences).Select(example => Json.Value(example.Sentence, ms => ms[ws])!.GetPlainText());
    //Sql.Property reaches the raw jsonb column (like SemanticDomains) so the empty-list check compares the column (= '[]').
    public override Expression<Func<Entry, object?>> EntrySensesExampleSentencesTranslations =>
        e => e.Senses.SelectMany(s => s.ExampleSentences).Select(example => Sql.Property<IList<Translation>>(example, nameof(ExampleSentence.Translations)));
    public override Func<string, object>? EntrySensesExampleSentencesTranslationsConverter =>
        EntryFilter.NormalizeEmptyToEmptyList<Translation>;
    public override Expression<Func<Entry, string, object>> EntrySensesExampleSentencesSentenceTranslation =>
        (e, ws) => e.Senses.SelectMany(s => s.ExampleSentences).Where(example => Json.HasPlainText(example.Sentence)).Select(example => Json.TranslationsPlainText(Sql.Property<IList<Translation>>(example, nameof(ExampleSentence.Translations)), ws));
    public override Expression<Func<Entry, string, object>> EntrySensesExampleSentencesTranslationsText =>
        (e, ws) => e.Senses.SelectMany(s => s.ExampleSentences).Select(example => Json.TranslationsPlainText(Sql.Property<IList<Translation>>(example, nameof(ExampleSentence.Translations)), ws));
    public override Expression<Func<Entry, string, object>> EntryCustomFields =>
        (e, id) => Json.CustomFieldPlainText(Sql.Property<CustomFieldValues>(e, nameof(Entry.CustomFields)), id);
    public override Expression<Func<Entry, string, object>> EntrySensesCustomFields =>
        (e, id) => e.Senses.Select(s => Json.CustomFieldPlainText(Sql.Property<CustomFieldValues>(s, nameof(Sense.CustomFields)), id));
    public override Expression<Func<Entry, string, object>> EntrySensesExampleSentencesCustomFields =>
        (e, id) => e.Senses.SelectMany(s => s.ExampleSentences).Select(example => Json.CustomFieldPlainText(Sql.Property<CustomFieldValues>(example, nameof(ExampleSentence.CustomFields)), id));
    //Sql.Property reaches the raw jsonb column (like SemanticDomains) so the empty-list check compares the column (= '[]').
    public override Expression<Func<Entry, object?>> EntrySensesPictures =>
        e => e.Senses.Select(s => Sql.Property<List<Picture>>(s, nameof(Sense.Pictures)));
    public override Func<string, object>? EntrySensesPicturesConverter => EntryFilter.NormalizeEmptyToEmptyList<Picture>;
    //with 15,000 entries, using the index on part of speech for each entry took over 30 seconds
    public override Expression<Func<Entry, object?>> EntrySensesPartOfSpeechId => e => e.Senses.Select(s => SqlHelpers.StoredIdWithoutIndex(s.PartOfSpeechId));
    public override Func<string, object>? EntrySensesPartOfSpeechIdConverter =>
        value => Guid.TryParse(value, out var id) ? SqlHelpers.StoredId(id)
            : value is "" ? value
            : throw new GridifyFilteringException($"'{value}' is not the id of a part of speech");
    public override Expression<Func<Entry, object?>> EntrySenses => e => e.Senses;

    public override Expression<Func<Entry, string, object>> EntrySensesGloss =>
        (entry, ws) => entry.Senses.Select(s => Json.Value(s.Gloss, ms => ms[ws]));
    public override Expression<Func<Entry, string, object>> EntrySensesDefinition =>
        (entry, ws) => entry.Senses.Select(s => Json.Value(s.Definition, ms => ms[ws])!.GetPlainText());
    public override Expression<Func<Entry, string, object>> EntryNote => (entry, ws) => Json.Value(entry.Note, ms => ms[ws])!.GetPlainText();
    public override Expression<Func<Entry, string, object>> EntryLexemeForm => (entry, ws) => Json.Value(entry.LexemeForm, ms => ms[ws])!;
    public override Expression<Func<Entry, string, object>> EntryCitationForm => (entry, ws) => Json.Value(entry.CitationForm, ms => ms[ws])!;
    public override Expression<Func<Entry, string, object>> EntryLiteralMeaning => (entry, ws) => Json.Value(entry.LiteralMeaning, ms => ms[ws])!.GetPlainText();
    public override Expression<Func<Entry, object?>> EntryMorphType => e => e.MorphType;
    public override Expression<Func<Entry, object?>> EntryComplexFormTypes => e => e.ComplexFormTypes;
    public override Func<string, object>? EntryComplexFormTypesConverter => EntryFilter.NormalizeEmptyToEmptyList<ComplexFormType>;
    public override Expression<Func<Entry, object?>> EntryPublishIn =>
        e => Sql.Property<List<Publication>>(e, nameof(Entry.PublishIn));
    public override Expression<Func<Entry, object?>> EntryPublishInId =>
        e => e.PublishIn.Select(p => Json.Value(p, p => p.Id.ToString()));
    public override Func<string, object>? EntryPublishInConverter => EntryFilter.NormalizeEmptyToEmptyList<Publication>;

    public override Expression<Func<Entry, object?>> EntryCommentThreads => e => EntryQueryHelpers.QueryCommentThreads(e);
    public override Expression<Func<Entry, object?>> EntryOpenCommentThreads => e => EntryQueryHelpers.QueryOpenCommentThreads(e);
    public override Expression<Func<Entry, object?>> EntryUnreadComments => e => EntryQueryHelpers.QueryEntryUnreadComments(e);
}
