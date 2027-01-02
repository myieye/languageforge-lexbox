using System.Linq.Expressions;

namespace MiniLcm.Filtering;

/// <summary>
/// Filters a list with one row per sense the way entries are filtered, except that the row's own sense is the only one an entry has.
/// So "noun" leaves out the verb senses of the same word, and "noun, body" needs both in one sense.
/// </summary>
/// <param name="sensesMember">The property of <typeparamref name="TEntry"/> that <paramref name="rowSenses"/> takes the place of.</param>
public abstract class SenseRowFilterMapProvider<TEntry, TRow>(
    EntryFilterMapProvider<TEntry> entries,
    Expression<Func<TRow, TEntry>> rowEntry,
    string sensesMember,
    LambdaExpression rowSenses) : EntryFilterMapProvider<TRow>
{
    private Expression<Func<TRow, object?>> ForRow(Expression<Func<TEntry, object?>> map)
    {
        return Expression.Lambda<Func<TRow, object?>>(Rewrite(map), rowEntry.Parameters[0]);
    }

    private Expression<Func<TRow, string, object>> ForRow(Expression<Func<TEntry, string, object>> map)
    {
        return Expression.Lambda<Func<TRow, string, object>>(Rewrite(map), rowEntry.Parameters[0], map.Parameters[1]);
    }

    private Expression Rewrite(LambdaExpression map)
    {
        var row = rowEntry.Parameters[0];
        var senses = new Replacer(e => e == rowSenses.Parameters[0], row).Visit(rowSenses.Body)!;
        var entry = map.Parameters[0];
        var body = new Replacer(e => e is MemberExpression member && member.Expression == entry && member.Member.Name == sensesMember, senses).Visit(map.Body)!;
        return new Replacer(e => e == entry, rowEntry.Body).Visit(body)!;
    }

    private sealed class Replacer(Func<Expression, bool> matches, Expression replacement) : ExpressionVisitor
    {
        public override Expression? Visit(Expression? node) => node is not null && matches(node) ? replacement : base.Visit(node);
    }

    public override Expression<Func<TRow, object?>> EntrySensesSemanticDomains => ForRow(entries.EntrySensesSemanticDomains);
    public override Expression<Func<TRow, object?>> EntrySensesSemanticDomainsCode => ForRow(entries.EntrySensesSemanticDomainsCode);
    public override Expression<Func<TRow, object?>> EntrySensesSemanticDomainsId => ForRow(entries.EntrySensesSemanticDomainsId);
    public override Func<string, object>? EntrySensesSemanticDomainsConverter => entries.EntrySensesSemanticDomainsConverter;
    public override Expression<Func<TRow, object?>> EntrySensesExampleSentences => ForRow(entries.EntrySensesExampleSentences);
    public override Expression<Func<TRow, string, object>> EntrySensesExampleSentencesSentence => ForRow(entries.EntrySensesExampleSentencesSentence);
    public override Expression<Func<TRow, string, object>> EntrySensesExampleSentencesExistingSentence => ForRow(entries.EntrySensesExampleSentencesExistingSentence);
    public override Expression<Func<TRow, object?>> EntrySensesExampleSentencesTranslations => ForRow(entries.EntrySensesExampleSentencesTranslations);
    public override Func<string, object>? EntrySensesExampleSentencesTranslationsConverter => entries.EntrySensesExampleSentencesTranslationsConverter;
    public override Expression<Func<TRow, string, object>> EntrySensesExampleSentencesTranslationsText => ForRow(entries.EntrySensesExampleSentencesTranslationsText);
    public override Expression<Func<TRow, string, object>> EntrySensesExampleSentencesSentenceTranslation => ForRow(entries.EntrySensesExampleSentencesSentenceTranslation);
    public override Expression<Func<TRow, object?>> EntrySensesPictures => ForRow(entries.EntrySensesPictures);
    public override Func<string, object>? EntrySensesPicturesConverter => entries.EntrySensesPicturesConverter;
    public override Expression<Func<TRow, object?>> EntrySensesPartOfSpeechId => ForRow(entries.EntrySensesPartOfSpeechId);
    public override Func<string, object>? EntrySensesPartOfSpeechIdConverter => entries.EntrySensesPartOfSpeechIdConverter;
    public override Expression<Func<TRow, object?>> EntrySenses => ForRow(entries.EntrySenses);
    public override Expression<Func<TRow, string, object>> EntrySensesGloss => ForRow(entries.EntrySensesGloss);
    public override Expression<Func<TRow, string, object>> EntrySensesDefinition => ForRow(entries.EntrySensesDefinition);
    public override Expression<Func<TRow, string, object>> EntryNote => ForRow(entries.EntryNote);
    public override Expression<Func<TRow, string, object>> EntryLexemeForm => ForRow(entries.EntryLexemeForm);
    public override Expression<Func<TRow, string, object>> EntryCitationForm => ForRow(entries.EntryCitationForm);
    public override Expression<Func<TRow, string, object>> EntryLiteralMeaning => ForRow(entries.EntryLiteralMeaning);
    public override Expression<Func<TRow, string, object>> EntryCustomFields => ForRow(entries.EntryCustomFields);
    public override Expression<Func<TRow, string, object>> EntrySensesCustomFields => ForRow(entries.EntrySensesCustomFields);
    public override Expression<Func<TRow, string, object>> EntrySensesExampleSentencesCustomFields => ForRow(entries.EntrySensesExampleSentencesCustomFields);
    public override Expression<Func<TRow, object?>> EntryMorphType => ForRow(entries.EntryMorphType);
    public override Expression<Func<TRow, object?>> EntryComplexFormTypes => ForRow(entries.EntryComplexFormTypes);
    public override Func<string, object>? EntryComplexFormTypesConverter => entries.EntryComplexFormTypesConverter;
    public override Expression<Func<TRow, object?>> EntryPublishIn => ForRow(entries.EntryPublishIn);
    public override Expression<Func<TRow, object?>> EntryPublishInId => ForRow(entries.EntryPublishInId);
    public override Func<string, object>? EntryPublishInConverter => entries.EntryPublishInConverter;
    public override Expression<Func<TRow, object?>> EntryCommentThreads => ForRow(entries.EntryCommentThreads);
    public override Expression<Func<TRow, object?>> EntryOpenCommentThreads => ForRow(entries.EntryOpenCommentThreads);
    public override Expression<Func<TRow, object?>> EntryUnreadComments => ForRow(entries.EntryUnreadComments);
}
